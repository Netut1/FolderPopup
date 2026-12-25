using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using FolderPopup.Application;
using Microsoft.Win32;

namespace FolderPopup.Infrastructure.Windows
{
    /// <summary>Выполнение в отдельном STA-потоке с таймаутом: зависшая оболочка не подвесит программу.</summary>
    static class StaWorker
    {
        public static T? Run<T>(Func<T> work, TimeSpan timeout)
        {
            T? result = default;
            var t = new Thread(() =>
            {
                try { result = work(); }
                catch (Exception ex) when (ex is not OutOfMemoryException) { }
            })
            { IsBackground = true, Name = "ShellWork" };
            t.SetApartmentState(ApartmentState.STA);
            t.Start();
            return t.Join(timeout) ? result : default;
        }
    }

    public static class FileCheck
    {
        /// <summary>Есть ли файл; 32-битной программе папку System32 нужно смотреть через Sysnative.</summary>
        public static bool Exists(string path)
        {
            if (File.Exists(path)) return true;
            if (Environment.Is64BitProcess || !Environment.Is64BitOperatingSystem) return false;
            var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            var system = windows + "\\System32\\";
            return path.StartsWith(system, StringComparison.OrdinalIgnoreCase) && File.Exists(windows + "\\Sysnative\\" + path.Substring(system.Length));
        }

        /// <summary>Ярлык ведёт на программу, которой на диске нет.</summary>
        public static bool IsDeadTarget(string target) =>
            target.Length > 3 && target[1] == ':' && target.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && !Exists(target);
    }

    /// <summary>«Параметры → Приложения → Установленные»: разделы Uninstall реестра.</summary>
    public static class InstalledPrograms
    {
        public static List<InstalledEntry> Read()
        {
            var res = new List<InstalledEntry>();
            const string path = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";
            foreach (var (hive, view) in new[] { (RegistryHive.LocalMachine, RegistryView.Registry64), (RegistryHive.LocalMachine, RegistryView.Registry32), (RegistryHive.CurrentUser, RegistryView.Default) })
            {
                try
                {
                    using var root = RegistryKey.OpenBaseKey(hive, view);
                    using var list = root.OpenSubKey(path);
                    if (list == null) continue;
                    foreach (var name in list.GetSubKeyNames())
                    {
                        try
                        {
                            using var k = list.OpenSubKey(name);
                            if (k?.GetValue("DisplayName") is not string title || title.Length == 0) continue;
                            if (k.GetValue("SystemComponent") is int sc && sc == 1) continue;
                            if (k.GetValue("ParentKeyName") != null) continue;
                            if (k.GetValue("ReleaseType") is string rt && (rt.Contains("Update") || rt.Contains("Hotfix"))) continue;
                            res.Add(new InstalledEntry(name, title, k.GetValue("DisplayIcon") as string ?? "",
                                                       Environment.ExpandEnvironmentVariables(k.GetValue("InstallLocation") as string ?? "")));
                        }
                        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException) { }
                    }
                }
                catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException) { }
            }
            return res;
        }
    }

    /// <summary>Ярлык меню «Пуск» или рабочего стола.</summary>
    public sealed class ShortcutEntry
    {
        public string Name = "";
        public string Target = "";
        public string Arguments = "";
        public string IconPath = "";
        public int IconIndex;

        public static ShortcutEntry? Read(string file)
        {
            var ext = Path.GetExtension(file).ToLowerInvariant();
            var e = new ShortcutEntry { Name = Path.GetFileNameWithoutExtension(file) };
            if (ext == ".lnk")
            {
                var d = ShellLink.Read(file);
                if (d == null) return null;
                e.Target = d.Target; e.Arguments = d.Arguments; e.IconPath = d.IconPath; e.IconIndex = d.IconIndex;
            }
            else if (ext == ".url")
            {
                try
                {
                    foreach (var line in File.ReadLines(file).Take(50))
                    {
                        if (line.StartsWith("URL=", StringComparison.OrdinalIgnoreCase)) e.Target = line.Substring(4).Trim();
                        else if (line.StartsWith("IconFile=", StringComparison.OrdinalIgnoreCase)) e.IconPath = line.Substring(9).Trim();
                        else if (line.StartsWith("IconIndex=", StringComparison.OrdinalIgnoreCase) && int.TryParse(line.AsSpan(10).Trim(), out var i)) e.IconIndex = i;
                    }
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
            }
            else return null;
            e.IconPath = Environment.ExpandEnvironmentVariables(e.IconPath.Trim().Trim('"'));
            return e;
        }

        /// <summary>Все ярлыки «Пуска» и рабочих столов.</summary>
        /// <summary>null — не успели прочитать (такой результат не запоминается).</summary>
        public static List<ShortcutEntry>? ReadAll() => StaWorker.Run(() =>
        {
            var res = new List<ShortcutEntry>();
            var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, MaxRecursionDepth = 6 };
            foreach (var (folder, deep) in new[]
            {
                (Environment.SpecialFolder.CommonPrograms, true), (Environment.SpecialFolder.Programs, true),
                (Environment.SpecialFolder.DesktopDirectory, false), (Environment.SpecialFolder.CommonDesktopDirectory, false)
            })
            {
                var root = Environment.GetFolderPath(folder);
                if (root.Length == 0 || !Directory.Exists(root)) continue;
                options.RecurseSubdirectories = deep;
                foreach (var f in Directory.EnumerateFiles(root, "*", options))
                {
                    var e = Read(f);
                    if (e != null) res.Add(e);
                }
            }
            return res;
        }, TimeSpan.FromSeconds(30));
    }

    /// <summary>Папка установленного пакета Store по его семейству.</summary>
    static class PackageLocator
    {
        public static List<string> Folders(string family)
        {
            var res = new List<string>();
            uint count = 0, length = 0;
            IconNative.GetPackagesByPackageFamily(family, ref count, null, ref length, IntPtr.Zero);
            if (count == 0 || length == 0) return res;
            var names = new IntPtr[count];
            var buffer = Marshal.AllocHGlobal((int)length * 2);
            try
            {
                if (IconNative.GetPackagesByPackageFamily(family, ref count, names, ref length, buffer) != 0) return res;
                for (int i = 0; i < count; i++)
                {
                    var full = Marshal.PtrToStringUni(names[i]);
                    if (full == null) continue;
                    uint n = 0;
                    IconNative.GetPackagePathByFullName(full, ref n, null);
                    if (n == 0) continue;
                    var chars = new char[n];
                    if (IconNative.GetPackagePathByFullName(full, ref n, chars) == 0) res.Add(new string(chars).TrimEnd('\0'));
                }
            }
            finally { Marshal.FreeHGlobal(buffer); }
            return res;
        }
    }

    /// <summary>Что именно ищем.</summary>
    public sealed class IconQuery
    {
        public string Name = "";
        /// <summary>AppUserModelID приложения «Пуска», иначе пусто.</summary>
        public string AppId = "";
        /// <summary>Файл программы или ссылка (steam://…).</summary>
        public string Target = "";
        /// <summary>Наш или исходный ярлык (.lnk/.url) элемента, если есть.</summary>
        public string ShortcutPath = "";
    }

    public sealed class FoundIcon
    {
        public FoundIcon(PixelImage? pixels, string? logoFile, string? sourceFile = null)
        { Pixels = pixels; LogoFile = logoFile; SourceFile = sourceFile ?? logoFile; }
        /// <summary>Файл, откуда взят значок: если он изменится, значок стоит получить заново. null — неизвестно.</summary>
        public string? SourceFile { get; }
        public PixelImage? Pixels { get; }
        /// <summary>PNG из пакета приложения Store (его читает интерфейс).</summary>
        public string? LogoFile { get; }
    }

    /// <summary>
    /// Значок приложения: из файлов пакета Store, из значка ярлыка или программы, и только потом через оболочку.
    /// Заглушки Windows (пустой лист, «типовая программа») значком не считаются: тогда возвращается null,
    /// и интерфейс рисует плитку с буквой.
    /// </summary>
    public sealed class AppIconProvider
    {
        const int Size = 256;
        readonly StartAppsCatalog _catalog;
        readonly object _gate = new object();
        List<ShortcutEntry>? _shortcuts;
        List<InstalledEntry>? _installed;
        HashSet<string>? _placeholders;
        DateTime _loaded;

        public AppIconProvider(StartAppsCatalog catalog) { _catalog = catalog; }

        /// <summary>Перечитать ярлыки и список программ при следующем запросе.</summary>
        public void Refresh() => _stale = true;   // без блокировки: вызывается и из потока окна
        volatile bool _stale;

        (List<ShortcutEntry>, List<InstalledEntry>) Index()
        {
            lock (_gate)
            {
                if (_stale || _shortcuts == null || _installed == null || DateTime.UtcNow - _loaded > TimeSpan.FromMinutes(5))
                {
                    _stale = false;
                    var read = ShortcutEntry.ReadAll();
                    _installed = InstalledPrograms.Read();
                    _shortcuts = read;
                    _loaded = DateTime.UtcNow;
                    if (read == null) return (new List<ShortcutEntry>(), _installed);
                }
                return (_shortcuts!, _installed!);
            }
        }

        public FoundIcon? Find(IconQuery q)
        {
            var target = q.Target;
            if (q.AppId.Length > 0 && target.Length == 0)
                target = _catalog.List().FirstOrDefault(a => string.Equals(a.AppId, q.AppId, StringComparison.OrdinalIgnoreCase))?.Target ?? "";

            if (AppRules.TryPackagedId(q.AppId, out var family, out var appId))
            {
                var logo = StoreLogoFile(family, appId);
                if (logo != null) return new FoundIcon(null, logo);
            }
            else
            {
                foreach (var (path, index) in Candidates(q, target))
                {
                    if (!AppRules.HasIcons(path) || !FileCheck.Exists(path)) continue;
                    var px = IconPixels.FromFile(path, index, Size);
                    if (px != null && px.TryBounds(out _, out _, out _, out _)) return new FoundIcon(px, null, path);
                }
            }

            var parsing = q.AppId.Length > 0 ? StartAppsCatalog.ParsingName(q.AppId)
                        : q.ShortcutPath.Length > 0 && File.Exists(q.ShortcutPath) ? q.ShortcutPath : target;
            var shell = FromShell(parsing);
            var placeholders = Placeholders();
            // не с чем сравнить — нельзя отличить заглушку, попробуем позже
            if (shell == null || placeholders == null || placeholders.Contains(shell.Fingerprint())) return null;
            shell.StripShellFrame();
            return new FoundIcon(shell, null);
        }

        static string? StoreLogoFile(string family, string appId)
        {
            foreach (var folder in PackageLocator.Folders(family))
            {
                try
                {
                    var manifest = Path.Combine(folder, "AppxManifest.xml");
                    if (!File.Exists(manifest)) continue;
                    var logo = StoreLogo.LogoPath(File.ReadAllText(manifest), appId);
                    if (logo == null) continue;
                    var dir = Path.GetDirectoryName(Path.Combine(folder, logo));
                    if (dir == null || !Directory.Exists(dir)) continue;
                    var files = Directory.EnumerateFiles(dir, "*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, MaxRecursionDepth = 3 });
                    var best = StoreLogo.PickBest(files, logo);
                    if (best != null) return best;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { }
            }
            return null;
        }

        // Источники значка по убыванию доверия
        IEnumerable<(string Path, int Index)> Candidates(IconQuery q, string target)
        {
            var (shortcuts, installed) = Index();
            var steam = AppRules.SteamId(target) ?? AppRules.SteamId(q.AppId);

            ShortcutEntry? own = null;
            if (q.ShortcutPath.Length > 0 && File.Exists(q.ShortcutPath))
                own = StaWorker.Run(() => ShortcutEntry.Read(q.ShortcutPath), TimeSpan.FromSeconds(5));
            if (own != null)
            {
                if (own.IconPath.Length > 0) yield return (own.IconPath, own.IconIndex);
                if (target.Length == 0) target = own.Target;
                steam ??= AppRules.SteamId(own.Target);
            }

            // у программы, чей exe называется как установщик (SoftEther: vpnsetup.exe), первый значок в файле чужой:
            // берём тот, что записан для неё в «Установленных приложениях» вместе с номером
            if (AppRules.IsInstallerExe(target))
                foreach (var e in installed)
                {
                    if (!string.Equals(e.Name, q.Name, StringComparison.CurrentCultureIgnoreCase)) continue;
                    var (path, index) = AppRules.ParseIconLocation(e.DisplayIcon);
                    if (path.Length > 0) yield return (path, index);
                }

            // ярлыки той же программы: сначала с той же целью, затем с тем же названием.
            // Ярлык с аргументами запускает не саму программу (ярлыки попапов ведут на FolderPopup.exe со своими значками)
            var same = shortcuts.Where(s => AppRules.IsSameLaunch(s.Target, s.Arguments, target))
                .Concat(shortcuts.Where(s => string.Equals(s.Name, q.Name, StringComparison.CurrentCultureIgnoreCase)))
                .ToList();
            if (steam != null) same.InsertRange(0, shortcuts.Where(s => AppRules.SteamId(s.Target) == steam));
            foreach (var s in same)
                if (s.IconPath.Length > 0) yield return (s.IconPath, s.IconIndex);

            bool host = AppRules.IsHostProgram(target);
            if (!host && target.Length > 0) yield return (target, 0);
            if (q.AppId.Length > 3 && q.AppId[0] == '{' && q.AppId.IndexOf("}\\", StringComparison.Ordinal) is var cut && cut > 0)
            {
                var path = KnownFolder(q.AppId.Substring(0, cut + 1), q.AppId.Substring(cut + 2));
                if (path != null && !AppRules.IsHostProgram(path)) yield return (path, 0);
            }
            else if (q.AppId.Length > 2 && q.AppId[1] == ':' && !AppRules.IsHostProgram(q.AppId)) yield return (q.AppId, 0);

            foreach (var s in same)
                if (s.Arguments.Length == 0 && s.Target.Length > 0 && !AppRules.IsHostProgram(s.Target)) yield return (s.Target, 0);

            // у справок и ссылок на сайты значок программы из реестра был бы неверным
            bool document = steam == null && target.Length > 0 && !AppRules.HasIcons(target);
            if (document || host) yield break;
            foreach (var e in installed)
            {
                bool match = steam != null ? e.SteamId == steam : AppRules.SameProgram(e.Name, "", q.Name, "");
                if (!match) continue;
                var (path, index) = AppRules.ParseIconLocation(e.DisplayIcon);
                if (path.Length > 0 && !AppRules.IsInstallerExe(path)) yield return (path, index);
            }
        }

        static string? KnownFolder(string guid, string rest)
        {
            if (!Guid.TryParse(guid, out var id)) return null;
            if (Native.SHGetKnownFolderPath(id, 0, IntPtr.Zero, out var p) != 0) return null;
            var root = Native.TakeString(p);
            return root == null ? null : Path.Combine(root, rest);
        }

        static PixelImage? FromShell(string parsingName)
        {
            if (parsingName.Length == 0) return null;
            using var h = ShellIconSource.TryGet(parsingName, Size);
            return h == null ? null : IconPixels.FromBitmap(h);
        }

        /// <summary>Значок файла или папки так, как его показывает Windows.</summary>
        public static PixelImage? Shell(string parsingName)
        {
            var px = FromShell(parsingName);
            px?.StripShellFrame();
            return px;
        }

        // как выглядят заглушки именно на этой системе: значки заведомо пустых файлов
        HashSet<string>? Placeholders()
        {
            lock (_gate)
            {
                if (_placeholders != null) return _placeholders;
                var set = new HashSet<string>(StringComparer.Ordinal);
                var dir = Path.Combine(Path.GetTempPath(), "FolderPopup-placeholders");
                try
                {
                    Directory.CreateDirectory(dir);
                    foreach (var (name, text) in new[]
                    {
                        ("a.exe", ""), ("a.fpunknown", ""), ("a.lnk", ""),
                        ("a.url", "[InternetShortcut]\r\nURL=https://example.invalid/\r\n"),
                        ("b.url", "[InternetShortcut]\r\nURL=fp-none://x\r\n")
                    })
                    {
                        var file = Path.Combine(dir, name);
                        if (!File.Exists(file)) File.WriteAllText(file, text);
                        var px = FromShell(file);
                        if (px != null) set.Add(px.Fingerprint());
                    }
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
                // неполный набор (оболочка не успела) не запоминаем
                if (set.Count == 0) return null;
                if (set.Count >= 2) _placeholders = set;
                return set;
            }
        }
    }
}
