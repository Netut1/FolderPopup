using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
namespace FolderPopup;

// Настройки программы: %AppData%\FolderPopup\settings.json (общие для главного окна и попапов)
public class AppSettings
{
    public string Language { get; set; } = "auto";     // auto | ru | en
    public string LastMoveDir { get; set; } = "";       // куда в прошлый раз переместили оригинал при перетаскивании
    public string ThemeId { get; set; } = "auto";       // auto (по теме Windows) | dark | light | id своего пресета
    public List<ThemePreset> Themes { get; set; } = new();   // свои пресеты оформления

    static AppSettings? _cur;
    static string FilePath => Path.Combine(Config.Dir, "settings.json");

    public static AppSettings Current => _cur ??= Load();

    static AppSettings Load()
    {
        try { return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath)) ?? new AppSettings(); }
        catch { return new AppSettings(); }
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Config.Dir);
            var tmp = FilePath + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
            File.Move(tmp, FilePath, true);
        }
        catch { }
    }
}
