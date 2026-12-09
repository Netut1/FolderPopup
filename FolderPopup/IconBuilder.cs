using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
namespace FolderPopup;

public static class IconBuilder
{
    [StructLayout(LayoutKind.Sequential)] struct SIZE { public int cx, cy; }

    [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"),
     InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellItemImageFactory
    {
        [PreserveSig] int GetImage(SIZE size, int flags, out IntPtr hbitmap);
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    static extern int SHCreateItemFromParsingName(string path, IntPtr pbc, ref Guid riid,
        [MarshalAs(UnmanagedType.Interface)] out IShellItemImageFactory factory);

    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr h);

    // Содержимое реальной папки без скрытых файлов
    public static List<string> GetItems(string folder)
    {
        try
        {
            return new DirectoryInfo(folder).EnumerateFileSystemInfos()
                .Where(i => !i.Attributes.HasFlag(FileAttributes.Hidden))
                .OrderBy(i => i.Name, StringComparer.CurrentCultureIgnoreCase)
                .Select(i => i.FullName).ToList();
        }
        catch { return new(); }
    }

    // Иконка только через Shell; null, если не вышло (несколько попыток с разными флагами)
    public static BitmapSource? GetShellIcon(string path, int size, int tries = 3)
    {
        int[] flagSets = { 0x4 | 0x1, 0x1, 0x0 };   // ICONONLY|BIGGERSIZEOK, BIGGERSIZEOK, по умолчанию
        for (int i = 0; i < tries; i++)
        {
            try
            {
                var iid = typeof(IShellItemImageFactory).GUID;
                if (SHCreateItemFromParsingName(path, IntPtr.Zero, ref iid, out var f) == 0 &&
                    f.GetImage(new SIZE { cx = size, cy = size }, flagSets[i % flagSets.Length], out var hbm) == 0)
                {
                    try
                    {
                        var bs = Imaging.CreateBitmapSourceFromHBitmap(
                            hbm, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                        bs.Freeze();
                        return IconNormalizer.Normalize(bs, size);   // маленькие иконки растягиваем до общего размера
                    }
                    finally { DeleteObject(hbm); }
                }
            }
            catch { }
            if (i < tries - 1) Thread.Sleep(150);
        }
        return null;
    }

    // Для содержимого реальных папок: Shell, а если не вышло, старый способ
    public static BitmapSource? GetIcon(string path, int size = 64) =>
        GetShellIcon(path, size) ?? GetIconOld(path);

    // Существует ли элемент оболочки (например, shell:AppsFolder\...)
    public static bool ShellItemExists(string parsingName)
    {
        try
        {
            var iid = typeof(IShellItemImageFactory).GUID;
            return SHCreateItemFromParsingName(parsingName, IntPtr.Zero, ref iid, out _) == 0;
        }
        catch { return false; }
    }

    static BitmapSource? GetIconOld(string path)
    {
        try
        {
            using var ico = System.Drawing.Icon.ExtractAssociatedIcon(path);
            if (ico == null) return null;
            var bs = Imaging.CreateBitmapSourceFromHIcon(
                ico.Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            bs.Freeze();
            return bs;
        }
        catch { return null; }
    }

    // Наша собственная иконка из PNG-файла
    public static BitmapImage? LoadPng(string path)
    {
        try
        {
            if (path.Length == 0 || !File.Exists(path)) return null;
            var bi = new BitmapImage();
            bi.BeginInit();
            bi.CacheOption = BitmapCacheOption.OnLoad;
            bi.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
            bi.UriSource = new Uri(path);
            bi.EndInit();
            bi.Freeze();
            return bi;
        }
        catch { return null; }
    }

    // Маленькая копия иконки для списков: декодируется сразу в нужный размер (меньше памяти) и кэшируется до смены файла
    static readonly Dictionary<string, (long ticks, BitmapImage img)> IconCache = new();

    public static BitmapImage? LoadPngSmall(string path, int px)
    {
        try
        {
            if (path.Length == 0 || !File.Exists(path)) return null;
            var key = path + "|" + px;
            long ticks = File.GetLastWriteTimeUtc(path).Ticks;
            lock (IconCache)
                if (IconCache.TryGetValue(key, out var c) && c.ticks == ticks) return c.img;

            var bi = new BitmapImage();
            bi.BeginInit();
            bi.CacheOption = BitmapCacheOption.OnLoad;
            bi.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
            bi.DecodePixelWidth = px;
            bi.UriSource = new Uri(path);
            bi.EndInit();
            bi.Freeze();
            lock (IconCache)
            {
                if (IconCache.Count > 400) IconCache.Clear();
                IconCache[key] = (ticks, bi);
            }
            return bi;
        }
        catch { return null; }
    }

    static string Hash(string s) => Convert.ToHexString(
        System.Security.Cryptography.SHA1.HashData(System.Text.Encoding.UTF8.GetBytes(s))).Substring(0, 8);

    // Рисует иконку 3x3 для ярлыка попапа из наших PNG (Shell не используется)
    public static string BuildDesktopIcon(PopupDef p)
    {
        bool light = Theme.IsLight;
        var items = p.Items.Take(9).ToList();
        var dir = Path.Combine(p.Dir, "desktop");
        Directory.CreateDirectory(dir);

        var key = Hash(light + "|" + string.Join("|", items.Select(i =>
            i.Id + ":" + (File.Exists(i.IconPath) ? File.GetLastWriteTimeUtc(i.IconPath).Ticks : 0))));
        var icoPath = Path.Combine(dir, key + ".ico");
        if (File.Exists(icoPath)) return icoPath;

        const int S = 256;
        var dv = new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(dv, BitmapScalingMode.HighQuality);
        using (var dc = dv.RenderOpen())
        {
            var tile = light ? Color.FromArgb(225, 246, 246, 250) : Color.FromArgb(210, 40, 40, 48);
            dc.DrawRoundedRectangle(new SolidColorBrush(tile), null, new Rect(8, 8, S - 16, S - 16), 48, 48);

            double pad = 30, cell = (S - 2 * pad) / 3;
            for (int i = 0; i < items.Count; i++)
            {
                var bmp = LoadPng(items[i].IconPath);
                if (bmp == null) continue;   // иконки ещё нет: слот пустой, потом пересоберём
                dc.DrawImage(bmp, new Rect(pad + (i % 3) * cell + 6, pad + (i / 3) * cell + 6, cell - 12, cell - 12));
            }
        }
        var rtb = new RenderTargetBitmap(S, S, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(dv);
        SaveIco(rtb, icoPath);
        return icoPath;
    }

    // Удаляет старые иконки ярлыка этого попапа, оставляя актуальную
    public static void CleanupDesktopIcons(PopupDef p, string keep)
    {
        try
        {
            foreach (var f in Directory.EnumerateFiles(Path.Combine(p.Dir, "desktop"), "*.ico"))
                if (!string.Equals(f, keep, StringComparison.OrdinalIgnoreCase))
                    try { File.Delete(f); } catch { }
        }
        catch { }
    }

    static void SaveIco(BitmapSource bmp, string path)
    {
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(bmp));
        using var ms = new MemoryStream();
        enc.Save(ms);
        var png = ms.ToArray();

        var tmp = path + ".tmp";   // сначала временный файл, чтобы не остался битый .ico
        using (var w = new BinaryWriter(File.Create(tmp)))
        {
            w.Write((short)0); w.Write((short)1); w.Write((short)1);
            w.Write((byte)0); w.Write((byte)0); w.Write((byte)0); w.Write((byte)0);
            w.Write((short)1); w.Write((short)32);
            w.Write(png.Length); w.Write(22);
            w.Write(png);
        }
        File.Move(tmp, path, true);
    }
}
