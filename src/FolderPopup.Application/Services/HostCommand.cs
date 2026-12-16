using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace FolderPopup.Application
{
    public enum HostAction { None, ShowMain, OpenPopup, ShowProperties, Zip, Rar, Quit, Cleanup, Repair }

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
                    return new HostCommand { Action = HostAction.ShowMain };   // ярлык версии 1.x с путём вместо номера
                case "--props": return Single(HostAction.ShowProperties, args);
                case "--zip": return Single(HostAction.Zip, args);
                case "--rar": return Single(HostAction.Rar, args);
                case "--quit": return new HostCommand { Action = HostAction.Quit };
                case "--cleanup": return new HostCommand { Action = HostAction.Cleanup };
                case "--repair": return new HostCommand { Action = HostAction.Repair };
                case "--pin-taskbar":   // в версии 2 такого приёма нет
                case "--background": return new HostCommand { Action = HostAction.None };   // автозапуск: только запустить значок в трее
                default: return new HostCommand { Action = HostAction.ShowMain };
            }
        }

        static HostCommand Single(HostAction a, string[] args) =>
            args.Length >= 2 && args[1].Length > 0
                ? new HostCommand { Action = a, Paths = new List<string> { args[1] } }
                : new HostCommand { Action = HostAction.None };

        /// <summary>Действия, которые выполняются в самом запущенном процессе, не в резидентном.</summary>
        public bool IsOneShot => Action is HostAction.Cleanup or HostAction.Repair or HostAction.None;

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
                if (c.Action is HostAction.Cleanup or HostAction.Repair) return null;   // по каналу такие команды не принимаем
                c.Paths ??= new List<string>();
                return c;
            }
            catch (JsonException) { return null; }
        }
    }
}
