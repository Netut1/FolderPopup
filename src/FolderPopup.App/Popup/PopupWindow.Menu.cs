using System;
using System.Collections.Specialized;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using FolderPopup.Domain;

namespace FolderPopup.Presentation;

// Меню по правой кнопке: свои действия и общий стиль окон программы (родное меню Windows не используется)
public partial class PopupWindow
{
    ContextMenu BuildMenu(Entry en)
    {
        var m = new ContextMenu();
        void Add(string header, Action act, string? glyph = null)
        {
            var mi = new MenuItem { Header = header, Tag = glyph };
            mi.Click += (_, _) => act();
            m.Items.Add(mi);
        }

        var it = en.Item;
        var path = _session.FsPath(en);

        Add(L.T("ui.open"), () => OnClick(en), "\uE8A7");
        m.Items.Add(new Separator());

        if (path != null)
        {
            Add(L.T("ui.copy"), () => CopyToClipboard(path), "\uE8C8");
            Add(L.T("ui.copy_as_path"), () => CopyAsPath(path), "\uE71B");
            if (it == null || it.Kind is ItemKind.File or ItemKind.Folder or ItemKind.App)
            {
                var pack = new MenuItem { Header = L.T("ui.compress_as"), Tag = "\uF012" };
                var zip = new MenuItem { Header = "ZIP" };
                zip.Click += (_, _) => { HostActions.Pack(false, path); CloseSafe(); };
                var rar = new MenuItem { Header = "RAR" };
                rar.Click += (_, _) => { HostActions.Pack(true, path); CloseSafe(); };
                pack.Items.Add(zip);
                pack.Items.Add(rar);
                m.Items.Add(pack);
            }
        }
        Add(L.T("ui.rename.ellipsis"), () => { if (it != null) RenameItem(it); else RenamePath(en); }, "\uE8AC");
        if (path != null) Add(L.T("ui.properties"), () => { HostActions.ShowProperties(path); CloseSafe(); }, "\uE946");

        if (it != null)
        {
            Add(L.T("ui.refresh_icon"), () => RefreshIcon(it), "\uE72C");
            Add(L.T("ui.choose_icon"), () => ChooseIcon(it), "\uEB9F");
            if (it.Kind != ItemKind.StartApp) Add(L.T("ui.open_location"), () => Reveal(_s.OriginalPath(_session.Popup, it)), "\uE838");
            m.Items.Add(new Separator());
            Add(L.T("ui.remove_from_popup"), () => RemoveItem(it), "\uE74D");   // удаляется только наша запись и наша иконка; файл остаётся
        }
        else
        {
            Add(L.T("ui.open_location"), () => Reveal(en.FullPath), "\uE838");
            m.Items.Add(new Separator());
            Add(L.T("ui.remove_from_popup"), () => HidePath(en), "\uE74D");   // файл остаётся на месте, только скрывается здесь
        }

        m.Opened += (_, _) => _busy = true;
        m.Closed += (_, _) =>
        {
            _busy = false;
            Dispatcher.InvokeAsync(() => { if (!_closed && !_busy && !_pinned && !IsActive) CloseSafe(); });
        };
        return m;
    }

    void RefreshIcon(PopupItem it)
    {
        var popup = _session.Popup;
        Sta.Run(() =>
        {
            bool ok = _s.Icons.Regenerate(popup, it, force: true);
            Dispatcher.InvokeAsync(() =>
            {
                if (_closed) return;
                if (ok) IconChanged(it.Id);
                else Info(L.T("ui.icon_not_found"));
            });
        });
    }

    void ChooseIcon(PopupItem it)
    {
        _busy = true;
        try
        {
            var d = new Microsoft.Win32.OpenFileDialog { Filter = "PNG, ICO, EXE, DLL|*.png;*.ico;*.exe;*.dll;*.jpg;*.bmp" };
            if (d.ShowDialog(this) != true) return;
            var popup = _session.Popup;
            var file = d.FileName;
            Sta.Run(() =>   // очередь значков может быть занята: окно не ждёт
            {
                bool ok = _s.Icons.SetManual(popup, it, file);
                Dispatcher.InvokeAsync(() =>
                {
                    if (_closed) return;
                    if (ok) IconChanged(it.Id);
                    else Info(L.T("ui.icon_not_found"));
                });
            });
        }
        finally { _busy = false; if (!_closed) Activate(); }
    }

    // «Копировать как путь»: путь в кавычках, как в Проводнике
    void CopyAsPath(string path)
    {
        try
        {
            Clipboard.SetText("\"" + path.TrimEnd('\\') + "\"");
            Clipboard.Flush();
            CloseSafe();
        }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or System.IO.IOException)
        { Info(L.T("ui.could_not_copy") + "\n" + ErrorText.Of(ex)); }
    }

    // Копирует файл или папку в буфер обмена, как в Проводнике (потом можно вставить через Ctrl+V)
    void CopyToClipboard(string path)
    {
        try
        {
            Clipboard.SetFileDropList(new StringCollection { path });
            Clipboard.Flush();
            CloseSafe();
        }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or System.IO.IOException)
        { Info(L.T("ui.could_not_copy") + "\n" + ErrorText.Of(ex)); }
    }

    // Переименование: название в попапе, а по флажку и сам файл или папка (с журналом и отменой)
    void RenameItem(PopupItem it)
    {
        _busy = true;
        try
        {
            var name = Prompt.AskRename(this, L.T("ui.new_name"), it.Name, _session.CanRenameOnDisk(it), out bool onDisk);
            if (name == null || (name == it.Name && !onDisk)) return;
            Done(_session.Relabel(it, name, onDisk));
        }
        finally { _busy = false; if (!_closed) Activate(); }
    }

    // Для файла из реальной папки: своё название в попапе либо переименование на диске
    void RenamePath(Entry en)
    {
        _busy = true;
        try
        {
            var name = Prompt.AskRename(this, L.T("ui.new_name"), en.Name, _session.CanRenameOnDisk(en), out bool onDisk);
            if (name == null || (name == en.Name && !onDisk)) return;
            Done(_session.RenamePath(en, name, onDisk));
        }
        finally { _busy = false; if (!_closed) Activate(); }
    }

    // Скрывает файл или папку только в этом попапе
    void HidePath(Entry en) => Done(_session.HidePath(en.FullPath));
}
