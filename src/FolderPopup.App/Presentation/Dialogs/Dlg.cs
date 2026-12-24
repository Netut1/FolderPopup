using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
namespace FolderPopup.Presentation;

// Окна уведомлений и вопросов в стиле программы (вместо системного MessageBox).
// Все такие окна сами получают фокус, а если фокус потерян (клик мимо, переключение окна) - закрываются как «Отмена».
public static class Dlg
{
    // Общее поведение для любых наших окон-диалогов: автофокус и закрытие при потере фокуса
    public static void Attach(Window w)
    {
        bool closing = false;
        w.Loaded += (_, _) =>
        {
            try { w.Activate(); w.Focus(); } catch { }
        };
        w.Closing += (_, _) => closing = true;
        w.Deactivated += (_, _) =>
        {
            if (closing) return;
            // Закрываем после завершения текущего сообщения, чтобы не мешать выбору кнопки
            w.Dispatcher.BeginInvoke(new Action(() =>
            {
                if (closing || w.IsActive) return;
                try { w.Close(); } catch { }
            }), System.Windows.Threading.DispatcherPriority.Background);
        };
    }

    static bool CanOwn(Window? o) => o != null && o.IsLoaded && o.IsVisible;

    public static MessageBoxResult Show(string text, string caption) =>
        Show(null, text, caption, MessageBoxButton.OK, MessageBoxImage.None);

    public static MessageBoxResult Show(Window? owner, string text, string caption) =>
        Show(owner, text, caption, MessageBoxButton.OK, MessageBoxImage.None);

    public static MessageBoxResult Show(Window? owner, string text, string caption,
        MessageBoxButton buttons, MessageBoxImage image)
    {
        var result = buttons == MessageBoxButton.OK ? MessageBoxResult.OK : MessageBoxResult.Cancel;
        if (buttons == MessageBoxButton.YesNo) result = MessageBoxResult.No;

        // Значок по типу сообщения
        string glyph = "";
        string brushKey = "Accent";
        switch (image)
        {
            case MessageBoxImage.Warning: glyph = ""; brushKey = "Danger"; break;
            case MessageBoxImage.Error: glyph = ""; brushKey = "Danger"; break;
            case MessageBoxImage.Question: glyph = ""; break;
            case MessageBoxImage.Information: glyph = ""; break;
        }

        var body = new StackPanel { Orientation = Orientation.Horizontal };
        if (glyph.Length > 0)
        {
            var ic = new TextBlock
            {
                Text = glyph,
                FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
                FontSize = 26,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 0, 14, 0)
            };
            if (System.Windows.Application.Current?.TryFindResource(brushKey) is Brush br) ic.Foreground = br;
            body.Children.Add(ic);
        }
        var tb = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, MaxWidth = 380, VerticalAlignment = VerticalAlignment.Center };
        var scroll = new ScrollViewer
        {
            Content = tb,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            MaxHeight = 320,
            Margin = new Thickness(0, 0, 0, 0)
        };
        body.Children.Add(scroll);

        var panel = new StackPanel { Margin = new Thickness(20), MinWidth = 320 };
        body.Margin = new Thickness(0, 0, 0, 18);
        panel.Children.Add(body);

        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        panel.Children.Add(row);

        var w = new Window
        {
            Title = string.IsNullOrEmpty(caption) ? "Folder Popup" : caption,
            Content = panel,
            SizeToContent = SizeToContent.WidthAndHeight,
            ResizeMode = ResizeMode.NoResize,
            ShowInTaskbar = !CanOwn(owner),
            Topmost = !CanOwn(owner) || owner!.Topmost
        };
        if (CanOwn(owner)) { w.Owner = owner; w.WindowStartupLocation = WindowStartupLocation.CenterOwner; }
        else w.WindowStartupLocation = WindowStartupLocation.CenterScreen;

        void Add(string label, MessageBoxResult r, bool def, bool cancel)
        {
            var b = new Button { Content = label, MinWidth = 96, IsDefault = def, IsCancel = cancel };
            if (row.Children.Count > 0) b.Margin = new Thickness(8, 0, 0, 0);
            b.Click += (_, _) => { result = r; w.Close(); };
            row.Children.Add(b);
        }
        switch (buttons)
        {
            case MessageBoxButton.OK:
                Add(L.T("ui.ok"), MessageBoxResult.OK, true, true); break;
            case MessageBoxButton.OKCancel:
                Add(L.T("ui.ok"), MessageBoxResult.OK, true, false);
                Add(L.T("ui.cancel"), MessageBoxResult.Cancel, false, true); break;
            case MessageBoxButton.YesNo:
                Add(L.T("ui.yes"), MessageBoxResult.Yes, true, false);
                Add(L.T("ui.no"), MessageBoxResult.No, false, true); break;
            case MessageBoxButton.YesNoCancel:
                Add(L.T("ui.yes"), MessageBoxResult.Yes, true, false);
                Add(L.T("ui.no"), MessageBoxResult.No, false, false);
                Add(L.T("ui.cancel"), MessageBoxResult.Cancel, false, true); break;
        }

        Attach(w);
        w.ShowDialog();
        return result;
    }
}
