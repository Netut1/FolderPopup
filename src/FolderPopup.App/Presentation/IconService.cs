using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using FolderPopup.Application;
using FolderPopup.Domain;
using FolderPopup.Infrastructure.Windows;

namespace FolderPopup.Presentation;

/// <summary>Иконки элементов: свои PNG в данных попапа, иконки оболочки для реальных папок, иконка ярлыка на рабочем столе.</summary>
public sealed class IconService
{
    const string IconsRev = "5";   // версия обработки иконок (как в версии 1.x): маленькие иконки растягиваются до общего размера
    readonly ILinkStore _links;
    readonly Dictionary<string, (long ticks, BitmapImage img)> _cache = new();

    public IconService(ILinkStore links) { _links = links; ShellIconSource.Log = IconLog.Write; }

    public static string IconsDir(string popupId) => Path.Combine(Config.PopupsDir, popupId, "icons");
    public static string IconPath(string popupId, string itemId) => Path.Combine(IconsDir(popupId), itemId + ".png");

    // ---------- загрузка PNG ----------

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
        catch (Exception ex) when (ex is IOException or NotSupportedException or InvalidOperationException) { return null; }
    }

    /// <summary>Уменьшенная копия для списков: декодируется сразу в нужный размер и кэшируется до смены файла.</summary>
    public BitmapImage? LoadSmall(string path, int px)
    {
        try
        {
            if (path.Length == 0 || !File.Exists(path)) return null;
            var key = path + "|" + px;
            long ticks = File.GetLastWriteTimeUtc(path).Ticks;
            lock (_cache)
                if (_cache.TryGetValue(key, out var c) && c.ticks == ticks) return c.img;

            var bi = new BitmapImage();
            bi.BeginInit();
            bi.CacheOption = BitmapCacheOption.OnLoad;
            bi.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
            bi.DecodePixelWidth = px;
            bi.UriSource = new Uri(path);
            bi.EndInit();
            bi.Freeze();
            lock (_cache)
            {
                if (_cache.Count > 400) _cache.Clear();
                _cache[key] = (ticks, bi);
            }
            return bi;
        }
        catch (Exception ex) when (ex is IOException or NotSupportedException or InvalidOperationException) { return null; }
    }

    // ---------- иконки оболочки ----------

    /// <summary>Иконка из оболочки Windows (файл, папка, shell:AppsFolder\...) в общем размере; null, если не вышло.</summary>
    public static BitmapSource? ShellIcon(string parsingName, int size)
    {
        using var h = ShellIconSource.TryGet(parsingName, size);
        if (h == null) return null;
        try
        {
            var bs = System.Windows.Interop.Imaging.CreateBitmapSourceFromHBitmap(
                h.Value, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            bs.Freeze();
            return IconNormalizer.Normalize(bs, size);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.Runtime.InteropServices.COMException) { return null; }
    }

    /// <summary>Последняя попытка для содержимого реальных папок: старый способ через ассоциацию.</summary>
    public static BitmapSource? ShellIconOrAssociated(string path, int size)
    {
        var bs = ShellIcon(path, size);
        if (bs != null) return bs;
        try
        {
            using var ico = System.Drawing.Icon.ExtractAssociatedIcon(path);
            if (ico == null) return null;
            var b = System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(
                ico.Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            b.Freeze();
            return b;
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or InvalidOperationException) { return null; }
    }

    // ---------- свои иконки элементов ----------

    string? SourceFor(Popup p, PopupItem it) => it.Kind switch
    {
        ItemKind.StartApp => StartAppsCatalog.ParsingName(it.Target),
        ItemKind.Link => _links.PathOf(p.Id, it.Target),
        _ => it.Target
    };

    public bool Has(Popup p, PopupItem it) => File.Exists(IconPath(p.Id, it.Id));

    /// <summary>Создаёт PNG иконки элемента (вызывать не из UI-потока).</summary>
    public bool Ensure(Popup p, PopupItem it)
    {
        var dst = IconPath(p.Id, it.Id);
        if (File.Exists(dst)) return true;
        var src = SourceFor(p, it);
        if (src == null)
        {
            IconLog.Write(it.Kind + " | «" + it.Name + "»: источник иконки не найден (" + it.Target + ")");
            return false;
        }
        var bmp = ShellIcon(src, 128);
        if (bmp == null) return false;
        try
        {
            Directory.CreateDirectory(IconsDir(p.Id));
            WritePng(bmp, dst);
            var marker = Path.Combine(IconsDir(p.Id), ".rev");
            if (!File.Exists(marker)) File.WriteAllText(marker, IconsRev);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>Повторяет попытки в фоне (оболочка при старте бывает занята), пока иконки не появятся или не выйдет время.</summary>
    public void EnsureInBackground(Popup p, IReadOnlyList<PopupItem> items, int maxSeconds, Action<PopupItem> onIcon, Func<bool>? cancelled = null)
    {
        var left = items.ToList();
        if (left.Count == 0) return;
        Sta.Run(() =>
        {
            var until = DateTime.UtcNow.AddSeconds(maxSeconds);
            while (left.Count > 0 && DateTime.UtcNow < until)
            {
                foreach (var it in left.ToList())
                {
                    if (cancelled?.Invoke() == true) return;
                    if (Ensure(p, it)) { left.Remove(it); onIcon(it); }
                }
                if (left.Count > 0) Thread.Sleep(700);
            }
        });
    }

    /// <summary>Пересоздаёт иконку заново поверх старой. Старая заменяется, только если новая получилась.</summary>
    public bool Regenerate(Popup p, PopupItem it)
    {
        var src = SourceFor(p, it);
        if (src == null)
        {
            IconLog.Write(it.Kind + " | «" + it.Name + "»: источник иконки не найден (" + it.Target + ")");
            return false;
        }
        var bmp = ShellIcon(src, 128);
        if (bmp == null) return false;
        try
        {
            Directory.CreateDirectory(IconsDir(p.Id));
            WritePng(bmp, IconPath(p.Id, it.Id));
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }

    public void MarkCurrent(string popupId)
    {
        try { Directory.CreateDirectory(IconsDir(popupId)); File.WriteAllText(Path.Combine(IconsDir(popupId), ".rev"), IconsRev); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    public void Delete(string popupId, string itemId)
    {
        try { File.Delete(IconPath(popupId, itemId)); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    /// <summary>Старые иконки версии 1.x могли быть мелкими: один раз приводим к общему размеру.</summary>
    public void MigrateIfNeeded(string popupId)
    {
        try
        {
            var dir = IconsDir(popupId);
            if (!Directory.Exists(dir)) return;
            var marker = Path.Combine(dir, ".rev");
            if (File.Exists(marker) && File.ReadAllText(marker).Trim() == IconsRev) return;
            foreach (var f in Directory.EnumerateFiles(dir, "*.png"))
            {
                var bmp = LoadPng(f);
                if (bmp == null) continue;
                WritePng(IconNormalizer.Normalize(bmp, 128), f);
            }
            File.WriteAllText(marker, IconsRev);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    static void WritePng(BitmapSource bmp, string path)
    {
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(bmp));
        var tmp = path + ".tmp";
        using (var fs = File.Create(tmp)) enc.Save(fs);
        File.Move(tmp, path, true);
    }

    // ---------- иконка ярлыка на рабочем столе ----------

    static string Hash(string s) => Convert.ToHexString(
        System.Security.Cryptography.SHA1.HashData(System.Text.Encoding.UTF8.GetBytes(s))).Substring(0, 8);

    /// <summary>Рисует иконку 3x3 из наших PNG (оболочка не используется).</summary>
    public string BuildDesktopIcon(Popup p)
    {
        bool light = Theme.IsLight;
        var items = p.Items.Take(9).ToList();
        var dir = Path.Combine(Config.PopupsDir, p.Id, "desktop");
        Directory.CreateDirectory(dir);

        var key = Hash(light + "|" + string.Join("|", items.Select(i =>
        {
            var f = IconPath(p.Id, i.Id);
            return i.Id + ":" + (File.Exists(f) ? File.GetLastWriteTimeUtc(f).Ticks : 0);
        })));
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
                var bmp = LoadPng(IconPath(p.Id, items[i].Id));
                if (bmp == null) continue;   // иконки ещё нет: слот пустой, потом пересоберём
                dc.DrawImage(bmp, new Rect(pad + (i % 3) * cell + 6, pad + (i / 3) * cell + 6, cell - 12, cell - 12));
            }
        }
        var rtb = new RenderTargetBitmap(S, S, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(dv);
        SaveIco(rtb, icoPath);
        return icoPath;
    }

    public void CleanupDesktopIcons(Popup p, string keep)
    {
        try
        {
            foreach (var f in Directory.EnumerateFiles(Path.Combine(Config.PopupsDir, p.Id, "desktop"), "*.ico"))
                if (!string.Equals(f, keep, StringComparison.OrdinalIgnoreCase))
                    try { File.Delete(f); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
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
