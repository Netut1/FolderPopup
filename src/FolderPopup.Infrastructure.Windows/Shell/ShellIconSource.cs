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

        public static HBitmapHandle? TryGet(string parsingName, int size, int tries = 3, TimeSpan? timeoutEach = null)
        {
            var timeout = timeoutEach ?? TimeSpan.FromSeconds(5);
            var reasons = new System.Collections.Generic.List<string>();
            for (int i = 0; i < tries; i++)
            {
                var flags = FlagSets[i % FlagSets.Length];
                HBitmapHandle? res = null;
                string why = "";
                var t = new Thread(() => res = GetOnce(parsingName, size, flags, out why)) { IsBackground = true, Name = "ShellIcon" };
                t.SetApartmentState(ApartmentState.STA);
                t.Start();
                if (!t.Join(timeout)) { reasons.Add("попытка " + (i + 1) + ": нет ответа оболочки за " + (int)timeout.TotalSeconds + " с"); }
                else if (res != null) return res;
                else reasons.Add("попытка " + (i + 1) + " (флаги " + flags + "): " + why);
                if (i < tries - 1) Thread.Sleep(150);
            }
            Log?.Invoke(parsingName + " | " + string.Join("; ", reasons));
            return null;
        }

        static HBitmapHandle? GetOnce(string parsingName, int size, int flags, out string why)
        {
            object? o = null;
            why = "";
            try
            {
                var iid = Native.IID_IShellItemImageFactory;
                int hr = Native.SHCreateItemFromParsingName(parsingName, IntPtr.Zero, ref iid, out o);
                if (hr != 0) { why = "SHCreateItemFromParsingName 0x" + hr.ToString("X8"); return null; }
                var f = (IShellItemImageFactory)o;
                hr = f.GetImage(new SIZE { cx = size, cy = size }, flags, out var hbm);
                if (hr == 0 && hbm != IntPtr.Zero) return new HBitmapHandle(hbm);
                why = "GetImage 0x" + hr.ToString("X8");
                return null;
            }
            catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or InvalidCastException)
            { why = ex.GetType().Name + " 0x" + ex.HResult.ToString("X8"); return null; }
            finally { Native.Release(o); }
        }
    }
}
