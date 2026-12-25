using System;
using System.Collections.Generic;
using FolderPopup.Domain;

namespace FolderPopup.Application
{
    public sealed class LoadReport
    {
        public LoadReport(IReadOnlyList<Popup> popups, IReadOnlyList<string> problems)
        { Popups = popups; Problems = problems; }
        public IReadOnlyList<Popup> Popups { get; }
        /// <summary>Что пошло не так при чтении (битый файл, восстановление из копии). Пользователю об этом нужно сказать.</summary>
        public IReadOnlyList<string> Problems { get; }
    }

    public enum IntegrityState { Unknown, Valid, Tampered }

    /// <summary>Хранилище попапов. Единственная точка записи popup.json.</summary>
    public interface IPopupRepository
    {
        LoadReport LoadAll();
        Popup? Load(string id);
        /// <summary>Сохраняет; если на диске уже более новая версия — OperationException(Concurrency).</summary>
        void Save(Popup popup);
        void Delete(string id);
        IntegrityState GetIntegrity(string popupId);
        /// <summary>Подтвердить текущее содержимое (пользователь согласился с внешней правкой).</summary>
        void Reseal(string popupId);
    }

    /// <summary>Низкоуровневое перемещение. Назначение указано точно и не должно существовать.</summary>
    public interface IFileOperations
    {
        void Move(string from, string to);
    }

    public interface IFileSystem
    {
        bool FileExists(string path);
        bool DirectoryExists(string path);
        bool IsReparsePoint(string path);
        void CreateDirectory(string path);
    }

    public enum JournalKind { Rename, Move, Trash }

    public sealed class JournalEntry
    {
        public string Id { get; set; } = Guid.NewGuid().ToString("N").Substring(0, 12);
        public DateTime UtcTime { get; set; } = DateTime.UtcNow;
        public JournalKind Kind { get; set; }
        public string From { get; set; } = "";
        public string To { get; set; } = "";
        public bool Undone { get; set; }
        /// <summary>Записи попапов, убранные вместе с этой операцией; «Отменить» возвращает их на прежнее место.</summary>
        public List<DetachedItem>? Detached { get; set; }
    }

    public sealed class DetachedItem
    {
        public string PopupId { get; set; } = "";
        public int Index { get; set; }
        public string Id { get; set; } = "";
        public string Name { get; set; } = "";
        public string Kind { get; set; } = "";
        public string Target { get; set; } = "";
        public string Args { get; set; } = "";
        public string WorkDir { get; set; } = "";
        public string Source { get; set; } = "";
    }

    public interface IOperationJournal
    {
        void Append(JournalEntry entry);
        IReadOnlyList<JournalEntry> Recent(int count);
        JournalEntry? Find(string id);
        void MarkUndone(string id);
    }
}

namespace FolderPopup.Application
{
    /// <summary>Установленное приложение: из меню «Пуск» или только из «Установленных приложений».</summary>
    public sealed class StartAppInfo
    {
        public StartAppInfo(string name, string appId, string target = "", string exePath = "", bool isJunk = false)
        { Name = name; AppId = appId; Target = target; ExePath = exePath; IsJunk = isJunk; }
        public string Name { get; }
        /// <summary>AUMID в «Пуске»; у приложений не из «Пуска» пусто.</summary>
        public string AppId { get; }
        /// <summary>Куда ведёт ярлык «Пуска» (файл или ссылка), если известно.</summary>
        public string Target { get; }
        /// <summary>Заполнено у приложений, которых нет в «Пуске»: запускаются по этому пути.</summary>
        public string ExePath { get; }
        /// <summary>Справка, удаление и тому подобное: по умолчанию не показывается.</summary>
        public bool IsJunk { get; }
    }

    public interface IStartAppsCatalog
    {
        /// <summary>Список приложений «Пуск». Может занять время; вызывать не из UI-потока. Пустой список — не удалось получить.</summary>
        IReadOnlyList<StartAppInfo> List(bool refresh = false);
        StartAppInfo? FindByName(string name);
        bool Exists(string appId);
    }

    /// <summary>Копии ярлыков без обычного пути (.url, ярлыки на Store-программы): лежат внутри данных попапа.</summary>
    public interface ILinkStore
    {
        void Copy(string popupId, string fileName, string sourcePath);
        void Delete(string popupId, string fileName);
        string PathOf(string popupId, string fileName);
    }

    /// <summary>Ярлык попапа на рабочем столе.</summary>
    public interface IDesktopShortcuts
    {
        /// <summary>Занято ли имя чужим ярлыком на рабочем столе.</summary>
        bool NameBusy(string name);
        /// <summary>Создаёт или обновляет ярлык. false — на этом месте чужой ярлык, мы его не трогаем.</summary>
        bool Create(Popup popup, string iconPath);
        /// <summary>Нужен ли пересбор иконки ярлыка.</summary>
        /// <summary>Есть ли на рабочем столе наш ярлык этого попапа.</summary>
        bool Exists(Popup popup);
        bool NeedsIcon(Popup popup, string iconPath);
        void Delete(Popup popup);
        /// <summary>Удаляет все наши ярлыки (для удаления программы), в том числе от версии 1.x.</summary>
        void DeleteAllOurs();
        /// <summary>Привязывает наши старые ярлыки («--open …») к этой программе; см. реализацию.</summary>
        int RepairAll(Func<string, Popup?> resolve, Func<Popup, string> icon, ISet<string>? covered);
    }

    /// <summary>Что получилось из перетащенного пути.</summary>
    public sealed class ResolvedItem
    {
        public ResolvedItem(PopupItem item, string? linkSource = null, string? iconSource = null)
        { Item = item; LinkSource = linkSource; IconSource = iconSource; }
        public PopupItem Item { get; }
        /// <summary>Откуда брать иконку (путь или shell:AppsFolder\...). null — по самому элементу.</summary>
        public string? IconSource { get; }
        /// <summary>Для Kind=Link: откуда копировать файл ярлыка в данные попапа.</summary>
        public string? LinkSource { get; }
    }
}
