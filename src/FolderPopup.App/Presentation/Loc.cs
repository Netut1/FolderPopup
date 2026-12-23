using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows.Markup;
namespace FolderPopup.Presentation;

// Локализация. Ключом служит русский текст (он же текст по умолчанию), перевод на английский лежит в словаре.
// L.T("текст") — перевести строку, L.F("шаблон {0}", ...) — перевести шаблон и подставить значения.
public static partial class L
{
    static string? _lang;

    // Языки: ru, en, fr, de, zh, а также шуточный su (номенклатурно-советский). Настройка «auto» берёт язык интерфейса Windows
    // (ru, fr, de, zh; остальные -> английский); su в авто-режиме не выбирается никогда
    public static string Lang => _lang ??= Resolve();
    // Тестовый язык «щ» (id test): каждая строка заменена буквами «щ» длиной с самый длинный вариант из ru, en, fr, de.
    // Нужен только в тестовой сборке 1.4.1, чтобы проверить, как интерфейс переносит длинный текст; в релизе 1.4.2 выключается.
    public const bool TestLanguageEnabled = true;
    public static readonly string[] Supported = TestLanguageEnabled
        ? new[] { "ru", "en", "fr", "de", "zh", "su", "test" }
        : new[] { "ru", "en", "fr", "de", "zh", "su" };

    static string Resolve()
    {
        var l = AppSettings.Current.Language;
        if (Array.IndexOf(Supported, l) >= 0) return l;
        var sys = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
        return sys != "su" && Array.IndexOf(Supported, sys) >= 0 ? sys : "en";
    }

    public static void Reload() => _lang = null;

    // Русский текст — ключ. Английский берётся из En/EnMore, французский и немецкий ищутся по английскому тексту;
    // если перевода нет, показывается английский (а при его отсутствии русский).
    public static string T(string ru)
    {
        var lang = Lang;
        if (lang == "ru") return ru;
        if (lang == "test") return Pseudo(ru);
        if (lang == "su") return Su.TryGetValue(ru, out var su) ? su : ru;
        if (!En.TryGetValue(ru, out var en) && !EnMore.TryGetValue(ru, out en)) return ru;
        if (lang == "fr" && Fr.TryGetValue(en, out var fr)) return fr;
        if (lang == "de" && De.TryGetValue(en, out var de)) return de;
        if (lang == "zh" && Zh.TryGetValue(en, out var zh)) return zh;
        return en;
    }

    static readonly Dictionary<string, string> _pseudo = new();

    // Длина берётся по самому длинному из основных языков (русский, английский, французский, немецкий). Пробелы, знаки,
    // переводы строк и подстановки {0} остаются: перенос слов и форматирование работают, как у настоящего текста.
    static string Pseudo(string ru)
    {
        if (_pseudo.TryGetValue(ru, out var cached)) return cached;
        string best = ru;
        void Try(string? s) { if (s != null && s.Length > best.Length) best = s; }
        if (En.TryGetValue(ru, out var en) || EnMore.TryGetValue(ru, out en))
        {
            Try(en);
            if (Fr.TryGetValue(en, out var fr)) Try(fr);
            if (De.TryGetValue(en, out var de)) Try(de);
        }
        var sb = new System.Text.StringBuilder(best.Length);
        bool inBrace = false;
        foreach (var ch in best)
        {
            if (ch == '{') inBrace = true;
            if (inBrace || !char.IsLetterOrDigit(ch)) sb.Append(ch);
            else sb.Append(char.IsUpper(ch) ? 'Щ' : 'щ');
            if (ch == '}') inBrace = false;
        }
        return _pseudo[ru] = sb.ToString();
    }

    public static string F(string ru, params object[] args)
    {
        try { return string.Format(T(ru), args); }
        catch (FormatException) { return T(ru); }
    }

    static readonly Dictionary<string, string> En = new()
    {
        ["WinRAR не найден. Установите WinRAR, чтобы создавать RAR-архивы."] = "WinRAR not found. Install WinRAR to create RAR archives.",
        ["Не удалось создать архив:"] = "Could not create the archive:",
        ["WinRAR завершился с ошибкой (код {0})."] = "WinRAR failed (exit code {0}).",
        ["Пока нет попапов."] = "No popups yet.",
        ["Нажмите «Создать попап», чтобы начать."] = "Click “Create popup” to get started.",
        ["Привязывает все ваши попапы и их ярлыки к этой копии программы (например, после удаления старой портативной версии) и импортирует папки версии 1.x"] = "Links all your popups and their shortcuts to this copy of the app (for example, after deleting an old portable version) and imports version 1.x folders",
        ["Сначала выберите попап в списке."] = "Select a popup in the list first.",
        ["Название не должно быть пустым и содержать символы \\ / : * ? \" < > |"] = "The name must not be empty or contain the characters \\ / : * ? \" < > |",
        ["Попап с таким названием уже есть."] = "A popup with this name already exists.",
        ["На рабочем столе уже есть другой ярлык с таким именем. Выберите другое название."] = "There is already another shortcut with this name on the desktop. Choose a different name.",
        ["Название попапа"] = "Popup name",
        ["Новое название"] = "New name",
        ["Что добавить в попап: файлы, программы, ярлыки"] = "What to add to the popup: files, programs, shortcuts",
        ["Какие папки добавить в попап"] = "Which folders to add to the popup",
        ["Найдены попапы из прошлой версии: {0}.\nСоздать из них новые попапы? Старые папки не изменятся: их содержимое добавится как ссылки."] = "Popups from the previous version found: {0}.\nCreate new popups from them? The old folders will not change: their contents will be added as links.",
        ["Готово. Проверьте новые попапы; старые папки можно удалить, когда убедитесь, что всё на месте."] = "Done. Check the new popups; you can delete the old folders once you are sure everything is in place.",
        ["Найдены старые папки версии 1.x: {0}.\nСоздать из них попапы? Содержимое добавится как ссылки, сами папки не изменятся."] = "Old version 1.x folders found: {0}.\nCreate popups from them? Contents will be added as links; the folders themselves will not change.",
        ["Попапов не найдено: привязывать нечего."] = "No popups found: nothing to link.",
        ["Готово.\nПопапов: {0}\nПерепривязано ярлыков: {1}\nСоздано новых ярлыков: {2}"] = "Done.\nPopups: {0}\nShortcuts re-linked: {1}\nNew shortcuts created: {2}",
        ["Импортировано старых папок: {0}"] = "Old folders imported: {0}",
        ["На рабочем столе уже есть чужие ярлыки с такими именами:"] = "The desktop already has other shortcuts with these names:",
        ["Выберите элемент внутри попапа (раскройте попап стрелкой)."] = "Select an item inside a popup (expand the popup with the arrow).",
        ["Удалить попап «{0}» вместе с его иконками и данными?\nФайлы и программы, на которые он ссылается, останутся на месте."] = "Delete popup “{0}” together with its icons and data?\nThe files and programs it points to will stay where they are.",
        ["\n\nВ нём есть ярлыки ({0}), которые хранятся только внутри попапа. Вернуть их на рабочий стол?\n\nДа: вернуть и удалить\nНет: удалить без возврата\nОтмена: не удалять"] = "\n\nIt contains shortcuts ({0}) that are stored only inside the popup. Restore them to the desktop?\n\nYes: restore and delete\nNo: delete without restoring\nCancel: do not delete",
        ["Готово: ярлыки на рабочем столе обновлены."] = "Done: desktop shortcuts updated.",
        ["Не удалось обновить ярлыки: на рабочем столе уже есть другие ярлыки с такими именами:"] = "Could not update shortcuts: the desktop already has other shortcuts with these names:",
        ["Попап не найден. Откройте Folder Popup и нажмите «Создать / обновить ярлыки»."] = "Popup not found. Open Folder Popup and click “Create / update shortcuts”.",
        ["Не найдено:"] = "Not found:",
        ["Папка не найдена:"] = "Folder not found:",
        ["Нельзя переместить папку внутрь самой себя."] = "A folder cannot be moved into itself.",
        ["В файле Updater.cs не указан репозиторий GitHub (константа Repo)."] = "The GitHub repository is not set in Updater.cs (the Repo constant).",
        ["Не удалось проверить обновления. Проверьте подключение к интернету."] = "Could not check for updates. Check your internet connection.",
        ["У вас последняя версия ({0})."] = "You have the latest version ({0}).",
        ["Доступна версия {0} (у вас {1}).\nСкачать и установить сейчас?"] = "Version {0} is available (you have {1}).\nDownload and install it now?",
        ["Не удалось скачать установщик. Откроется страница релиза."] = "Could not download the installer. The release page will open.",
        ["папка"] = "folder",
        ["программа"] = "program",
        ["приложение"] = "app",
        ["ярлык"] = "shortcut",
        ["файл"] = "file",
        ["КБ"] = "KB",
        ["МБ"] = "MB",
        ["Открыть"] = "Open",
        ["Открыть от имени администратора"] = "Run as administrator",
        ["Копировать"] = "Copy",
        ["Копировать как путь"] = "Copy as path",
        ["Сжать как"] = "Compress as",
        ["Переименовать…"] = "Rename…",
        ["Свойства"] = "Properties",
        ["Показать расположение оригинала"] = "Show original location",
        ["Убрать из попапа"] = "Remove from popup",
        ["Показать в Проводнике"] = "Show in Explorer",
        ["Не удалось запустить от имени администратора:"] = "Could not run as administrator:",
        ["Не удалось скопировать:"] = "Could not copy:",
        ["OK"] = "OK",
        ["Отмена"] = "Cancel",
        ["Да"] = "Yes",
        ["Нет"] = "No",
        ["Приложение из меню «Пуск» нельзя поместить в папку."] = "An app from the Start menu cannot be put into a folder.",
        ["Не удалось переместить «{0}»:\n{1}"] = "Could not move “{0}”:\n{1}",
        ["Не удалось переместить:"] = "Could not move:",
        ["Не удалось получить список приложений из меню «Пуск»."] = "Could not get the list of apps from the Start menu.",
        ["Поиск"] = "Search",
        ["Добавить"] = "Add",
        ["Выберите приложения"] = "Choose apps",
        ["Назад"] = "Back",
        ["Открыть в Проводнике"] = "Open in Explorer",
        ["Не закрывать окно (чтобы перетаскивать файлы с рабочего стола)"] = "Keep this window open (to drag files in from the desktop)",
        ["Не найдено"] = "Not found",
        ["Не удалось открыть «{0}»:\n{1}"] = "Could not open “{0}”:\n{1}",
        ["Приложение «{0}» не найдено.\n\nУбрать его из попапа?"] = "App “{0}” was not found.\n\nRemove it from the popup?",
        ["«{0}» не найден (возможно, его переместили).\n\nДа: указать новое расположение\nНет: убрать из попапа\nОтмена: ничего не делать"] = "“{0}” was not found (it may have been moved).\n\nYes: choose a new location\nNo: remove from the popup\nCancel: do nothing",
        ["Новое расположение «{0}»"] = "New location of “{0}”",
        ["объектов: {0}"] = "{0} items",
        ["Добавляется в попап: {0}.\nКуда переместить оригинал с рабочего стола?"] = "Adding to the popup: {0}.\nWhere should the original on the desktop go?",
        ["Переместить в «{0}»"] = "Move to “{0}”",
        ["Выбрать папку…"] = "Choose folder…",
        ["Оставить на рабочем столе"] = "Keep on desktop",
        ["Куда переместить оригинал?"] = "Where to move the original?",
        ["На рабочий стол"] = "To desktop",
        ["На уровень выше ({0})"] = "One level up ({0})",
        ["Куда переместить «{0}»?"] = "Where should “{0}” go?",
        ["Не удалось переместить оригиналы (они остались на месте):"] = "Could not move the originals (they stayed in place):",
        ["Попапы на рабочем столе"] = "Popups on your desktop",
        ["Свернуть"] = "Minimize",
        ["Закрыть"] = "Close",
        ["＋ Создать попап"] = "＋ Create popup",
        ["Переименовать"] = "Rename",
        ["Добавить файлы"] = "Add files",
        ["Добавить папку"] = "Add folder",
        ["Добавить приложения"] = "Add apps",
        ["Убрать элемент"] = "Remove item",
        ["Удалить попап"] = "Delete popup",
        ["Создать / обновить ярлыки"] = "Create / update shortcuts",
        ["Импорт старых папок"] = "Import old folders",
        ["Проверить обновления"] = "Check for updates",
        ["Возвращено скрытых элементов: {0}"] = "Hidden items restored: {0}",
        ["Доступна версия {0} (у вас {1})"] = "Version {0} is available (you have {1})",
        ["Обновить"] = "Update",
        ["Скрыть"] = "Hide",
        ["Меню"] = "Menu",
        ["Открыть расположение"] = "Open location",
        ["Не удалось добавить в попап:"] = "Could not add to the popup:",
        ["это ярлык самого попапа"] = "this is a popup's own shortcut",
        ["файл не найден"] = "file not found",
        ["Не удалось выполнить перетаскивание:\n{0}"] = "The drag & drop failed:\n{0}",
        ["ID"] = "ID",
        ["Добавляется в попап: {0}.\nПрограмма, на которую ссылается ярлык, окажется в попапе. Что сделать с самим ярлыком на рабочем столе?"] = "Adding to the popup: {0}.\nThe program the shortcut points to will be in the popup. What should be done with the shortcut itself on the desktop?",
        ["Какие папки добавить в «{0}»"] = "Which folders to add to “{0}”",
        ["Нельзя скопировать папку внутрь самой себя."] = "A folder cannot be copied into itself.",
        ["Удалить ярлык с рабочего стола"] = "Delete the shortcut from the desktop",
        ["ярлыков: {0}"] = "shortcuts: {0}",
        ["Авто"] = "Auto",
        ["Версия"] = "Version",
        ["Все файлы"] = "All files",
        ["Встроенный пресет изменить нельзя. Нажмите «+», чтобы создать свою копию."] = "Built-in presets can't be edited. Click “+” to create your own copy.",
        ["Всё равно удалить попап?"] = "Delete the popup anyway?",
        ["Выбрать…"] = "Choose…",
        ["Готово. Осталось удалить сам файл программы вручную."] = "Done. All that's left is to delete the program file yourself.",
        ["Готово. Ярлыков на рабочем столе: {0}"] = "Done. Shortcuts on the desktop: {0}",
        ["Градиент"] = "Gradient",
        ["Документы"] = "Documents",
        ["Заливка"] = "Fill",
        ["Картинка на фон"] = "Background image",
        ["Картинки"] = "Images",
        ["Мой пресет"] = "My preset",
        ["Название"] = "Name",
        ["Настройки"] = "Settings",
        ["Не удалось вынести на рабочий стол:"] = "Could not put on the desktop:",
        ["Не удалось обработать оригиналы (они остались на месте):"] = "Could not process the originals (they stayed in place):",
        ["Новый пресет"] = "New preset",
        ["Обновить попапы"] = "Update popups",
        ["Обновить ярлыки"] = "Update shortcuts",
        ["Один цвет"] = "Solid color",
        ["Основные"] = "General",
        ["Откроется программа удаления Windows."] = "The Windows uninstaller will open.",
        ["Папка не найдена на диске."] = "The folder was not found on disk.",
        ["Папки"] = "Folders",
        ["По умолчанию"] = "Default",
        ["Приложения"] = "Apps",
        ["Развернуть"] = "Maximize",
        ["Свернуть в окно"] = "Restore down",
        ["Создать попап"] = "Create popup",
        ["Тема"] = "Theme",
        ["Убрать"] = "Remove",
        ["Удаление"] = "Uninstall",
        ["Удалить Folder Popup с этого компьютера?"] = "Remove Folder Popup from this computer?",
        ["Удалить попап «{0}»?\nВсе его элементы появятся на рабочем столе в виде ярлыков. Сами файлы и программы останутся на своих местах."] = "Delete the popup “{0}”?\nAll its items will appear on the desktop as shortcuts. The files and programs themselves stay where they are.",
        ["Удалить попап мягко"] = "Delete popup softly",
        ["Удалить пресет"] = "Delete preset",
        ["Удалить приложение"] = "Uninstall the app",
        ["Удалить элемент"] = "Delete item",
        ["Удалить ярлыки всех попапов с рабочего стола и данные программы (попапы, настройки)?\nЭто нельзя отменить. Файлы и программы, на которые ссылались попапы, не изменятся."] = "Delete all popup shortcuts from the desktop and the program's data (popups, settings)?\nThis cannot be undone. Files and programs the popups pointed to will not change.",
        ["Удалить ярлыки с рабочего стола"] = "Delete shortcuts from the desktop",
        ["Удаляются только ярлыки; файлы и папки останутся на месте"] = "Only shortcuts are deleted; files and folders stay in place",
        ["Файлы"] = "Files",
        ["Цвет значков"] = "Icon color",
        ["Цвет текста"] = "Text color",
        ["Цвета заливки"] = "Fill colors",
        ["Что добавить в папку «{0}»"] = "What to add to the folder “{0}”",
        ["Шрифт"] = "Font",
        ["Это портативная копия: будут удалены ярлыки попапов и данные программы. Сам файл программы удалите вручную."] = "This is a portable copy: popup shortcuts and the program's data will be deleted. Delete the program file itself manually.",
        ["Язык"] = "Language",
        ["Тёмная"] = "Dark",
        ["Светлая"] = "Light",
    };
}

// Для XAML: Content="{local:Tr Текст}"
public class TrExtension : MarkupExtension
{
    public string Text { get; set; }
    public TrExtension(string text) { Text = text; }
    public override object ProvideValue(IServiceProvider serviceProvider) => L.T(Text);
}
