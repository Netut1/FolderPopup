using System.Windows;
using System.Windows.Controls;
namespace FolderPopup.Presentation;

public static class Prompt
{
    // Возвращает введённый текст или null, если нажали «Отмена»
    public static string? Ask(Window? owner, string title, string initial = "")
    {
        var tb = new TextBox
        {
            Text = initial,
            MinWidth = 320,
            Padding = new Thickness(8, 6, 8, 6),
            Margin = new Thickness(0, 0, 0, 16)
        };

        // Кнопки как везде в программе: стиль «таблетка» из Styles.xaml с обычными отступами (16,8)
        var ok = new Button { Content = L.T("OK"), IsDefault = true, MinWidth = 96, Margin = new Thickness(0, 0, 8, 0) };
        var cancel = new Button { Content = L.T("Отмена"), IsCancel = true, MinWidth = 96 };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        buttons.Children.Add(ok);
        buttons.Children.Add(cancel);

        var panel = new StackPanel { Margin = new Thickness(20) };
        panel.Children.Add(tb);
        panel.Children.Add(buttons);

        var w = new Window
        {
            Title = title,
            Content = panel,
            Owner = owner,
            SizeToContent = SizeToContent.WidthAndHeight,
            ResizeMode = ResizeMode.NoResize,
            ShowInTaskbar = false,
            Topmost = owner?.Topmost ?? true,
            WindowStartupLocation = owner != null ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen
        };
        ok.Click += (_, _) => w.DialogResult = true;
        w.Loaded += (_, _) => { tb.Focus(); tb.SelectAll(); if (owner == null) w.Activate(); };
        Dlg.Attach(w);
        return w.ShowDialog() == true ? tb.Text.Trim() : null;
    }

    /// <summary>
    /// Переименование с проверкой имени. offerDisk: показать флажок «и на диске» (его состояние запоминается).
    /// Возвращает новое имя или null; onDisk сообщает, нужно ли переименовать и сам файл или папку.
    /// </summary>
    public static string? AskRename(Window owner, string title, string initial, bool offerDisk, out bool onDisk)
    {
        var st = AppSettings.Current;
        var tb = new TextBox { Text = initial, MinWidth = 340, Padding = new Thickness(8, 6, 8, 6), Margin = new Thickness(0, 0, 0, 10) };
        var err = new TextBlock { Foreground = System.Windows.Media.Brushes.IndianRed, TextWrapping = TextWrapping.Wrap,
                                  Margin = new Thickness(0, 0, 0, 10), Visibility = Visibility.Collapsed, MaxWidth = 340 };
        var cb = new CheckBox
        {
            Content = L.T("Переименовать и на диске"), IsChecked = offerDisk && st.RenameOnDisk,
            Margin = new Thickness(0, 0, 0, 6), Visibility = offerDisk ? Visibility.Visible : Visibility.Collapsed
        };
        var hint = new TextBlock
        {
            Text = L.T("Изменится имя самого файла или папки. Ссылки во всех попапах обновятся, действие можно отменить."),
            TextWrapping = TextWrapping.Wrap, Opacity = 0.65, FontSize = 11.5, MaxWidth = 340,
            Margin = new Thickness(0, 0, 0, 14), Visibility = offerDisk ? Visibility.Visible : Visibility.Collapsed
        };

        var ok = new Button { Content = L.T("OK"), IsDefault = true, MinWidth = 96, Margin = new Thickness(0, 0, 8, 0) };
        var cancel = new Button { Content = L.T("Отмена"), IsCancel = true, MinWidth = 96 };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        buttons.Children.Add(ok);
        buttons.Children.Add(cancel);

        var panel = new StackPanel { Margin = new Thickness(20) };
        panel.Children.Add(tb); panel.Children.Add(err); panel.Children.Add(cb); panel.Children.Add(hint); panel.Children.Add(buttons);

        var w = new Window
        {
            Title = title, Content = panel, Owner = owner, SizeToContent = SizeToContent.WidthAndHeight,
            ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, Topmost = owner.Topmost,
            WindowStartupLocation = WindowStartupLocation.CenterOwner
        };
        bool disk = false;
        ok.Click += (_, _) =>
        {
            var name = tb.Text.Trim();
            disk = offerDisk && cb.IsChecked == true;
            string? problem = name.Length == 0 ? L.T("Название не должно быть пустым.")
                : disk && FolderPopup.Domain.PopupName.CheckFileName(name) != FolderPopup.Domain.NameProblem.None
                    ? L.T("Для имени файла нельзя использовать символы \\ / : * ? \" < > | и зарезервированные имена.") : null;
            if (problem != null) { err.Text = problem; err.Visibility = Visibility.Visible; return; }
            w.DialogResult = true;
        };
        w.Loaded += (_, _) => { tb.Focus(); tb.SelectAll(); };
        Dlg.Attach(w);
        var res = w.ShowDialog() == true ? tb.Text.Trim() : null;
        onDisk = res != null && disk;
        if (res != null && offerDisk) { st.RenameOnDisk = disk; st.Save(); }
        return res;
    }
}
