using System;
using System.Text.RegularExpressions;

namespace FolderPopup.Application
{
    /// <summary>Правила списка приложений и выбора источника иконки. Без Windows API: проверяются тестами.</summary>
    public static class AppRules
    {
        static readonly Regex PackagedId = new Regex(@"^([^\\!:/]+_[a-z0-9]{13})!(.+)$", RegexOptions.CultureInvariant);

        static readonly Regex JunkName = new Regex(
            @"uninstall|удал|деинстал|\bhelp\b|справк|documentation|документац|manual|read ?me|release notes|installation notes|\bfaq|website|visit |support|поддержк|check for updates|^sample |^tools for ",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        static readonly Regex RuntimeName = new Regex(
            @"redistributable|\bruntime\b|\bsdk\b|\bjdk\b|driver|драйвер|\bupdate\b|обновлени|language pack|языковой пакет|\bredist\b|targeting pack|\bKB\d{5,}|codec|remove only|^OpenAL$|^Git LFS|на панели задач",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        static readonly Regex DocumentTarget = new Regex(@"^https?:|\.(chm|hlp|pdf|txt|html?|rtf|md)$",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        static readonly Regex InstallerExe = new Regex(@"^(unins.*|uninst.*|setup.*|install.*|.*setup|vc_?redist.*|.*redist.*|msiexec|dotnet-.*|windowsdesktop-runtime.*|maintenancetool)\.exe$",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        static readonly string[] Hosts = { "explorer", "mmc", "cmd", "powershell", "pwsh", "rundll32", "java", "javaw", "msiexec", "control", "conhost", "python", "pythonw", "wscript", "cscript" };

        /// <summary>AUMID приложения из Store: «семейство_хэш!приложение».</summary>
        public static bool TryPackagedId(string? id, out string family, out string appId)
        {
            var m = PackagedId.Match(id ?? "");
            family = m.Success ? m.Groups[1].Value : "";
            appId = m.Success ? m.Groups[2].Value : "";
            return m.Success;
        }

        /// <summary>Мусор в списке: справки, удаление, ссылки на сайты, ярлыки на отсутствующие программы. Приложения Store не прячем.</summary>
        public static bool IsJunk(string name, string appId, string target, bool targetMissing)
        {
            if (TryPackagedId(appId, out _, out _)) return false;
            return targetMissing || JunkName.IsMatch(name) || DocumentTarget.IsMatch(target) || DocumentTarget.IsMatch(appId);
        }

        /// <summary>Запись из «Установленных приложений», которая сама не является программой для запуска.</summary>
        public static bool IsRuntimeEntry(string name) => RuntimeName.IsMatch(name) || JunkName.IsMatch(name);

        static string FileName(string path)
        {
            int i = path.LastIndexOfAny(new[] { '\\', '/' });
            return i < 0 ? path : path.Substring(i + 1);
        }

        static string BaseName(string path)
        {
            var n = FileName(path);
            int i = n.LastIndexOf('.');
            return i < 0 ? n : n.Substring(0, i);
        }

        /// <summary>Программа-посредник: её значок не является значком приложения (explorer, mmc, java…).</summary>
        public static bool IsHostProgram(string path) =>
            Array.FindIndex(Hosts, h => string.Equals(h, BaseName(path), StringComparison.OrdinalIgnoreCase)) >= 0;

        public static bool IsInstallerExe(string path) => InstallerExe.IsMatch(FileName(path));

        /// <summary>Ярлык запускает ровно эту программу: та же цель и без аргументов.</summary>
        public static bool IsSameLaunch(string shortcutTarget, string arguments, string target) =>
            target.Length > 0 && arguments.Trim().Length == 0 && !IsHostProgram(target) &&
            string.Equals(shortcutTarget, target, StringComparison.OrdinalIgnoreCase);

        /// <summary>Файл, из которого можно достать значок.</summary>
        public static bool HasIcons(string path)
        {
            int i = path.LastIndexOf('.');
            var ext = i < 0 ? "" : path.Substring(i).ToLowerInvariant();
            return ext == ".exe" || ext == ".dll" || ext == ".ico" || ext == ".cpl";
        }

        /// <summary>«"C:\app.exe",0» или «C:\app.ico» → путь и номер значка.</summary>
        public static (string Path, int Index) ParseIconLocation(string? value)
        {
            var s = (value ?? "").Trim();
            int index = 0;
            int comma = s.LastIndexOf(',');
            if (comma > 0 && int.TryParse(s.Substring(comma + 1).Trim(), out var n)) { index = n; s = s.Substring(0, comma); }
            return (s.Trim().Trim('"'), index);
        }

        /// <summary>Номер игры из «steam://rungameid/N».</summary>
        public static string? SteamId(string? url)
        {
            var m = Regex.Match(url ?? "", @"^steam://(?:rungameid|run)/(\d+)", RegexOptions.IgnoreCase);
            return m.Success ? m.Groups[1].Value : null;
        }

        /// <summary>Запись реестра и приложение «Пуска» — одна и та же программа.</summary>
        public static bool SameProgram(string registryName, string installLocation, string appName, string appTarget)
        {
            if (string.Equals(registryName, appName, StringComparison.CurrentCultureIgnoreCase)) return true;
            // «7-Zip 26.06 (x64)» и «7-Zip File Manager» по имени не совпадут, а «Blender 4.2» и «Blender» должны
            if (registryName.StartsWith(appName + " ", StringComparison.CurrentCultureIgnoreCase)) return true;
            var dir = installLocation.Trim().Trim('"').TrimEnd('\\');
            return dir.Length > 3 && appTarget.StartsWith(dir + "\\", StringComparison.OrdinalIgnoreCase);
        }
    }
}
