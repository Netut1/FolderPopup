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
        if (on) ok = FolderPopup.Infrastructure.Windows.ExplorerNewMenu.Enable(AppServices.ExePath, L.T("Попап"));
        else FolderPopup.Infrastructure.Windows.ExplorerNewMenu.Disable();
        if (!ok)
        {
            ExplorerBox.IsChecked = !on;
            Dlg.Show(this, L.T("Не удалось изменить меню проводника."), "Folder Popup");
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
        body.Children.Add(Txt(L.T(st.Name), 14, false, FontWeights.SemiBold, new Thickness(0, 0, 0, 3)));
        body.Children.Add(Txt(L.T(st.Description), 11));

        var tile = new Border
        {
            Child = body, Padding = new Thickness(10), Margin = new Thickness(0, 0, 10, 10), Cursor = System.Windows.Input.Cursors.Hand,
            BorderThickness = new Thickness(2), Tag = st.Id, Background = Brushes.Transparent
        };
        tile.SetResourceReference(Border.CornerRadiusProperty, "RCard");
        System.Windows.Automation.AutomationProperties.SetName(tile, L.T(st.Name));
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
        BgPanel.Children.Add(Txt(L.T("Картинка кладётся под содержимое окна. Перед применением показывается предпросмотр. Копия сохраняется в папке программы."), 12, true, null, new Thickness(2, 0, 2, 10)));

        BgPanel.Children.Add(Card(BgRow(L.T("Приложение"), L.T("Главное окно, настройки и диалоги"), Backgrounds.KindApp, () => null, () => L.T("Приложение"))));
        BgPanel.Children.Add(Card(BgRow(L.T("Все попапы"), L.T("Общий фон, если у попапа нет своего"), Backgrounds.KindAll, () => null, () => L.T("Все попапы"))));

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
        void Rebuild() { rowHolder.Content = Sel() == null ? Txt(L.T("Попапов пока нет."), 12) : BgRow(L.T("Отдельный попап"), L.T("Свой фон важнее общего"), "popup", Sel, SelName); }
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
        var empty = Txt(L.T("Нет картинки"), 11);
        empty.HorizontalAlignment = HorizontalAlignment.Center; empty.VerticalAlignment = VerticalAlignment.Center;

        var pick = new Button { Content = L.T("Выбрать…"), Margin = new Thickness(0, 0, 8, 0) };
        var clear = new Button { Content = L.T("Убрать") };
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
                Title = L.T("Картинка на фон"),
                Filter = L.T("Картинки") + "|*.png;*.jpg;*.jpeg;*.bmp;*.gif|" + L.T("Все файлы") + "|*.*"
            };
            if (d.ShowDialog(this) != true) return;
            if (!BackgroundPreview.Confirm(this, d.FileName, kind, targetName)) return;
            Backgrounds.Set(kind, popupId, d.FileName);
            if (kind == Backgrounds.KindApp) Theme.Apply();
            refresh();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        { Dlg.Show(this, ex.Message, "Folder Popup"); }
        finally { _busy = false; }
    }

    // ---------- справка ----------

    void BuildHelpPage()
    {
        HelpPanel.Children.Clear();
        HelpPanel.Children.Add(HelpCard(L.T("Мышь"), new[]
        {
            ("Щелчок по ярлыку на рабочем столе", "Открывает попап рядом с курсором; повторный щелчок закрывает его."),
            ("Щелчок по элементу", "Открывает файл, папку или приложение."),
            ("Правая кнопка мыши", "Меню элемента: переименовать, скрыть, вернуть на рабочий стол, свойства, сжать."),
            ("Перетаскивание на попап", "Добавляет файл, папку или программу. Shift: не переносить файл с рабочего стола."),
            ("Перетаскивание из попапа", "Выносит файл в другую папку или на рабочий стол."),
            ("Колесо мыши", "Листает страницы попапа."),
            ("Значок в трее", "Левая кнопка открывает главное окно, правая показывает меню: отмена последнего действия, настройки, выход."),
        }));
        HelpPanel.Children.Add(HelpCard(L.T("Клавиатура в попапе"), new[]
        {
            ("Стрелки", "Перемещают выбор по ячейкам; на краю страницы листают дальше."),
            ("Enter или Пробел", "Открыть выбранный элемент."),
            ("F2", "Переименовать выбранный элемент."),
            ("Клавиша «Меню» или Shift+F10", "Контекстное меню выбранного элемента."),
            ("Backspace или Alt+←", "Подняться на уровень выше внутри папки."),
            ("Esc", "Подняться на уровень выше; из корня закрывает попап."),
            ("Home, End", "К первой и последней ячейке страницы."),
            ("Page Up, Page Down", "Предыдущая и следующая страница."),
            ("Tab", "Переход между кнопками и ячейками."),
        }));
        HelpPanel.Children.Add(HelpCard(L.T("Главное окно"), new[]
        {
            ("Правая кнопка по попапу или элементу", "Меню действий: переименовать (в том числе файл на диске), удалить, вернуть на рабочий стол."),
            ("Esc", "Свернуть боковую панель."),
            ("Проводник: Создать → Попап", "Быстрое создание попапа из меню правой кнопки (включается в «Основных»)."),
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
