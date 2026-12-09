using System;
using System.Diagnostics;
using System.IO;
using System.Collections.Generic;
using System.IO.Compression;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32;
namespace FolderPopup;

// Служебные режимы, которые работают в отдельном процессе: свойства файла, архивирование, закрепление на панели задач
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

    // ---------- архивы ----------

    public static void Zip(string path) => Pack(path, ".zip", CreateZip);

    public static void Rar(string path)
    {
        var rar = FindRar();
        if (rar == null)
        {
            System.Windows.MessageBox.Show(L.T("WinRAR не найден. Установите WinRAR, чтобы создавать RAR-архивы."), "Folder Popup");
            return;
        }
        Pack(path, ".rar", (p, isDir, arc) => CreateRar(rar, p, isDir, arc));
    }

    // Архив рядом с оригиналом (как «Сжать» в Проводнике); если нельзя, то на рабочий стол
    static void Pack(string path, string ext, Action<string, bool, string> create)
    {
        string arc = "";
        try
        {
            path = path.TrimEnd('\\');
            var isDir = Directory.Exists(path);
            if (!isDir && !File.Exists(path)) return;

            var desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            var baseName = isDir ? Path.GetFileName(path) : Path.GetFileNameWithoutExtension(path);
            var parent = Path.GetDirectoryName(path) ?? desktop;

            arc = Unique(parent, baseName, ext);
            try { create(path, isDir, arc); if (!File.Exists(arc)) throw new IOException("no archive"); }
            catch when (!string.Equals(parent, desktop, StringComparison.OrdinalIgnoreCase))
            {
                try { File.Delete(arc); } catch { }
                arc = Unique(desktop, baseName, ext);
                create(path, isDir, arc);
                if (!File.Exists(arc)) throw new IOException("no archive");
            }
            Process.Start("explorer.exe", $"/select,\"{arc}\"");
        }
        catch (Exception ex)
        {
            try { if (arc.Length > 0 && File.Exists(arc) && new FileInfo(arc).Length == 0) File.Delete(arc); } catch { }
            System.Windows.MessageBox.Show(L.T("Не удалось создать архив:") + "\n" + ex.Message, "Folder Popup");
        }
    }

    static string Unique(string dir, string name, string ext)
    {
        var p = Path.Combine(dir, name + ext);
        int n = 2;
        while (File.Exists(p)) p = Path.Combine(dir, $"{name} ({n++}){ext}");
        return p;
    }

    static void CreateZip(string path, bool isDir, string zip)
    {
        if (isDir)
            ZipFile.CreateFromDirectory(path, zip, CompressionLevel.Optimal, includeBaseDirectory: true);
        else
        {
            using var z = ZipFile.Open(zip, ZipArchiveMode.Create);
            z.CreateEntryFromFile(path, Path.GetFileName(path), CompressionLevel.Optimal);
        }
    }

    // Создать RAR можно только программой WinRAR (формат закрытый), поэтому ищем её на компьютере
    static string? _rar;
    static bool _rarSearched;
    public static string? FindRar()
    {
        if (_rarSearched) return _rar;
        _rarSearched = true;
        var dirs = new List<string>();
        foreach (var root in new[] { Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                                     Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86) })
            if (root.Length > 0) dirs.Add(Path.Combine(root, "WinRAR"));
        try
        {
            foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
            {
                using var hk = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view);
                using var k = hk.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\WinRAR.exe");
                if (k?.GetValue("Path") is string d && d.Length > 0) dirs.Add(d);
                else if (k?.GetValue(null) is string f && f.Length > 0) dirs.Add(Path.GetDirectoryName(f) ?? "");
            }
        }
        catch { }

        foreach (var d in dirs.Where(x => x.Length > 0))
            foreach (var exe in new[] { "Rar.exe", "WinRAR.exe" })   // консольная Rar.exe лучше: без окон
            {
                var p = Path.Combine(d, exe);
                if (File.Exists(p)) return _rar = p;
            }
        return _rar = null;
    }

    static void CreateRar(string rar, string path, bool isDir, string archive)
    {
        var console = Path.GetFileName(rar).Equals("Rar.exe", StringComparison.OrdinalIgnoreCase);
        // a = добавить в архив, -ep1 = хранить имена относительно родительской папки, -r = с подпапками
        var args = $"a -ep1 {(isDir ? "-r " : "")}{(console ? "-idq" : "-ibck")} \"{archive}\" \"{path}\"";
        var psi = new ProcessStartInfo(rar, args) { UseShellExecute = false, CreateNoWindow = true };
        using var pr = Process.Start(psi) ?? throw new IOException("WinRAR");
        pr.WaitForExit();
        if (pr.ExitCode != 0) throw new IOException(L.F("WinRAR завершился с ошибкой (код {0}).", pr.ExitCode));
    }

    // ---------- панель задач ----------

    // Закрепление на панели задач. В Windows 10/11 для этого нет официального способа, поэтому делается
    // «обходным путём» (временный обработчик команды). Если не получилось, ничего страшного: можно закрепить вручную
    public static void PinToTaskbar()
    {
        const string keyPath = @"Software\Classes\*\shell\FolderPopupPinTemp";
        try
        {
            var handler = Registry.GetValue(
                @"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\Windows.taskbarpin",
                "ExplorerCommandHandler", null) as string;
            if (string.IsNullOrEmpty(handler)) return;

            var lnk = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "Folder Popup.lnk");
            var target = File.Exists(lnk) ? lnk : Environment.ProcessPath;
            if (target == null || !File.Exists(target)) return;

            using (var k = Registry.CurrentUser.CreateSubKey(keyPath))
                k.SetValue("ExplorerCommandHandler", handler);
            try
            {
                dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application")!)!;
                var folder = shell.NameSpace(Path.GetDirectoryName(target));
                var item = folder.ParseName(Path.GetFileName(target));
                item.InvokeVerb("FolderPopupPinTemp");
                Thread.Sleep(1500);
            }
            finally { try { Registry.CurrentUser.DeleteSubKeyTree(keyPath, false); } catch { } }
        }
        catch { }
    }
}
