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
    const int Size = 128;
    readonly ILinkStore _links;
    readonly AppIconProvider _apps;
    readonly Dictionary<string, (long ticks, BitmapImage img)> _cache = new();
    readonly object _work = new();      // значки получаются и записываются по одному
    readonly object _desktop = new();

    public IconService(ILinkStore links, AppIconProvider apps) { _links = links; _apps = apps; ShellIconSource.Log = IconLog.Write; }

    public static string IconsDir(string popupId) => Path.Combine(Config.PopupsDir, popupId, "icons");
    public static string IconPath(string popupId, string itemId) => Path.Combine(IconsDir(popupId), itemId + ".png");

    // рядом с PNG: .letter — пока только буква, .manual — картинку выбрал пользователь, .src — откуда взят значок
    static string Side(string popupId, string itemId, string ext) => Path.Combine(IconsDir(popupId), itemId + ext);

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

    // ---------- значки оболочки (содержимое реальных папок) ----------

    /// <summary>Значок из оболочки Windows в нужном размере; null, если не вышло.</summary>
    public static BitmapSource? ShellIcon(string parsingName, int size)
    {
        var px = AppIconProvider.Shell(parsingName);
        return px == null ? null : IconComposer.FromPixels(px, size);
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

    // ---------- свои значки элементов ----------

    public bool Has(Popup p, PopupItem it) => File.Exists(IconPath(p.Id, it.Id));

    /// <summary>Нужно ли получать значок: его нет, вместо него буква или исходный файл изменился (программа обновилась).</summary>
    public bool NeedsIcon(Popup p, PopupItem it)
    {
        if (!Has(p, it)) return true;
        if (File.Exists(Side(p.Id, it.Id, ".manual"))) return false;
        if (File.Exists(Side(p.Id, it.Id, ".letter"))) return true;
        try
        {
            var src = Side(p.Id, it.Id, ".src");
            if (!File.Exists(src)) return false;
            var lines = File.ReadAllLines(src);
            return lines.Length == 2 && (!File.Exists(lines[0]) || Stamp(lines[0]) != lines[1]);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }

    static string Stamp(string file) => File.GetLastWriteTimeUtc(file).Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture);

    enum Result { Unchanged, Letter, Real }

    // Настоящий значок записывается поверх чего угодно, буква — только на пустое место
    Result Fetch(Popup p, PopupItem it, bool force = false)
    {
        lock (_work)
        {
            try
            {
                // пока ждали очереди, пользователь мог выбрать картинку сам
                if (!force && File.Exists(Side(p.Id, it.Id, ".manual")) && File.Exists(IconPath(p.Id, it.Id))) return Result.Unchanged;
                Directory.CreateDirectory(IconsDir(p.Id));
                var dst = IconPath(p.Id, it.Id);
                var (bmp, source) = Find(p, it);
                if (bmp != null)
                {
                    WritePng(bmp, dst);
                    File.Delete(Side(p.Id, it.Id, ".letter"));
                    File.Delete(Side(p.Id, it.Id, ".manual"));
                    var src = Side(p.Id, it.Id, ".src");
                    if (source != null && File.Exists(source)) File.WriteAllLines(src, new[] { source, Stamp(source) });
                    else File.Delete(src);
                    return Result.Real;
                }
                if (File.Exists(dst)) return Result.Unchanged;
                WritePng(IconComposer.Letter(it.Name, Size), dst);
                File.WriteAllText(Side(p.Id, it.Id, ".letter"), "");
                return Result.Letter;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException
                or InvalidOperationException or System.Runtime.InteropServices.COMException or OverflowException)
            {
                IconLog.Write(it.Kind + " | «" + it.Name + "»: " + ex.GetType().Name + " " + ex.Message);
                return Result.Unchanged;
            }
        }
    }

    (BitmapSource?, string?) Find(Popup p, PopupItem it)
    {
        var query = new IconQuery { Name = it.Name };
        switch (it.Kind)
        {
            case ItemKind.File:
            case ItemKind.Folder:
                // у файлов и папок значок тот, что показывает Проводник
                return (ShellIcon(it.Target, Size), null);
            case ItemKind.StartApp:
                query.AppId = it.Target;
                break;
            case ItemKind.Link:
                query.ShortcutPath = _links.PathOf(p.Id, it.Target);
                break;
            default:
                query.Target = it.Target;
                // у программы, добавленной файлом, сначала её собственный значок
                if (AppRules.HasIcons(it.Target) && !AppRules.IsHostProgram(it.Target) && !AppRules.IsInstallerExe(it.Target) && FileCheck.Exists(it.Target))
                {
                    var own = IconPixels.FromFile(it.Target, 0, 256);
                    if (own != null && own.TryBounds(out _, out _, out _, out _)) return (IconComposer.FromPixels(own, Size), it.Target);
                }
                break;
        }

        var found = _apps.Find(query);
        if (found != null)
        {
            var px = found.Pixels ?? (found.LogoFile != null ? IconComposer.ReadFile(found.LogoFile) : null);
            if (px != null) return (IconComposer.FromPixels(px, Size, plateForWhite: found.LogoFile != null), found.SourceFile);
        }
        // ссылка на сайт: значок браузера от Windows здесь и есть правильный
        if (it.Kind == ItemKind.Link && query.ShortcutPath.EndsWith(".url", StringComparison.OrdinalIgnoreCase)
            && ShortcutEntry.Read(query.ShortcutPath)?.Target.StartsWith("http", StringComparison.OrdinalIgnoreCase) == true)
            return (ShellIcon(query.ShortcutPath, Size), null);

        IconLog.Write(it.Kind + " | «" + it.Name + "»: значок не найден (" + it.Target + ")");
        return (null, null);
    }

    /// <summary>Получает значок, если он нужен (вызывать не из UI-потока). true — настоящий значок на месте.</summary>
    public bool Ensure(Popup p, PopupItem it) => !NeedsIcon(p, it) || Fetch(p, it) == Result.Real;

    // паузы между повторами: сразу после входа в систему слабый компьютер отвечает не с первого раза
    static readonly int[] Pauses = { 2, 8, 20, 45 };

    /// <summary>Получает значки в фоне, повторяя с паузами; onIcon вызывается, когда картинка элемента изменилась.</summary>
    public void EnsureInBackground(Popup p, IReadOnlyList<PopupItem> items, int maxSeconds, Action<PopupItem> onIcon, Func<bool>? cancelled = null)
    {
        var left = items.ToList();
        if (left.Count == 0) return;
        Sta.Run(() =>
        {
            var until = DateTime.UtcNow.AddSeconds(maxSeconds);
            for (int pass = 0; ; pass++)
            {
                foreach (var it in left.ToList())
                {
                    if (cancelled?.Invoke() == true) return;
                    if (!NeedsIcon(p, it)) { left.Remove(it); onIcon(it); continue; }   // уже получила другая задача
                    var r = Fetch(p, it);
                    if (r == Result.Real) left.Remove(it);
                    if (r != Result.Unchanged) onIcon(it);
                }
                if (left.Count == 0 || pass >= Pauses.Length || DateTime.UtcNow.AddSeconds(Pauses[pass]) > until) return;
                for (int i = 0; i < Pauses[pass] * 4; i++)
                {
                    if (cancelled?.Invoke() == true) return;
                    Thread.Sleep(250);
                }
                _apps.Refresh();
            }
        });
    }

    /// <summary>Получает значок заново. Старый заменяется, только если нашёлся настоящий. Выбранный вручную не трогаем без force.</summary>
    public bool Regenerate(Popup p, PopupItem it, bool force = false)
    {
        if (!force && File.Exists(Side(p.Id, it.Id, ".manual"))) return true;
        return Fetch(p, it, force) == Result.Real;
    }

    /// <summary>Картинка, выбранная пользователем: png, ico или значок из exe и dll.</summary>
    public bool SetManual(Popup p, PopupItem it, string file)
    {
        var px = AppRules.HasIcons(file) ? IconPixels.FromFile(file, 0, 256) : IconComposer.ReadFile(file);
        if (px == null) return false;
        lock (_work)
        {
            try
            {
                Directory.CreateDirectory(IconsDir(p.Id));
                WritePng(IconComposer.FromPixels(px, Size), IconPath(p.Id, it.Id));
                File.Delete(Side(p.Id, it.Id, ".letter"));
                File.Delete(Side(p.Id, it.Id, ".src"));
                File.WriteAllText(Side(p.Id, it.Id, ".manual"), "");
                return true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { return false; }
        }
    }

    public void Delete(string popupId, string itemId)
    {
        foreach (var ext in new[] { ".png", ".letter", ".manual", ".src" })
            try { File.Delete(Side(popupId, itemId, ext)); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    // у каждой записи свой временный файл: две фоновые задачи не мешают друг другу
    static string Temp(string path) => path + "." + Guid.NewGuid().ToString("N") + ".tmp";

    static void WritePng(BitmapSource bmp, string path)
    {
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(bmp));
        var tmp = Temp(path);
        using (var fs = File.Create(tmp)) enc.Save(fs);
        File.Move(tmp, path, true);
    }

    // ---------- иконка ярлыка на рабочем столе ----------

    static string Hash(string s) => Convert.ToHexString(
        System.Security.Cryptography.SHA1.HashData(System.Text.Encoding.UTF8.GetBytes(s))).Substring(0, 8);

    /// <summary>Рисует иконку 3x3 из наших PNG (оболочка не используется).</summary>
    public string BuildDesktopIcon(Popup p)
    {
        lock (_desktop) return Build(p);
    }

    string Build(Popup p)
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

        var tmp = Temp(path);   // сначала временный файл, чтобы не остался битый .ico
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
