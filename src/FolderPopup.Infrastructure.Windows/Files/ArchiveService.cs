using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using Microsoft.Win32;

namespace FolderPopup.Infrastructure.Windows
{
    /// <summary>Архив рядом с оригиналом (как «Сжать» в Проводнике); если рядом нельзя, то на рабочем столе.</summary>
    public sealed class ArchiveService
    {
        public sealed class WinRarMissingException : Exception { public WinRarMissingException() : base("WinRAR not found") { } }

        public string Zip(string path) => Pack(path, ".zip", CreateZip);

        public string Rar(string path)
        {
            var rar = FindRar() ?? throw new WinRarMissingException();
            return Pack(path, ".rar", (p, isDir, arc) => CreateRar(rar, p, isDir, arc));
        }

        string Pack(string path, string ext, Action<string, bool, string> create)
        {
            path = path.TrimEnd('\\', '/');
            var isDir = Directory.Exists(path);
            if (!isDir && !File.Exists(path)) throw new FileNotFoundException(path);

            var desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            var baseName = isDir ? Path.GetFileName(path) : Path.GetFileNameWithoutExtension(path);
            var parent = Path.GetDirectoryName(path) ?? desktop;

            var arc = Unique(parent, baseName, ext);
            try
            {
                try { create(path, isDir, arc); if (!File.Exists(arc)) throw new IOException("no archive"); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException &&
                                           !string.Equals(parent, desktop, StringComparison.OrdinalIgnoreCase))
                {
                    TryDelete(arc);
                    arc = Unique(desktop, baseName, ext);
                    create(path, isDir, arc);
                    if (!File.Exists(arc)) throw new IOException("no archive");
                }
            }
            catch
            {
                TryDelete(arc);
                throw;
            }
            return arc;
        }

        static void TryDelete(string f) { try { if (File.Exists(f)) File.Delete(f); } catch (IOException) { } catch (UnauthorizedAccessException) { } }

        static string Unique(string dir, string name, string ext)
        {
            var p = Path.Combine(dir, name + ext);
            int n = 2;
            while (File.Exists(p)) p = Path.Combine(dir, $"{name} ({n++}){ext}");
            return p;
        }

        static void CreateZip(string path, bool isDir, string zip)
        {
            if (isDir) ZipFile.CreateFromDirectory(path, zip, CompressionLevel.Optimal, includeBaseDirectory: true);
            else
            {
                using var z = ZipFile.Open(zip, ZipArchiveMode.Create);
                z.CreateEntryFromFile(path, Path.GetFileName(path), CompressionLevel.Optimal);
            }
        }

        // RAR создаёт только WinRAR (формат закрытый), поэтому ищем её на компьютере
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
            catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException) { }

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
            var psi = new ProcessStartInfo(rar) { UseShellExecute = false, CreateNoWindow = true };
            // аргументы списком: имя файла с кавычками или пробелами не превратится в чужие параметры
            psi.ArgumentList.Add("a");
            psi.ArgumentList.Add("-ep1");
            if (isDir) psi.ArgumentList.Add("-r");
            psi.ArgumentList.Add(console ? "-idq" : "-ibck");
            psi.ArgumentList.Add("--");
            psi.ArgumentList.Add(archive);
            psi.ArgumentList.Add(path);
            using var pr = Process.Start(psi) ?? throw new IOException("WinRAR");
            pr.WaitForExit();
            if (pr.ExitCode != 0) throw new IOException("WinRAR exit code " + pr.ExitCode);
        }
    }
}
