using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using FolderPopup.Application;

namespace FolderPopup.Presentation;

public static class AppPicker
{
    /// <summary>Окно выбора приложений из меню «Пуск»: поиск и галочки; null, если нажали «Отмена».</summary>
    public static async Task<List<StartAppInfo>?> PickAsync(Window owner)
    {
        Mouse.OverrideCursor = Cursors.Wait;
        IReadOnlyList<StartAppInfo> apps;
        try { apps = await Task.Run(() => AppServices.Instance.StartApps.List()); }
        finally { Mouse.OverrideCursor = null; }

        if (apps.Count == 0)
        {
            Dlg.Show(owner, L.T("Не удалось получить список приложений из меню «Пуск»."), "Folder Popup");
            return null;
        }

        var boxes = apps.Select(a => new CheckBox { Content = a.Name, Tag = a, Margin = new Thickness(2, 3, 2, 3) }).ToList();
        var search = new TextBox { Padding = new Thickness(4), Margin = new Thickness(0, 0, 0, 8), ToolTip = L.T("Поиск") };
        var list = new StackPanel();
        foreach (var b in boxes) list.Children.Add(b);
        var scroll = new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };

        search.TextChanged += (_, _) =>
        {
            var q = search.Text.Trim();
            foreach (var b in boxes)
                b.Visibility = q.Length == 0 || ((StartAppInfo)b.Tag).Name.Contains(q, StringComparison.CurrentCultureIgnoreCase)
                    ? Visibility.Visible : Visibility.Collapsed;   // отмеченные галочки сохраняются и при скрытии
        };

        var ok = new Button { Content = L.T("Добавить"), IsDefault = true, MinWidth = 96, Margin = new Thickness(0, 0, 8, 0) };
        var cancel = new Button { Content = L.T("Отмена"), IsCancel = true, MinWidth = 96 };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 8, 0, 0) };
        buttons.Children.Add(ok);
        buttons.Children.Add(cancel);

        var grid = new Grid { Margin = new Thickness(12) };
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Grid.SetRow(search, 0); Grid.SetRow(scroll, 1); Grid.SetRow(buttons, 2);
        grid.Children.Add(search); grid.Children.Add(scroll); grid.Children.Add(buttons);

        var w = new Window
        {
            Title = L.T("Выберите приложения"), Content = grid, Owner = owner,
            Width = 440, Height = 560, WindowStartupLocation = WindowStartupLocation.CenterOwner
        };
        ok.Click += (_, _) => w.DialogResult = true;
        w.Loaded += (_, _) => search.Focus();

        if (w.ShowDialog() != true) return null;
        return boxes.Where(b => b.IsChecked == true).Select(b => (StartAppInfo)b.Tag).ToList();
    }
}
