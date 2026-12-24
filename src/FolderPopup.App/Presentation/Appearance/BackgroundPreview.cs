using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Controls.Primitives;
namespace FolderPopup.Presentation;

// Предпросмотр фона перед применением: макет окна приложения или попапа с выбранной картинкой
public static class BackgroundPreview
{
    // true, если пользователь согласен применить картинку; при ошибке чтения картинки показывает сообщение и возвращает false
    public static bool Confirm(Window owner, string file, string kind, string targetName)
    {
        ImageSource img;
        try { img = Backgrounds.Load(file, 900); }
        catch (Exception ex) when (ex is System.IO.IOException or NotSupportedException or InvalidOperationException or UnauthorizedAccessException)
        {
            Dlg.Show(owner, L.T("ui.could_not_open_the_picture") + "\n" + ErrorText.Of(ex), "Folder Popup");
            return false;
        }

        bool app = kind == Backgrounds.KindApp;
        bool light = Theme.IsLight;
        var fg = new SolidColorBrush(Theme.TextColorValue);

        var mock = new Grid { Width = 420, Height = 250, ClipToBounds = true };
        mock.Children.Add(new Border { Background = new ImageBrush(img) { Stretch = Stretch.UniformToFill } });

        if (app)
        {
            // окно приложения: картинка видна между карточками, как в настоящем окне
            var head = new Border { Height = 42, Margin = new Thickness(10, 10, 10, 0), VerticalAlignment = VerticalAlignment.Top };
            head.SetResourceReference(Border.BackgroundProperty, "CardBg");
            head.SetResourceReference(Border.CornerRadiusProperty, "RHeader");
            head.Child = new TextBlock { Text = "Folder Popup", Foreground = fg, FontWeight = FontWeights.SemiBold, Margin = new Thickness(14, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            var list = new Border { Margin = new Thickness(10, 62, 10, 10) };
            list.SetResourceReference(Border.BackgroundProperty, "CardBg");
            list.SetResourceReference(Border.CornerRadiusProperty, "RCard");
            var rows = new StackPanel { Margin = new Thickness(14, 12, 14, 0) };
            for (int i = 0; i < 4; i++)
                rows.Children.Add(new TextBlock { Text = L.T("ui.popup") + " " + (i + 1), Foreground = fg, Margin = new Thickness(0, 0, 0, 10) });
            list.Child = rows;
            mock.Children.Add(head);
            mock.Children.Add(list);
        }
        else
        {
            // попап: вуаль для читаемости и сетка ячеек
            mock.Children.Add(new Border { Background = new SolidColorBrush(light ? Color.FromArgb(0x88, 255, 255, 255) : Color.FromArgb(0x88, 0, 0, 0)) });
            var grid = new UniformGrid { Columns = 4, Rows = 2, Margin = new Thickness(24, 44, 24, 20) };
            for (int i = 0; i < 8; i++)
            {
                var dot = new Border { Width = 40, Height = 40, Margin = new Thickness(0, 0, 0, 4), Background = new SolidColorBrush(Color.FromArgb(0x55, Theme.TextColorValue.R, Theme.TextColorValue.G, Theme.TextColorValue.B)) };
                dot.SetResourceReference(Border.CornerRadiusProperty, "RCell");
                var cell = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
                cell.Children.Add(dot);
                cell.Children.Add(new TextBlock { Text = "· · ·", Foreground = fg, HorizontalAlignment = HorizontalAlignment.Center, FontSize = 11 });
                grid.Children.Add(cell);
            }
            mock.Children.Add(new TextBlock { Text = targetName, Foreground = fg, FontWeight = FontWeights.SemiBold, Margin = new Thickness(24, 14, 24, 0), VerticalAlignment = VerticalAlignment.Top });
            mock.Children.Add(grid);
        }

        var frame = new Border { Child = mock, Margin = new Thickness(0, 0, 0, 16), BorderThickness = new Thickness(1) };
        frame.SetResourceReference(Border.CornerRadiusProperty, "RCard");
        frame.SetResourceReference(Border.BorderBrushProperty, "Divider");
        frame.Clip = new RectangleGeometry(new Rect(0, 0, 422, 252), 14, 14);

        var ok = new Button { Content = L.T("ui.apply"), IsDefault = true, MinWidth = 110, Margin = new Thickness(0, 0, 8, 0) };
        var cancel = new Button { Content = L.T("ui.cancel"), IsCancel = true, MinWidth = 96 };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        buttons.Children.Add(ok); buttons.Children.Add(cancel);

        var panel = new StackPanel { Margin = new Thickness(20) };
        var head2 = new TextBlock { Text = L.T("ui.the_background_will_look_like_this") + " " + targetName, Margin = new Thickness(0, 0, 0, 12), TextWrapping = TextWrapping.Wrap, MaxWidth = 420 };
        panel.Children.Add(head2);
        panel.Children.Add(frame);
        panel.Children.Add(buttons);

        var w = new Window
        {
            Title = L.T("ui.background_preview"), Content = panel, Owner = owner, SizeToContent = SizeToContent.WidthAndHeight,
            ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, Topmost = owner.Topmost,
            WindowStartupLocation = WindowStartupLocation.CenterOwner
        };
        ok.Click += (_, _) => w.DialogResult = true;
        Dlg.Attach(w);
        return w.ShowDialog() == true;
    }
}
