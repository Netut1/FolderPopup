using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using FolderPopup.Domain;
using FolderPopup.Infrastructure.Windows;
using Microsoft.Win32;

namespace FolderPopup.Presentation;

/// <summary>Окно попапа: рисует сетку и принимает действия мыши. Данные и операции живут в PopupSession и сервисах ядра.</summary>
public partial class PopupWindow : Window
{
    const int Cols = PopupSession.Cols, Rows = PopupSession.Rows, PageSize = PopupSession.PageSize;

    readonly AppServices _s = AppServices.Instance;
    readonly PopupSession _session;
    readonly int? _cursorX, _cursorY;
    readonly Dictionary<string, System.Windows.Controls.Image> _imgById = new();
    int _page;
    readonly List<CellBorder> _cells = new();                 // ячейки текущей страницы
    readonly System.Collections.Concurrent.ConcurrentDictionary<string, System.Windows.Media.Imaging.BitmapSource> _iconCache = new();
    bool _kbdMode;                                              // последний ввод был с клавиатуры: показываем рамку фокуса
    volatile int _loadId;                    // отменяет устаревшую загрузку иконок
    bool _busy, _closed, _pinned, _openMenuAction;

    // перетаскивание
    const string DragFormat = "FolderPopup.Entry";
    Entry? _pressed, _dragEntry;
    Point _dragStart;
    Action? _afterDrag;                      // что сделать, когда перетаскивание закончится
    Border? _hintCell;
    DispatcherTimer? _flipTimer;
    int _flipDir;
    enum DropMode { None, Before, After, Into }

    readonly bool _light = Theme.IsLight;
    readonly Color _fgColor;
    readonly Brush _fg;

    List<Entry> Entries => _session.Entries;
    string? CurrentFolder => _session.Folder;
    public string PopupId => _session.PopupId;

    public PopupWindow(PopupSession session, int? cursorX = null, int? cursorY = null)
    {
        InitializeComponent();
        _session = session;
        ApplyBackground();
        _cursorX = cursorX; _cursorY = cursorY;
        Left = Top = -10000;                 // пока не посчитали позицию, окно за экраном
        Cells.Columns = Cols; Cells.Rows = Rows;

        _fgColor = Theme.TextColorValue;   // цвет текста из выбранной темы
        _fg = new SolidColorBrush(_fgColor);
        FolderTitle.Foreground = BackBtn.Foreground = OpenBtn.Foreground = PinBtn.Foreground = _fg;
        BackBtn.ToolTip = L.T("ui.back");
        OpenBtn.ToolTip = L.T("ui.open_in_explorer");
        PinBtn.ToolTip = L.T("ui.keep_this_window_open_to_drag_files_in_from_the_desktop");

        // Правая кнопка по ↗ открывает выбор между Vault и данными попапа.
        // Правая кнопка по ↗ открывает выбор между Vault и данными попапа.
        var openMenu = new ContextMenu();
        var vaultItem = new MenuItem
        {
            Header = L.T("ui.open_popup_folder"),
            Tag = "\uE838"
        };
        vaultItem.Click += (_, _) =>
        {
            _openMenuAction = true;
            OpenSelectedFolder(_s.Vault.FolderFor(_session.Popup.Name));
        };

        var dataItem = new MenuItem
        {
            Header = L.T("ui.open_popup_data_folder"),
            Tag = "\uE838"
        };
        dataItem.Click += (_, _) =>
        {
            _openMenuAction = true;
            OpenSelectedFolder(Path.Combine(Config.PopupsDir, _session.PopupId));
        };

        openMenu.Items.Add(vaultItem);
        openMenu.Items.Add(dataItem);

        openMenu.Opened += (_, _) => _busy = true;
        openMenu.Closed += (_, _) =>
        {
            if (_openMenuAction)
            {
                _openMenuAction = false;
                _busy = false;
                return;
            }

            _busy = false;
            Dispatcher.InvokeAsync(() =>
            {
                if (!_closed && !_busy && !_pinned && !IsActive)
                    CloseSafe();
            });
        };

        OpenBtn.ContextMenu = openMenu;

        AutomationProperties.SetName(BackBtn, L.Raw("accessibility.popup.back"));
        AutomationProperties.SetName(OpenBtn, L.Raw("accessibility.popup.open_explorer"));
        AutomationProperties.SetName(PinBtn, L.Raw("accessibility.popup.pin"));
        PreviewKeyDown += (_, _) => _kbdMode = true;
        PreviewMouseDown += (_, _) => _kbdMode = false;

        Deactivated += (_, _) => { if (!_busy && !_pinned) CloseSafe(); };
        Closing += (_, _) => _closed = true;   // после начала закрытия повторный Close() вызывает исключение
        Closed += (_, _) => { _closed = true; _loadId++; };
        SourceInitialized += OnSourceInit;
        Loaded += OnLoaded;

        ShowLocation(null);
    }

    void CloseSafe()
    {
        if (_closed) return;
        _closed = true;
        try { Close(); }
        catch (InvalidOperationException) { }   // окно уже закрывается: ничего делать не нужно
    }

    /// <summary>Файлы, перетащенные на ярлык попапа на рабочем столе.</summary>
    public void AddDroppedFromShortcut(IEnumerable<string> files) => ExternalDrop(files.ToArray(), null);

    // ---------- окно ----------

    void OnSourceInit(object? s, EventArgs e)
    {
        var h = new WindowInteropHelper(this).Handle;
        var st = StyleManager.Current;
        int build = Environment.OSVersion.Version.Build;
        var c1 = Theme.ParseColor(Theme.Current.Color1, Colors.Black);
        if (build >= 22621 && st.PopupBackdrop == "acrylic")   // Windows 11 22H2+: акрил
        {
            HwndSource.FromHwnd(h).CompositionTarget.BackgroundColor = Colors.Transparent;
            var m = new NativeApp.MARGINS { L = -1, R = -1, T = -1, B = -1 };
            NativeApp.DwmExtendFrameIntoClientArea(h, ref m);
            int v = _light ? 0 : 1; NativeApp.DwmSetWindowAttribute(h, 20, ref v, 4);   // тема окна
            v = 3; NativeApp.DwmSetWindowAttribute(h, 38, ref v, 4);   // акрил
            v = st.PopupCorner; NativeApp.DwmSetWindowAttribute(h, 33, ref v, 4);   // углы окна по стилю
            // заливка цветом темы поверх акрила (у стиля «Наш» её нет)
            if (st.PopupTint > 0) Background = new SolidColorBrush(Color.FromArgb(st.PopupTint, c1.R, c1.G, c1.B));
        }
        else   // плотная заливка: запасной вариант для Windows 10 и стиль без акрила
        {
            if (st.Id == "ours")
                Background = new SolidColorBrush(_light ? Color.FromArgb(245, 245, 245, 250)
                                                        : Color.FromArgb(245, 32, 32, 38));
            else if (st.PopupBackdrop == "acrylic")
            {
                // без системного акрила (Windows 10) прозрачность недоступна: сплошной цвет темы, у стеклянных стилей чуть светлее или темнее
                var to = _light ? Colors.White : Colors.Black;
                double k = st.PopupOverlay is "sheen" or "gloss" ? 0.10 : 0.04;
                Background = new SolidColorBrush(Color.FromRgb((byte)(c1.R + (to.R - c1.R) * k), (byte)(c1.G + (to.G - c1.G) * k), (byte)(c1.B + (to.B - c1.B) * k)));
            }
            else
                Background = new SolidColorBrush(Color.FromArgb(st.PopupTint > 0 ? st.PopupTint : (byte)245, c1.R, c1.G, c1.B));
            if (build >= 22000)
            {
                int v = _light ? 0 : 1; NativeApp.DwmSetWindowAttribute(h, 20, ref v, 4);
                v = st.PopupCorner; NativeApp.DwmSetWindowAttribute(h, 33, ref v, 4);   // углы окна по стилю
            }
        }
    }

    // Позиция считается в физических пикселях по монитору под курсором: так окно не «уезжает» на втором мониторе
    // и при разном масштабе экранов
    void OnLoaded(object? s, RoutedEventArgs e)
    {
        int cx, cy;
        if (_cursorX.HasValue && _cursorY.HasValue) { cx = _cursorX.Value; cy = _cursorY.Value; }
        else if (!MonitorHelper.TryGetCursor(out cx, out cy)) { cx = cy = 0; }

        var area = MonitorHelper.FromPoint(cx, cy);
        if (area is MonitorArea a)
        {
            int w = (int)Math.Round(ActualWidth * a.Scale), h = (int)Math.Round(ActualHeight * a.Scale);
            int x = Math.Clamp(cx - w / 2, a.Left, Math.Max(a.Left, a.Right - w));
            int y = Math.Clamp(cy - h / 2, a.Top, Math.Max(a.Top, a.Bottom - h));
            NativeApp.SetWindowPos(new WindowInteropHelper(this).Handle, NativeApp.HWND_TOPMOST, x, y, 0, 0,
                                   NativeApp.SWP_NOSIZE | NativeApp.SWP_NOACTIVATE);
        }
        Activate();
        NativeApp.SetForegroundWindow(new WindowInteropHelper(this).Handle);

        PrefetchIcons();
        EnsureIcons();
        RefreshShortcutIcon();
        PlayAppear();
    }

    // ---------- фон и анимации по стилю ----------

    Grid? _host;

    // Картинка на фон попапа (своя или общая) кладётся под содержимое, поверх неё полупрозрачная вуаль для читаемости текста
    void ApplyBackground()
    {
        var content = Content as UIElement;
        if (content == null) return;
        Content = null;
        _host = new Grid();
        var path = Backgrounds.ForPopup(_session.PopupId);
        if (path != "")
        {
            try
            {
                var ib = new ImageBrush(Backgrounds.Load(path, 700)) { Stretch = Stretch.UniformToFill };
                _host.Children.Add(new Border { Background = ib });
                _host.Children.Add(new Border
                {
                    Background = new SolidColorBrush(_light ? Color.FromArgb(0x88, 255, 255, 255) : Color.FromArgb(0x88, 0, 0, 0))
                });
            }
            catch (Exception ex) when (ex is IOException or NotSupportedException or InvalidOperationException or UnauthorizedAccessException)
            { App.LogError(ex); }   // битая картинка не должна мешать открыть попап
        }
        foreach (var layer in PopupSurface.Layers(StyleManager.Current, _light)) _host.Children.Add(layer);   // поверхность по стилю
        _host.Children.Add(content);
        Content = _host;
    }

    // Появление окна: у стилей с анимацией содержимое плавно выезжает и проявляется
    void PlayAppear()
    {
        var st = StyleManager.Current;
        if (st.PopupAnimMs <= 0 || _host == null) return;
        var d = TimeSpan.FromMilliseconds(st.PopupAnimMs);
        var tr = new TranslateTransform(0, 10);
        _host.RenderTransform = tr;
        _host.Opacity = 0;
        var ease = st.Easing;
        _host.BeginAnimation(OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(0, 1, d) { EasingFunction = ease });
        tr.BeginAnimation(TranslateTransform.YProperty, new System.Windows.Media.Animation.DoubleAnimation(10, 0, d) { EasingFunction = ease });
    }

    // ---------- что показываем ----------

    void ShowLocation(string? folder)
    {
        _session.Show(folder);
        SyncHeader();
        ShowPage(0, force: true);
    }

    void SyncHeader()
    {
        FolderTitle.Text = _session.Title + (_session.Truncated ? "  (" + L.F("ui.first_arg0", PopupSession.MaxFolderEntries) + ")" : "");
        AutomationProperties.SetName(Cells, L.RawF("accessibility.popup.items", FolderTitle.Text));
        BackBtn.Visibility = _session.CanGoBack ? Visibility.Visible : Visibility.Collapsed;
    }

    void Enter(string folder) { _session.Enter(folder); SyncHeader(); ShowPage(0, force: true); }
    void GoBack() { if (_session.GoBack()) { SyncHeader(); ShowPage(0, force: true); } }

    void ShowPage(int page, bool force = false)
    {
        int pages = Math.Max(1, (Entries.Count + PageSize - 1) / PageSize);
        int p = Math.Clamp(page, 0, pages - 1);
        if (p == _page && !force) return;
        bool animate = _cells.Count > 0 && StyleManager.Current.PageAnimMs > 0;
        _page = p;
        if (animate)
            Cells.BeginAnimation(OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(0.2, 1,
                TimeSpan.FromMilliseconds(StyleManager.Current.PageAnimMs))
            { EasingFunction = StyleManager.Current.Easing });

        Cells.Children.Clear();
        _cells.Clear();
        _imgById.Clear();
        var live = new List<(string path, System.Windows.Controls.Image img)>();
        foreach (var en in Entries.Skip(_page * PageSize).Take(PageSize))
        {
            var img = new System.Windows.Controls.Image { Width = 48, Height = 48, Margin = new Thickness(0, 0, 0, 6) };
            if (en.Item != null)
            {
                // наша собственная иконка (из кэша); пока её нет, плитка с буквой, а не пустое место
                img.Source = CachedIcon(en.Item.Id) ?? IconComposer.Letter(en.Name, 96);
                _imgById[en.Item.Id] = img;
            }
            else live.Add((en.FullPath, img));                         // содержимое реальной папки: иконки у Windows
            var cellUi = MakeCell(en, img);
            _cells.Add(cellUi);
            Cells.Children.Add(cellUi);
        }

        Dots.Children.Clear();
        AutomationProperties.SetName(Dots, L.RawF("accessibility.popup.page", _page + 1, pages));
        if (pages > 1)
            for (int i = 0; i < pages; i++)
                Dots.Children.Add(new System.Windows.Shapes.Ellipse
                {
                    Width = 7,
                    Height = 7,
                    Margin = new Thickness(3, 0, 3, 0),
                    Fill = new SolidColorBrush(Color.FromArgb(i == _page ? (byte)255 : (byte)90,
                                                              _fgColor.R, _fgColor.G, _fgColor.B))
                });

        if (live.Count > 0) LoadIcons(live);
    }

    // Иконки реальных папок грузятся в фоне; не получившиеся пробуем ещё раз через 0,7 с
    void LoadIcons(List<(string path, System.Windows.Controls.Image img)> jobs)
    {
        int id = ++_loadId;
        Sta.Run(() =>
        {
            var failed = new List<(string path, System.Windows.Controls.Image img)>();
            foreach (var j in jobs)
            {
                if (id != _loadId) return;
                var bmp = IconService.ShellIcon(j.path, 64);
                if (bmp == null) failed.Add(j); else SetIcon(j.img, bmp, id);
            }
            if (failed.Count == 0) return;

            System.Threading.Thread.Sleep(700);
            foreach (var j in failed)
            {
                if (id != _loadId) return;
                SetIcon(j.img, IconService.ShellIconOrAssociated(j.path, 64), id);
            }
        });
    }

    void SetIcon(System.Windows.Controls.Image img, System.Windows.Media.Imaging.BitmapSource? bmp, int id) =>
        Dispatcher.InvokeAsync(() => { if (id == _loadId) img.Source = bmp; });

    CellBorder MakeCell(Entry en, System.Windows.Controls.Image img)
    {
        bool missing = _session.IsMissing(en);
        var panel = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        panel.Children.Add(img);
        panel.Children.Add(new TextBlock
        {
            Text = en.Name,
            Foreground = _fg,
            FontSize = 12,
            MaxHeight = 32,
            TextAlignment = TextAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(4, 0, 4, 0)
        });
        var hover = new SolidColorBrush(_light ? Color.FromArgb(40, 0, 0, 0) : Color.FromArgb(40, 255, 255, 255));
        var ring = new SolidColorBrush(Color.FromArgb(200, _fgColor.R, _fgColor.G, _fgColor.B));
        var cell = new CellBorder
        {
            Width = StyleManager.Current.CellW,
            Height = StyleManager.Current.CellH,
            CornerRadius = new CornerRadius(StyleManager.Current.RCell),
            BorderThickness = new Thickness(2),
            BorderBrush = Brushes.Transparent,
            Focusable = true,
            FocusVisualStyle = null,
            Activate = () => OnClick(en),
            Background = Brushes.Transparent,
            Child = panel,
            Cursor = Cursors.Hand,
            Opacity = missing ? 0.45 : 1,
            ToolTip = missing ? L.T("ui.error.not_found") : null,
            ContextMenu = BuildMenu(en),
            AllowDrop = true
        };
        AutomationProperties.SetName(cell, en.Name);
        if (missing) AutomationProperties.SetHelpText(cell, L.Raw("accessibility.item.missing"));
        cell.GotKeyboardFocus += (_, _) => { if (_kbdMode) cell.BorderBrush = ring; };
        cell.LostKeyboardFocus += (_, _) => cell.BorderBrush = Brushes.Transparent;
        cell.MouseEnter += (_, _) => { if (_hintCell != cell) cell.Background = hover; };
        cell.MouseLeave += (_, _) => { if (_hintCell != cell) cell.Background = Brushes.Transparent; };

        // Клик открывает элемент; если мышь сдвинули с нажатой кнопкой, начинается перетаскивание
        cell.MouseLeftButtonDown += (_, e) => { _pressed = en; _dragStart = e.GetPosition(this); };
        cell.MouseMove += (_, e) =>
        {
            if (_pressed != en || e.LeftButton != MouseButtonState.Pressed) return;
            var pos = e.GetPosition(this);
            if (Math.Abs(pos.X - _dragStart.X) < SystemParameters.MinimumHorizontalDragDistance &&
                Math.Abs(pos.Y - _dragStart.Y) < SystemParameters.MinimumVerticalDragDistance) return;
            _pressed = null;
            StartDrag(cell, en);
        };
        cell.MouseLeftButtonUp += (_, _) => { if (_pressed == en) { _pressed = null; OnClick(en); } };
        cell.DragOver += (_, e) => Cell_DragOver(cell, en, e);
        cell.DragLeave += (_, _) => { if (_hintCell == cell) ClearHint(); };
        cell.Drop += (_, e) => Cell_Drop(cell, en, e);
        return cell;
    }

    // ---------- действия ----------

    void OnClick(Entry en, bool confirmed = false)
    {
        switch (_session.Open(en, confirmed, out var msg))
        {
            case OpenOutcome.Navigated: SyncHeader(); ShowPage(0, force: true); break;
            case OpenOutcome.Done: CloseSafe(); break;
            case OpenOutcome.Missing: if (en.Item != null) HandleMissing(en.Item); break;
            case OpenOutcome.NeedsConfirmation: ConfirmTampered(en); break;
            default: Info(L.F("ui.could_not_open_arg0_arg1", en.Name, msg)); break;
        }
    }

    // Файл данных попапа изменили вне программы: запускаем программу и ярлыки только с подтверждением
    void ConfirmTampered(Entry en)
    {
        _busy = true;
        try
        {
            var r = Dlg.Show(this,
                L.F("ui.this_popup_s_data_file_was_changed_outside_the_program_make_sure_you", en.Name) + "\n\n" + L.T("ui.run_it"),
                "Folder Popup", MessageBoxButton.YesNo, MessageBoxImage.Warning);
            if (r == MessageBoxResult.Yes) { _session.Trust(); OnClick(en, confirmed: true); }
        }
        finally { _busy = false; if (!_closed) Activate(); }
    }

    void Reveal(string? path)
    {
        if (path != null && (File.Exists(path) || Directory.Exists(path)))
        {
            try { WindowsProcessLauncher.Reveal(path); } catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException) { }
            CloseSafe();
        }
        else Info(L.T("ui.error.not_found.prefix") + "\n" + path);
    }

    // Показывает ошибку, если операция не удалась, и перерисовывает текущее место
    bool Done(OpResult r)
    {
        RefreshView();
        if (!r.Ok) { Info(r.Message); return false; }
        RefreshShortcutIcon();
        return true;
    }

    void RemoveItem(PopupItem it) => Done(_session.RemoveItem(it.Id));

    // Перерисовывает текущее место, оставаясь на той же странице
    void RefreshView()
    {
        if (!_session.Reload()) { CloseSafe(); return; }   // попап удалили в другом окне
        int pg = _page;
        SyncHeader();
        ShowPage(pg, force: true);
    }

    // Элемент не найден: приложение предлагаем убрать, остальное можно перенести или убрать
    void HandleMissing(PopupItem it)
    {
        _busy = true;
        try
        {
            if (it.Kind is ItemKind.App or ItemKind.StartApp)
            {
                var r = Dlg.Show(this, L.F("ui.app_arg0_was_not_found_remove_it_from_the_popup", it.Name),
                    "Folder Popup", MessageBoxButton.YesNo, MessageBoxImage.Warning);
                if (r == MessageBoxResult.Yes) RemoveItem(it);
            }
            else
            {
                var r = Dlg.Show(this,
                    L.F("ui.arg0_was_not_found_it_may_have_been_moved_yes_choose_a_new_location", it.Name),
                    "Folder Popup", MessageBoxButton.YesNoCancel, MessageBoxImage.Warning);
                if (r == MessageBoxResult.Yes) Relocate(it);
                else if (r == MessageBoxResult.No) RemoveItem(it);
            }
        }
        finally { _busy = false; if (!_closed) Activate(); }
    }

    void Relocate(PopupItem it)
    {
        string? path = null;
        if (it.Kind == ItemKind.Folder)
        {
            var d = new OpenFolderDialog { Title = L.F("ui.new_location_of_arg0", it.Name) };
            if (d.ShowDialog(this) == true) path = d.FolderName;
        }
        else
        {
            var d = new OpenFileDialog { Title = L.F("ui.new_location_of_arg0", it.Name) };
            if (d.ShowDialog(this) == true) path = d.FileName;
        }
        if (path == null) return;
        Done(_session.Relocate(it, path));
        EnsureIcons();
    }

    void Info(string text)
    {
        _busy = true;
        try { Dlg.Show(this, text, "Folder Popup"); }
        finally { _busy = false; if (!_closed) Activate(); }
    }

    void Back_Click(object sender, RoutedEventArgs e) => GoBack();

    // Кнопка «закрепить»: окно не закрывается при потере фокуса, и в него можно перетащить файлы с рабочего стола
    void Pin_Click(object sender, RoutedEventArgs e)
    {
        _pinned = !_pinned;
        PinBtn.Opacity = _pinned ? 1 : 0.45;
    }

    // Правая кнопка по ↗ показывает меню выбора только в корне попапа.
    void OpenBtn_ContextMenuOpening(object sender, ContextMenuEventArgs e)
    {
        if (CurrentFolder != null) e.Handled = true;
    }

    // Левая кнопка открывает текущую папку, а в корне — Vault (с прежним fallback на данные попапа).
    void Open_Click(object sender, RoutedEventArgs e)
    {
        var path = CurrentFolder ?? _s.Vault.FolderFor(_session.Popup.Name);
        if (!Directory.Exists(path)) path = Path.Combine(Config.PopupsDir, _session.PopupId);
        OpenFolderPath(path);
    }

    void OpenSelectedFolder(string path)
    {
        if (!Directory.Exists(path))
        {
            Info(L.T("ui.error.not_found.prefix") + "\n" + path);
            return;
        }

        OpenFolderPath(path);
    }

    void OpenFolderPath(string path)
    {
        try
        {
            WindowsProcessLauncher.OpenPath(path);
            CloseSafe();
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            Info(L.T("ui.error.open_folder.prefix") + "\n" + ErrorText.Of(ex));
        }
    }

    // ---------- иконки в фоне ----------

    // Иконки элементов читаются с диска один раз и кэшируются; при открытии кэш заполняется в фоне,
    // чтобы перелистывание страниц не читало файлы в потоке интерфейса
    System.Windows.Media.Imaging.BitmapSource? CachedIcon(string itemId)
    {
        if (_iconCache.TryGetValue(itemId, out var hit)) return hit;
        var bmp = IconService.LoadPng(IconService.IconPath(_session.PopupId, itemId));
        if (bmp != null) _iconCache[itemId] = bmp;
        return bmp;
    }

    void PrefetchIcons()
    {
        var ids = _session.Popup.Items.Select(i => i.Id).Where(id => !_iconCache.ContainsKey(id)).ToList();
        if (ids.Count == 0) return;
        var popupId = _session.PopupId;
        System.Threading.Tasks.Task.Run(() =>
        {
            foreach (var id in ids)
            {
                if (_closed) return;
                var bmp = IconService.LoadPng(IconService.IconPath(popupId, id));   // замороженное изображение можно передавать между потоками
                if (bmp != null) _iconCache[id] = bmp;
            }
        });
    }

    // Для элементов без иконки повторяем попытки (до 8 секунд, пока попап открыт)
    void EnsureIcons() =>
        _session.EnsureIcons(it => Dispatcher.InvokeAsync(() =>
        {
            if (!_closed) IconChanged(it.Id);
        }), () => _closed);

    void IconChanged(string itemId)
    {
        _iconCache.TryRemove(itemId, out _);   // иконка только что создана или обновлена
        if (_imgById.TryGetValue(itemId, out var img)) img.Source = CachedIcon(itemId);
        RefreshShortcutIcon();
    }

    // Иконка ярлыка на рабочем столе пересобирается, если состав попапа или иконки изменились
    void RefreshShortcutIcon() => _s.RefreshShortcutAsync(_session.Popup);

    // ---------- клавиши и колесо ----------

    int FocusedIndex() => Keyboard.FocusedElement is CellBorder c ? _cells.IndexOf(c) : -1;

    void FocusCell(int index)
    {
        if (_cells.Count == 0) return;
        _kbdMode = true;
        var c = _cells[Math.Clamp(index, 0, _cells.Count - 1)];
        c.Focus();
        Keyboard.Focus(c);
    }

    // На другую страницу и фокус на ячейку (last: на последнюю)
    void FlipTo(int page, bool last = false)
    {
        int before = _page;
        ShowPage(page);
        if (_page != before || _cells.Count > 0) FocusCell(last ? _cells.Count - 1 : 0);
    }

    void Window_KeyDown(object sender, KeyEventArgs e)
    {
        int pages = Math.Max(1, (Entries.Count + PageSize - 1) / PageSize);
        int i = FocusedIndex();
        bool alt = (Keyboard.Modifiers & ModifierKeys.Alt) != 0;
        bool shift = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
        e.Handled = true;

        if (e.Key == Key.Escape) { if (_session.CanGoBack) GoBack(); else CloseSafe(); }
        else if ((alt && e.Key == Key.Left) || e.Key == Key.Back) GoBack();
        else if (e.Key == Key.PageDown) FlipTo(_page + 1);
        else if (e.Key == Key.PageUp) FlipTo(_page - 1);
        else if (e.Key == Key.Home) FocusCell(0);
        else if (e.Key == Key.End) FocusCell(_cells.Count - 1);
        else if (e.Key == Key.Right)
        {
            if (i < 0) FocusCell(0);
            else if (i + 1 < _cells.Count) FocusCell(i + 1);
            else if (_page + 1 < pages) FlipTo(_page + 1);
        }
        else if (e.Key == Key.Left)
        {
            if (i < 0) FocusCell(0);
            else if (i > 0) FocusCell(i - 1);
            else if (_page > 0) FlipTo(_page - 1, last: true);
        }
        else if (e.Key == Key.Down)
        {
            if (i < 0) FocusCell(0);
            else if (i + Cols < _cells.Count) FocusCell(i + Cols);
        }
        else if (e.Key == Key.Up)
        {
            if (i < 0) FocusCell(0);
            else if (i - Cols >= 0) FocusCell(i - Cols);
        }
        else if ((e.Key == Key.Enter || e.Key == Key.Space) && i >= 0 && !(Keyboard.FocusedElement is Button))
            OnClick(Entries[_page * PageSize + i]);
        else if (e.Key == Key.F2 && i >= 0)
        {
            var en = Entries[_page * PageSize + i];
            if (en.Item != null) RenameItem(en.Item); else RenamePath(en);
        }
        else e.Handled = false;
    }

    void Window_MouseWheel(object sender, MouseWheelEventArgs e) =>
        ShowPage(_page + (e.Delta < 0 ? 1 : -1));
}