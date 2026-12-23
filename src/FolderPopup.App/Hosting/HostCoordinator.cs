using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using FolderPopup.Application;
using FolderPopup.Domain;

namespace FolderPopup.Presentation;

/// <summary>Резидентная часть: трей, открытые попапы, главное окно. Все команды (из ярлыков, трея, канала) проходят через Handle.</summary>
public sealed class HostCoordinator : IDisposable
{
    readonly System.Windows.Application _app;
    readonly TrayIcon _tray;
    readonly Dictionary<string, PopupWindow> _popups = new(StringComparer.Ordinal);
    MainWindow? _main;

    public HostCoordinator(System.Windows.Application app)
    {
        _app = app;
        MainWindow.HostRef = this;
        _tray = new TrayIcon("Folder Popup");
        _tray.Open += () => ShowMain();
        _tray.ShowMenu += ShowTrayMenu;
    }

    public void Handle(HostCommand c)
    {
        try
        {
            switch (c.Action)
            {
                case HostAction.ShowMain: ShowMain(); break;
                case HostAction.OpenPopup: OpenPopup(c); break;
                case HostAction.OpenLegacy: OpenLegacy(c); break;
                case HostAction.NewPopup: NewPopup(); break;
                case HostAction.ShowProperties: if (c.Paths.Count > 0) HostActions.ShowProperties(c.Paths[0]); break;
                case HostAction.Zip: if (c.Paths.Count > 0) HostActions.Pack(false, c.Paths[0]); break;
                case HostAction.Rar: if (c.Paths.Count > 0) HostActions.Pack(true, c.Paths[0]); break;
                case HostAction.Quit: _app.Shutdown(); break;
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            App.LogError(ex);
            Dlg.Show(null, L.T("Не удалось выполнить действие:") + "\n" + ex.Message, "Folder Popup");
        }
    }

    public void ShowMain()
    {
        if (_main == null)
        {
            _main = new MainWindow();
            _main.Closed += (_, _) => _main = null;   // закрытие окна программу не завершает: она остаётся в трее
        }
        if (!_main.IsVisible) _main.Show();
        if (_main.WindowState == WindowState.Minimized) _main.WindowState = WindowState.Normal;
        _main.Activate();
    }

    // «Создать → Попап» в меню проводника: спрашиваем название, создаём попап и ярлык на рабочем столе
    void NewPopup()
    {
        var s = AppServices.Instance;
        var name = Prompt.Ask(null, L.T("Название попапа"));
        if (name == null) return;
        const string busy = "На рабочем столе уже есть другой ярлык с таким именем. Выберите другое название.";
        if (s.Shortcuts.NameBusy(name.Trim())) { Dlg.Show(null, L.T(busy), "Folder Popup"); return; }
        var p = s.Popups.Create(name);
        if (!s.Shortcuts.Create(p, s.Icons.BuildDesktopIcon(p))) Dlg.Show(null, L.T(busy), "Folder Popup");
        _main?.Reload(p.Id);
    }

    // Ярлык версии 1.x («--open путь к папке»): папка превращается в попап, ярлык обновится при ближайшем «--repair»
    void OpenLegacy(HostCommand c)
    {
        var popup = c.Paths.Count == 1 ? LegacyImporter.ImportOne(AppServices.Instance, c.Paths[0]) : null;
        if (popup == null)
        {
            Dlg.Show(null, L.T("Попап не найден. Откройте Folder Popup и нажмите «Создать / обновить ярлыки»."), "Folder Popup");
            return;
        }
        c.PopupId = popup.Id; c.Paths = new System.Collections.Generic.List<string>();
        OpenPopup(c);
    }

    void OpenPopup(HostCommand c)
    {
        var id = c.PopupId ?? "";
        if (_popups.TryGetValue(id, out var open))
        {
            if (c.Paths.Count > 0) open.AddDroppedFromShortcut(c.Paths);
            open.Close();   // повторный щелчок по ярлыку закрывает открытый попап
            return;
        }
        var popup = AppServices.Instance.Repo.Load(id);
        if (popup == null)
        {
            Dlg.Show(null, L.T("Попап не найден. Возможно, он был удалён."), "Folder Popup");
            return;
        }
        var win = new PopupWindow(new PopupSession(AppServices.Instance, popup), c.CursorX, c.CursorY);
        _popups[id] = win;
        win.Closed += (_, _) => _popups.Remove(id);
        win.Show();
        win.Activate();
        if (c.Paths.Count > 0) win.AddDroppedFromShortcut(c.Paths);
    }

    // Закрыть открытый попап (например, при удалении)
    public void ClosePopup(string id) { if (_popups.TryGetValue(id, out var w)) w.Close(); }

    // ---- меню трея в стиле программы ----
    Window? _owner;
    void ShowTrayMenu()
    {
        _owner ??= new Window
        {
            Width = 0, Height = 0, WindowStyle = WindowStyle.None, ShowInTaskbar = false,
            ShowActivated = false, AllowsTransparency = true, Background = System.Windows.Media.Brushes.Transparent, Left = -10000, Top = -10000
        };
        if (!_owner.IsVisible) _owner.Show();
        NativeApp.SetForegroundWindow(new WindowInteropHelper(_owner).Handle);   // иначе меню не закроется щелчком снаружи

        var m = new ContextMenu { Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint };
        m.Items.Add(Item(L.T("Открыть программу"), "", () => ShowMain()));
        m.Items.Add(Item(L.T("Настройки"), "", () => { ShowMain(); _main?.OpenSettings(); }));
        var last = LastUndoable();
        var undo = Item(L.T("Отменить последнее действие"), "", UndoLast);
        undo.IsEnabled = last != null;
        m.Items.Add(undo);
        m.Items.Add(new Separator());
        m.Items.Add(Item(L.T("Выход"), "", () => _app.Shutdown()));
        m.Closed += (_, _) => _owner?.Hide();
        m.IsOpen = true;
    }

    static MenuItem Item(string text, string glyph, Action a)
    {
        var mi = new MenuItem { Header = text, Tag = glyph };
        mi.Click += (_, _) => a();
        return mi;
    }

    static JournalEntry? LastUndoable() =>
        AppServices.Instance.Journal.Recent(20).Where(e => !e.Undone).OrderByDescending(e => e.UtcTime).FirstOrDefault();

    void UndoLast()
    {
        var e = LastUndoable();
        if (e == null) return;
        try { AppServices.Instance.Files.Undo(e.Id); _main?.Reload(); }
        catch (OperationException ex) { Dlg.Show(null, ErrorText.Of(ex), "Folder Popup"); }
    }

    public void Dispose()
    {
        foreach (var w in _popups.Values.ToList()) w.Close();
        _tray.Dispose();
        _owner?.Close();
    }
}
