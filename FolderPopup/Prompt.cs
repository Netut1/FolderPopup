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
            MinWidth = 300,
            Padding = new Thickness(4),
            Margin = new Thickness(0, 0, 0, 12)
        };
        var ok = new Button
        {
            Content = "OK",
            IsDefault = true,
            MinWidth = 80,
            Padding = new Thickness(8, 4, 8, 4),
            Margin = new Thickness(0, 0, 8, 0)
        };
        var cancel = new Button
        {
            Content = "Отмена",
            IsCancel = true,
            MinWidth = 80,
            Padding = new Thickness(8, 4, 8, 4)
        };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        buttons.Children.Add(ok);
        buttons.Children.Add(cancel);

        var panel = new StackPanel { Margin = new Thickness(16) };
        panel.Children.Add(tb);
        panel.Children.Add(buttons);

        var w = new Window
        {
            Title = title,
            Content = panel,
            Owner = owner,
            SizeToContent = SizeToContent.WidthAndHeight,
            ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = WindowStartupLocation.CenterOwner
        };
        ok.Click += (_, _) => w.DialogResult = true;
        w.Loaded += (_, _) => { tb.Focus(); tb.SelectAll(); };
        return w.ShowDialog() == true ? tb.Text.Trim() : null;
    }
}
