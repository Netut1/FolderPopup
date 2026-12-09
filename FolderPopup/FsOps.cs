using System;
using System.IO;
namespace FolderPopup;

// Файловые операции для перетаскивания: перемещение с проверками, уникальные имена, ярлыки
public static class FsOps
{
    public static string Desktop => Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
    public static string CommonDesktop => Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory);

    static string Norm(string p) => Path.GetFullPath(p).TrimEnd('\\', '/');

    static bool SamePath(string a, string b)
    {
        try { return b.Length > 0 && string.Equals(Norm(a), Norm(b), StringComparison.OrdinalIgnoreCase); }
        catch { return false; }
    }

    // Лежит ли элемент прямо на рабочем столе (личном или общем)
    public static bool IsOnDesktop(string path)
    {
        try
        {
            var dir = Path.GetDirectoryName(path.TrimEnd('\\', '/'));
            return dir != null && (SamePath(dir, Desktop) || SamePath(dir, CommonDesktop));
        }
        catch { return false; }
    }

    // Находится ли path внутри folder (или это та же папка)
    public static bool IsInside(string path, string folder)
    {
        try
        {
            var p = Norm(path) + "\\";
            var f = Norm(folder) + "\\";
            return p.StartsWith(f, StringComparison.OrdinalIgnoreCase);
        }
        catch { return false; }
    }

    // Свободное имя в папке: «имя», затем «имя (2)», «имя (3)»...
    public static string UniquePath(string dir, string name, bool isDir)
    {
        var p = Path.Combine(dir, name);
        if (!File.Exists(p) && !Directory.Exists(p)) return p;
        var stem = isDir ? name : Path.GetFileNameWithoutExtension(name);
        var ext = isDir ? "" : Path.GetExtension(name);
        int n = 2;
        while (true)
        {
            p = Path.Combine(dir, $"{stem} ({n++}){ext}");
            if (!File.Exists(p) && !Directory.Exists(p)) return p;
        }
    }

    // Перемещает файл или папку в папку destDir; возвращает новый путь. При ошибке бросает исключение
    public static string MoveInto(string src, string destDir)
    {
        src = src.TrimEnd('\\', '/');
        bool isDir = Directory.Exists(src);
        if (!isDir && !File.Exists(src)) throw new FileNotFoundException(L.T("Не найдено:") + "\n" + src);
        if (!Directory.Exists(destDir)) throw new DirectoryNotFoundException(L.T("Папка не найдена:") + "\n" + destDir);
        if (isDir && IsInside(destDir, src)) throw new IOException(L.T("Нельзя переместить папку внутрь самой себя."));

        var parent = Path.GetDirectoryName(src);
        if (parent != null && SamePath(parent, destDir)) return src;   // уже там

        var dest = UniquePath(destDir, Path.GetFileName(src), isDir);
        if (!isDir) { File.Move(src, dest); return dest; }

        bool sameVolume = string.Equals(Path.GetPathRoot(Norm(src)), Path.GetPathRoot(Norm(destDir)),
                                        StringComparison.OrdinalIgnoreCase);
        if (sameVolume) Directory.Move(src, dest);
        else { CopyDir(src, dest); Directory.Delete(src, true); }
        return dest;
    }

    public static void CopyDir(string src, string dest)
    {
        Directory.CreateDirectory(dest);
        foreach (var f in Directory.GetFiles(src)) File.Copy(f, Path.Combine(dest, Path.GetFileName(f)));
        foreach (var d in Directory.GetDirectories(src)) CopyDir(d, Path.Combine(dest, Path.GetFileName(d)));
    }

    // Создаёт ярлык на программу
    public static void CreateShortcut(string lnkPath, string target, string args, string workDir)
    {
        var s = ShortcutHelper.Shell().CreateShortcut(lnkPath);
        s.TargetPath = target;
        if (args.Length > 0) s.Arguments = args;
        if (workDir.Length > 0 && Directory.Exists(workDir)) s.WorkingDirectory = workDir;
        s.Save();
    }
}
