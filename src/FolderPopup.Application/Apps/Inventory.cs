using System;
using System.Collections.Generic;
using System.Linq;

namespace FolderPopup.Application
{
    /// <summary>Запись из «Установленных приложений» (раздел Uninstall реестра).</summary>
    public sealed class InstalledEntry
    {
        public InstalledEntry(string key, string name, string displayIcon, string installLocation)
        { Key = key; Name = name; DisplayIcon = displayIcon; InstallLocation = installLocation; }
        public string Key { get; }
        public string Name { get; }
        public string DisplayIcon { get; }
        public string InstallLocation { get; }
        /// <summary>Номер игры, если запись создал Steam («Steam App N»).</summary>
        public string? SteamId => Key.StartsWith("Steam App ", StringComparison.OrdinalIgnoreCase) ? Key.Substring(10).Trim() : null;
    }

    /// <summary>Что из «Установленных приложений» добавить к списку «Пуска».</summary>
    public static class Inventory
    {
        public static List<(InstalledEntry Entry, string ExePath)> NotInStart(
            IEnumerable<InstalledEntry> installed, IReadOnlyList<StartAppInfo> start, Func<string, bool> exists)
        {
            var res = new List<(InstalledEntry, string)>();
            var seen = new HashSet<string>(StringComparer.CurrentCultureIgnoreCase);
            var steam = new HashSet<string>(start.Select(a => AppRules.SteamId(a.Target) ?? AppRules.SteamId(a.AppId)).Where(s => s != null)!);
            foreach (var e in installed)
            {
                if (e.Name.Length == 0 || AppRules.IsRuntimeEntry(e.Name) || !seen.Add(e.Name)) continue;
                var icon = AppRules.ParseIconLocation(e.DisplayIcon).Path;
                var dir = e.InstallLocation.Trim().Trim('"').TrimEnd('\\');
                if (dir.Length <= 3) dir = Folder(icon);
                if (e.SteamId != null)
                {
                    if (!steam.Contains(e.SteamId) && !start.Any(a => string.Equals(a.Name, e.Name, StringComparison.CurrentCultureIgnoreCase)))
                        res.Add((e, ""));       // игра без ярлыка: запускается через Steam
                    continue;
                }
                if (start.Any(a => AppRules.SameProgram(e.Name, dir, a.Name, a.Target))) continue;
                var exe = FindExe(e.Name, icon, dir, exists);
                // та же программа под другим названием: в «Пуске» уже есть ярлык на этот файл
                if (exe.Length == 0 || start.Any(a => string.Equals(a.Target, exe, StringComparison.OrdinalIgnoreCase))) continue;
                res.Add((e, exe));
            }
            return res;
        }

        static string Folder(string path)
        {
            int i = path.LastIndexOf('\\');
            return i > 2 ? path.Substring(0, i) : "";
        }

        static bool Usable(string path, Func<string, bool> exists) =>
            path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && !AppRules.IsInstallerExe(path) &&
            !path.Contains("\\Package Cache\\", StringComparison.OrdinalIgnoreCase) &&
            !path.Contains("\\Windows\\Installer\\", StringComparison.OrdinalIgnoreCase) && exists(path);

        // значок записи часто и есть сама программа; если там деинсталлятор, ищем рядом файл с именем программы
        static string FindExe(string name, string icon, string dir, Func<string, bool> exists)
        {
            if (Usable(icon, exists)) return icon;
            if (dir.Length == 0) return "";
            var words = name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            foreach (var stem in new[] { name.Replace(" ", ""), name, words.Length > 0 ? words[0] : "" })
            {
                if (stem.Length < 3 || stem.IndexOfAny(new[] { '\\', '/', ':', '*', '?', '"', '<', '>', '|' }) >= 0) continue;
                var path = dir + "\\" + stem + ".exe";
                if (Usable(path, exists)) return path;
            }
            return "";
        }
    }
}
