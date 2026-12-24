using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using FolderPopup.Application;

namespace FolderPopup.Presentation;

/// <summary>Главное окно: оформление, боковая панель, список попапов. Действия — в MainWindow.Actions.cs, дерево и меню — в MainWindow.Tree.cs.</summary>
public partial class MainWindow : Window
{
    List<PopupNode> _nodes = new();
    FileSystemWatcher? _watcher;
    readonly DispatcherTimer _reloadTimer = new() { Interval = TimeSpan.FromMilliseconds(400) };
    string? _sig;   // «отпечаток» данных на момент последнего чтения
    static AppServices S => AppServices.Instance;

    public MainWindow()
    {
        InitializeComponent();
        SourceInitialized += OnSourceInit;
        WindowBackdrop.Attach(this);
        EmptyHint.Text = L.T("ui.popup_list.empty") + "\n" + L.T("ui.click_create_popup_to_get_started");
        _sbTimer.Tick += (_, _) => { _sbTimer.Stop(); SetSidebar(_sbWant); };
        Tree.PreviewMouseLeftButtonDown += Tree_PreviewLeftDown;
        Tree.PreviewMouseLeftButtonUp += Tree_PreviewLeftUp;
        Tree.PreviewMouseRightButtonDown += Tree_PreviewRightDown;
        Tree.ContextMenuOpening += Tree_ContextMenuOpening;
        Reload();
        StartWatcher();
        Closed += (_, _) => { _reloadTimer.Stop(); _sbTimer.Stop(); _watcher?.Dispose(); };
        Loaded += async (_, _) =>
        {
            try { OfferImport(); await AutoCheckUpdatesAsync(); }
            catch (Exception ex) when (ex is not OutOfMemoryException) { App.LogError(ex); }   // проверка обновлений не должна ронять программу
        };
    }

    // ---------- оформление окна ----------

    void OnSourceInit(object? s, EventArgs e)
    {
        var h = new WindowInteropHelper(this).Handle;
        if (Environment.OSVersion.Version.Build >= 22000)
        {
            int v = Theme.IsLight ? 0 : 1; NativeApp.DwmSetWindowAttribute(h, 20, ref v, 4);   // тема окна
            v = 2;                         NativeApp.DwmSetWindowAttribute(h, 33, ref v, 4);   // скруглённые углы
        }
        HwndSource.FromHwnd(h)?.AddHook(WndProc);
    }

    // Системное меню окна (правая кнопка по шапке) заменяем меню в стиле программы
    IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        const int WM_NCRBUTTONUP = 0x0205, HTCAPTION = 2;
        if (msg == WM_NCRBUTTONUP && wParam.ToInt32() == HTCAPTION)
        {
            handled = true;
            ShowWindowMenu();
        }
        return IntPtr.Zero;
    }

    void ShowWindowMenu()
    {
        var m = new System.Windows.Controls.ContextMenu { Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint };
        var max = WindowState == WindowState.Maximized;
        m.Items.Add(MI(L.T(max ? "ui.restore_down" : "ui.maximize"), max ? "\uE923" : "\uE922", () => Max_Click(this, new RoutedEventArgs())));
        m.Items.Add(MI(L.T("ui.minimize"), "\uE921", () => WindowState = WindowState.Minimized));
        m.Items.Add(new System.Windows.Controls.Separator());
        m.Items.Add(MI(L.T("ui.close"), "\uE8BB", Close));
        m.IsOpen = true;
    }

    void Window_StateChanged(object? sender, EventArgs e)
    {
        bool max = WindowState == WindowState.Maximized;
        Root.Margin = max ? SystemParameters.WindowResizeBorderThickness : new Thickness(0);
        MaxBtn.Content = max ? "\uE923" : "\uE922";
        MaxBtn.ToolTip = L.T(max ? "ui.restore_down" : "ui.maximize");
    }

    void Max_Click(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    void Min_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    void Close_Click(object sender, RoutedEventArgs e) => Close();

    // ---------- боковая панель ----------

    const double SbOpenW = 232, SbClosedW = 75;
    bool _sbOpen, _sbWant;
    readonly DispatcherTimer _sbTimer = new();

    void SetSidebar(bool open)
    {
        _sbTimer.Stop();
        _sbWant = open;
        if (_sbOpen == open) return;
        _sbOpen = open;
        Sidebar.BeginAnimation(WidthProperty, new DoubleAnimation(open ? SbOpenW : SbClosedW, TimeSpan.FromMilliseconds(StyleManager.Current.AnimMs))
        {
            EasingFunction = StyleManager.Current.Easing ?? new QuadraticEase { EasingMode = EasingMode.EaseOut }
        });
    }

    void Sidebar_MouseEnter(object sender, MouseEventArgs e) { _sbWant = true; _sbTimer.Interval = TimeSpan.FromMilliseconds(120); _sbTimer.Start(); }
    void Sidebar_MouseLeave(object sender, MouseEventArgs e) { _sbWant = false; _sbTimer.Interval = TimeSpan.FromMilliseconds(300); _sbTimer.Start(); }
    void Sidebar_Click(object sender, RoutedEventArgs e) => SetSidebar(!_sbOpen);
    void Content_PreviewMouseDown(object sender, MouseButtonEventArgs e) => SetSidebar(false);
    void Window_Deactivated(object? sender, EventArgs e) => SetSidebar(false);
    void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && _sbOpen) { SetSidebar(false); e.Handled = true; }
    }

    // ---------- настройки и язык ----------

    SettingsWindow? _settings;
    void Settings_Click(object sender, RoutedEventArgs e) { SetSidebar(false); OpenSettings(false); }

    public void OpenSettings(bool onTheme = false)
    {
        if (_settings != null) { _settings.Activate(); return; }
        var w = new SettingsWindow { Owner = this, StartOnTheme = onTheme };
        _settings = w;
        w.Closed += (_, _) =>
        {
            _settings = null;
            if (w.LanguageChanged) ReloadForLanguage(w.Reopen, w.OnTheme);
        };
        w.Show();
    }

    void ReloadForLanguage(bool reopenSettings, bool onTheme)
    {
        L.Reload();
        var w = new MainWindow
        {
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = Left, Top = Top, Width = Width, Height = Height, WindowState = WindowState
        };
        System.Windows.Application.Current.MainWindow = w;
        w.Show();
        if (reopenSettings) w.OpenSettings(onTheme);
        Close();
    }

    // ---------- загрузка списка ----------

    // Отпечаток данных: если он не изменился, перестраивать список не нужно
    static string Signature()
    {
        try
        {
            if (!Directory.Exists(Config.PopupsDir)) return "";
            var sb = new System.Text.StringBuilder();
            foreach (var d in Directory.EnumerateDirectories(Config.PopupsDir))
            {
                var fi = new FileInfo(Path.Combine(d, "popup.json"));
                sb.Append(d).Append(fi.Exists ? fi.LastWriteTimeUtc.Ticks + ":" + fi.Length : "-").Append('|');
            }
            return sb.ToString();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return ""; }
    }

    /// <summary>Перечитывает попапы с диска; раскрытые строки и выделение сохраняются.</summary>
    public void Reload(string? expandId = null, string? expandItemId = null)
    {
        _sig = Signature();
        var open = _nodes.Where(x => x.Expanded).Select(x => x.Id).ToHashSet();
        var openItems = _nodes.SelectMany(x => x.Items).Where(i => i.Expanded).Select(i => i.Id).ToHashSet();
        string? selPopup = null, selItem = null;
        switch (Tree.SelectedItem)
        {
            case PopupNode d: selPopup = d.Id; break;
            case ItemNode i: selItem = i.Id; break;
        }

        var report = S.Popups.LoadAll();
        _nodes = report.Popups.Select(p => new PopupNode(p)).ToList();
        foreach (var x in _nodes)
        {
            x.Expanded = open.Contains(x.Id) || x.Id == expandId;
            x.Selected = x.Id == selPopup;
            foreach (var i in x.Items)
            {
                i.Selected = i.Id == selItem;
                i.Expanded = openItems.Contains(i.Id) || i.Id == expandItemId;
            }
        }
        Tree.ItemsSource = null;
        Tree.ItemsSource = _nodes;
        EmptyHint.Visibility = _nodes.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        if (report.Problems.Count > 0 && !_problemsShown)
        {
            _problemsShown = true;   // о проблеме с данными говорим один раз за запуск
            Dispatcher.BeginInvoke(new Action(() => Info(L.T("ui.some_data_could_not_be_read") + "\n" + string.Join("\n", report.Problems))));
        }
    }
    static bool _problemsShown;

    // Попапы сохраняют данные в файлы (перетаскивание, переименование): следим за ними и обновляем список
    void StartWatcher()
    {
        _reloadTimer.Tick += (_, _) => { _reloadTimer.Stop(); if (_sig == null || Signature() != _sig) Reload(); };
        try
        {
            Directory.CreateDirectory(Config.PopupsDir);
            var w = new FileSystemWatcher(Config.PopupsDir)
            {
                IncludeSubdirectories = true,
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite
            };
            w.Changed += (_, e) => OnDataChanged(e.FullPath);
            w.Created += (_, e) => OnDataChanged(e.FullPath);
            w.Deleted += (_, e) => OnDataChanged(e.FullPath);
            w.Renamed += (_, e) => OnDataChanged(e.FullPath);
            w.Error += (_, _) => Dispatcher.BeginInvoke(new Action(() => { _sig = null; _reloadTimer.Stop(); _reloadTimer.Start(); }));
            w.EnableRaisingEvents = true;
            _watcher = w;
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException) { }
    }

    void OnDataChanged(string path)
    {
        var p = path.Replace('/', '\\');
        foreach (var skip in new[] { ".tmp", ".lock", ".bak", "\\icons", "\\links" })
            if (p.Contains(skip, StringComparison.OrdinalIgnoreCase)) return;   // иконки, копии ярлыков и временные файлы на список не влияют
        Dispatcher.BeginInvoke(new Action(() => { _reloadTimer.Stop(); _reloadTimer.Start(); }));
    }

    void Info(string text) => Dlg.Show(this, text, "Folder Popup");
}
