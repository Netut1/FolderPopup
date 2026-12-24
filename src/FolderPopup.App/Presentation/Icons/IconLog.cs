using System;
using System.IO;
namespace FolderPopup.Presentation;

// Журнал причин, по которым не удалось получить иконку (icons.log в папке данных). Нужен для редких случаев вроде
// приложений из Microsoft Store без иконки на отдельных компьютерах. Размер ограничен: старые записи отбрасываются.
public static class IconLog
{
    const int MaxBytes = 64 * 1024;
    static readonly object _gate = new();

    public static void Write(string line)
    {
        try
        {
            lock (_gate)
            {
                Directory.CreateDirectory(Config.Dir);
                var p = System.IO.Path.Combine(Config.Dir, "icons.log");
                if (File.Exists(p) && new FileInfo(p).Length > MaxBytes)
                {
                    var all = File.ReadAllText(p);
                    File.WriteAllText(p, all.Substring(all.Length / 2));
                }
                File.AppendAllText(p, DateTime.Now.ToString("s") + " " + line + "\n");
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}
