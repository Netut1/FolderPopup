using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
namespace FolderPopup.Presentation;

// Разделы настроек, которые собираются в коде: «Стиль», «Фон», «Справка», а также пункт меню проводника
public partial class SettingsWindow
{
    ComboBox? _bgCombo;
    readonly Dictionary<string, Border> _styleTiles = new();

    // ---------- меню проводника ----------

    void Explorer_Click(object sender, RoutedEventArgs e)
    {
        bool on = ExplorerBox.IsChecked == true;
        bool ok = true;
        if (on) ok = FolderPopup.Infrastructure.Windows.ExplorerNewMenu.Enable(AppServices.ExePath, L.T("ui.popup"));
        else FolderPopup.Infrastructure.Windows.ExplorerNewMenu.Disable();
        if (!ok)
        {
            ExplorerBox.IsChecked = !on;
            Dlg.Show(this, L.T("ui.could_not_change_the_explorer_menu"), "Folder Popup");
            return;
        }
        AppSettings.Current.ExplorerNew = on;
        AppSettings.Current.Save();
    }

    // ---------- стиль ----------

    static TextBlock Txt(string text, double size = 12, bool secondary = true, FontWeight? weight = null, Thickness? margin = null)
    {
        var t = new TextBlock { Text = text, FontSize = size, TextWrapping = TextWrapping.Wrap };
        t.SetResourceReference(TextBlock.ForegroundProperty, secondary ? "TextSecondary" : "TextPrimary");
        if (weight != null) t.FontWeight = weight.Value;
        if (margin != null) t.Margin = margin.Value;
        return t;
    }

    Border Card(UIElement child, Thickness? margin = null)
    {
        var b = new Border { Style = (Style)FindResource("Card"), Child = child, Margin = margin ?? new Thickness(0, 0, 0, 8) };
        return b;
    }

    void BuildStylePage()
    {
        StyleList.Children.Clear();
        _styleTiles.Clear();
        foreach (var st in StyleManager.All) StyleList.Children.Add(MakeStyleTile(st));
        MarkStyle();
    }

    // Плитка стиля: миниатюра с формами этого стиля (карточка, поле, кнопка) в цветах текущей темы
    Border MakeStyleTile(StyleDef st)
    {
        const double k = 0.6;   // миниатюра мельче настоящих элементов
        var card = new Border { Height = 26, CornerRadius = new CornerRadius(Math.Min(13, st.RCard * k)), Margin = new Thickness(0, 0, 0, 6),
                                BorderThickness = new Thickness(st.CardBorderW) };
        card.SetResourceReference(Border.BackgroundProperty, "CardBg");
        card.SetResourceReference(Border.BorderBrushProperty, "Divider");
        var line = new Border { Height = 5, Width = 60, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(10, 0, 0, 0), CornerRadius = new CornerRadius(3) };
        line.SetResourceReference(Border.BackgroundProperty, "TextTertiary");
        card.Child = line;

        var input = new Border { Height = 20, Width = 70, CornerRadius = new CornerRadius(Math.Min(10, st.RInput * k)), BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 8, 0) };
        input.SetResourceReference(Border.BackgroundProperty, "InputBg");
        input.SetResourceReference(Border.BorderBrushProperty, "Divider");
        var btn = new Border { Height = 20, Width = 46, CornerRadius = new CornerRadius(Math.Min(10, st.RButton * k)) };
        btn.SetResourceReference(Border.BackgroundProperty, "Accent");
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(input);
        row.Children.Add(btn);

        var inner = new StackPanel { Margin = new Thickness(8) };
        inner.Children.Add(card);
        inner.Children.Add(row);
        var preview = new Border { CornerRadius = new CornerRadius(Math.Min(16, st.RCard * k)), Child = inner, Margin = new Thickness(0, 0, 0, 10) };
        preview.SetResourceReference(Border.BackgroundProperty, "BgSolid");
        // на миниатюре видны и слои поверхности стиля (блики, рамки), как у настоящего попапа
        preview.Child = null;
        var previewHost = new Grid();
        previewHost.Children.Add(inner);
        foreach (var layer in PopupSurface.Layers(st, Theme.IsLight, Math.Min(16, st.RCard * k))) previewHost.Children.Add(layer);
        preview.Child = previewHost;
        preview.ClipToBounds = true;

        var body = new StackPanel { Width = 214 };
        body.Children.Add(preview);
        body.Children.Add(Txt(L.T(st.NameKey), 14, false, FontWeights.SemiBold, new Thickness(0, 0, 0, 3)));
        body.Children.Add(Txt(L.T(st.DescriptionKey), 11));

        var tile = new Border
        {
            Child = body, Padding = new Thickness(10), Margin = new Thickness(0, 0, 10, 10), Cursor = System.Windows.Input.Cursors.Hand,
            BorderThickness = new Thickness(2), Tag = st.Id, Background = Brushes.Transparent
        };
        tile.SetResourceReference(Border.CornerRadiusProperty, "RCard");
        System.Windows.Automation.AutomationProperties.SetName(tile, L.T(st.NameKey));
        tile.MouseLeftButtonUp += (_, _) =>
        {
            AppSettings.Current.StyleId = st.Id;
            StyleManager.Apply();
            ScheduleSave();
            MarkStyle();
        };
        _styleTiles[st.Id] = tile;
        return tile;
    }

    void MarkStyle()
    {
        foreach (var (id, tile) in _styleTiles)
        {
            if (id == StyleManager.Current.Id) tile.SetResourceReference(Border.BorderBrushProperty, "Accent");
            else tile.SetResourceReference(Border.BorderBrushProperty, "Divider");
        }
    }

    // ---------- фон ----------

    void BuildBackgroundPage()
    {
        BgPanel.Children.Clear();
        BgPanel.Children.Add(Txt(L.T("ui.the_picture_goes_under_the_window_content_a_preview_is_shown_before"), 12, true, null, new Thickness(2, 0, 2, 10)));

        BgPanel.Children.Add(Card(BgRow(L.T("ui.application"), L.T("ui.main_window_settings_and_dialogs"), Backgrounds.KindApp, () => null, () => L.T("ui.application"))));
        BgPanel.Children.Add(Card(BgRow(L.T("ui.all_popups"), L.T("ui.shared_background_when_a_popup_has_none_of_its_own"), Backgrounds.KindAll, () => null, () => L.T("ui.all_popups"))));

        // отдельный попап: выбор попапа и его картинка
        var popups = new List<(string id, string name)>();
        try { foreach (var p in AppServices.Instance.Popups.LoadAll().Popups) popups.Add((p.Id, p.Name)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { App.LogError(ex); }

        var box = new StackPanel();
        _bgCombo = new ComboBox { Width = 260, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 10) };
        foreach (var (id, name) in popups) _bgCombo.Items.Add(new ComboBoxItem { Content = name, Tag = id });
        string? Sel() => (_bgCombo.SelectedItem as ComboBoxItem)?.Tag as string;
        string SelName() => (_bgCombo.SelectedItem as ComboBoxItem)?.Content as string ?? "";
        var rowHolder = new ContentControl();
        void Rebuild() { rowHolder.Content = Sel() == null ? Txt(L.T("ui.background.popup_picker.empty"), 12) : BgRow(L.T("ui.single_popup"), L.T("ui.a_popups_own_background_takes_priority_over_the_shared_one"), "popup", Sel, SelName); }
        _bgCombo.SelectionChanged += (_, _) => Rebuild();
        box.Children.Add(_bgCombo);
        box.Children.Add(rowHolder);
        BgPanel.Children.Add(Card(box));
        if (_bgCombo.Items.Count > 0) _bgCombo.SelectedIndex = 0; else Rebuild();
    }

    // Строка с миниатюрой текущей картинки и кнопками «Выбрать» и «Убрать»
    UIElement BgRow(string title, string hint, string kind, Func<string?> popupId, Func<string> targetName)
    {
        var thumb = new Border { Width = 112, Height = 64, BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 14, 0), ClipToBounds = true };
        thumb.SetResourceReference(Border.CornerRadiusProperty, "RTitleBtn");
        thumb.SetResourceReference(Border.BorderBrushProperty, "Divider");
        var empty = Txt(L.T("ui.no_picture"), 11);
        empty.HorizontalAlignment = HorizontalAlignment.Center; empty.VerticalAlignment = VerticalAlignment.Center;

        var pick = new Button { Content = L.T("ui.choose"), Margin = new Thickness(0, 0, 8, 0) };
        var clear = new Button { Content = L.T("ui.remove") };
        clear.SetResourceReference(Control.ForegroundProperty, "Danger");

        void Refresh()
        {
            var path = Backgrounds.Get(kind, popupId());
            bool has = !string.IsNullOrEmpty(path) && File.Exists(path);
            thumb.Background = Brushes.Transparent;
            thumb.Child = empty;
            if (has)
            {
                try { thumb.Background = new ImageBrush(Backgrounds.Load(path, 240)) { Stretch = Stretch.UniformToFill }; thumb.Child = null; }
                catch (Exception ex) when (ex is IOException or NotSupportedException or InvalidOperationException) { has = false; }
            }
            clear.IsEnabled = has;
        }

        pick.Click += (_, _) => PickBackground(kind, popupId(), targetName(), Refresh);
        clear.Click += (_, _) =>
        {
            Backgrounds.Clear(kind, popupId());
            if (kind == Backgrounds.KindApp) Theme.Apply();
            Refresh();
        };

        var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        texts.Children.Add(Txt(title, 14, false, FontWeights.SemiBold));
        texts.Children.Add(Txt(hint, 11, true, null, new Thickness(0, 2, 0, 10)));
        var btns = new StackPanel { Orientation = Orientation.Horizontal };
        btns.Children.Add(pick); btns.Children.Add(clear);
        texts.Children.Add(btns);

        var g = new StackPanel { Orientation = Orientation.Horizontal };
        g.Children.Add(thumb);
        g.Children.Add(texts);
        Refresh();
        return g;
    }

    void PickBackground(string kind, string? popupId, string targetName, Action refresh)
    {
        if (kind == "popup" && popupId == null) return;
        _busy = true;   // окно выбора файла и предпросмотр не должны закрыть настройки
        try
        {
            var d = new OpenFileDialog
            {
                Title = L.T("ui.background_image"),
                Filter = L.T("ui.images") + "|*.png;*.jpg;*.jpeg;*.bmp;*.gif|" + L.T("ui.all_files") + "|*.*"
            };
            if (d.ShowDialog(this) != true) return;
            if (!BackgroundPreview.Confirm(this, d.FileName, kind, targetName)) return;
            Backgrounds.Set(kind, popupId, d.FileName);
            if (kind == Backgrounds.KindApp) Theme.Apply();
            refresh();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        { Dlg.Show(this, ErrorText.Of(ex), "Folder Popup"); }
        finally { _busy = false; }
    }

    // ---------- справка ----------

    void BuildHelpPage()
    {
        HelpPanel.Children.Clear();
        HelpPanel.Children.Add(HelpCard(L.T("ui.mouse"), new[]
        {
            ("ui.help.mouse.desktop_shortcut_click", "ui.help.mouse.desktop_shortcut_click.description"),
            ("ui.help.mouse.item_click", "ui.help.mouse.item_click.description"),
            ("ui.help.mouse.right_click", "ui.help.mouse.right_click.description"),
            ("ui.help.mouse.drag_to_popup", "ui.help.mouse.drag_to_popup.description"),
            ("ui.help.mouse.drag_from_popup", "ui.help.mouse.drag_from_popup.description"),
            ("ui.help.mouse.wheel", "ui.help.mouse.wheel.description"),
            ("ui.help.mouse.tray_icon", "ui.help.mouse.tray_icon.description"),
        }));
        HelpPanel.Children.Add(HelpCard(L.T("ui.keyboard_in_a_popup"), new[]
        {
            ("ui.help.keyboard.arrows", "ui.help.keyboard.arrows.description"),
            ("ui.help.keyboard.enter_space", "ui.help.keyboard.enter_space.description"),
            ("ui.help.keyboard.f2", "ui.help.keyboard.f2.description"),
            ("ui.help.keyboard.context_menu", "ui.help.keyboard.context_menu.description"),
            ("ui.help.keyboard.backspace", "ui.help.keyboard.backspace.description"),
            ("ui.help.keyboard.escape", "ui.help.keyboard.escape.description"),
            ("ui.help.keyboard.home_end", "ui.help.keyboard.home_end.description"),
            ("ui.help.keyboard.page_navigation", "ui.help.keyboard.page_navigation.description"),
            ("ui.help.keyboard.tab", "ui.help.keyboard.tab.description"),
        }));
        HelpPanel.Children.Add(HelpCard(L.T("ui.main_window"), new[]
        {
            ("ui.help.main_window.right_click", "ui.help.main_window.right_click.description"),
            ("ui.help.main_window.escape", "ui.help.main_window.escape.description"),
            ("ui.help.main_window.explorer", "ui.help.main_window.explorer.description"),
        }));
    }

    Border HelpCard(string title, (string key, string text)[] rows)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(230) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        int r = 0;
        foreach (var (k, t) in rows)
        {
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var key = Txt(L.T(k), 12, false, FontWeights.SemiBold, new Thickness(0, 0, 12, 8));
            var text = Txt(L.T(t), 12, true, null, new Thickness(0, 0, 0, 8));
            Grid.SetRow(key, r); Grid.SetRow(text, r); Grid.SetColumn(text, 1);
            grid.Children.Add(key); grid.Children.Add(text);
            r++;
        }
        var stack = new StackPanel();
        stack.Children.Add(Txt(title, 14, false, FontWeights.SemiBold, new Thickness(0, 0, 0, 10)));
        stack.Children.Add(grid);
        return Card(stack);
    }
}
