using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using FolderPopup.Application;
using FolderPopup.Domain;

namespace FolderPopup.Presentation;

/// <summary>Дерево попапов: раскрытие по левой кнопке и меню по правой в стиле программы.</summary>
public partial class MainWindow
{
    static DependencyObject? ParentOf(DependencyObject d) =>
        d is Visual || d is System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d);

    static TreeViewItem? FindTvi(DependencyObject? d)
    {
        while (d != null && d is not TreeViewItem) d = ParentOf(d);
        return d as TreeViewItem;
    }

    static bool InToggle(DependencyObject? d)
    {
        while (d != null && d is not TreeViewItem)
        {
            if (d is ToggleButton) return true;
            d = ParentOf(d);
        }
        return false;
    }

    bool _skipUp;
    object? _ctx;   // строка, на которую нажали правой кнопкой

    void Tree_PreviewLeftDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount >= 2 && !InToggle(e.OriginalSource as DependencyObject))
        {
            _skipUp = true;
            e.Handled = true;   // двойной щелчок не должен ещё раз переключать строку
        }
    }

    void Tree_PreviewLeftUp(object sender, MouseButtonEventArgs e)
    {
        if (_skipUp) { _skipUp = false; return; }
        var src = e.OriginalSource as DependencyObject;
        if (InToggle(src)) return;
        var tvi = FindTvi(src);
        if (tvi != null && tvi.HasItems) tvi.IsExpanded = !tvi.IsExpanded;
    }

    void Tree_PreviewRightDown(object sender, MouseButtonEventArgs e)
    {
        var tvi = FindTvi(e.OriginalSource as DependencyObject);
        _ctx = tvi?.DataContext;
        if (tvi != null) { tvi.IsSelected = true; tvi.Focus(); }
    }

    static MenuItem MI(string header, string glyph, Action act)
    {
        var mi = new MenuItem { Header = header, Tag = glyph };
        mi.Click += (_, _) => act();
        return mi;
    }

    MenuItem AddMenu(Action files, Action folders, Action apps)
    {
        var add = new MenuItem { Header = L.T("ui.add"), Tag = "\uE710" };
        add.Items.Add(MI(L.T("ui.folders"), "\uE8B7", folders));
        add.Items.Add(MI(L.T("ui.files"), "\uE8A5", files));
        add.Items.Add(MI(L.T("ui.apps"), "\uE71D", apps));
        return add;
    }

    void Tree_ContextMenuOpening(object sender, ContextMenuEventArgs e)
    {
        var m = new ContextMenu();
        switch (_ctx)
        {
            case PopupNode pn:
            {
                var vault = S.Vault.FolderFor(pn.Name);
                if (HasVaultFiles(pn.Name)) m.Items.Add(MI(L.T("ui.open_files_folder"), "\uE838", () => OpenLocation(vault)));
                m.Items.Add(MI(L.T("ui.rename"), "\uE8AC", () => RenamePopup(pn)));
                m.Items.Add(AddMenu(() => AddFiles(pn), () => AddFolder(pn), () => AddApps(pn)));
                if (HasVaultFiles(pn.Name)) m.Items.Add(MI(L.T("ui.return_files_to_desktop"), "\uE7A7", () => ReturnPopupFiles(pn)));
                m.Items.Add(new Separator());
                m.Items.Add(MI(L.T("ui.delete_popup"), "\uE74D", () => DeletePopup(pn)));
                m.Items.Add(MI(L.T("ui.delete_popup_softly"), "\uE7A7", () => SoftDeletePopup(pn)));
                break;
            }
            case ItemNode it:
            {
                if (it.Item.Kind == ItemKind.Folder)
                    m.Items.Add(AddMenu(() => AddIntoFolder(it, FolderAdd.Files), () => AddIntoFolder(it, FolderAdd.Folders), () => AddIntoFolder(it, FolderAdd.Apps)));
                var loc = S.OriginalPath(it.Owner, it.Item);
                if (loc != null && (File.Exists(loc) || Directory.Exists(loc)))
                    m.Items.Add(MI(L.T("ui.open_location"), "\uE838", () => OpenLocation(loc)));
                m.Items.Add(MI(L.T("ui.rename"), "\uE8AC", () => RenameItem(it)));
                if (S.Files.CanTouchOriginal(it.Item) && S.Vault.IsInVault(it.Item.Target))
                    m.Items.Add(MI(L.T("ui.return_to_desktop"), "\uE7A7", () => ReturnItem(it)));
                m.Items.Add(new Separator());
                m.Items.Add(MI(L.T("ui.delete_item"), "\uE74D", () => RemoveItem(it)));
                break;
            }
            case FsNode fn when !fn.IsPlaceholder:
            {
                m.Items.Add(MI(L.T("ui.open_location"), "\uE838", () => OpenLocation(fn.Path)));
                m.Items.Add(MI(L.T("ui.rename"), "\uE8AC", () => RenameNode(fn)));
                m.Items.Add(new Separator());
                m.Items.Add(MI(L.T("ui.remove_from_popup"), "\uE74D", () => HideNode(fn)));
                break;
            }
        }
        if (m.Items.Count == 0) { e.Handled = true; return; }
        Tree.ContextMenu = m;
    }

    // Показывает файл или папку в Проводнике (без командной строки: путь передаётся аргументом)
    void OpenLocation(string path)
    {
        try
        {
            if (File.Exists(path) || Directory.Exists(path)) FolderPopup.Infrastructure.Windows.WindowsProcessLauncher.Reveal(path);
            else Info(L.T("ui.error.not_found.prefix") + "\n" + path);
        }
        catch (Exception ex) when (ex is IOException or System.ComponentModel.Win32Exception or InvalidOperationException) { Info(ErrorText.Of(ex)); }
    }
}
