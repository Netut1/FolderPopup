using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using FolderPopup.Application;
using FolderPopup.Domain;
using FolderPopup.Infrastructure.Windows;

namespace FolderPopup.Presentation;

/// <summary>Окно выбора приложений: плоский список «значок + название», выбранное обводится рамкой, есть поиск.</summary>
public static class AppPicker
{
    const string SteamPrefix = "steam://rungameid/";

    // значки игр Steam, которых нет в «Пуске»: пригодятся, когда будем создавать для них ярлык
    static readonly Dictionary<string, string> SteamIcons = new(StringComparer.Ordinal);
    static readonly ConcurrentDictionary<string, BitmapSource> Cache = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Путь, который понимает добавление элементов: идентификатор «Пуска», exe или ярлык игры Steam.</summary>
    public static string PathFor(StartAppInfo app)
    {
        if (app.ExePath.Length > 0) return app.ExePath;
        if (!app.AppId.StartsWith(SteamPrefix, StringComparison.Ordinal)) return StartAppsCatalog.ParsingName(app.AppId);

        var dir = Path.Combine(Config.Dir, "steam");
        Directory.CreateDirectory(dir);
        var file = Path.Combine(dir, ShortcutFiles.Safe(app.Name) + ".url");
        SteamIcons.TryGetValue(app.AppId, out var icon);
        var (iconPath, index) = AppRules.ParseIconLocation(icon ?? "");
        File.WriteAllText(file, "[InternetShortcut]\r\nURL=" + app.AppId + "\r\n" +
            (iconPath.Length > 0 ? "IconFile=" + iconPath + "\r\nIconIndex=" + index + "\r\n" : ""), System.Text.Encoding.Unicode);
        return file;
    }

    // Всё, что есть в «Пуске», плюс программы из «Установленных приложений», которых там нет
    static List<StartAppInfo> Collect()
    {
        var start = AppServices.Instance.StartApps.List(refresh: true);
        if (start.Count == 0) return new();
        var all = start.ToList();
        foreach (var (entry, exe) in Inventory.NotInStart(InstalledPrograms.Read(), start, FileCheck.Exists))
        {
            if (exe.Length > 0) { all.Add(new StartAppInfo(entry.Name, exe, exe, exe)); continue; }
            var url = SteamPrefix + entry.SteamId;
            lock (SteamIcons) SteamIcons[url] = entry.DisplayIcon;
            all.Add(new StartAppInfo(entry.Name, url, url));
        }
        // одна и та же программа с одним названием показывается один раз
        return all.GroupBy(a => a.Name + "|" + (a.Target.Length > 0 ? a.Target : a.AppId), StringComparer.CurrentCultureIgnoreCase)
                  .Select(g => g.First())
                  .OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    sealed class Row : INotifyPropertyChanged
    {
        readonly Loader _loader;
        BitmapSource? _icon, _letter;
        bool _selected;

        public Row(StartAppInfo app, bool added, Loader loader)
        {
            App = app; CanAdd = !added; _loader = loader;
            Cache.TryGetValue(app.AppId, out _icon);
        }

        public StartAppInfo App { get; }
        public string Name => App.Name;
        public bool CanAdd { get; }
        public string? Tip => CanAdd ? null : L.T("ui.already_added");
        public bool IsSelected
        {
            get => _selected;
            set { if (_selected != value) { _selected = value; Changed(nameof(IsSelected)); } }
        }

        // список виртуализирован: значок запрашивают только видимые строки
        public BitmapSource Icon
        {
            get
            {
                if (_icon != null) return _icon;
                _loader.Request(this);
                return _letter ??= IconComposer.Letter(Name, 64);
            }
        }

        public void SetIcon(BitmapSource bmp) { _icon = bmp; Changed(nameof(Icon)); }

        public event PropertyChangedEventHandler? PropertyChanged;
        void Changed(string n) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(n));
    }

    // Значки по одному в фоне; последние запрошенные (то, что сейчас на экране) идут первыми
    sealed class Loader
    {
        readonly Stack<Row> _wait = new();
        readonly HashSet<Row> _asked = new();
        readonly Dispatcher _ui;
        bool _running;
        public volatile bool Stopped;

        public Loader(Dispatcher ui) => _ui = ui;

        public void Request(Row row)
        {
            lock (_wait)
            {
                if (!_asked.Add(row)) return;
                _wait.Push(row);
                if (_running) return;
                _running = true;
            }
            Sta.Run(Work);
        }

        void Work()
        {
            while (true)
            {
                Row row;
                lock (_wait)
                {
                    if (Stopped || _wait.Count == 0) { _running = false; return; }
                    row = _wait.Pop();
                }
                try
                {
                    var bmp = Load(row.App);
                    if (bmp == null) continue;
                    Cache[row.App.AppId] = bmp;
                    _ui.InvokeAsync(() => row.SetIcon(bmp));
                }
                catch (Exception ex) when (ex is not OutOfMemoryException) { IconLog.Write("«" + row.Name + "»: " + ex.Message); }
            }
        }

        static BitmapSource? Load(StartAppInfo app)
        {
            bool plain = app.ExePath.Length == 0 && !app.AppId.StartsWith(SteamPrefix, StringComparison.Ordinal);
            var found = AppServices.Instance.AppIcons.Find(new IconQuery { Name = app.Name, AppId = plain ? app.AppId : "", Target = app.Target });
            var px = found?.Pixels ?? (found?.LogoFile != null ? IconComposer.ReadFile(found.LogoFile) : null);
            return px == null ? null : IconComposer.FromPixels(px, 64, plateForWhite: found!.LogoFile != null);
        }
    }

    const string RowTemplate = @"
<DataTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>
  <ToggleButton IsChecked='{Binding IsSelected, Mode=TwoWay}' IsEnabled='{Binding CanAdd}' ToolTip='{Binding Tip}'
                AutomationProperties.Name='{Binding Name}' ToolTipService.ShowOnDisabled='True' Cursor='Hand' Margin='0,1'>
    <ToggleButton.Template>
      <ControlTemplate TargetType='ToggleButton'>
        <Border x:Name='Bd' BorderThickness='2' BorderBrush='Transparent' Background='Transparent' CornerRadius='{DynamicResource RRow}' Padding='8,5'>
          <ContentPresenter/>
        </Border>
        <ControlTemplate.Triggers>
          <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='Bd' Property='Background' Value='{DynamicResource SurfaceHover}'/></Trigger>
          <Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='Bd' Property='BorderBrush' Value='{DynamicResource TextSecondary}'/></Trigger>
          <Trigger Property='IsChecked' Value='True'>
            <Setter TargetName='Bd' Property='BorderBrush' Value='{DynamicResource Accent}'/>
            <Setter TargetName='Bd' Property='Background' Value='{DynamicResource AccentSoft}'/>
          </Trigger>
          <Trigger Property='IsEnabled' Value='False'><Setter TargetName='Bd' Property='Opacity' Value='0.45'/></Trigger>
        </ControlTemplate.Triggers>
      </ControlTemplate>
    </ToggleButton.Template>
    <DockPanel>
      <Image DockPanel.Dock='Left' Width='32' Height='32' Margin='0,0,12,0' Source='{Binding Icon}'/>
      <TextBlock Text='{Binding Name}' Foreground='{DynamicResource TextPrimary}' VerticalAlignment='Center' TextTrimming='CharacterEllipsis'/>
    </DockPanel>
  </ToggleButton>
</DataTemplate>";

    const string ContainerStyle = @"
<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='ListBoxItem'>
  <Setter Property='Focusable' Value='False'/>
  <Setter Property='HorizontalContentAlignment' Value='Stretch'/>
  <Setter Property='Template'>
    <Setter.Value><ControlTemplate TargetType='ListBoxItem'><ContentPresenter/></ControlTemplate></Setter.Value>
  </Setter>
</Style>";

    static bool IsAdded(StartAppInfo a, IReadOnlyList<PopupItem> existing) => existing.Any(i => i.Kind switch
    {
        ItemKind.StartApp => string.Equals(i.Target, a.AppId, StringComparison.OrdinalIgnoreCase),
        ItemKind.App => a.Target.Length > 0 && i.Args.Length == 0 && string.Equals(i.Target, a.Target, StringComparison.OrdinalIgnoreCase),
        ItemKind.Link => string.Equals(i.Name, a.Name, StringComparison.CurrentCultureIgnoreCase),
        _ => false
    });

    /// <summary>Выбранные приложения или null, если нажали «Отмена». existing — что в попапе уже есть.</summary>
    public static async Task<List<StartAppInfo>?> PickAsync(Window owner, IReadOnlyList<PopupItem>? existing = null)
    {
        Mouse.OverrideCursor = Cursors.Wait;
        List<StartAppInfo> apps;
        try
        {
            AppServices.Instance.AppIcons.Refresh();
            apps = await Task.Run(Collect);
        }
        finally { Mouse.OverrideCursor = null; }

        if (apps.Count == 0)
        {
            Dlg.Show(owner, L.T("ui.could_not_get_the_list_of_apps_from_the_start_menu"), "Folder Popup");
            return null;
        }

        var loader = new Loader(owner.Dispatcher);
        var rows = apps.Select(a => new Row(a, IsAdded(a, existing ?? Array.Empty<PopupItem>()), loader)).ToList();

        var search = new TextBox { Padding = new Thickness(6), Margin = new Thickness(0, 0, 0, 8), ToolTip = L.T("ui.search") };
        AutomationProperties.SetName(search, L.T("ui.search"));
        var all = new CheckBox { Content = L.T("ui.show_all"), VerticalAlignment = VerticalAlignment.Center };

        var view = new ListCollectionView(rows);
        view.Filter = o =>
        {
            var r = (Row)o;
            var q = search.Text.Trim();
            // выбранное остаётся выбранным, даже когда скрыто поиском
            return (all.IsChecked == true || !r.App.IsJunk) && (q.Length == 0 || r.Name.Contains(q, StringComparison.CurrentCultureIgnoreCase));
        };

        var list = new ListBox
        {
            ItemsSource = view,
            ItemTemplate = (DataTemplate)XamlReader.Parse(RowTemplate),
            ItemContainerStyle = (Style)XamlReader.Parse(ContainerStyle),
            Background = System.Windows.Media.Brushes.Transparent,
            BorderThickness = new Thickness(0)
        };
        ScrollViewer.SetHorizontalScrollBarVisibility(list, ScrollBarVisibility.Disabled);
        VirtualizingPanel.SetIsVirtualizing(list, true);
        VirtualizingPanel.SetVirtualizationMode(list, VirtualizationMode.Recycling);
        VirtualizingPanel.SetScrollUnit(list, ScrollUnit.Pixel);
        KeyboardNavigation.SetDirectionalNavigation(list, KeyboardNavigationMode.Contained);

        var ok = new Button { Content = L.T("ui.add"), IsDefault = true, IsEnabled = false, MinWidth = 96, Margin = new Thickness(0, 0, 8, 0) };
        var cancel = new Button { Content = L.T("ui.cancel"), IsCancel = true, MinWidth = 96 };
        void Count()
        {
            int n = rows.Count(r => r.IsSelected);
            ok.IsEnabled = n > 0;
            ok.Content = n > 0 ? L.T("ui.add") + " (" + n + ")" : L.T("ui.add");
        }
        foreach (var r in rows) r.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(Row.IsSelected)) Count(); };
        search.TextChanged += (_, _) => view.Refresh();
        all.Checked += (_, _) => view.Refresh();
        all.Unchecked += (_, _) => view.Refresh();

        var buttons = new DockPanel { Margin = new Thickness(0, 8, 0, 0), LastChildFill = false };
        DockPanel.SetDock(cancel, Dock.Right);
        DockPanel.SetDock(ok, Dock.Right);
        buttons.Children.Add(cancel);
        buttons.Children.Add(ok);
        buttons.Children.Add(all);

        var grid = new Grid { Margin = new Thickness(12) };
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Grid.SetRow(search, 0); Grid.SetRow(list, 1); Grid.SetRow(buttons, 2);
        grid.Children.Add(search); grid.Children.Add(list); grid.Children.Add(buttons);

        var w = new Window
        {
            Title = L.T("ui.choose_apps"), Content = grid, Owner = owner,
            Width = 440, Height = 600, MinWidth = 340, MinHeight = 360, WindowStartupLocation = WindowStartupLocation.CenterOwner
        };
        ok.Click += (_, _) => w.DialogResult = true;
        w.Loaded += (_, _) => search.Focus();

        try
        {
            if (w.ShowDialog() != true) return null;
            return rows.Where(r => r.IsSelected).Select(r => r.App).ToList();
        }
        finally { loader.Stopped = true; }
    }
}
