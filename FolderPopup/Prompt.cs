using System.Windows;
using System.Windows.Controls;
namespace FolderPopup;

public static class Prompt
{
    // Возвращает введённый текст или null, если нажали «Отмена»
    public static string? Ask(Window owner, string title, string initial = "")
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
            Topmost = owner.Topmost,
            WindowStartupLocation = WindowStartupLocation.CenterOwner
        };
        ok.Click += (_, _) => w.DialogResult = true;
        w.Loaded += (_, _) => { tb.Focus(); tb.SelectAll(); };
        return w.ShowDialog() == true ? tb.Text.Trim() : null;
    }
}
