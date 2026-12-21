using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using FolderPopup.Application;
using FolderPopup.Domain;
using FolderPopup.Infrastructure.Windows;
using Microsoft.Win32;
using DomainPopup = FolderPopup.Domain.Popup;

namespace FolderPopup.Presentation;

/// <summary>Действия главного окна. Данные меняются только через сервисы ядра; ошибки показываются понятным текстом.</summary>
public partial class MainWindow
{
    enum FolderAdd { Files, Folders, Apps }

    static string Desktop => Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
    static DomainPopup Fresh(DomainPopup p) => S.Repo.Load(p.Id) ?? p;

    // Выполняет действие; ожидаемые ошибки показывает пользователю и возвращает false
    bool Try(Action act)
    {
        try { act(); return true; }
        catch (Exception ex) when (ex is OperationException or DomainException or IOException or UnauthorizedAccessException
                                      or System.Runtime.InteropServices.COMException)
        {
            Info(ErrorText.Of(ex));
            return false;
        }
    }

    static bool HasVaultFiles(string popupName)
    {
        try { return S.Vault.HasFiles(popupName) && Directory.EnumerateFileSystemEntries(S.Vault.FolderFor(popupName)).Any(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }

    // ---------- создание, переименование ----------

    void Create_Click(object sender, RoutedEventArgs e)
    {
        SetSidebar(false);
        var name = Prompt.Ask(this, L.T("Название попапа"));
        if (name == null) return;
        if (S.Shortcuts.NameBusy(name.Trim())) { Info(L.T("На рабочем столе уже есть другой ярлык с таким именем. Выберите другое название.")); return; }
        DomainPopup? p = null;
        if (!Try(() => p = S.Popups.Create(name))) return;
        if (!S.Shortcuts.Create(p!, S.Icons.BuildDesktopIcon(p!))) Info(L.T("На рабочем столе уже есть другой ярлык с таким именем. Выберите другое название."));
        Reload(p!.Id);
    }

    void RenamePopup(PopupNode pn)
    {
        var name = Prompt.Ask(this, L.T("Новое название"), pn.Name);
        if (name == null || name.Trim() == pn.Name) return;
        name = name.Trim();
        if (S.Shortcuts.NameBusy(name)) { Info(L.T("На рабочем столе уже есть другой ярлык с таким именем. Выберите другое название.")); return; }

        var old = Fresh(pn.Popup);
        DomainPopup? renamed = null;
        JournalEntry? vault = null;
        Try(() =>
        {
            // сначала папка с файлами (если есть): при ошибке попап не меняется; при ошибке самого переименования папку возвращаем
            vault = S.Vault.RenamePopupFolder(old.Name, name);
            try { renamed = S.Popups.Rename(old.Id, name); }
            catch { if (vault != null) S.Files.Undo(vault.Id); throw; }
        });
        if (renamed == null) { Reload(); return; }
        try
        {
            S.Shortcuts.Delete(old);   // ярлык со старым именем
            S.Shortcuts.Create(renamed, S.Icons.BuildDesktopIcon(renamed));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException) { Info(ex.Message); }
        Reload(renamed.Id);
    }

    // ---------- добавление в попап ----------

    void AddFiles(PopupNode pn)
    {
        var d = new OpenFileDialog
        {
            Multiselect = true,
            DereferenceLinks = false,   // ярлыки берём как есть, а не их цели
            Title = L.T("Что добавить в попап: файлы, программы, ярлыки")
        };
        if (d.ShowDialog(this) == true) AddPaths(pn, d.FileNames);
    }

    void AddFolder(PopupNode pn)
    {
        var d = new OpenFolderDialog { Multiselect = true, Title = L.T("Какие папки добавить в попап") };
        if (d.ShowDialog(this) == true) AddPaths(pn, d.FolderNames);
    }

    async void AddApps(PopupNode pn)
    {
        try
        {
            var picked = await AppPicker.PickAsync(this);
            if (picked == null || picked.Count == 0) return;
            AddPaths(pn, picked.Select(a => StartAppsCatalog.ParsingName(a.AppId)));
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { App.LogError(ex); Info(ex.Message); }
    }

    void AddPaths(PopupNode pn, IEnumerable<string> paths)
    {
        AddResult? res = null;
        Mouse.OverrideCursor = Cursors.Wait;
        try { Try(() => res = S.Items.Add(pn.Id, paths)); }
        finally { Mouse.OverrideCursor = null; }
        if (res == null) return;

        var popup = Fresh(pn.Popup);
        var pending = res.Added.Where(i => !S.Icons.Has(popup, i)).ToList();
        if (pending.Count > 0)   // иконку не удалось получить сразу: ждём её в фоне (до минуты)
            S.Icons.EnsureInBackground(popup, pending, 60, _ => Dispatcher.InvokeAsync(() =>
            {
                var f = S.Repo.Load(pn.Id);
                if (f == null) return;
                S.RefreshShortcutAsync(f);
                Reload(f.Id);
            }));
        S.RefreshShortcutAsync(popup);
        Reload(pn.Id);
        if (res.Failed.Count > 0) Info(L.T("Не удалось добавить:") + "\n" + string.Join("\n", res.Failed));
    }

    // Кладёт в реальную папку, на которую ссылается элемент: файлы и папки копируются, у приложений создаются ярлыки
    async void AddIntoFolder(ItemNode it, FolderAdd kind)
    {
        try
        {
            var target = it.Item.Target;
            if (!Directory.Exists(target)) { Info(L.T("Папка не найдена на диске.")); return; }
            if (!S.Files.CanTouchOriginal(it.Item)) { Info(L.T("Это защищённое место: сюда программа ничего не кладёт.")); return; }

            var errors = new List<string>();
            switch (kind)
            {
                case FolderAdd.Files:
                {
                    var d = new OpenFileDialog { Multiselect = true, DereferenceLinks = false, Title = L.F("Что добавить в папку «{0}»", it.Name) };
                    if (d.ShowDialog(this) != true) return;
                    foreach (var f in d.FileNames)
                        try { File.Copy(f, ShortcutFiles.Unique(target, Path.GetFileNameWithoutExtension(f), Path.GetExtension(f))); }
                        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { errors.Add(Path.GetFileName(f) + ": " + ex.Message); }
                    break;
                }
                case FolderAdd.Folders:
                {
                    var d = new OpenFolderDialog { Multiselect = true, Title = L.F("Какие папки добавить в «{0}»", it.Name) };
                    if (d.ShowDialog(this) != true) return;
                    Mouse.OverrideCursor = Cursors.Wait;
                    try
                    {
                        foreach (var dir in d.FolderNames)
                        {
                            var name = PathKey.LeafName(dir);
                            try
                            {
                                if (PathKey.IsInside(target, dir)) throw new IOException(L.T("Нельзя скопировать папку внутрь самой себя."));
                                CopyDir(dir, ShortcutFiles.Unique(target, name.Length > 0 ? name : "folder", ""));
                            }
                            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { errors.Add(name + ": " + ex.Message); }
                        }
                    }
                    finally { Mouse.OverrideCursor = null; }
                    break;
                }
                case FolderAdd.Apps:
                {
                    var picked = await AppPicker.PickAsync(this);
                    if (picked == null || picked.Count == 0) return;
                    foreach (var a in picked)
                        try { ShortcutFiles.CreateForApp(target, a.Name, "explorer.exe", StartAppsCatalog.ParsingName(a.AppId), ""); }
                        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException) { errors.Add(a.Name + ": " + ex.Message); }
                    break;
                }
            }
            Reload(it.Owner.Id, it.Id);
            if (errors.Count > 0) Info(L.T("Не удалось скопировать:") + "\n" + string.Join("\n", errors));
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { App.LogError(ex); Info(ex.Message); }
    }

    // Копия папки; вложенные ссылки (junction/symlink) пропускаем, чтобы не уйти копированием по ним за пределы папки
    static void CopyDir(string src, string dest)
    {
        Directory.CreateDirectory(dest);
        foreach (var f in Directory.GetFiles(src)) File.Copy(f, Path.Combine(dest, Path.GetFileName(f)));
        foreach (var d in Directory.GetDirectories(src))
        {
            if ((File.GetAttributes(d) & FileAttributes.ReparsePoint) != 0) continue;
            CopyDir(d, Path.Combine(dest, Path.GetFileName(d)));
        }
    }

    // ---------- переименование и удаление строк ----------

    void RenameItem(ItemNode it)
    {
        var canDisk = S.Files.CanTouchOriginal(it.Item);
        var name = Prompt.AskRename(this, L.T("Новое название"), it.Name, canDisk, out var onDisk);
        if (string.IsNullOrWhiteSpace(name) || name.Trim() == it.Name) return;
        var r = new PopupSession(S, Fresh(it.Owner)).Relabel(it.Item, name.Trim(), onDisk && canDisk);
        if (!r.Ok) Info(r.Message);
        Reload(it.Owner.Id);
    }

    void RemoveItem(ItemNode it)
    {
        if (S.Files.CanTouchOriginal(it.Item) && S.Vault.IsInVault(it.Item.Target) &&
            Dlg.Show(this, L.F("«{0}» останется в папке с перенесёнными файлами. Убрать элемент только из попапа?", it.Name),
                     "Folder Popup", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        var r = new PopupSession(S, Fresh(it.Owner)).RemoveItem(it.Id);   // удаляется только наша запись и наша иконка
        if (!r.Ok) Info(r.Message);
        Reload(it.Owner.Id);
    }

    void RenameNode(FsNode n)
    {
        var canDisk = S.Policy.IsAllowed(n.Path);
        var name = Prompt.AskRename(this, L.T("Новое название"), n.Name, canDisk, out var onDisk);
        if (string.IsNullOrWhiteSpace(name) || name.Trim() == n.Name) return;
        name = name.Trim();
        Try(() =>
        {
            if (onDisk && canDisk)
            {
                var ext = n.IsDir ? "" : Path.GetExtension(n.Path);
                S.Files.RenameOriginal(n.Path, name + ext);
            }
            else
            {
                var real = Path.GetFileName(n.Path.TrimEnd('\\', '/'));
                S.Popups.Update(n.Owner.Id, p => p.SetAlias(n.Path, name == real ? null : name));   // настоящее имя не меняется
            }
        });
        Reload(n.Owner.Id);
    }

    void HideNode(FsNode n)
    {
        Try(() => S.Popups.Update(n.Owner.Id, p => p.Hide(n.Path)));   // скрывается только в попапе
        Reload(n.Owner.Id);
    }

    // ---------- возврат на рабочий стол ----------

    // Возврат на рабочий стол убирает элемент из попапа: файл снова обычный. Чтобы вернуть его в попап, достаточно перетащить файл на попап.
    void ReturnItem(ItemNode it)
    {
        if (Try(() => S.Vault.Return(it.Item.Target, Desktop, detach: true)))
            Info(L.T("Готово. Файл вернулся на рабочий стол и убран из попапа. Чтобы вернуть его в попап, перетащите файл на попап. «Отменить последнее действие» в трее вернёт и файл, и запись."));
        Reload(it.Owner.Id);
    }

    // Возвращает всё содержимое папки попапа на рабочий стол; возвращает число перенесённых и список ошибок
    (int moved, List<string> errors) ReturnAll(string popupName)
    {
        int n = 0;
        var errors = new List<string>();
        var dir = S.Vault.FolderFor(popupName);
        foreach (var path in Directory.EnumerateFileSystemEntries(dir).ToList())
        {
            try { S.Vault.Return(path, Desktop, detach: true); n++; }   // вернувшийся файл больше не числится в попапе
            catch (Exception ex) when (ex is OperationException or IOException or UnauthorizedAccessException)
            { errors.Add(Path.GetFileName(path) + ": " + ErrorText.Of(ex)); }
        }
        try { Directory.Delete(dir); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }   // только пустую папку
        return (n, errors);
    }

    void ReturnPopupFiles(PopupNode pn)
    {
        if (Dlg.Show(this, L.F("Вернуть все файлы попапа «{0}» на рабочий стол?", pn.Name), "Folder Popup",
                     MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        (int moved, List<string> errors) r = (0, new List<string>());
        Mouse.OverrideCursor = Cursors.Wait;
        try { Try(() => r = ReturnAll(pn.Name)); }
        finally { Mouse.OverrideCursor = null; }
        Reload(pn.Id);
        Info(L.F("Возвращено на рабочий стол: {0}", r.moved) + (r.errors.Count > 0 ? "\n\n" + L.T("Не удалось вернуть:") + "\n" + string.Join("\n", r.errors) : ""));
    }

    // ---------- удаление попапа ----------

    void DeletePopup(PopupNode pn)
    {
        var p = Fresh(pn.Popup);
        if (Dlg.Show(this, L.F("Удалить попап «{0}» вместе с его иконками и данными?\nФайлы и программы, на которые он ссылается, останутся на месте.", p.Name),
                     "Folder Popup", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;

        var links = p.Items.Where(i => i.Kind == ItemKind.Link).ToList();
        if (links.Count > 0)
        {
            var r = Dlg.Show(this, L.F("В нём есть ярлыки ({0}), которые хранятся только внутри попапа. Вернуть их на рабочий стол?", links.Count),
                             "Folder Popup", MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
            if (r == MessageBoxResult.Cancel) return;
            if (r == MessageBoxResult.Yes) RestoreLinks(p, links);
        }

        if (HasVaultFiles(p.Name))
        {
            var r = Dlg.Show(this,
                L.F("В папке попапа лежат перенесённые файлы:\n{0}\n\nВернуть их на рабочий стол?\n\nДа: вернуть\nНет: оставить в папке (ссылок на них больше не будет)\nОтмена: не удалять попап", S.Vault.FolderFor(p.Name)),
                "Folder Popup", MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
            if (r == MessageBoxResult.Cancel) return;
            if (r == MessageBoxResult.Yes)
            {
                (int moved, List<string> errors) res = (0, new List<string>());
                Try(() => res = ReturnAll(p.Name));
                if (res.errors.Count > 0 && Dlg.Show(this,
                        L.T("Не удалось вернуть:") + "\n" + string.Join("\n", res.errors) + "\n\n" + L.T("Всё равно удалить попап?"),
                        "Folder Popup", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) { Reload(); return; }
            }
        }
        Remove(p);
    }

    // «Мягкое» удаление: элементы попапа появляются на рабочем столе, затем попап удаляется
    void SoftDeletePopup(PopupNode pn)
    {
        var p = Fresh(pn.Popup);
        if (Dlg.Show(this,
                L.F("Удалить попап «{0}»?\nВсе его элементы появятся на рабочем столе: перенесённые файлы вернутся, остальное станет ярлыками. Программы и файлы на своих местах останутся.", p.Name),
                "Folder Popup", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;

        int n = 0;
        var errors = new List<string>();
        Mouse.OverrideCursor = Cursors.Wait;
        try
        {
            foreach (var it in p.Items)
            {
                try { if (ToDesktop(p, it)) n++; }
                catch (Exception ex) when (ex is OperationException or IOException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException)
                { errors.Add(it.Name + ": " + ex.Message); }
            }
            if (HasVaultFiles(p.Name)) { var r = ReturnAll(p.Name); n += r.moved; errors.AddRange(r.errors); }
        }
        finally { Mouse.OverrideCursor = null; }

        if (errors.Count > 0 && Dlg.Show(this,
                L.T("Не удалось вынести на рабочий стол:") + "\n" + string.Join("\n", errors) + "\n\n" + L.T("Всё равно удалить попап?"),
                "Folder Popup", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) { Reload(); return; }
        Remove(p);
        Info(L.F("Готово. Элементов на рабочем столе: {0}", n));
    }

    // Убирает ярлык попапа и его данные. Папка с перенесёнными файлами не затрагивается никогда.
    void Remove(DomainPopup p)
    {
        if (!Try(() => { S.Shortcuts.Delete(p); S.Popups.Delete(p.Id); })) { Reload(); return; }
        if (System.Windows.Application.Current is App && Host != null) Host.ClosePopup(p.Id);
        Reload();
    }

    HostCoordinator? Host => HostRef;
    public static HostCoordinator? HostRef { get; set; }

    // Элемент попапа -> рабочий стол: ярлык (или копия ярлыка); файлы из папки попапа возвращаются целиком
    static bool ToDesktop(DomainPopup p, PopupItem it)
    {
        if (it.Kind == ItemKind.Link)
        {
            var src = S.Links.PathOf(p.Id, it.Target);
            if (!File.Exists(src)) return false;
            File.Copy(src, ShortcutFiles.Unique(Desktop, ShortcutFiles.Safe(it.Name), Path.GetExtension(src)));
            return true;
        }
        if (it.Kind == ItemKind.StartApp)
        {
            ShortcutFiles.CreateForApp(Desktop, it.Name, "explorer.exe", StartAppsCatalog.ParsingName(it.Target), "");
            return true;
        }
        if (!S.Exists(p, it)) return false;
        if (S.Vault.IsInVault(it.Target)) return false;   // вернётся вместе с папкой попапа ниже
        var work = it.WorkDir.Length > 0 ? it.WorkDir : it.Kind == ItemKind.Folder ? it.Target : Path.GetDirectoryName(it.Target) ?? "";
        ShortcutFiles.CreateForApp(Desktop, it.Name, it.Target, it.Args, work);
        return true;
    }

    static void RestoreLinks(DomainPopup p, List<PopupItem> links)
    {
        foreach (var it in links)
        {
            try
            {
                var src = S.Links.PathOf(p.Id, it.Target);
                File.Copy(src, ShortcutFiles.Unique(Desktop, ShortcutFiles.Safe(it.Name), Path.GetExtension(src)));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }

    // ---------- обновление ярлыков и попапов ----------

    // Пересоздаёт ярлыки на рабочем столе и догружает недостающие иконки
    List<string> RefreshAllShortcuts()
    {
        var busy = new List<string>();
        foreach (var p in S.Popups.LoadAll().Popups)
        {
            var missing = p.Items.Where(i => !S.Icons.Has(p, i)).ToList();
            if (missing.Count > 0) S.Icons.EnsureInBackground(p, missing, 30, _ => S.RefreshShortcutAsync(S.Repo.Load(p.Id) ?? p));
            try { if (!S.Shortcuts.Create(p, S.Icons.BuildDesktopIcon(p))) busy.Add(p.Name); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException) { busy.Add(p.Name); }
        }
        return busy;
    }

    void Apply_Click(object sender, RoutedEventArgs e)
    {
        SetSidebar(false);
        List<string> busy;
        Mouse.OverrideCursor = Cursors.Wait;
        try { busy = RefreshAllShortcuts(); }
        finally { Mouse.OverrideCursor = null; }
        Reload();
        Info(busy.Count == 0
            ? L.T("Готово: ярлыки на рабочем столе обновлены.")
            : L.T("Не удалось обновить ярлыки: на рабочем столе уже есть другие ярлыки с такими именами:") + "\n" + string.Join(", ", busy));
    }

    // При первом запуске после обновления с версии 1.x: предлагает превратить старые папки в попапы (спрашивает один раз)
    void OfferImport()
    {
        if (!LegacyImporter.Pending) return;
        var folders = LegacyImporter.Folders();
        var r = Dlg.Show(this,
            L.F("Найдены попапы из прошлой версии: {0}.\nСоздать из них новые попапы? Старые папки не изменятся: их содержимое добавится как ссылки.", folders.Count),
            "Folder Popup", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (r == MessageBoxResult.Yes)
        {
            LegacyImporter.Run(S, folders);
            Reload();
            Info(L.T("Готово. Проверьте новые попапы; старые папки можно удалить, когда убедитесь, что всё на месте."));
        }
        else LegacyImporter.MarkDone();
    }

    // «Обновить попапы»: привязывает ярлыки (в том числе от версии 1.x) к этой программе, возвращает скрытое внутри папок,
    // создаёт недостающие ярлыки и предлагает импортировать старые папки
    void Import_Click(object sender, RoutedEventArgs e)
    {
        SetSidebar(false);
        int restored = 0, rebound = 0, imported = 0;
        List<string> busy;
        var oldFolders = LegacyImporter.Folders();
        if (oldFolders.Count > 0 && Dlg.Show(this,
                L.F("Найдены старые папки версии 1.x: {0}.\nСоздать из них попапы? Содержимое добавится как ссылки, сами папки не изменятся.", oldFolders.Count),
                "Folder Popup", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
            imported = LegacyImporter.Run(S, oldFolders);

        Mouse.OverrideCursor = Cursors.Wait;
        try
        {
            rebound = S.RepairShortcuts();
            foreach (var p in S.Popups.LoadAll().Popups.Where(x => x.Hidden.Count > 0))
            {
                restored += p.Hidden.Count;
                Try(() => S.Popups.Update(p.Id, x => { foreach (var k in x.Hidden.ToList()) x.Unhide(k); }));
            }
            busy = RefreshAllShortcuts();
        }
        finally { Mouse.OverrideCursor = null; }
        Reload();
        var msg = L.T("Готово.");
        if (rebound > 0) msg += "\n" + L.F("Перепривязано ярлыков: {0}", rebound);
        if (imported > 0) msg += "\n" + L.F("Импортировано старых папок: {0}", imported);
        if (restored > 0) msg += "\n" + L.F("Возвращено скрытых элементов: {0}", restored);
        if (busy.Count > 0) msg += "\n\n" + L.T("На рабочем столе уже есть чужие ярлыки с такими именами:") + "\n" + string.Join(", ", busy);
        Info(msg);
    }

    // ---------- обновление программы ----------

    ReleaseInfo? _release;

    async Task AutoCheckUpdatesAsync()
    {
        var rel = await UpdateFlow.GetLatestAsync();
        if (rel == null || rel.Version <= UpdateFlow.Current) return;
        if (AppSettings.Current.SkipVersion == rel.Version.ToString()) return;
        _release = rel;
        UpdateText.Text = L.F("Доступна версия {0} (у вас {1})", rel.Version, UpdateFlow.Current);
        UpdateBar.Visibility = Visibility.Visible;
    }

    async void UpdateNow_Click(object sender, RoutedEventArgs e)
    {
        if (_release == null) return;
        UpdateBar.IsEnabled = false;
        try { if (await UpdateFlow.InstallAsync(_release, this)) System.Windows.Application.Current.Shutdown(); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { App.LogError(ex); }
        finally { UpdateBar.IsEnabled = true; }
    }

    void UpdateHide_Click(object sender, RoutedEventArgs e)
    {
        AppSettings.Current.SkipVersion = _release?.Version.ToString() ?? "";
        AppSettings.Current.Save();
        UpdateBar.Visibility = Visibility.Collapsed;
    }
}
