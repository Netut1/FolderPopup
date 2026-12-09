using System.Runtime.InteropServices;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Threading.Tasks;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using Microsoft.Win32;
namespace FolderPopup;

public partial class MainWindow : Window
{
    List<PopupDef> _popups = new();
    FileSystemWatcher? _watcher;
    readonly DispatcherTimer _reloadTimer = new() { Interval = TimeSpan.FromMilliseconds(400) };

    public MainWindow()
    {
        InitializeComponent();
        SourceInitialized += OnSourceInit;
        EmptyHint.Text = L.T("Пока нет попапов.") + "\n" + L.T("Нажмите «Создать попап», чтобы начать.");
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
            catch { }   // импорт и проверка обновлений не должны ронять программу
        };   // импорт из версии 1.x и проверка обновлений раз в сутки
    }

    // ---------- оформление окна ----------

    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int v, int size);
    [DllImport("dwmapi.dll")] static extern int DwmExtendFrameIntoClientArea(IntPtr h, ref MARGINS m);
    [StructLayout(LayoutKind.Sequential)] struct MARGINS { public int L, R, T, B; }

    // Окно рисуется само (WindowChrome): непрозрачный фон из темы, скруглённые углы на Windows 11
    void OnSourceInit(object? s, EventArgs e)
    {
        var h = new WindowInteropHelper(this).Handle;
        if (Environment.OSVersion.Version.Build >= 22000)
        {
            int v = Theme.IsLight ? 0 : 1; DwmSetWindowAttribute(h, 20, ref v, 4);   // тема окна
            v = 2;                         DwmSetWindowAttribute(h, 33, ref v, 4);   // скруглённые углы
        }
    }

    // В развёрнутом состоянии окно с WindowChrome вылезает за экран на толщину рамки: подтягиваем содержимое
    void Window_StateChanged(object? sender, EventArgs e)
    {
        bool max = WindowState == WindowState.Maximized;
        Root.Margin = max ? SystemParameters.WindowResizeBorderThickness : new Thickness(0);
        MaxBtn.Content = max ? "\uE923" : "\uE922";
        MaxBtn.ToolTip = L.T(max ? "Свернуть в окно" : "Развернуть");
    }

    void Max_Click(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    // ---------- боковая панель ----------

    const double SbOpenW = 200, SbClosedW = 50;
    bool _sbOpen, _sbWant;
    readonly DispatcherTimer _sbTimer = new();

    // Панель раскрывается поверх окна (содержимое не двигается), пока на ней мышь или фокус, и сворачивается без них
    void SetSidebar(bool open)
    {
        _sbTimer.Stop();
        _sbWant = open;
        if (_sbOpen == open) return;
        _sbOpen = open;
        Sidebar.BeginAnimation(WidthProperty, new DoubleAnimation(open ? SbOpenW : SbClosedW, TimeSpan.FromMilliseconds(160))
        {
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
        });
    }

    // Небольшие задержки, чтобы панель не мигала, когда мышь просто проезжает мимо
    void Sidebar_MouseEnter(object sender, MouseEventArgs e)
    {
        _sbWant = true;
        _sbTimer.Interval = TimeSpan.FromMilliseconds(120);
        _sbTimer.Start();
    }

    void Sidebar_MouseLeave(object sender, MouseEventArgs e)
    {
        _sbWant = false;
        _sbTimer.Interval = TimeSpan.FromMilliseconds(300);
        _sbTimer.Start();
    }

    void Sidebar_Click(object sender, RoutedEventArgs e) => SetSidebar(!_sbOpen);
    void Content_PreviewMouseDown(object sender, MouseButtonEventArgs e) => SetSidebar(false);    // щелчок вне панели
    void Window_Deactivated(object? sender, EventArgs e) => SetSidebar(false);                    // окно потеряло фокус

    void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && _sbOpen) { SetSidebar(false); e.Handled = true; }
    }

    SettingsWindow? _settings;

    void Settings_Click(object sender, RoutedEventArgs e)
    {
        SetSidebar(false);
        if (_settings != null) { _settings.Activate(); return; }
        var w = new SettingsWindow { Owner = this };
        _settings = w;
        w.Closed += (_, _) =>
        {
            _settings = null;
            if (w.LanguageChanged) ReloadForLanguage();
        };
        w.Show();
    }

    // Язык сменился: окно создаётся заново с новыми подписями
    void ReloadForLanguage()
    {
        L.Reload();
        var w = new MainWindow
        {
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = Left, Top = Top, Width = Width, Height = Height, WindowState = WindowState
        };
        Application.Current.MainWindow = w;
        w.Show();
        Close();
    }

    void Min_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    void Close_Click(object sender, RoutedEventArgs e) => Close();

    // Перечитывает попапы с диска; раскрытые строки остаются раскрытыми, выделение сохраняется
    string? _sig;   // «отпечаток» файлов попапов на момент последнего чтения

    // Отпечаток данных: если он не изменился, перечитывать и перестраивать список не нужно
    static string Signature()
    {
        try
        {
            if (!Directory.Exists(Store.Root)) return "";
            var sb = new System.Text.StringBuilder();
            foreach (var d in Directory.EnumerateDirectories(Store.Root))
            {
                var fi = new FileInfo(Path.Combine(d, "popup.json"));
                sb.Append(d).Append(fi.Exists ? fi.LastWriteTimeUtc.Ticks + ":" + fi.Length : "-").Append('|');
            }
            return sb.ToString();
        }
        catch { return ""; }
    }

    void Reload(string? expandId = null, string? expandItemId = null)
    {
        _sig = Signature();
        var open = _popups.Where(x => x.Expanded).Select(x => x.Id).ToHashSet();
        var openItems = _popups.SelectMany(x => x.Items).Where(i => i.Expanded).Select(i => i.Id).ToHashSet();
        string? selPopup = null, selItem = null;
        switch (Tree.SelectedItem)
        {
            case PopupDef d: selPopup = d.Id; break;
            case PopupItem i: selItem = i.Id; break;
        }

        _popups = Store.LoadAll();
        foreach (var x in _popups)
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
        Tree.ItemsSource = _popups;
        EmptyHint.Visibility = _popups.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    // ---------- дерево: раскрытие по левой кнопке, меню по правой ----------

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
        if (InToggle(src)) return;   // на стрелку раскрытия нажали сами: она сработает как обычно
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

    void Tree_ContextMenuOpening(object sender, ContextMenuEventArgs e)
    {
        var m = new ContextMenu();
        var none = new RoutedEventArgs();
        switch (_ctx)
        {
            case PopupDef pd:
            {
                m.Items.Add(MI(L.T("Открыть расположение"), "\uE838", () => OpenLocation(pd.Dir)));
                m.Items.Add(MI(L.T("Переименовать"), "\uE8AC", () => Rename_Click(this, none)));
                var add = new MenuItem { Header = L.T("Добавить"), Tag = "\uE710" };
                add.Items.Add(MI(L.T("Папки"), "\uE8B7", () => AddFolder_Click(this, none)));
                add.Items.Add(MI(L.T("Файлы"), "\uE8A5", () => AddFiles_Click(this, none)));
                add.Items.Add(MI(L.T("Приложения"), "\uE71D", () => AddApps_Click(this, none)));
                m.Items.Add(add);
                m.Items.Add(new Separator());
                m.Items.Add(MI(L.T("Удалить попап"), "\uE74D", () => DeletePopup_Click(this, none)));
                m.Items.Add(MI(L.T("Удалить попап мягко"), "\uE7A7", () => SoftDelete_Click(this, none)));
                break;
            }
            case PopupItem it:
            {
                if (it.Kind == "folder")
                {
                    var add = new MenuItem { Header = L.T("Добавить"), Tag = "\uE710" };
                    add.Items.Add(MI(L.T("Файлы"), "\uE8A5", () => AddIntoFolder(it, FolderAdd.Files)));
                    add.Items.Add(MI(L.T("Папки"), "\uE8B7", () => AddIntoFolder(it, FolderAdd.Folders)));
                    add.Items.Add(MI(L.T("Приложения"), "\uE71D", () => AddIntoFolder(it, FolderAdd.Apps)));
                    m.Items.Add(add);
                }
                var loc = ItemLocation(it);
                if (loc != null) m.Items.Add(MI(L.T("Открыть расположение"), "\uE838", () => OpenLocation(loc)));
                m.Items.Add(MI(L.T("Переименовать"), "\uE8AC", () => RenameItem(it)));
                m.Items.Add(new Separator());
                m.Items.Add(MI(L.T("Удалить элемент"), "\uE74D", () => RemoveItem_Click(this, none)));
                break;
            }
            case FsNode fn:
                m.Items.Add(MI(L.T("Открыть расположение"), "\uE838", () => OpenLocation(fn.Path)));
                break;
        }
        if (m.Items.Count == 0) { e.Handled = true; return; }
        Tree.ContextMenu = m;
    }

    // Где лежит оригинал элемента (для приложений из «Пуска» места нет)
    static string? ItemLocation(PopupItem it)
    {
        if (it.Kind == "startapp") return null;
        var path = it.Kind == "link" ? (File.Exists(it.Source) ? it.Source : it.RunPath) : it.Target;
        return File.Exists(path) || Directory.Exists(path) ? path : null;
    }

    // Показывает файл или папку в Проводнике
    void OpenLocation(string path)
    {
        try
        {
            if (File.Exists(path)) System.Diagnostics.Process.Start("explorer.exe", $"/select,\"{path}\"");
            else if (Directory.Exists(path)) System.Diagnostics.Process.Start("explorer.exe", $"\"{path.TrimEnd('\\')}\"");
            else Info(L.T("Не найдено:") + "\n" + path);
        }
        catch (Exception ex) { Info(ex.Message); }
    }

    void RenameItem(PopupItem it)
    {
        if (it.Owner == null) return;
        var name = Prompt.Ask(this, L.T("Новое название"), it.Name);
        if (string.IsNullOrWhiteSpace(name) || name == it.Name) return;
        var p = Fresh(it.Owner);
        var cur = p.Items.FirstOrDefault(i => i.Id == it.Id);
        if (cur == null) return;
        cur.Name = name.Trim();   // меняется только название внутри попапа, сам файл не трогаем
        Store.Save(p);
        Reload(p.Id);
    }

    enum FolderAdd { Files, Folders, Apps }

    static string SafeFile(string name)
    {
        foreach (var c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
        return name.Length > 0 ? name : "item";
    }

    // Кладёт в реальную папку, на которую ссылается элемент: файлы и папки копируются, у приложений создаются ярлыки
    void AddIntoFolder(PopupItem it, FolderAdd kind)
    {
        if (it.Owner == null) return;
        if (!Directory.Exists(it.Target)) { Info(L.T("Папка не найдена на диске.")); return; }

        var errors = new List<string>();
        switch (kind)
        {
            case FolderAdd.Files:
            {
                var d = new OpenFileDialog { Multiselect = true, DereferenceLinks = false, Title = L.F("Что добавить в папку «{0}»", it.Name) };
                if (d.ShowDialog(this) != true) return;
                foreach (var f in d.FileNames)
                    try { File.Copy(f, FsOps.UniquePath(it.Target, Path.GetFileName(f), false)); }
                    catch (Exception ex) { errors.Add(Path.GetFileName(f) + ": " + ex.Message); }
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
                        var name = Path.GetFileName(dir.TrimEnd('\\', '/'));
                        try
                        {
                            if (FsOps.IsInside(it.Target, dir)) throw new IOException(L.T("Нельзя скопировать папку внутрь самой себя."));
                            FsOps.CopyDir(dir, FsOps.UniquePath(it.Target, name.Length > 0 ? name : "folder", true));
                        }
                        catch (Exception ex) { errors.Add(name + ": " + ex.Message); }
                    }
                }
                finally { Mouse.OverrideCursor = null; }
                break;
            }
            case FolderAdd.Apps:
            {
                var picked = AppPicker.Pick(this);
                if (picked == null || picked.Count == 0) return;
                foreach (var a in picked)
                    try { FsOps.CreateShortcut(FsOps.UniquePath(it.Target, SafeFile(a.Name) + ".lnk", false), "explorer.exe", StartApps.Parsing(a.AppId), ""); }
                    catch (Exception ex) { errors.Add(a.Name + ": " + ex.Message); }
                break;
            }
        }

        Reload(it.Owner.Id, it.Id);
        if (errors.Count > 0) Info(L.T("Не удалось скопировать:") + "\n" + string.Join("\n", errors));
    }

    // ---------- синхронизация с попапами ----------
    // Попапы работают в отдельных процессах и сохраняют данные в файлы (перетаскивание, переименование и т.д.).
    // Следим за этими файлами и обновляем список, когда они меняются.

    void StartWatcher()
    {
        _reloadTimer.Tick += (_, _) => { _reloadTimer.Stop(); if (_sig == null || Signature() != _sig) Reload(); };
        try
        {
            Directory.CreateDirectory(Store.Root);
            var w = new FileSystemWatcher(Store.Root)
            {
                IncludeSubdirectories = true,
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite
            };
            w.Changed += (_, e) => OnDataChanged(e.FullPath);
            w.Created += (_, e) => OnDataChanged(e.FullPath);
            w.Deleted += (_, e) => OnDataChanged(e.FullPath);
            w.Renamed += (_, e) => OnDataChanged(e.FullPath);
            w.Error += (_, _) => Dispatcher.BeginInvoke(new Action(() => { _sig = null; _reloadTimer.Stop(); _reloadTimer.Start(); }));   // переполнение буфера: перечитываем всё
            w.EnableRaisingEvents = true;
            _watcher = w;
        }
        catch { }
    }

    void OnDataChanged(string path)
    {
        var p = path.Replace('/', '\\');
        if (p.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase)) return;
        foreach (var skip in new[] { "\\icons", "\\desktop", "\\links" })   // иконки и ярлыки на список не влияют
            if (p.Contains(skip, StringComparison.OrdinalIgnoreCase)) return;
        Dispatcher.BeginInvoke(new Action(() => { _reloadTimer.Stop(); _reloadTimer.Start(); }));   // несколько событий подряд = одно обновление
    }

    // Свежая копия попапа с диска: окно могло устареть, пока работал другой попап
    static PopupDef Fresh(PopupDef p) => Store.Load(p.Id) ?? p;

    void Info(string text) => MessageBox.Show(this, text, "Folder Popup");

    // Попап, к которому относится выделенная строка (сам попап или его элемент)
    PopupDef? NeedPopup()
    {
        var p = Tree.SelectedItem switch { PopupDef d => d, PopupItem i => i.Owner, _ => null };
        if (p == null) { Info(L.T("Сначала выберите попап в списке.")); return null; }
        return Fresh(p);
    }

    // Проверка названия; возвращает текст ошибки или null
    string? CheckName(string name, PopupDef? except = null)
    {
        if (Store.BadName(name)) return L.T("Название не должно быть пустым и содержать символы \\ / : * ? \" < > |");
        if (Store.NameTaken(name, except)) return L.T("Попап с таким названием уже есть.");
        if (ShortcutHelper.NameBusy(name)) return L.T("На рабочем столе уже есть другой ярлык с таким именем. Выберите другое название.");
        return null;
    }

    void Create_Click(object sender, RoutedEventArgs e)
    {
        SetSidebar(false);
        var name = Prompt.Ask(this, L.T("Название попапа"));
        if (name == null) return;
        var err = CheckName(name);
        if (err != null) { Info(err); return; }

        var p = Store.Create(name);
        ShortcutHelper.Create(p);
        Reload(p.Id);
    }

    void Rename_Click(object sender, RoutedEventArgs e)
    {
        var p = NeedPopup();
        if (p == null) return;
        var name = Prompt.Ask(this, L.T("Новое название"), p.Name);
        if (name == null || name == p.Name) return;
        var err = CheckName(name, p);
        if (err != null) { Info(err); return; }

        p = Fresh(p);
        ShortcutHelper.Delete(p);   // убираем ярлык со старым именем
        p.Name = name;
        Store.Save(p);
        ShortcutHelper.Create(p);
        Reload(p.Id);
    }

    void AddFiles_Click(object sender, RoutedEventArgs e)
    {
        var p = NeedPopup();
        if (p == null) return;
        var d = new OpenFileDialog
        {
            Multiselect = true,
            DereferenceLinks = false,   // ярлыки берём как есть, а не их цели
            Title = L.T("Что добавить в попап: файлы, программы, ярлыки")
        };
        if (d.ShowDialog(this) == true) AddPaths(p, d.FileNames);
    }

    void AddFolder_Click(object sender, RoutedEventArgs e)
    {
        var p = NeedPopup();
        if (p == null) return;
        var d = new OpenFolderDialog { Multiselect = true, Title = L.T("Какие папки добавить в попап") };
        if (d.ShowDialog(this) == true) AddPaths(p, d.FolderNames);
    }

    void AddPaths(PopupDef p, IEnumerable<string> paths)
    {
        p = Fresh(p);
        var added = new List<PopupItem>();
        Mouse.OverrideCursor = Cursors.Wait;
        try
        {
            foreach (var path in paths)
            {
                var it = Store.AddItem(p, path);
                if (it != null) added.Add(it);
            }
        }
        finally { Mouse.OverrideCursor = null; }

        // Если иконку не удалось получить сразу, ждём её в фоне (до минуты)
        var pending = added.Where(i => !File.Exists(i.IconPath)).ToList();
        if (pending.Count > 0)
            Store.EnsureIconsBackground(p, pending, 60, _ => Dispatcher.InvokeAsync(() =>
            {
                var fresh = Store.Load(p.Id);
                if (fresh != null) ShortcutHelper.Refresh(fresh);
                Reload(p.Id);
            }));

        ShortcutHelper.Refresh(p);
        Reload(p.Id);
    }

    // Проверка обновлений на GitHub не чаще раза в сутки
    async Task AutoCheckUpdatesAsync()
    {
        var stamp = Path.Combine(Config.Dir, "update.check");
        try
        {
            if (File.Exists(stamp) && (DateTime.UtcNow - File.GetLastWriteTimeUtc(stamp)).TotalHours < 24) return;
            Directory.CreateDirectory(Config.Dir);
            File.WriteAllText(stamp, DateTime.UtcNow.ToString("O"));
        }
        catch { }
        if (await Updater.CheckAndOfferAsync(this, silent: true)) Application.Current.Shutdown();
    }

    // Выбор приложений из меню «Пуск» (запускаются напрямую, без ярлыков)
    void AddApps_Click(object sender, RoutedEventArgs e)
    {
        var p = NeedPopup();
        if (p == null) return;
        var picked = AppPicker.Pick(this);
        if (picked == null || picked.Count == 0) return;
        p = Fresh(p);

        var added = new List<PopupItem>();
        Mouse.OverrideCursor = Cursors.Wait;
        try
        {
            foreach (var a in picked)
            {
                var it = StartApps.Add(p, a);
                if (it != null) added.Add(it);
            }
        }
        finally { Mouse.OverrideCursor = null; }

        var pending = added.Where(i => !File.Exists(i.IconPath)).ToList();
        if (pending.Count > 0)   // иконку не удалось получить сразу: ждём её в фоне (до минуты)
            Store.EnsureIconsBackground(p, pending, 60, _ => Dispatcher.InvokeAsync(() =>
            {
                var fresh = Store.Load(p.Id);
                if (fresh != null) ShortcutHelper.Refresh(fresh);
                Reload(p.Id);
            }));

        ShortcutHelper.Refresh(p);
        Reload(p.Id);
    }

    void OfferImport()
    {
        if (!Importer.Pending) return;
        var folders = Importer.LegacyFolders();
        var r = MessageBox.Show(this,
            L.F("Найдены попапы из прошлой версии: {0}.\nСоздать из них новые попапы? Старые папки не изменятся: их содержимое добавится как ссылки.", folders.Count),
            "Folder Popup", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (r == MessageBoxResult.Yes)
        {
            Importer.Run(folders);
            Reload();
            Info(L.T("Готово. Проверьте новые попапы; старые папки можно удалить, когда убедитесь, что всё на месте."));
        }
        else Importer.MarkDone();
    }

    // «Импорт старых папок»: привязывает все попапы к этой копии программы (в том числе после удаления
    // старой портативной версии), создаёт недостающие ярлыки и при необходимости импортирует папки версии 1.x
    void Import_Click(object sender, RoutedEventArgs e)
    {
        SetSidebar(false);
        int rebound = 0, created = 0;
        var busy = new List<string>();
        var all = new List<PopupDef>();
        Mouse.OverrideCursor = Cursors.Wait;
        try
        {
            var covered = new HashSet<string>();
            rebound = Importer.RepairAll(covered);   // ярлыки с рабочего стола и панели задач -> эта программа
            all = Store.LoadAll();
            foreach (var p in all)
            {
                foreach (var it in p.Items) Store.EnsureIcon(p, it);
                if (covered.Contains(p.Id)) continue;
                if (ShortcutHelper.Create(p)) created++; else busy.Add(p.Name);   // у попапа не нашлось ярлыка: создаём
            }
        }
        finally { Mouse.OverrideCursor = null; }

        int imported = 0;
        var folders = Importer.LegacyFolders();
        if (folders.Count > 0 && MessageBox.Show(this,
                L.F("Найдены старые папки версии 1.x: {0}.\nСоздать из них попапы? Содержимое добавится как ссылки, сами папки не изменятся.", folders.Count),
                "Folder Popup", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
            imported = Importer.Run(folders);

        Reload();
        if (all.Count == 0 && imported == 0) { Info(L.T("Попапов не найдено: привязывать нечего.")); return; }

        var msg = L.F("Готово.\nПопапов: {0}\nПерепривязано ярлыков: {1}\nСоздано новых ярлыков: {2}", all.Count, rebound, created);
        if (imported > 0) msg += "\n" + L.F("Импортировано старых папок: {0}", imported);
        if (busy.Count > 0) msg += "\n\n" + L.T("На рабочем столе уже есть чужие ярлыки с такими именами:") + "\n" + string.Join(", ", busy);
        Info(msg);
    }

    void RemoveItem_Click(object sender, RoutedEventArgs e)
    {
        if (Tree.SelectedItem is not PopupItem it || it.Owner == null)
        {
            Info(L.T("Выберите элемент внутри попапа (раскройте попап стрелкой)."));
            return;
        }
        var p = Fresh(it.Owner);
        var cur = p.Items.FirstOrDefault(i => i.Id == it.Id);
        if (cur != null) Store.RemoveItem(p, cur);   // удаляется только наша запись и наша иконка
        ShortcutHelper.Refresh(p);
        Reload(p.Id);
    }

    void DeletePopup_Click(object sender, RoutedEventArgs e)
    {
        var p = NeedPopup();
        if (p == null) return;

        var links = p.Items.Where(i => i.Kind == "link").ToList();
        var msg = L.F("Удалить попап «{0}» вместе с его иконками и данными?\nФайлы и программы, на которые он ссылается, останутся на месте.", p.Name);
        if (links.Count == 0)
        {
            if (MessageBox.Show(this, msg, "Folder Popup", MessageBoxButton.YesNo, MessageBoxImage.Question)
                != MessageBoxResult.Yes) return;
        }
        else
        {
            var r = MessageBox.Show(this,
                msg + L.F("\n\nВ нём есть ярлыки ({0}), которые хранятся только внутри попапа. Вернуть их на рабочий стол?\n\nДа: вернуть и удалить\nНет: удалить без возврата\nОтмена: не удалять", links.Count),
                "Folder Popup", MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
            if (r == MessageBoxResult.Cancel) return;
            if (r == MessageBoxResult.Yes) RestoreLinks(links);
        }

        ShortcutHelper.Delete(p);
        Store.DeleteData(p);
        Reload();
    }

    // «Мягкое» удаление: все элементы попапа появляются на рабочем столе как ярлыки, затем попап удаляется
    void SoftDelete_Click(object sender, RoutedEventArgs e)
    {
        var p = NeedPopup();
        if (p == null) return;
        if (MessageBox.Show(this,
                L.F("Удалить попап «{0}»?\nВсе его элементы появятся на рабочем столе в виде ярлыков. Сами файлы и программы останутся на своих местах.", p.Name),
                "Folder Popup", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;

        int n = 0;
        var errors = new List<string>();
        Mouse.OverrideCursor = Cursors.Wait;
        try
        {
            foreach (var it in p.Items)
            {
                try { if (ToDesktop(it)) n++; }
                catch (Exception ex) { errors.Add(it.Name + ": " + ex.Message); }
            }
        }
        finally { Mouse.OverrideCursor = null; }

        if (errors.Count > 0 && MessageBox.Show(this,
                L.T("Не удалось вынести на рабочий стол:") + "\n" + string.Join("\n", errors) + "\n\n" + L.T("Всё равно удалить попап?"),
                "Folder Popup", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;

        ShortcutHelper.Delete(p);
        Store.DeleteData(p);
        Reload();
        Info(L.F("Готово. Ярлыков на рабочем столе: {0}", n));
    }

    // Кладёт на рабочий стол ярлык на элемент попапа
    static bool ToDesktop(PopupItem it)
    {
        var desktop = FsOps.Desktop;
        if (it.Kind == "link")
        {
            if (!File.Exists(it.RunPath)) return false;
            File.Copy(it.RunPath, FsOps.UniquePath(desktop, it.Name + Path.GetExtension(it.RunPath), false));
            return true;
        }
        var lnk = FsOps.UniquePath(desktop, it.Name + ".lnk", false);
        if (it.Kind == "startapp")
        {
            FsOps.CreateShortcut(lnk, "explorer.exe", StartApps.Parsing(it.Target), "");
            return true;
        }
        if (!it.Exists()) return false;
        var work = it.WorkDir;
        if (work.Length == 0) work = it.Kind == "folder" ? it.Target : Path.GetDirectoryName(it.Target) ?? "";
        FsOps.CreateShortcut(lnk, it.Target, it.Args, work);
        return true;
    }

    static void RestoreLinks(List<PopupItem> links)
    {
        var desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        foreach (var it in links)
        {
            var ext = Path.GetExtension(it.RunPath);
            var dest = Path.Combine(desktop, it.Name + ext);
            int n = 2;
            while (File.Exists(dest)) dest = Path.Combine(desktop, $"{it.Name} ({n++}){ext}");
            try { File.Copy(it.RunPath, dest); } catch { }
        }
    }

    void Apply_Click(object sender, RoutedEventArgs e)
    {
        SetSidebar(false);
        var busy = new List<string>();
        Mouse.OverrideCursor = Cursors.Wait;
        try
        {
            Importer.RepairAll();   // старые ярлыки (в том числе от версии 1.x) привязываем к этой программе
            _popups = Store.LoadAll();
            foreach (var p in _popups)
            {
                foreach (var it in p.Items) Store.EnsureIcon(p, it);   // догружаем недостающие иконки
                if (!ShortcutHelper.Create(p)) busy.Add(p.Name);
            }
        }
        finally { Mouse.OverrideCursor = null; }

        Reload();
        Info(busy.Count == 0
            ? L.T("Готово: ярлыки на рабочем столе обновлены.")
            : L.T("Не удалось обновить ярлыки: на рабочем столе уже есть другие ярлыки с такими именами:") + "\n" + string.Join(", ", busy));
    }
}
