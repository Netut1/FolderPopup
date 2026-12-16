using System;

namespace FolderPopup.Domain
{
    /// <summary>Ссылка на файл, папку, программу или приложение «Пуск». Сам файл попапу не принадлежит.</summary>
    public sealed class PopupItem
    {
        public PopupItem(string id, string name, ItemKind kind, string target,
                         string args = "", string workDir = "", string source = "")
        {
            Id = id ?? throw new ArgumentNullException(nameof(id));
            Name = name ?? "";
            Kind = kind;
            Target = target ?? "";
            Args = args ?? "";
            WorkDir = workDir ?? "";
            Source = source ?? "";
        }

        public static string NewId() => Guid.NewGuid().ToString("N").Substring(0, 8);

        public string Id { get; }
        public string Name { get; private set; }
        public ItemKind Kind { get; }
        /// <summary>Путь; для Link — имя файла-копии в папке links; для StartApp — AppUserModelID.</summary>
        public string Target { get; private set; }
        public string Args { get; }
        public string WorkDir { get; }
        public string Source { get; private set; }

        /// <summary>Только подпись в попапе; файл на диске не затрагивается.</summary>
        public void Relabel(string name) => Name = name;

        /// <summary>Оригинал переехал/переименован: ссылка следует за ним.</summary>
        public void Retarget(string newTarget)
        {
            if (Kind is ItemKind.Link or ItemKind.StartApp) throw new InvalidOperationException("Этот тип ссылки не указывает на путь.");
            Target = newTarget;
        }

        public void SetSource(string source) => Source = source;

        /// <summary>Указывает ли элемент на файловый путь (а не на копию ярлыка / AUMID).</summary>
        public bool PointsToPath => Kind is ItemKind.File or ItemKind.Folder or ItemKind.App;

        /// <summary>Дубликат для проверки «уже есть в попапе».</summary>
        public bool IsSameReferenceAs(PopupItem other) =>
            Kind != ItemKind.Link && Kind == other.Kind &&
            string.Equals(Target, other.Target, StringComparison.OrdinalIgnoreCase) && Args == other.Args;
    }
}
