using System.Runtime.InteropServices;
using System.IO;
namespace FolderPopup;

public static class ShortcutHelper
{
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    static extern void SHChangeNotify(int eventId, uint flags, string path, IntPtr item2);

    // Сообщаем Проводнику об изменении только нашего ярлыка и рабочего стола (кэш иконок системы не сбрасываем)
    static void UpdateItem(string path) => SHChangeNotify(0x00002000, 0x0005, path, IntPtr.Zero);   // SHCNE_UPDATEITEM
    static void UpdateDir(string path) => SHChangeNotify(0x00001000, 0x0005, path, IntPtr.Zero);    // SHCNE_UPDATEDIR

    static string Desktop => Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);

    public static string LnkPath(PopupDef p) => Path.Combine(Desktop, p.Name + ".lnk");

    public static dynamic Shell() => Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")!)!;

    // Наш ли это ярлык (ведёт на FolderPopup.exe с аргументом --open)
    static bool IsOurs(string lnk)
    {
        try
        {
            var s = Shell().CreateShortcut(lnk);
            string target = s.TargetPath;
            string args = s.Arguments;
            return args.StartsWith("--open") &&
                   string.Equals(Path.GetFileName(target), Path.GetFileName(Environment.ProcessPath), StringComparison.OrdinalIgnoreCase);
        }
        catch { return false; }
    }

    // true, если на рабочем столе уже лежит чужой ярлык с таким именем
    public static bool NameBusy(string name)
    {
        var lnk = Path.Combine(Desktop, name + ".lnk");
        return File.Exists(lnk) && !IsOurs(lnk);
    }

    public static bool Create(PopupDef p, string? lnkPath = null)
    {
        var lnk = lnkPath ?? LnkPath(p);
        if (File.Exists(lnk) && !IsOurs(lnk)) return false;   // чужой ярлык не затираем

        var ico = IconBuilder.BuildDesktopIcon(p);
        var s = Shell().CreateShortcut(lnk);
        s.TargetPath = Environment.ProcessPath;
        s.Arguments = "--open " + p.Id;
        s.IconLocation = ico + ",0";
        s.Save();
        UpdateItem(lnk);
        UpdateDir(Desktop);
        IconBuilder.CleanupDesktopIcons(p, ico);
        return true;
    }

    // Пересобирает иконку ярлыка, если состав попапа или иконки изменились
    public static void Refresh(PopupDef p)
    {
        var lnk = LnkPath(p);
        if (!File.Exists(lnk) || !IsOurs(lnk)) return;
        var ico = IconBuilder.BuildDesktopIcon(p);
        string cur = Shell().CreateShortcut(lnk).IconLocation;
        if (!cur.StartsWith(ico, StringComparison.OrdinalIgnoreCase)) Create(p);
    }

    public static void Delete(PopupDef p)
    {
        try
        {
            var lnk = LnkPath(p);
            if (File.Exists(lnk) && IsOurs(lnk)) File.Delete(lnk);
        }
        catch { }
    }

    // Для --cleanup: удаляет все наши ярлыки на рабочем столе (в том числе от версии 1.x)
    public static void DeleteAllOurs()
    {
        try
        {
            foreach (var f in Directory.EnumerateFiles(Desktop, "*.lnk"))
                if (IsOurs(f)) try { File.Delete(f); } catch { }
        }
        catch { }
    }
}
