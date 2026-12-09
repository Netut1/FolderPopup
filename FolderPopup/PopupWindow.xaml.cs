using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
namespace FolderPopup;

public partial class PopupWindow : Window
{
    const int Cols = 4, Rows = 4, PageSize = Cols * Rows;

    [DllImport("user32.dll")] static extern bool GetCursorPos(out POINT p);
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int v, int size);
    [DllImport("dwmapi.dll")] static extern int DwmExtendFrameIntoClientArea(IntPtr h, ref MARGINS m);
    [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] struct MARGINS { public int L, R, T, B; }

    // Ячейка: либо элемент попапа (наши данные), либо содержимое реальной папки
    sealed class Entry
    {
        public string Name = "";
        public PopupItem? Item;
        public string FullPath = "";
        public bool IsDir;
    }

    readonly PopupDef _popup;
    readonly Stack<string?> _back = new();   // для кнопки «Назад»: null = корень попапа
    string? _folder;                         // null = корень попапа, иначе реальная папка
    List<Entry> _entries = new();
    readonly Dictionary<string, Image> _imgById = new();
    int _page;
    volatile int _loadId;                    // отменяет устаревшую загрузку иконок
    bool _busy, _closed, _pinned;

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

    public PopupWindow(PopupDef popup)
    {
        InitializeComponent();
        _popup = popup;
        Left = Top = -10000;                 // пока не посчитали позицию, окно за экраном
        Cells.Columns = Cols; Cells.Rows = Rows;

        _fgColor = Theme.TextColorValue;   // цвет текста из выбранной темы
        _fg = new SolidColorBrush(_fgColor);
        FolderTitle.Foreground = BackBtn.Foreground = OpenBtn.Foreground = PinBtn.Foreground = _fg;
        BackBtn.ToolTip = L.T("Назад");
        OpenBtn.ToolTip = L.T("Открыть в Проводнике");
        PinBtn.ToolTip = L.T("Не закрывать окно (чтобы перетаскивать файлы с рабочего стола)");

        Deactivated += (_, _) => { if (!_busy && !_pinned) CloseSafe(); };
        Closed += (_, _) => _closed = true;
        SourceInitialized += OnSourceInit;
        Loaded += OnLoaded;

        ShowLocation(null);
    }

    void CloseSafe() { if (!_closed) Close(); }

    // ---------- окно ----------

    void OnSourceInit(object? s, EventArgs e)
    {
        var h = new WindowInteropHelper(this).Handle;
        if (Environment.OSVersion.Version.Build >= 22621)   // Windows 11 22H2+: акрил
        {
            HwndSource.FromHwnd(h).CompositionTarget.BackgroundColor = Colors.Transparent;
            var m = new MARGINS { L = -1, R = -1, T = -1, B = -1 };
            DwmExtendFrameIntoClientArea(h, ref m);
            int v = _light ? 0 : 1; DwmSetWindowAttribute(h, 20, ref v, 4);   // тема окна
            v = 3;                  DwmSetWindowAttribute(h, 38, ref v, 4);   // акрил
            v = 2;                  DwmSetWindowAttribute(h, 33, ref v, 4);   // скруглённые углы
        }
        else   // запасной вариант для Windows 10: полупрозрачный фон
        {
            Background = new SolidColorBrush(_light ? Color.FromArgb(245, 245, 245, 250)
                                                    : Color.FromArgb(245, 32, 32, 38));
        }
    }

    void OnLoaded(object? s, RoutedEventArgs e)
    {
        GetCursorPos(out var p);
        var dpi = VisualTreeHelper.GetDpi(this);
        double x = p.X / dpi.DpiScaleX, y = p.Y / dpi.DpiScaleY;
        var wa = SystemParameters.WorkArea;
        Left = Math.Clamp(x - ActualWidth / 2, wa.Left, wa.Right - ActualWidth);
        Top = Math.Clamp(y - ActualHeight / 2, wa.Top, wa.Bottom - ActualHeight);
        Activate();

        EnsureIcons();
        RefreshShortcutIcon();
    }

    // ---------- что показываем ----------

    void ShowLocation(string? folder)
    {
        _folder = folder;
        if (folder == null)
        {
            FolderTitle.Text = _popup.Name;
            _entries = _popup.Items.Select(i => new Entry { Name = i.Name, Item = i, IsDir = i.Kind == "folder" }).ToList();
        }
        else
        {
            var n = Path.GetFileName(folder.TrimEnd('\\'));
            FolderTitle.Text = n.Length > 0 ? n : folder;
            _entries = IconBuilder.GetItems(folder).Select(p => new Entry
            {
                Name = Directory.Exists(p) ? Path.GetFileName(p) : Path.GetFileNameWithoutExtension(p),
                FullPath = p,
                IsDir = Directory.Exists(p)
            }).ToList();
        }
        BackBtn.Visibility = _back.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        ShowPage(0, force: true);
    }

    void GoBack() { if (_back.Count > 0) ShowLocation(_back.Pop()); }

    void ShowPage(int page, bool force = false)
    {
        int pages = Math.Max(1, (_entries.Count + PageSize - 1) / PageSize);
        int p = Math.Clamp(page, 0, pages - 1);
        if (p == _page && !force) return;
        _page = p;

        Cells.Children.Clear();
        _imgById.Clear();
        var live = new List<(string path, Image img)>();
        foreach (var en in _entries.Skip(_page * PageSize).Take(PageSize))
        {
            var img = new Image { Width = 48, Height = 48, Margin = new Thickness(0, 0, 0, 6) };
            if (en.Item != null)
            {
                img.Source = IconBuilder.LoadPng(en.Item.IconPath);   // наша собственная иконка
                _imgById[en.Item.Id] = img;
            }
            else live.Add((en.FullPath, img));                         // содержимое реальной папки: иконки у Windows
            Cells.Children.Add(MakeCell(en, img));
        }

        Dots.Children.Clear();
        if (pages > 1)
            for (int i = 0; i < pages; i++)
                Dots.Children.Add(new System.Windows.Shapes.Ellipse
                {
                    Width = 7, Height = 7, Margin = new Thickness(3, 0, 3, 0),
                    Fill = new SolidColorBrush(Color.FromArgb(i == _page ? (byte)255 : (byte)90,
                                                              _fgColor.R, _fgColor.G, _fgColor.B))
                });

        if (live.Count > 0) LoadIcons(live);
    }

    // Иконки реальных папок грузятся в фоне; не получившиеся пробуем ещё раз через 0,7 с
    void LoadIcons(List<(string path, Image img)> jobs)
    {
        int id = ++_loadId;
        var t = new Thread(() =>
        {
            var failed = new List<(string path, Image img)>();
            foreach (var j in jobs)
            {
                if (id != _loadId) return;
                var bmp = IconBuilder.GetShellIcon(j.path, 64);
                if (bmp == null) failed.Add(j); else SetIcon(j.img, bmp, id);
            }
            if (failed.Count == 0) return;

            Thread.Sleep(700);
            foreach (var j in failed)
            {
                if (id != _loadId) return;
                SetIcon(j.img, IconBuilder.GetIcon(j.path, 64), id);
            }
        });
        t.SetApartmentState(ApartmentState.STA);
        t.IsBackground = true;
        t.Start();
    }

    void SetIcon(Image img, System.Windows.Media.Imaging.BitmapSource? bmp, int id) =>
        Dispatcher.InvokeAsync(() => { if (id == _loadId) img.Source = bmp; });

    UIElement MakeCell(Entry en, Image img)
    {
        bool missing = en.Item != null && !en.Item.Exists();
        var panel = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        panel.Children.Add(img);
        panel.Children.Add(new TextBlock
        {
            Text = en.Name, Foreground = _fg, FontSize = 12, MaxHeight = 32,
            TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(4, 0, 4, 0)
        });
        var hover = new SolidColorBrush(_light ? Color.FromArgb(40, 0, 0, 0) : Color.FromArgb(40, 255, 255, 255));
        var cell = new Border
        {
            Width = 92, Height = 100, CornerRadius = new CornerRadius(12),
            Background = Brushes.Transparent, Child = panel, Cursor = Cursors.Hand,
            Opacity = missing ? 0.45 : 1,
            ToolTip = missing ? L.T("Не найдено") : null,
            ContextMenu = BuildMenu(en),
            AllowDrop = true
        };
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

    void OnClick(Entry en)
    {
        var it = en.Item;
        if (it != null)
        {
            if (!it.Exists() || (it.Kind == "startapp" && !StartApps.Exists(it.Target))) { HandleMissing(it); return; }
            if (it.Kind == "folder") { _back.Push(_folder); ShowLocation(it.Target); return; }   // попап в попапе
            try { Store.Launch(it); CloseSafe(); }
            catch (Exception ex) { Info(L.F("Не удалось открыть «{0}»:\n{1}", it.Name, ex.Message)); }
            return;
        }

        if (en.IsDir) { _back.Push(_folder); ShowLocation(en.FullPath); return; }
        try { Process.Start(new ProcessStartInfo(en.FullPath) { UseShellExecute = true }); CloseSafe(); }
        catch (Exception ex) { Info(L.F("Не удалось открыть «{0}»:\n{1}", en.Name, ex.Message)); }
    }


    static string OriginalPath(PopupItem it) =>
        it.Kind == "link" ? (File.Exists(it.Source) ? it.Source : it.RunPath) : it.Target;

    void Reveal(string path)
    {
        if (File.Exists(path) || Directory.Exists(path))
        {
            try { Process.Start("explorer.exe", $"/select,\"{path}\""); } catch { }
            CloseSafe();
        }
        else Info(L.T("Не найдено:") + "\n" + path);
    }

    void RemoveItem(PopupItem it)
    {
        SyncFromDisk();   // главное окно или другой попап могли изменить список
        var cur = _popup.Items.FirstOrDefault(i => i.Id == it.Id);
        if (cur != null) Store.RemoveItem(_popup, cur);
        RefreshView();
        RefreshShortcutIcon();
    }

    // Перечитывает список элементов с диска перед изменением, чтобы не затереть чужие правки
    void SyncFromDisk()
    {
        var fresh = Store.Load(_popup.Id);
        if (fresh == null) return;
        _popup.Name = fresh.Name;
        _popup.Items = fresh.Items;
        foreach (var i in _popup.Items) i.Owner = _popup;
    }

    // Перерисовывает текущее место, оставаясь на той же странице
    void RefreshView()
    {
        int pg = _page;
        ShowLocation(_folder);
        ShowPage(pg, force: true);
    }

    // Элемент не найден: приложение предлагаем убрать, остальное можно перенести или убрать
    void HandleMissing(PopupItem it)
    {
        _busy = true;
        try
        {
            if (it.Kind == "app" || it.Kind == "startapp")
            {
                var r = MessageBox.Show(this, L.F("Приложение «{0}» не найдено.\n\nУбрать его из попапа?", it.Name),
                    "Folder Popup", MessageBoxButton.YesNo, MessageBoxImage.Warning);
                if (r == MessageBoxResult.Yes) RemoveItem(it);
            }
            else
            {
                var r = MessageBox.Show(this,
                    L.F("«{0}» не найден (возможно, его переместили).\n\nДа: указать новое расположение\nНет: убрать из попапа\nОтмена: ничего не делать", it.Name),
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
        if (it.Kind == "folder")
        {
            var d = new OpenFolderDialog { Title = L.F("Новое расположение «{0}»", it.Name) };
            if (d.ShowDialog(this) == true) path = d.FolderName;
        }
        else
        {
            var d = new OpenFileDialog { Title = L.F("Новое расположение «{0}»", it.Name) };
            if (d.ShowDialog(this) == true) path = d.FileName;
        }
        if (path == null) return;

        it.Target = path;
        try { File.Delete(it.IconPath); } catch { }
        Store.Save(_popup);
        Store.SaveIcon(_popup, it);
        ShowLocation(_folder);
        RefreshShortcutIcon();
    }

    void Info(string text)
    {
        _busy = true;
        try { MessageBox.Show(this, text, "Folder Popup"); }
        finally { _busy = false; if (!_closed) Activate(); }
    }

    void Back_Click(object sender, RoutedEventArgs e) => GoBack();

    // Кнопка «закрепить»: окно не закрывается при потере фокуса, и в него можно перетащить файлы с рабочего стола
    void Pin_Click(object sender, RoutedEventArgs e)
    {
        _pinned = !_pinned;
        PinBtn.Opacity = _pinned ? 1 : 0.45;
    }

    // Кнопка «↗»: в корне попапа показывает папку с его данными, внутри реальной папки открывает её
    void Open_Click(object sender, RoutedEventArgs e)
    {
        var path = _folder ?? _popup.Dir;
        try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); } catch { }
        CloseSafe();
    }

    // ---------- иконки в фоне ----------

    // Для элементов без иконки повторяем попытки (до 8 секунд, пока попап открыт)
    void EnsureIcons()
    {
        var missing = _popup.Items.Where(i => !File.Exists(i.IconPath)).ToList();
        if (missing.Count == 0) return;
        Store.EnsureIconsBackground(_popup, missing, 8, it => Dispatcher.InvokeAsync(() =>
        {
            if (_closed) return;
            if (_imgById.TryGetValue(it.Id, out var img)) img.Source = IconBuilder.LoadPng(it.IconPath);
            RefreshShortcutIcon();
        }));
    }

    // Иконка ярлыка на рабочем столе пересобирается, если состав попапа или иконки изменились
    void RefreshShortcutIcon()
    {
        var p = _popup;
        var t = new Thread(() => { try { ShortcutHelper.Refresh(p); } catch { } });
        t.SetApartmentState(ApartmentState.STA);
        t.IsBackground = true;
        t.Start();
    }

    // ---------- клавиши и колесо ----------

    void Window_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape) { if (_back.Count > 0) GoBack(); else CloseSafe(); }
        else if (e.Key == Key.Right) ShowPage(_page + 1);
        else if (e.Key == Key.Left) ShowPage(_page - 1);
    }

    void Window_MouseWheel(object sender, MouseWheelEventArgs e) =>
        ShowPage(_page + (e.Delta < 0 ? 1 : -1));
}
