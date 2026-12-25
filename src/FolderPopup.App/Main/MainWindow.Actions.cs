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
        var name = Prompt.Ask(this, L.T("ui.popup_name"));
        if (name == null) return;
        if (S.Shortcuts.NameBusy(name.Trim())) { Info(L.T("ui.there_is_already_another_shortcut_with_this_name_on_the_desktop_choo")); return; }
        DomainPopup? p = null;
        if (!Try(() => p = S.CreatePopup(name))) return;
        if (!S.Shortcuts.Create(p!, S.Icons.BuildDesktopIcon(p!))) Info(L.T("ui.there_is_already_another_shortcut_with_this_name_on_the_desktop_choo"));
        Reload(p!.Id);
    }

    void RenamePopup(PopupNode pn)
    {
        var name = Prompt.Ask(this, L.T("ui.new_name"), pn.Name);
        if (name == null || name.Trim() == pn.Name) return;
        name = name.Trim();
        if (S.Shortcuts.NameBusy(name)) { Info(L.T("ui.there_is_already_another_shortcut_with_this_name_on_the_desktop_choo")); return; }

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
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException) { Info(ErrorText.Of(ex)); }
        Reload(renamed.Id);
    }

    // ---------- добавление в попап ----------

    void AddFiles(PopupNode pn)
    {
        var d = new OpenFileDialog
        {
            Multiselect = true,
            DereferenceLinks = false,   // ярлыки берём как есть, а не их цели
            Title = L.T("ui.what_to_add_to_the_popup_files_programs_shortcuts")
        };
        if (d.ShowDialog(this) == true) AddPaths(pn, d.FileNames);
    }

    void AddFolder(PopupNode pn)
    {
        var d = new OpenFolderDialog { Multiselect = true, Title = L.T("ui.which_folders_to_add_to_the_popup") };
        if (d.ShowDialog(this) == true) AddPaths(pn, d.FolderNames);
    }

    async void AddApps(PopupNode pn)
    {
        try
        {
            var picked = await AppPicker.PickAsync(this, Fresh(pn.Popup).Items);
            if (picked == null || picked.Count == 0) return;
            var named = picked.Where(a => a.ExePath.Length > 0).GroupBy(a => a.ExePath, StringComparer.OrdinalIgnoreCase)
                              .ToDictionary(g => g.Key, g => g.First().Name, StringComparer.OrdinalIgnoreCase);
            AddPaths(pn, picked.Select(AppPicker.PathFor).ToList(), named);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { App.LogError(ex); Info(ErrorText.Of(ex)); }
    }

    void AddPaths(PopupNode pn, IEnumerable<string> paths, IReadOnlyDictionary<string, string>? names = null)
    {
        AddResult? res = null;
        Mouse.OverrideCursor = Cursors.Wait;
        try { Try(() => res = S.Items.Add(pn.Id, paths)); }
        finally { Mouse.OverrideCursor = null; }
        if (res == null) return;

        // программы из «Установленных приложений» добавляются файлом: возвращаем им их название
        if (names != null)
            foreach (var i in res.Added)
                if (names.TryGetValue(i.Target, out var title)) Try(() => S.Items.Relabel(pn.Id, i.Id, title));

        var popup = Fresh(pn.Popup);
        var pending = res.Added.Where(i => S.Icons.NeedsIcon(popup, i)).ToList();
        if (pending.Count > 0)   // значки получаем в фоне: до этого в списке пусто, но окно не ждёт
            S.Icons.EnsureInBackground(popup, pending, 60, _ => Dispatcher.InvokeAsync(() =>
            {
                var f = S.Repo.Load(pn.Id);
                if (f == null) return;
                S.RefreshShortcutAsync(f);
                Reload(f.Id);
            }));
        S.RefreshShortcutAsync(popup);
        Reload(pn.Id);
        if (res.Failed.Count > 0) Info(L.T("ui.could_not_add") + "\n" + string.Join("\n", res.Failed));
    }

    // Кладёт в реальную папку, на которую ссылается элемент: файлы и папки копируются, у приложений создаются ярлыки
    async void AddIntoFolder(ItemNode it, FolderAdd kind)
    {
        try
        {
            var target = it.Item.Target;
            if (!Directory.Exists(target)) { Info(L.T("ui.the_folder_was_not_found_on_disk")); return; }
            if (!S.Files.CanTouchOriginal(it.Item)) { Info(L.T("ui.this_is_a_protected_location_the_program_puts_nothing_here")); return; }

            var errors = new List<string>();
            switch (kind)
            {
                case FolderAdd.Files:
                {
                    var d = new OpenFileDialog { Multiselect = true, DereferenceLinks = false, Title = L.F("ui.what_to_add_to_the_folder_arg0", it.Name) };
                    if (d.ShowDialog(this) != true) return;
                    foreach (var f in d.FileNames)
                        try { File.Copy(f, ShortcutFiles.Unique(target, Path.GetFileNameWithoutExtension(f), Path.GetExtension(f))); }
                        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { errors.Add(Path.GetFileName(f) + ": " + ErrorText.Of(ex)); }
                    break;
                }
                case FolderAdd.Folders:
                {
                    var d = new OpenFolderDialog { Multiselect = true, Title = L.F("ui.which_folders_to_add_to_arg0", it.Name) };
                    if (d.ShowDialog(this) != true) return;
                    Mouse.OverrideCursor = Cursors.Wait;
                    try
                    {
                        foreach (var dir in d.FolderNames)
                        {
                            var name = PathKey.LeafName(dir);
                            try
                            {
                                if (PathKey.IsInside(target, dir)) throw new IOException(L.T("ui.a_folder_cannot_be_copied_into_itself"));
                                CopyDir(dir, ShortcutFiles.Unique(target, name.Length > 0 ? name : "folder", ""));
                            }
                            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { errors.Add(name + ": " + ErrorText.Of(ex)); }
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
                        try
                        {
                            var path = AppPicker.PathFor(a);
                            if (path.EndsWith(".url", StringComparison.OrdinalIgnoreCase))
                                File.Copy(path, ShortcutFiles.Unique(target, ShortcutFiles.Safe(a.Name), ".url"));
                            else if (a.ExePath.Length > 0)
                                ShortcutFiles.CreateForApp(target, a.Name, a.ExePath, "", Path.GetDirectoryName(a.ExePath) ?? "");
                            else ShortcutFiles.CreateForApp(target, a.Name, "explorer.exe", path, "");
                        }
                        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException) { errors.Add(a.Name + ": " + ErrorText.Of(ex)); }
                    break;
                }
            }
            Reload(it.Owner.Id, it.Id);
            if (errors.Count > 0) Info(L.T("ui.could_not_copy") + "\n" + string.Join("\n", errors));
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { App.LogError(ex); Info(ErrorText.Of(ex)); }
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
        var name = Prompt.AskRename(this, L.T("ui.new_name"), it.Name, canDisk, out var onDisk);
        if (string.IsNullOrWhiteSpace(name) || name.Trim() == it.Name) return;
        var r = new PopupSession(S, Fresh(it.Owner)).Relabel(it.Item, name.Trim(), onDisk && canDisk);
        if (!r.Ok) Info(r.Message);
        Reload(it.Owner.Id);
    }

    void RemoveItem(ItemNode it)
    {
        if (S.Files.CanTouchOriginal(it.Item) && S.Vault.IsInVault(it.Item.Target) &&
            Dlg.Show(this, L.F("ui.arg0_will_stay_in_the_folder_with_moved_files_remove_the_item_from_t", it.Name),
                     "Folder Popup", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        var r = new PopupSession(S, Fresh(it.Owner)).RemoveItem(it.Id);   // удаляется только наша запись и наша иконка
        if (!r.Ok) Info(r.Message);
        Reload(it.Owner.Id);
    }

    void RenameNode(FsNode n)
    {
        var canDisk = S.Policy.IsAllowed(n.Path);
        var name = Prompt.AskRename(this, L.T("ui.new_name"), n.Name, canDisk, out var onDisk);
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
            Info(L.T("ui.done_the_file_is_back_on_the_desktop_and_removed_from_the_popup_drag"));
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
        if (Dlg.Show(this, L.F("ui.return_all_files_of_popup_arg0_to_the_desktop", pn.Name), "Folder Popup",
                     MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        (int moved, List<string> errors) r = (0, new List<string>());
        Mouse.OverrideCursor = Cursors.Wait;
        try { Try(() => r = ReturnAll(pn.Name)); }
        finally { Mouse.OverrideCursor = null; }
        Reload(pn.Id);
        Info(L.F("ui.returned_to_desktop_arg0", r.moved) + (r.errors.Count > 0 ? "\n\n" + L.T("ui.could_not_return") + "\n" + string.Join("\n", r.errors) : ""));
    }

    // ---------- удаление попапа ----------

    void DeletePopup(PopupNode pn)
    {
        var p = Fresh(pn.Popup);
        if (Dlg.Show(this, L.F("ui.delete_popup_arg0_together_with_its_icons_and_data_the_files_and_pro", p.Name),
                     "Folder Popup", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;

        var links = p.Items.Where(i => i.Kind == ItemKind.Link).ToList();
        if (links.Count > 0)
        {
            var r = Dlg.Show(this, L.F("ui.it_contains_shortcuts_arg0_stored_only_inside_the_popup_return_them", links.Count),
                             "Folder Popup", MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
            if (r == MessageBoxResult.Cancel) return;
            if (r == MessageBoxResult.Yes) RestoreLinks(p, links);
        }

        if (HasVaultFiles(p.Name))
        {
            var r = Dlg.Show(this,
                L.F("ui.the_popup_folder_contains_moved_files_arg0_return_them_to_the_deskto", S.Vault.FolderFor(p.Name)),
                "Folder Popup", MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
            if (r == MessageBoxResult.Cancel) return;
            if (r == MessageBoxResult.Yes)
            {
                (int moved, List<string> errors) res = (0, new List<string>());
                Try(() => res = ReturnAll(p.Name));
                if (res.errors.Count > 0 && Dlg.Show(this,
                        L.T("ui.could_not_return") + "\n" + string.Join("\n", res.errors) + "\n\n" + L.T("ui.delete_the_popup_anyway"),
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
                L.F("ui.delete_popup_arg0_all_its_items_will_appear_on_the_desktop_moved_fil", p.Name),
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
                { errors.Add(it.Name + ": " + ErrorText.Of(ex)); }
            }
            if (HasVaultFiles(p.Name)) { var r = ReturnAll(p.Name); n += r.moved; errors.AddRange(r.errors); }
        }
        finally { Mouse.OverrideCursor = null; }

        if (errors.Count > 0 && Dlg.Show(this,
                L.T("ui.could_not_put_on_the_desktop") + "\n" + string.Join("\n", errors) + "\n\n" + L.T("ui.delete_the_popup_anyway"),
                "Folder Popup", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) { Reload(); return; }
        Remove(p);
        Info(L.F("ui.done_items_on_the_desktop_arg0", n));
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
            var missing = p.Items.Where(i => S.Icons.NeedsIcon(p, i)).ToList();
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
            ? L.T("ui.done_desktop_shortcuts_updated")
            : L.T("ui.could_not_update_shortcuts_the_desktop_already_has_other_shortcuts_w") + "\n" + string.Join(", ", busy));
    }

    // При первом запуске после обновления с версии 1.x: предлагает превратить старые папки в попапы (спрашивает один раз)
    void OfferImport()
    {
        if (!LegacyImporter.Pending) return;
        var folders = LegacyImporter.Folders();
        var r = Dlg.Show(this,
            L.F("ui.popups_from_the_previous_version_found_arg0_create_new_popups_from_t", folders.Count),
            "Folder Popup", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (r == MessageBoxResult.Yes)
        {
            LegacyImporter.Run(S, folders);
            Reload();
            Info(L.T("ui.done_check_the_new_popups_you_can_delete_the_old_folders_once_you_ar"));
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
        List<string> vaultFailed;
        var oldFolders = LegacyImporter.Folders();
        if (oldFolders.Count > 0 && Dlg.Show(this,
                L.F("ui.old_version_1_x_folders_found_arg0_create_popups_from_them_contents", oldFolders.Count),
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
            // После импорта и восстановления проверяем также все ранее созданные попапы.
            // CreatePopup создаёт каталог только для новых; эта операция закрывает старый пробел.
            vaultFailed = S.EnsurePopupVaultFolders();
            busy = RefreshAllShortcuts();
        }
        finally { Mouse.OverrideCursor = null; }
        Reload();
        var msg = L.T("ui.done");
        if (rebound > 0) msg += "\n" + L.F("ui.shortcuts_re_linked_arg0", rebound);
        if (imported > 0) msg += "\n" + L.F("ui.old_folders_imported_arg0", imported);
        if (restored > 0) msg += "\n" + L.F("ui.hidden_items_restored_arg0", restored);
        if (vaultFailed.Count > 0) msg += "\n\n" + L.F("ui.popup_folders_not_created_arg0", string.Join(", ", vaultFailed));
        if (busy.Count > 0) msg += "\n\n" + L.T("ui.the_desktop_already_has_other_shortcuts_with_these_names") + "\n" + string.Join(", ", busy);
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
        UpdateText.Text = L.F("ui.version_arg0_is_available_you_have_arg1", rel.Version, UpdateFlow.Current);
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
