using System;
using System.Runtime.InteropServices;
using FolderPopup.Application;

namespace FolderPopup.Infrastructure.Windows
{
    /// <summary>
    /// Пиксели значков напрямую из GDI. Прозрачность читается сами: стандартное преобразование HBITMAP
    /// на части систем теряет или искажает её.
    /// </summary>
    public static class IconPixels
    {
        static byte[]? Read(IntPtr hbm, out int w, out int h)
        {
            w = 0; h = 0;
            var bm = new BITMAP();
            if (hbm == IntPtr.Zero || IconNative.GetObject(hbm, Marshal.SizeOf<BITMAP>(), ref bm) == 0) return null;
            w = bm.bmWidth; h = Math.Abs(bm.bmHeight);
            if (w <= 0 || h <= 0 || w > 2048 || h > 2048) return null;
            var bi = new BITMAPINFO { biSize = 40, biWidth = w, biHeight = -h, biPlanes = 1, biBitCount = 32 };   // сверху вниз
            var buf = new byte[w * h * 4];
            var dc = IconNative.GetDC(IntPtr.Zero);
            try { return IconNative.GetDIBits(dc, hbm, 0, (uint)h, buf, ref bi, 0) == 0 ? null : buf; }
            finally { IconNative.ReleaseDC(IntPtr.Zero, dc); }
        }

        static bool NoAlpha(byte[] px)
        {
            for (int i = 3; i < px.Length; i += 4) if (px[i] != 0) return false;
            return true;
        }

        /// <summary>Картинка оболочки: прозрачность обычно умножена на цвет, возвращаем обычную.</summary>
        public static PixelImage? FromBitmap(HBitmapHandle handle)
        {
            var px = Read(handle.Value, out var w, out var h);
            if (px == null) return null;
            if (NoAlpha(px)) { for (int i = 3; i < px.Length; i += 4) px[i] = 255; return new PixelImage(w, h, px); }
            bool premultiplied = true;
            for (int i = 0; i < px.Length && premultiplied; i += 4)
                premultiplied = px[i] <= px[i + 3] && px[i + 1] <= px[i + 3] && px[i + 2] <= px[i + 3];
            if (premultiplied)
                for (int i = 0; i < px.Length; i += 4)
                {
                    int a = px[i + 3];
                    if (a == 0 || a == 255) continue;
                    for (int c = 0; c < 3; c++) px[i + c] = (byte)Math.Min(255, (px[i + c] * 255 + a / 2) / a);
                }
            return new PixelImage(w, h, px);
        }

        static PixelImage? FromIcon(IntPtr hicon)
        {
            if (!IconNative.GetIconInfo(hicon, out var info)) return null;
            try
            {
                var px = Read(info.hbmColor, out var w, out var h);
                if (px == null) return null;
                if (NoAlpha(px))   // старый значок без прозрачности: берём её из маски
                {
                    var mask = Read(info.hbmMask, out _, out _);
                    for (int i = 0; i < px.Length; i += 4)
                        px[i + 3] = (byte)(mask != null && i < mask.Length && mask[i] != 0 ? 0 : 255);
                }
                return new PixelImage(w, h, px);
            }
            finally
            {
                if (info.hbmColor != IntPtr.Zero) Native.DeleteObject(info.hbmColor);
                if (info.hbmMask != IntPtr.Zero) Native.DeleteObject(info.hbmMask);
            }
        }

        /// <summary>Значок прямо из exe, dll или ico в нужном размере (меньший растягивается).</summary>
        public static PixelImage? FromFile(string path, int index, int size)
        {
            var icons = new IntPtr[1];
            var ids = new int[1];
            int n = IconNative.PrivateExtractIcons(path, index, size, size, icons, ids, 1, 0);
            if (n <= 0 || icons[0] == IntPtr.Zero) return null;
            try { return FromIcon(icons[0]); }
            finally { IconNative.DestroyIcon(icons[0]); }
        }
    }
}
