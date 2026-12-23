using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
namespace FolderPopup.Presentation;

// Окно настроек: разделы «Основные» и «Тема». Закрывается крестиком или при потере фокуса; всё сохраняется сразу
public partial class SettingsWindow : Window
{
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);

    record FontEntry(string Name, string Source, FontFamily Family);

    readonly Dictionary<ThemePreset, (TextBlock name, Border preview, TextBlock aa)> _tiles = new();
    readonly string _initialLang = AppSettings.Current.Language;
    bool _loading = true;       // идёт заполнение элементов: их события игнорируются
    bool _busy;                 // открыт диалог: окно не закрывается при потере фокуса
    bool _closing, _noSave;
    ThemePreset? _sel;
    bool _fontsReady;
    // Сохранение на диск откладывается, пока пользователь двигает цвета: пишем один раз, когда он остановился
    readonly DispatcherTimer _saveTimer = new() { Interval = TimeSpan.FromMilliseconds(500) };

    void ScheduleSave() { _saveTimer.Stop(); _saveTimer.Start(); }

    // Язык изменился: главное окно пересоздаётся на новом языке (настройки при этом открываются снова)
    public bool LanguageChanged { get; private set; }
    public bool Reopen { get; private set; }           // закрыты только ради смены языка: после неё открыть заново
    public bool StartOnTheme { get; set; }             // открыть сразу раздел «Тема»
    public bool OnTheme => TabTheme.IsChecked == true;
    public static void ResetLastTab() => _lastTab = "general";

    public SettingsWindow()
    {
        InitializeComponent();
        WindowBackdrop.Attach(this);
        VersionText.Text = "Folder Popup " + UpdateFlow.Current + (Config.Portable ? "  (portable)" : "");
        UninstallHint.Text = FindUninstaller() != null
            ? L.T("Откроется программа удаления Windows.")
            : L.T("Это портативная копия: будут удалены ярлыки попапов и данные программы. Сам файл программы удалите вручную.");
        BuiltinHint.Text = L.T("Встроенный пресет изменить нельзя. Нажмите «+», чтобы создать свою копию.");
        SectionTitle.Text = L.T("Основные");

        var langs = new List<(string id, string text)> { ("auto", L.T("Авто")), ("ru", "Русский"), ("en", "English"), ("fr", "Français"), ("de", "Deutsch"), ("zh", "中文（简体）"), ("su", "Русский (номенклатурный)") };
        if (L.TestLanguageEnabled) langs.Add(("test", "ЩЩЩ (тест длины текста)"));
        foreach (var (id, text) in langs)
            LangBox.Items.Add(new ComboBoxItem { Content = text, Tag = id });
        LangBox.SelectedIndex = Math.Max(0, langs.FindIndex(l => l.id == AppSettings.Current.Language));

        AutostartBox.IsChecked = FolderPopup.Infrastructure.Windows.Autostart.IsEnabled();
        AutostartHint.Text = L.T("Программа тихо работает в трее: попапы открываются мгновенно.");
        VaultBox.IsChecked = AppSettings.Current.VaultEnabled;
        ShowVault();
        ExplorerBox.IsChecked = FolderPopup.Infrastructure.Windows.ExplorerNewMenu.IsEnabled();
        ExplorerHint.Text = L.T("В меню «Создать» (правая кнопка на рабочем столе или в папке) появится пункт «Попап»: он спросит название и создаст попап с ярлыком на рабочем столе. Файлы при этом не создаются. Если переместить программу, выключите пункт и включите снова.");
        ModeHint.Text = L.T("Светлая или тёмная тема не зависит от стиля. «Авто» следует настройке Windows.");
        StyleHint.Text = L.T("Стиль задаёт форму и поведение элементов: скругления, рамки, анимации и фон окон. Цвета берутся из темы, их стиль не меняет.");
        ModeAuto.IsChecked = AppSettings.Current.ThemeMode is not ("light" or "dark");
        ModeLight.IsChecked = AppSettings.Current.ThemeMode == "light";
        ModeDark.IsChecked = AppSettings.Current.ThemeMode == "dark";
        BuildStylePage();
        BuildBackgroundPage();
        BuildHelpPage();
        VaultHint.Text = L.T("Файлы и папки, перетащенные с рабочего стола на попап, переносятся в папку с названием попапа (Shift при перетаскивании оставляет на месте). Они не удаляются: вернуть на рабочий стол можно через меню. Удаление программы эту папку не трогает.");

        _saveTimer.Tick += (_, _) => { _saveTimer.Stop(); AppSettings.Current.Save(); };
        BuildRibbon();
        _loading = false;
        Loaded += (_, _) => { if (StartOnTheme) TabTheme.IsChecked = true; else SelectTab(_lastTab); };
    }

    // ---------- общее ----------

    static string _lastTab = "general";   // раздел запоминается до закрытия программы (например, при смене языка)

    (RadioButton tab, ScrollViewer page, string title, string key)[] Tabs() => new[]
    {
        (TabGeneral, PageGeneral, "Основные", "general"), (TabFiles, PageFiles, "Файлы", "files"),
        (TabStyle, PageStyle, "Стиль", "style"), (TabTheme, PageTheme, "Тема", "theme"),
        (TabBackground, PageBackground, "Фон", "background"), (TabHelp, PageHelp, "Справка", "help"),
        (TabAbout, PageAbout, "О программе", "about")
    };

    void SelectTab(string key)
    {
        foreach (var t in Tabs()) if (t.key == key) { t.tab.IsChecked = true; return; }
    }

    void Tab_Checked(object sender, RoutedEventArgs e)
    {
        if (PageAbout == null || SectionTitle == null) return;   // окно ещё собирается
        bool theme = false;
        foreach (var t in Tabs())
        {
            bool on = t.tab.IsChecked == true;
            t.page.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
            if (on) { SectionTitle.Text = L.T(t.title); _lastTab = t.key; theme = t.key == "theme"; }
        }

        if (theme && !_fontsReady)   // список шрифтов собирается только когда он действительно нужен
        {
            _fontsReady = true;
            bool was = _loading;
            _loading = true;
            FillFonts();
            LoadEditor(_sel);
            _loading = was;
        }
    }

    void Close_Click(object sender, RoutedEventArgs e) => Close();

    void Window_Closing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        _closing = true;
        LanguageChanged = AppSettings.Current.Language != _initialLang;
        _saveTimer.Stop();
        if (!_noSave) AppSettings.Current.Save();
    }

    // При потере фокуса окно сохраняет настройки и закрывается, если пользователь ушёл в другое окно
    void Window_Deactivated(object? sender, EventArgs e)
    {
        if (_busy || _closing) return;
        Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(async () =>
        {
            await System.Threading.Tasks.Task.Delay(150);
            if (_busy || _closing || IsActive || AnyPopupOpen()) return;

            // закрываем только если активно главное окно или другая программа, а не выпадающая палитра этого окна
            var fg = GetForegroundWindow();
            GetWindowThreadProcessId(fg, out var pid);
            bool foreign = pid != (uint)Environment.ProcessId;
            bool owner = Owner != null && fg == new WindowInteropHelper(Owner).Handle;
            if (foreign || owner) Close();
        }));
    }

    bool AnyPopupOpen() =>
        LangBox.IsDropDownOpen || FontBox.IsDropDownOpen || (_bgCombo?.IsDropDownOpen ?? false) ||
        TextPick.IsOpen || Fill1Pick.IsOpen || Fill2Pick.IsOpen || IconPick.IsOpen;

    // ---------- основные ----------

    void ShowVault() => VaultPath.Text = AppServices.VaultRoot();

    void Autostart_Click(object sender, RoutedEventArgs e)
    {
        var on = AutostartBox.IsChecked == true;
        if (!FolderPopup.Infrastructure.Windows.Autostart.Set(on, AppServices.ExePath))
        {
            AutostartBox.IsChecked = !on;
            Dlg.Show(this, L.T("Не удалось изменить автозапуск."), "Folder Popup");
        }
    }

    void Vault_Click(object sender, RoutedEventArgs e)
    {
        AppSettings.Current.VaultEnabled = VaultBox.IsChecked == true;
        AppSettings.Current.Save();
    }

    void VaultChange_Click(object sender, RoutedEventArgs e)
    {
        _busy = true;   // окно выбора папки не должно закрыть настройки
        try
        {
            var dir = DropDialogs.PickFolder(this, AppServices.VaultRoot(), L.T("Куда складывать файлы попапов"));
            if (dir == null) return;
            if (!AppServices.Instance.Policy.IsAllowed(dir))
            {
                Dlg.Show(this, L.T("Это защищённое место: выберите обычную папку, например в профиле пользователя."), "Folder Popup");
                return;
            }
            AppSettings.Current.VaultRoot = dir;
            AppSettings.Current.Save();
            ShowVault();
            Dlg.Show(this, L.T("Уже перенесённые файлы остаются в прежней папке; новые пойдут в выбранную."), "Folder Popup");
        }
        finally { _busy = false; }
    }

    void VaultOpen_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var dir = AppServices.VaultRoot();
            Directory.CreateDirectory(dir);
            FolderPopup.Infrastructure.Windows.WindowsProcessLauncher.OpenPath(dir);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Dlg.Show(this, ex.Message, "Folder Popup"); }
    }

    async void Update_Click(object sender, RoutedEventArgs e)
    {
        _busy = true;
        UpdateBtn.IsEnabled = false;
        try
        {
            if (await UpdateFlow.CheckAndOfferAsync(this, silent: false))
            {
                _noSave = false;
                System.Windows.Application.Current.Shutdown();
            }
        }
        catch { }   // сбой сети не должен ронять программу
        finally { _busy = false; UpdateBtn.IsEnabled = true; }
    }

    void Lang_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || LangBox.SelectedItem is not ComboBoxItem it) return;
        AppSettings.Current.Language = (string)it.Tag;
        AppSettings.Current.Save();

        // Язык применяется сразу, как и тема: окна пересоздаются на новом языке, настройки остаются открытыми
        Reopen = true;
        _busy = true;
        Dispatcher.BeginInvoke(new Action(Close));
    }

    static string? FindUninstaller()
    {
        try { return Directory.GetFiles(AppContext.BaseDirectory, "unins*.exe").FirstOrDefault(); }
        catch { return null; }
    }

    void Uninstall_Click(object sender, RoutedEventArgs e)
    {
        _busy = true;
        try
        {
            var unins = FindUninstaller();
            if (unins != null)
            {
                if (Dlg.Show(this, L.T("Удалить Folder Popup с этого компьютера?"), "Folder Popup",
                        MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
                _noSave = true;
                Process.Start(new ProcessStartInfo(unins) { UseShellExecute = true });
                System.Windows.Application.Current.Shutdown();
                return;
            }

            if (Dlg.Show(this,
                    L.T("Удалить ярлыки всех попапов с рабочего стола и данные программы (попапы, настройки)?\nЭто нельзя отменить. Файлы и программы, на которые ссылались попапы, не изменятся.") + "\n" + L.T("Папка с перенесёнными файлами остаётся на диске."),
                    "Folder Popup", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;

            _noSave = true;   // иначе при закрытии настройки создались бы заново
            try { AppServices.Instance.Shortcuts.DeleteAllOurs(); } catch { }
            try { Directory.Delete(Config.Dir, true); } catch { }
            Dlg.Show(this, L.T("Готово. Осталось удалить сам файл программы вручную."), "Folder Popup");
            System.Windows.Application.Current.Shutdown();
        }
        finally { _busy = false; }
    }

    // ---------- тема: лента пресетов ----------

    void BuildRibbon()
    {
        bool was = _loading;
        _loading = true;
        Ribbon.Items.Clear();
        _tiles.Clear();

        ListBoxItem? current = null;
        foreach (var p in Theme.All)
        {
            var item = MakeTile(p);
            Ribbon.Items.Add(item);
            if (p.Id == AppSettings.Current.ThemeId) current = item;
        }
        Ribbon.Items.Add(MakeAddTile());

        Ribbon.SelectedItem = current ?? Ribbon.Items[0];
        LoadEditor((Ribbon.SelectedItem as ListBoxItem)?.Tag as ThemePreset);
        _loading = was;
    }

    ListBoxItem MakeTile(ThemePreset p)
    {
        var grid = new Grid { Width = 96 };
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var aa = new TextBlock
        {
            Text = "Aa", FontSize = 20, FontWeight = FontWeights.SemiBold,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
        };
        var preview = new Border
        {
            Height = 56, CornerRadius = new CornerRadius(14), Child = aa,
            BorderThickness = new Thickness(1), BorderBrush = new SolidColorBrush(Color.FromArgb(0x40, 0x80, 0x80, 0x80))
        };
        grid.Children.Add(preview);

        var name = new TextBlock
        {
            FontSize = 12, Margin = new Thickness(0, 6, 0, 0), TextAlignment = TextAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        name.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimary");
        Grid.SetRow(name, 1);
        grid.Children.Add(name);

        if (!p.Builtin)   // у своих пресетов вверху справа крестик удаления
        {
            var x = new Button
            {
                Style = (Style)FindResource("TitleBtn"), Content = "", Width = 22, Height = 22, FontSize = 9,
                Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 5, 5, 0),
                Background = new SolidColorBrush(Color.FromArgb(0x99, 0, 0, 0)), ToolTip = L.T("Удалить пресет")
            };
            // у кнопки из стиля нет своего фона: кладём её на тёмный кружок
            var wrap = new Border
            {
                Width = 22, Height = 22, CornerRadius = new CornerRadius(11), Background = x.Background,
                HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 5, 5, 0), Child = x
            };
            x.Margin = new Thickness(0);
            x.Background = Brushes.Transparent;
            x.Click += (_, e) => { e.Handled = true; DeletePreset(p); };
            x.PreviewMouseLeftButtonDown += (_, e) => e.Handled = false;
            grid.Children.Add(wrap);
        }

        _tiles[p] = (name, preview, aa);
        UpdateTile(p);
        return new ListBoxItem { Content = grid, Tag = p };
    }

    ListBoxItem MakeAddTile()
    {
        var grid = new Grid { Width = 96 };
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var plus = new TextBlock
        {
            Text = "", FontFamily = (FontFamily)FindResource("IconFont"), FontSize = 24,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
        };
        plus.SetResourceReference(TextBlock.ForegroundProperty, "IconBrush");
        var box = new Border { Height = 56, CornerRadius = new CornerRadius(14), BorderThickness = new Thickness(1), Child = plus };
        box.SetResourceReference(Border.BackgroundProperty, "InputBg");
        box.SetResourceReference(Border.BorderBrushProperty, "Divider");
        grid.Children.Add(box);

        var name = new TextBlock
        {
            Text = L.T("Новый пресет"), FontSize = 12, Margin = new Thickness(0, 6, 0, 0),
            TextAlignment = TextAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis
        };
        name.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondary");
        Grid.SetRow(name, 1);
        grid.Children.Add(name);
        return new ListBoxItem { Content = grid, Tag = null };
    }

    // Обновляет вид плитки по текущим значениям пресета
    void UpdateTile(ThemePreset p)
    {
        if (!_tiles.TryGetValue(p, out var t)) return;
        t.name.Text = p.DisplayName;
        var v = ViewOf(p);
        t.preview.Background = Theme.BuildFill(v);
        t.aa.Foreground = new SolidColorBrush(Theme.ParseColor(v.TextColor, Colors.White));
    }

    // Колесо мыши листает ленту вбок
    void Ribbon_Wheel(object sender, MouseWheelEventArgs e)
    {
        var sv = FindScroll(Ribbon);
        if (sv == null) return;
        sv.ScrollToHorizontalOffset(sv.HorizontalOffset - e.Delta);
        e.Handled = true;
    }

    static ScrollViewer? FindScroll(DependencyObject d)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(d); i++)
        {
            var c = VisualTreeHelper.GetChild(d, i);
            if (c is ScrollViewer s) return s;
            var r = FindScroll(c);
            if (r != null) return r;
        }
        return null;
    }

    void Ribbon_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || Ribbon.SelectedItem is not ListBoxItem it) return;

        if (it.Tag is not ThemePreset p)
        {
            // плитка «+»: новый пресет — копия выбранного
            var src = _sel is { Builtin: false } ? _sel : Theme.ModeIsLight() ? Theme.Light : Theme.Dark;
            var np = src.Copy();
            np.Name = NewName();
            AppSettings.Current.Themes.Add(np);
            AppSettings.Current.ThemeId = np.Id;
            Theme.Apply();
            AppSettings.Current.Save();
            BuildRibbon();
            return;
        }

        AppSettings.Current.ThemeId = p.Id;
        Theme.Apply();
        AppSettings.Current.Save();
        LoadEditor(p);
    }

    string NewName()
    {
        var baseName = L.T("Мой пресет");
        var names = AppSettings.Current.Themes.Select(t => t.Name).ToHashSet();
        if (!names.Contains(baseName)) return baseName;
        int n = 2;
        while (names.Contains($"{baseName} {n}")) n++;
        return $"{baseName} {n}";
    }

    void DeletePreset(ThemePreset p)
    {
        bool wasCurrent = AppSettings.Current.ThemeId == p.Id;
        AppSettings.Current.Themes.Remove(p);
        if (wasCurrent) AppSettings.Current.ThemeId = "standard";
        Theme.Apply();
        AppSettings.Current.Save();
        BuildRibbon();
    }

    // ---------- тема: настройки выбранного пресета ----------

    void FillFonts()
    {
        var culture = XmlLanguage.GetLanguage(CultureInfo.CurrentUICulture.Name);
        var list = new List<FontEntry> { new(L.T("По умолчанию"), "", new FontFamily("Segoe UI")) };
        foreach (var f in Fonts.SystemFontFamilies.OrderBy(f => f.Source, StringComparer.CurrentCultureIgnoreCase))
        {
            var shown = f.FamilyNames.TryGetValue(culture, out var n) ? n : f.Source;
            list.Add(new FontEntry(shown, f.Source, f));
        }

        var tpl = new FrameworkElementFactory(typeof(TextBlock));
        tpl.SetBinding(TextBlock.TextProperty, new Binding("Name"));
        tpl.SetBinding(TextBlock.FontFamilyProperty, new Binding("Family"));
        FontBox.ItemTemplate = new DataTemplate { VisualTree = tpl };
        FontBox.SelectedValuePath = "Source";
        FontBox.ItemsSource = list;
    }

    void LoadEditor(ThemePreset? p)
    {
        bool was = _loading;
        _loading = true;
        _sel = p;
        bool has = p != null;
        bool edit = has && !p!.Builtin;

        BuiltinHint.Visibility = has && p!.Builtin ? Visibility.Visible : Visibility.Collapsed;
        foreach (UIElement c in new UIElement[] { NameBox, FontBox, TextPick, Fill1Pick, Fill2Pick, IconPick, ModeGradient, ModeSolid })
            c.IsEnabled = edit;

        if (p != null)
        {
            var v = ViewOf(p);   // у «Стандартного» показываем цвета выбранного режима
            NameBox.Text = p.DisplayName;
            FontBox.SelectedValue = v.Font ?? "";
            if (FontBox.SelectedIndex < 0) FontBox.SelectedIndex = 0;
            TextPick.Color = Theme.ParseColor(v.TextColor, Colors.White);
            Fill1Pick.Color = Theme.ParseColor(v.Color1, Colors.Black);
            Fill2Pick.Color = Theme.ParseColor(v.Color2, Fill1Pick.Color);
            IconPick.Color = Theme.ParseColor(v.IconColor, Colors.White);
            ModeSolid.IsChecked = v.FillMode == "solid";
            ModeGradient.IsChecked = v.FillMode != "solid";
            Fill2Pick.IsEnabled = edit && v.FillMode != "solid";
        }
        _loading = was;
    }

    bool CanEdit => !_loading && _sel is { Builtin: false };

    // Применяет изменение ко всему приложению сразу и сохраняет
    void Commit()
    {
        if (_sel == null) return;
        UpdateTile(_sel);
        Theme.Apply();
        ScheduleSave();
    }

    void Name_Changed(object sender, TextChangedEventArgs e)
    {
        if (!CanEdit) return;
        _sel!.Name = NameBox.Text;
        Commit();
    }

    void Font_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!CanEdit) return;
        _sel!.Font = FontBox.SelectedValue as string ?? "";
        Commit();
    }

    void Colors_Changed(object? sender, EventArgs e)
    {
        if (!CanEdit) return;
        _sel!.TextColor = Theme.ToHex(TextPick.Color);
        _sel.Color1 = Theme.ToHex(Fill1Pick.Color);
        _sel.Color2 = Theme.ToHex(Fill2Pick.Color);
        _sel.IconColor = Theme.ToHex(IconPick.Color);
        Commit();
    }

    void Fill_Changed(object sender, RoutedEventArgs e)
    {
        if (!CanEdit) return;
        _sel!.FillMode = ModeSolid.IsChecked == true ? "solid" : "gradient";
        Fill2Pick.IsEnabled = _sel.FillMode != "solid";
        Commit();
    }

    // Что показывать в редакторе и на плитке: у «Стандартного» пресета цвета берутся из светлой или тёмной темы по режиму
    static ThemePreset ViewOf(ThemePreset p) => p.Builtin ? (Theme.ModeIsLight() ? Theme.Light : Theme.Dark) : p;

    void Mode_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading || ModeAuto == null || ModeLight == null) return;
        AppSettings.Current.ThemeMode = ModeLight.IsChecked == true ? "light" : ModeDark.IsChecked == true ? "dark" : "auto";
        Theme.Apply();
        ScheduleSave();
        foreach (var p in _tiles.Keys.ToList()) UpdateTile(p);
        bool was = _loading; _loading = true; LoadEditor(_sel); _loading = was;
    }
}
