using System;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace FolderPopup.Infrastructure.Windows
{
    /// <summary>HBITMAP от оболочки. Освобождается сам (DeleteObject), утечки GDI-объектов невозможны.</summary>
    public sealed class HBitmapHandle : SafeHandleZeroOrMinusOneIsInvalid
    {
        public HBitmapHandle(IntPtr h) : base(true) { SetHandle(h); }
        protected override bool ReleaseHandle() => Native.DeleteObject(handle);
        public IntPtr Value => handle;
    }

    /// <summary>
    /// Иконки из оболочки (IShellItemImageFactory): файлы, папки, shell:AppsFolder\...
    /// Обработчики сторонних расширений Проводника выполняются в НАШЕМ процессе, поэтому вызов идёт в отдельном потоке
    /// с таймаутом: зависший обработчик не подвесит окно и не тронет Проводник.
    /// </summary>
    public static class ShellIconSource
    {
        static readonly int[] FlagSets =
        {
            Native.SIIGBF_ICONONLY | Native.SIIGBF_BIGGERSIZEOK,   // как раньше: сначала только иконка
            Native.SIIGBF_BIGGERSIZEOK,
            0
        };

        /// <summary>Сюда уходит краткая причина, если иконку получить не удалось (для диагностики: какое приложение и почему).</summary>
        public static Action<string>? Log { get; set; }

        const int Pending = unchecked((int)0x8000000A);   // E_PENDING: оболочка ещё готовит значок
        static readonly int[] Delays = { 150, 300, 600, 1200, 2500, 4000, 4000 };

        /// <summary>
        /// Слабому компьютеру нужно время: «ещё не готово» ждём с растущими паузами, а долгий ответ не бросаем
        /// через несколько секунд. Всё идёт в отдельном потоке, общий предел — patience.
        /// </summary>
        public static HBitmapHandle? TryGet(string parsingName, int size, TimeSpan? patience = null)
        {
            var limit = patience ?? TimeSpan.FromSeconds(20);
            var reasons = new System.Collections.Generic.List<string>();
            HBitmapHandle? res = null;
            var t = new Thread(() =>
            {
                var until = DateTime.UtcNow + limit;
                int other = 0;   // ошибки не из-за неготовности: после трёх дальше ждать нечего
                for (int i = 0; ; i++)
                {
                    var flags = FlagSets[other % FlagSets.Length];
                    res = GetOnce(parsingName, size, flags, out var why, out var hr);
                    if (res != null) return;
                    lock (reasons) reasons.Add("попытка " + (i + 1) + " (флаги " + flags + "): " + why);
                    if (hr != Pending && ++other >= FlagSets.Length) return;
                    if (i >= Delays.Length || DateTime.UtcNow.AddMilliseconds(Delays[i]) >= until) return;
                    Thread.Sleep(Delays[i]);
                }
            })
            { IsBackground = true, Name = "ShellIcon" };
            t.SetApartmentState(ApartmentState.STA);
            t.Start();
            bool finished = t.Join(limit);
            if (finished && res != null) return res;
            lock (reasons)
            {
                if (!finished) reasons.Add("нет ответа оболочки за " + (int)limit.TotalSeconds + " с");
                Log?.Invoke(parsingName + " | " + string.Join("; ", reasons));
            }
            return null;
        }

        static HBitmapHandle? GetOnce(string parsingName, int size, int flags, out string why, out int hr)
        {
            hr = 0;
            object? o = null;
            why = "";
            try
            {
                var iid = Native.IID_IShellItemImageFactory;
                hr = Native.SHCreateItemFromParsingName(parsingName, IntPtr.Zero, ref iid, out o);
                if (hr != 0) { why = "SHCreateItemFromParsingName 0x" + hr.ToString("X8"); return null; }
                var f = (IShellItemImageFactory)o;
                hr = f.GetImage(new SIZE { cx = size, cy = size }, flags, out var hbm);
                if (hr == 0 && hbm != IntPtr.Zero) return new HBitmapHandle(hbm);
                why = "GetImage 0x" + hr.ToString("X8");
                return null;
            }
            catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or InvalidCastException)
            { hr = ex.HResult; why = ex.GetType().Name + " 0x" + ex.HResult.ToString("X8"); return null; }
            finally { Native.Release(o); }
        }
    }
}
