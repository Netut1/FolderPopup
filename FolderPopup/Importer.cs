using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Input;
namespace FolderPopup;

// Перенос попапов из версии 1.x (реальные папки) в новые попапы и ремонт старых ярлыков
public static class Importer
{
    static string Marker => Path.Combine(Config.Dir, "import.done");

    public static List<string> LegacyFolders() => Config.Load().Where(Directory.Exists).ToList();

    // Есть старые папки, и вопрос про импорт ещё не закрывали
    public static bool Pending => !File.Exists(Marker) && LegacyFolders().Count > 0;

    public static void MarkDone()
    {
        try
        {
            Directory.CreateDirectory(Config.Dir);
            File.WriteAllText(Marker, DateTime.Now.ToString("O"));
        }
        catch { }
    }

    // Создаёт попап с названием папки (или дополняет существующий); содержимое добавляется как ссылки, папка не меняется
    public static PopupDef? ImportOne(string folder)
    {
        var name = Path.GetFileName(folder.TrimEnd('\\'));
        if (Store.BadName(name)) return null;

        var p = Store.LoadAll().FirstOrDefault(x => string.Equals(x.Name, name, StringComparison.CurrentCultureIgnoreCase))
                ?? Store.Create(name);
        foreach (var entry in IconBuilder.GetItems(folder))
        {
            if (p.Items.Any(i => string.Equals(i.Source, entry, StringComparison.OrdinalIgnoreCase))) continue;   // уже импортировано
            Store.AddItem(p, entry);
        }
        ShortcutHelper.Create(p);   // старый ярлык с тем же именем заменяется новым
        return p;
    }

    public static int Run(List<string> folders)
    {
        int count = 0;
        Mouse.OverrideCursor = Cursors.Wait;
        try
        {
            foreach (var f in folders)
                if (ImportOne(f) != null) count++;
        }
        finally { Mouse.OverrideCursor = null; }
        MarkDone();
        return count;
    }

    // Проходит по нашим ярлыкам на рабочем столе (в том числе от старых версий и старых путей к exe):
    // старые «--open путь» превращает в новые попапы, а все ярлыки перепривязывает к текущей программе
    public static void RepairAll()
    {
        var desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        var myExe = Path.GetFileName(Environment.ProcessPath);
        List<string> files;
        try { files = Directory.EnumerateFiles(desktop, "*.lnk").ToList(); }
        catch { return; }

        foreach (var lnk in files)
        {
            try
            {
                var s = ShortcutHelper.Shell().CreateShortcut(lnk);
                string target = s.TargetPath;
                string args = s.Arguments;
                if (!args.StartsWith("--open")) continue;
                if (!string.Equals(Path.GetFileName(target), myExe, StringComparison.OrdinalIgnoreCase)) continue;

                var arg = args.Substring(6).Trim().Trim('"');
                var p = Store.Load(arg);
                if (p == null && Directory.Exists(arg)) p = ImportOne(arg);
                if (p != null) ShortcutHelper.Create(p, lnk);   // новый путь к exe и актуальная иконка
            }
            catch { }
        }
    }
}
