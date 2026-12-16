using System;

namespace FolderPopup.Infrastructure.Windows
{
    public readonly struct MonitorArea
    {
        public MonitorArea(int l, int t, int r, int b, double scale) { Left = l; Top = t; Right = r; Bottom = b; Scale = scale; }
        /// <summary>Рабочая область монитора (без панели задач) в физических пикселях.</summary>
        public int Left { get; }
        public int Top { get; }
        public int Right { get; }
        public int Bottom { get; }
        /// <summary>Масштаб монитора (1.0 = 96 dpi).</summary>
        public double Scale { get; }
    }

    /// <summary>Какой монитор под точкой. Прежний код брал рабочую область только основного монитора.</summary>
    public static class MonitorHelper
    {
        public static bool TryGetCursor(out int x, out int y)
        {
            if (Native.GetCursorPos(out var p)) { x = p.X; y = p.Y; return true; }
            x = y = 0; return false;
        }

        public static MonitorArea? FromPoint(int x, int y)
        {
            try
            {
                var h = Native.MonitorFromPoint(new POINT { X = x, Y = y }, Native.MONITOR_DEFAULTTONEAREST);
                var mi = new MONITORINFO { cbSize = System.Runtime.InteropServices.Marshal.SizeOf<MONITORINFO>() };
                if (h == IntPtr.Zero || !Native.GetMonitorInfo(h, ref mi)) return null;
                double scale = 1.0;
                if (Native.GetDpiForMonitor(h, 0 /* MDT_EFFECTIVE_DPI */, out var dx, out _) == 0 && dx > 0) scale = dx / 96.0;
                return new MonitorArea(mi.rcWork.Left, mi.rcWork.Top, mi.rcWork.Right, mi.rcWork.Bottom, scale);
            }
            catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException) { return null; }
        }
    }
}
