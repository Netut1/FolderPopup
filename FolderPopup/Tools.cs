using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Threading;
namespace FolderPopup;

// Служебные режимы, которые работают в отдельном процессе: свойства файла и архивирование
public static class Tools
{
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    static extern bool SHObjectProperties(IntPtr hwnd, uint shopObjectType, string pszObjectName, string? pszPropertyPage);

    delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumWindowsProc cb, IntPtr lParam);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hWnd);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);

    const uint SHOP_FILEPATH = 0x2;

    // Окно «Свойства» живёт в нашем процессе, поэтому ждём, пока оно не закроется
    public static void ShowProperties(string path)
    {
        if (!SHObjectProperties(IntPtr.Zero, SHOP_FILEPATH, path, null)) return;
        uint me = (uint)Environment.ProcessId;
        var until = DateTime.UtcNow.AddSeconds(5);   // даём окну появиться
        while (true)
        {
            Thread.Sleep(300);
            if (HasVisibleWindow(me)) until = DateTime.UtcNow.AddSeconds(1);
            else if (DateTime.UtcNow > until) break;
        }
    }

    static bool HasVisibleWindow(uint pid)
    {
        bool found = false;
        EnumWindows((h, _) =>
        {
            GetWindowThreadProcessId(h, out var p);
            if (p == pid && IsWindowVisible(h)) found = true;
            return !found;
        }, IntPtr.Zero);
        return found;
    }

    // Архив рядом с оригиналом (как «Сжать в ZIP-файл» в Проводнике); если нельзя, то на рабочий стол
    public static void Zip(string path)
    {
        try
        {
            path = path.TrimEnd('\\');
            var isDir = Directory.Exists(path);
            if (!isDir && !File.Exists(path)) return;

            var desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            var baseName = isDir ? Path.GetFileName(path) : Path.GetFileNameWithoutExtension(path);
            var parent = Path.GetDirectoryName(path) ?? desktop;

            var zip = Unique(parent, baseName);
            try { Create(path, isDir, zip); }
            catch (UnauthorizedAccessException)
            {
                try { File.Delete(zip); } catch { }
                zip = Unique(desktop, baseName);
                Create(path, isDir, zip);
            }
            Process.Start("explorer.exe", $"/select,\"{zip}\"");
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show("Не удалось создать архив:\n" + ex.Message, "Folder Popup");
        }
    }

    static string Unique(string dir, string name)
    {
        var p = Path.Combine(dir, name + ".zip");
        int n = 2;
        while (File.Exists(p)) p = Path.Combine(dir, $"{name} ({n++}).zip");
        return p;
    }

    static void Create(string path, bool isDir, string zip)
    {
        if (isDir)
            ZipFile.CreateFromDirectory(path, zip, CompressionLevel.Optimal, includeBaseDirectory: true);
        else
        {
            using var z = ZipFile.Open(zip, ZipArchiveMode.Create);
            z.CreateEntryFromFile(path, Path.GetFileName(path), CompressionLevel.Optimal);
        }
    }
}
