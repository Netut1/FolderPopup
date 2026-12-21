using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using FolderPopup.Application;
using FolderPopup.Domain;

namespace FolderPopup.Presentation;

/// <summary>
/// Перенос попапов версии 1.x (реальные папки, список которых лежит в config.json) в новые попапы.
/// Содержимое папки добавляется как ссылки, сама папка не меняется. Вопрос про импорт задаётся один раз (import.done).
/// </summary>
public static class LegacyImporter
{
    static string ConfigFile => Path.Combine(Config.Dir, "config.json");
    static string Marker => Path.Combine(Config.Dir, "import.done");

    public static List<string> Folders()
    {
        try { return (JsonSerializer.Deserialize<List<string>>(File.ReadAllText(ConfigFile)) ?? new()).Where(Directory.Exists).ToList(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { return new(); }
    }

    /// <summary>Есть старые папки, а вопрос про импорт ещё не закрывали.</summary>
    public static bool Pending => !File.Exists(Marker) && Folders().Count > 0;

    public static void MarkDone()
    {
        try { Directory.CreateDirectory(Config.Dir); File.WriteAllText(Marker, DateTime.Now.ToString("O")); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>Создаёт попап с названием папки (или дополняет существующий с тем же названием); null — название не подходит.</summary>
    public static Popup? ImportOne(AppServices s, string folder)
    {
        var name = Path.GetFileName(folder.TrimEnd('\\', '/'));
        if (!PopupName.IsValid(name) || !Directory.Exists(folder)) return null;

        try
        {
            var popup = s.Popups.LoadAll().Popups.FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.CurrentCultureIgnoreCase))
                        ?? s.Popups.Create(name);

            var entries = new DirectoryInfo(folder).EnumerateFileSystemInfos()
                .Where(i => !i.Attributes.HasFlag(FileAttributes.Hidden))
                .OrderBy(i => i.Name, StringComparer.CurrentCultureIgnoreCase)
                .Select(i => i.FullName).ToList();
            if (entries.Count > 0) s.Items.Add(popup.Id, entries);   // уже имеющиеся ссылки не дублируются

            var fresh = s.Repo.Load(popup.Id) ?? popup;
            s.Icons.EnsureInBackground(fresh, fresh.Items.ToList(), 20, _ => s.RefreshShortcutAsync(s.Repo.Load(fresh.Id) ?? fresh));
            s.RefreshShortcutAsync(fresh);
            return fresh;
        }
        catch (Exception ex) when (ex is OperationException or IOException or UnauthorizedAccessException) { return null; }
    }

    public static int Run(AppServices s, IEnumerable<string> folders)
    {
        int n = 0;
        foreach (var f in folders) if (ImportOne(s, f) != null) n++;
        MarkDone();
        return n;
    }
}
