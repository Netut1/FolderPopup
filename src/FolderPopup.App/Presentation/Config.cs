using System;
using System.IO;

namespace FolderPopup.Presentation;

/// <summary>Где программа хранит данные пользователя (как и в версии 1.x: %AppData%\FolderPopup).</summary>
public static class Config
{
    public static readonly string Dir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "FolderPopup");
    public static string PopupsDir => Path.Combine(Dir, "Popups");
    public static string KeyFile => Path.Combine(Dir, "integrity.key");
    public static string JournalFile => Path.Combine(Dir, "journal.jsonl");
    public static string TrashDir => Path.Combine(Dir, "Trash");
    public static string UpdatesDir => Path.Combine(Dir, "Updates");
    public static string ErrorLog => Path.Combine(Dir, "error.log");
}
