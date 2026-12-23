using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace FolderPopup.Application
{
    // Числа записываются в канал: новые действия добавляем только в конец
    public enum HostAction { None, ShowMain, OpenPopup, ShowProperties, Zip, Rar, Quit, Cleanup, Repair, OpenLegacy, Configure, NewPopup }

    /// <summary>
    /// Что просит новый запуск у уже работающей программы. Разбор командной строки и передача по каналу
    /// не зависят от интерфейса, поэтому проверяются тестами.
    /// </summary>
    public sealed class HostCommand
    {
        public HostAction Action { get; set; }
        public string PopupId { get; set; } = "";
        /// <summary>Файлы, перетащенные на ярлык попапа, либо путь для «Свойства»/«Сжать».</summary>
        public List<string> Paths { get; set; } = new List<string>();
        /// <summary>Положение курсора при запуске (физические пиксели); попап открывается рядом.</summary>
        public int? CursorX { get; set; }
        public int? CursorY { get; set; }

        // Параметры служебных запусков установщика (по каналу не принимаются)
        /// <summary>--cleanup --purge: при удалении программы стереть и данные программы (иначе они остаются).</summary>
        public bool Purge { get; set; }
        /// <summary>--configure --autostart on|off.</summary>
        public bool? Autostart { get; set; }
        /// <summary>--configure --lang auto|ru|en|fr|de.</summary>
        public string Lang { get; set; } = "";
        /// <summary>--configure --data keep|backup|fresh.</summary>
        public string DataMode { get; set; } = "keep";
        /// <summary>--configure --explorer on|off: пункт «Создать → Попап» в меню проводника.</summary>
        public bool? ExplorerNew { get; set; }

        public static readonly string[] Languages = { "auto", "ru", "en", "fr", "de", "zh", "su" };
        public static readonly string[] DataModes = { "keep", "backup", "fresh" };

        /// <summary>Похоже ли на путь к папке (ярлык версии 1.x: «--open путь»), а не на номер попапа.</summary>
        public static bool LooksLikePath(string? s) =>
            !string.IsNullOrWhiteSpace(s) && s!.Length <= 32000 && s.IndexOf('\0') < 0 &&
            ((s.Length >= 3 && char.IsLetter(s[0]) && s[1] == ':' && (s[2] == '\\' || s[2] == '/')) || s.StartsWith(@"\\", StringComparison.Ordinal));   // диск или сетевой путь

        public static bool IsValidId(string? id) =>
            !string.IsNullOrEmpty(id) && id!.Length <= 32 && id.All(c => c < 128 && char.IsLetterOrDigit(c));

        /// <summary>Разбор аргументов. Неизвестное или повреждённое даёт ShowMain (безопасное действие по умолчанию).</summary>
        public static HostCommand Parse(string[] args)
        {
            if (args.Length == 0) return new HostCommand { Action = HostAction.ShowMain };
            switch (args[0])
            {
                case "--open":
                    if (args.Length >= 2 && IsValidId(args[1]))
                        return new HostCommand { Action = HostAction.OpenPopup, PopupId = args[1], Paths = args.Skip(2).Where(a => a.Length > 0).ToList() };
                    if (args.Length >= 2 && LooksLikePath(args[1]))   // ярлык версии 1.x: путь к папке вместо номера
                        return new HostCommand { Action = HostAction.OpenLegacy, Paths = new List<string> { args[1] } };
                    return new HostCommand { Action = HostAction.ShowMain };
                case "--props": return Single(HostAction.ShowProperties, args);
                case "--zip": return Single(HostAction.Zip, args);
                case "--rar": return Single(HostAction.Rar, args);
                case "--quit": return new HostCommand { Action = HostAction.Quit };
                case "--cleanup": return new HostCommand { Action = HostAction.Cleanup, Purge = args.Skip(1).Contains("--purge") };
                case "--configure": return ParseConfigure(args);
                case "--repair": return new HostCommand { Action = HostAction.Repair };
                case "--new": return new HostCommand { Action = HostAction.NewPopup };   // из меню проводника «Создать → Попап»; лишние аргументы игнорируются
                case "--pin-taskbar":   // в версии 2 такого приёма нет
                case "--background": return new HostCommand { Action = HostAction.None };   // автозапуск: только запустить значок в трее
                default: return new HostCommand { Action = HostAction.ShowMain };
            }
        }

        // --configure [--autostart on|off] [--lang xx] [--data keep|backup|fresh]; неизвестные значения игнорируются
        static HostCommand ParseConfigure(string[] args)
        {
            var c = new HostCommand { Action = HostAction.Configure };
            for (int i = 1; i + 1 < args.Length; i += 2)
            {
                var v = args[i + 1];
                switch (args[i])
                {
                    case "--autostart": if (v == "on") c.Autostart = true; else if (v == "off") c.Autostart = false; break;
                    case "--lang": if (Array.IndexOf(Languages, v) >= 0) c.Lang = v; break;
                    case "--data": if (Array.IndexOf(DataModes, v) >= 0) c.DataMode = v; break;
                    case "--explorer": if (v == "on") c.ExplorerNew = true; else if (v == "off") c.ExplorerNew = false; break;
                }
            }
            return c;
        }

        static HostCommand Single(HostAction a, string[] args) =>
            args.Length >= 2 && args[1].Length > 0
                ? new HostCommand { Action = a, Paths = new List<string> { args[1] } }
                : new HostCommand { Action = HostAction.None };

        /// <summary>Действия, которые выполняются в самом запущенном процессе, не в резидентном.</summary>
        public bool IsOneShot => Action is HostAction.Cleanup or HostAction.Repair or HostAction.Configure or HostAction.None;

        public string Serialize() => JsonSerializer.Serialize(this);

        /// <summary>Разбор строки из канала. Любая ошибка даёт null: чужие данные не должны ничего запускать.</summary>
        public static HostCommand? Deserialize(string? line)
        {
            if (string.IsNullOrWhiteSpace(line) || line!.Length > 64 * 1024) return null;
            try
            {
                var c = JsonSerializer.Deserialize<HostCommand>(line);
                if (c == null || !Enum.IsDefined(typeof(HostAction), c.Action)) return null;
                if (c.Action == HostAction.OpenPopup && !IsValidId(c.PopupId)) return null;
                if (c.Action is HostAction.ShowProperties or HostAction.Zip or HostAction.Rar && c.Paths.Count != 1) return null;
                if (c.Action is HostAction.Cleanup or HostAction.Repair or HostAction.Configure) return null;   // по каналу такие команды не принимаем
                if (c.Action == HostAction.OpenLegacy && (c.Paths.Count != 1 || !LooksLikePath(c.Paths[0]))) return null;
                c.Paths ??= new List<string>();
                return c;
            }
            catch (JsonException) { return null; }
        }
    }
}
