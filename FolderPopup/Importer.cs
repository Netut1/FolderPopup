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

    // Проходит по нашим ярлыкам (рабочий стол, общий рабочий стол, панель задач), в том числе от старых версий,
    // от удалённой «портативной» копии программы и с другим именем exe: все они привязываются к этой программе.
    // Старые «--open путь» превращаются в новые попапы. В covered складываются id попапов, у которых ярлык найден.
    // Возвращает число перепривязанных ярлыков
    public static int RepairAll(HashSet<string>? covered = null)
    {
        int n = 0;
        foreach (var dir in ShortcutHelper.ShortcutDirs())
        {
            List<string> files;
            try { files = Directory.EnumerateFiles(dir, "*.lnk").ToList(); }
            catch { continue; }

            foreach (var lnk in files)
            {
                try
                {
                    var s = ShortcutHelper.Shell().CreateShortcut(lnk);
                    string args = s.Arguments;
                    if (!args.StartsWith("--open")) continue;
                    if (!ShortcutHelper.IsOurs(lnk)) continue;

                    var arg = args.Substring(6).Trim().Trim('"');
                    var p = Store.Load(arg);
                    if (p == null && Directory.Exists(arg)) p = ImportOne(arg);
                    if (p == null) continue;
                    if (ShortcutHelper.Create(p, lnk)) { n++; covered?.Add(p.Id); }   // новый путь к exe и актуальная иконка
                }
                catch { }
            }
        }
        return n;
    }
}
