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

        public static HBitmapHandle? TryGet(string parsingName, int size, int tries = 3, TimeSpan? timeoutEach = null)
        {
            var timeout = timeoutEach ?? TimeSpan.FromSeconds(5);
            for (int i = 0; i < tries; i++)
            {
                var flags = FlagSets[i % FlagSets.Length];
                HBitmapHandle? res = null;
                var t = new Thread(() => res = GetOnce(parsingName, size, flags)) { IsBackground = true, Name = "ShellIcon" };
                t.SetApartmentState(ApartmentState.STA);
                t.Start();
                if (t.Join(timeout) && res != null) return res;
                if (i < tries - 1) Thread.Sleep(150);
            }
            return null;
        }

        static HBitmapHandle? GetOnce(string parsingName, int size, int flags)
        {
            object? o = null;
            try
            {
                var iid = Native.IID_IShellItemImageFactory;
                if (Native.SHCreateItemFromParsingName(parsingName, IntPtr.Zero, ref iid, out o) != 0) return null;
                var f = (IShellItemImageFactory)o;
                return f.GetImage(new SIZE { cx = size, cy = size }, flags, out var hbm) == 0 && hbm != IntPtr.Zero
                    ? new HBitmapHandle(hbm) : null;
            }
            catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or InvalidCastException) { return null; }
            finally { Native.Release(o); }
        }
    }
}
