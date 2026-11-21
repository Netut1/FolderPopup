using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Windows.Media;
using System.Windows.Media.Imaging;
namespace FolderPopup;

// Элемент попапа: приложение, файл, папка или копия ярлыка (если у ярлыка нет обычного пути)
public class PopupItem
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..8];
    public string Name { get; set; } = "";
    public string Kind { get; set; } = "file";   // file | folder | app | link
    public string Target { get; set; } = "";     // путь; для link это имя файла-копии в папке links
    public string Args { get; set; } = "";
    public string WorkDir { get; set; } = "";
    public string Source { get; set; } = "";     // откуда добавлено

    [JsonIgnore] public PopupDef? Owner { get; set; }
    [JsonIgnore] public bool Expanded { get; set; }
    [JsonIgnore] public string IconPath => Owner == null ? "" : Path.Combine(Owner.IconsDir, Id + ".png");
    [JsonIgnore] public string RunPath => Kind == "link" && Owner != null ? Path.Combine(Owner.LinksDir, Target) : Target;
    [JsonIgnore] public ImageSource? Icon => IconBuilder.LoadPng(IconPath);
    [JsonIgnore] public string KindText => Kind switch
    {
        "folder" => "папка", "app" => "программа", "startapp" => "приложение", "link" => "ярлык", _ => "файл"
    };

    public bool Exists() => Kind == "startapp" || (Kind == "folder" ? Directory.Exists(Target) : File.Exists(RunPath));
}

// Попап: название и список элементов; всё лежит в %AppData%\FolderPopup\Popups\<id>\
public class PopupDef
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..8];
    public string Name { get; set; } = "";
    public int Version { get; set; } = 2;   // версия формата данных, для будущих миграций
    public List<PopupItem> Items { get; set; } = new();

    [JsonIgnore] public bool Expanded { get; set; }
    [JsonIgnore] public string Dir => Path.Combine(Store.Root, Id);
    [JsonIgnore] public string IconsDir => Path.Combine(Dir, "icons");
    [JsonIgnore] public string LinksDir => Path.Combine(Dir, "links");
    [JsonIgnore] public string SizeText => Store.SizeText(this);
}

public static class Store
{
    public static readonly string Root = Path.Combine(Config.Dir, "Popups");

    // ---------- загрузка и сохранение ----------

    public static List<PopupDef> LoadAll()
    {
        var list = new List<PopupDef>();
        if (!Directory.Exists(Root)) return list;
        foreach (var d in Directory.EnumerateDirectories(Root))
        {
            var p = Load(Path.GetFileName(d));
            if (p != null) list.Add(p);
        }
        return list.OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    public static PopupDef? Load(string id)
    {
        try
        {
            if (id.Length == 0 || !id.All(char.IsLetterOrDigit)) return null;   // защита от странных аргументов
            var p = JsonSerializer.Deserialize<PopupDef>(File.ReadAllText(Path.Combine(Root, id, "popup.json")));
            if (p == null) return null;
            p.Id = id;
            foreach (var i in p.Items) i.Owner = p;
            return p;
        }
        catch { return null; }
    }

    public static void Save(PopupDef p)
    {
        Directory.CreateDirectory(p.Dir);
        var tmp = Path.Combine(p.Dir, "popup.json.tmp");
        File.WriteAllText(tmp, JsonSerializer.Serialize(p, new JsonSerializerOptions { WriteIndented = true }));
        File.Move(tmp, Path.Combine(p.Dir, "popup.json"), true);
    }

    public static PopupDef Create(string name)
    {
        var p = new PopupDef { Name = name };
        Save(p);
        return p;
    }

    public static void DeleteData(PopupDef p)
    {
        try { Directory.Delete(p.Dir, true); } catch { }
    }

    // ---------- названия ----------

    static readonly string[] Reserved =
    {
        "CON", "PRN", "AUX", "NUL",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9"
    };

    public static bool BadName(string name) =>
        name.Length == 0
        || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0
        || name.EndsWith(' ') || name.EndsWith('.')
        || Reserved.Contains(name.ToUpperInvariant());

    public static bool NameTaken(string name, PopupDef? except = null) =>
        LoadAll().Any(x => x.Id != except?.Id && string.Equals(x.Name, name, StringComparison.CurrentCultureIgnoreCase));

    public static string SizeText(PopupDef p)
    {
        long n = 0;
        try { n = new DirectoryInfo(p.Dir).EnumerateFiles("*", SearchOption.AllDirectories).Sum(f => f.Length); }
        catch { }
        return n < 1024 * 1024 ? $"{Math.Max(1, n / 1024)} КБ" : $"{n / 1024.0 / 1024.0:F1} МБ";
    }

    // ---------- элементы ----------

    // Добавляет путь в попап. Возвращает элемент (новый или уже существующий) или null
    public static PopupItem? AddItem(PopupDef p, string path)
    {
        try
        {
            var it = new PopupItem { Owner = p, Source = path };
            string iconSource = path;

            if (Directory.Exists(path))
            {
                it.Kind = "folder";
                it.Target = path;
                var n = Path.GetFileName(path.TrimEnd('\\'));
                it.Name = n.Length > 0 ? n : path;
            }
            else if (File.Exists(path))
            {
                var ext = Path.GetExtension(path).ToLowerInvariant();
                it.Name = Path.GetFileNameWithoutExtension(path);

                if (ext == ".lnk")
                {
                    var s = ShortcutHelper.Shell().CreateShortcut(path);
                    string target = s.TargetPath;
                    if (string.Equals(target, Environment.ProcessPath, StringComparison.OrdinalIgnoreCase))
                        return null;   // это ярлык одного из наших попапов
                    if (target.Length > 0 && File.Exists(target))
                    {
                        it.Kind = "app";
                        it.Target = target;
                        it.Args = s.Arguments;
                        it.WorkDir = s.WorkingDirectory;
                    }
                    else if (target.Length > 0 && Directory.Exists(target))
                    {
                        it.Kind = "folder";
                        it.Target = target;
                    }
                    else
                    {
                        // Store-приложения: ищем такое же приложение в меню «Пуск» и ссылаемся на него напрямую
                        var app = StartApps.FindByName(it.Name);
                        if (app != null) { it.Kind = "startapp"; it.Target = app.AppId; }
                        else CopyLink(p, it, path);   // иначе храним копию ярлыка
                    }
                }
                else if (ext == ".url") CopyLink(p, it, path);
                else
                {
                    it.Kind = ext == ".exe" ? "app" : "file";
                    it.Target = path;
                }
            }
            else return null;

            if (it.Kind != "link")
            {
                var same = p.Items.FirstOrDefault(i => i.Kind == it.Kind &&
                    string.Equals(i.Target, it.Target, StringComparison.OrdinalIgnoreCase) && i.Args == it.Args);
                if (same != null) return same;
            }

            p.Items.Add(it);
            SaveIcon(p, it, iconSource);   // если не получилось, повторим позже
            Save(p);
            return it;
        }
        catch { return null; }
    }

    static void CopyLink(PopupDef p, PopupItem it, string path)
    {
        Directory.CreateDirectory(p.LinksDir);
        it.Kind = "link";
        it.Target = it.Id + Path.GetExtension(path);
        File.Copy(path, Path.Combine(p.LinksDir, it.Target), true);
    }

    // Удаляет только нашу запись, нашу иконку и нашу копию ярлыка
    public static void RemoveItem(PopupDef p, PopupItem it)
    {
        p.Items.Remove(it);
        try { File.Delete(it.IconPath); } catch { }
        if (it.Kind == "link") try { File.Delete(it.RunPath); } catch { }
        Save(p);
    }

    // После перетаскивания с рабочего стола удаляем только ярлыки; реальные файлы и папки не трогаем
    public static void RemoveDroppedOriginal(string path)
    {
        try
        {
            var ext = Path.GetExtension(path).ToLowerInvariant();
            if (ext == ".lnk" || ext == ".url") File.Delete(path);
        }
        catch { }
    }

    // ---------- иконки ----------

    public static bool SaveIcon(PopupDef p, PopupItem it, string? source = null)
    {
        var src = source ?? (it.Kind == "startapp" ? StartApps.Parsing(it.Target) : it.Kind == "link" ? it.RunPath : it.Target);
        var bmp = IconBuilder.GetShellIcon(src, 128, 3);
        if (bmp == null) return false;
        try
        {
            Directory.CreateDirectory(p.IconsDir);
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(bmp));
            var tmp = it.IconPath + ".tmp";
            using (var fs = File.Create(tmp)) enc.Save(fs);
            File.Move(tmp, it.IconPath, true);
            return true;
        }
        catch { return false; }
    }

    public static bool EnsureIcon(PopupDef p, PopupItem it) => File.Exists(it.IconPath) || SaveIcon(p, it);

    // Фоновые повторные попытки получить иконки (каждые 3 секунды, не дольше maxSeconds)
    public static void EnsureIconsBackground(PopupDef p, List<PopupItem> items, int maxSeconds, Action<PopupItem> onIcon)
    {
        var t = new Thread(() =>
        {
            var left = new List<PopupItem>(items);
            var until = DateTime.UtcNow.AddSeconds(maxSeconds);
            while (left.Count > 0)
            {
                foreach (var it in left.ToList())
                    if (EnsureIcon(p, it)) { left.Remove(it); onIcon(it); }
                if (left.Count == 0 || DateTime.UtcNow >= until) break;
                Thread.Sleep(3000);
            }
        });
        t.SetApartmentState(ApartmentState.STA);
        t.IsBackground = true;
        t.Start();
    }

    // ---------- запуск ----------

    public static void Launch(PopupItem it)
    {
        if (it.Kind == "startapp") { StartApps.Launch(it.Target); return; }
        var psi = new ProcessStartInfo(it.RunPath) { UseShellExecute = true };
        if (it.Kind == "app")
        {
            if (it.Args.Length > 0) psi.Arguments = it.Args;
            if (Directory.Exists(it.WorkDir)) psi.WorkingDirectory = it.WorkDir;
        }
        Process.Start(psi);
    }
}
