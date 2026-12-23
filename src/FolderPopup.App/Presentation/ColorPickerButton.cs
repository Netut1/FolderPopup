using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
namespace FolderPopup.Presentation;

// Кнопка выбора цвета: образец и код цвета; по нажатию открывается палитра с полем для своего кода (#RRGGBB)
public class ColorPickerButton : Button
{
    public static readonly DependencyProperty ColorProperty = DependencyProperty.Register(
        nameof(Color), typeof(Color), typeof(ColorPickerButton),
        new FrameworkPropertyMetadata(Colors.White, (d, _) => ((ColorPickerButton)d).UpdateView()));

    public Color Color
    {
        get => (Color)GetValue(ColorProperty);
        set => SetValue(ColorProperty, value);
    }

    // Цвет выбрал пользователь (а не задан из кода)
    public event EventHandler? ColorChanged;

    readonly Border _swatch = new() { Width = 20, Height = 20, CornerRadius = new CornerRadius(7), BorderThickness = new Thickness(1) };
    readonly TextBlock _hex = new() { Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
    readonly Popup _popup;
    readonly TextBox _input = new() { Width = 110, Padding = new Thickness(8, 5, 8, 5), MaxLength = 9 };
    DateTime _closedAt = DateTime.MinValue;

    public bool IsOpen => _popup.IsOpen;

    public ColorPickerButton()
    {
        _swatch.SetResourceReference(Border.BorderBrushProperty, "Divider");
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(_swatch);
        row.Children.Add(_hex);
        Content = row;
        Padding = new Thickness(12, 7, 16, 7);
        HorizontalContentAlignment = HorizontalAlignment.Left;

        _popup = new Popup
        {
            PlacementTarget = this,
            Placement = PlacementMode.Bottom,
            StaysOpen = false,
            AllowsTransparency = true,
            PopupAnimation = PopupAnimation.Fade,
            Child = BuildPalette()
        };
        _popup.Closed += (_, _) => _closedAt = DateTime.Now;
        Click += (_, _) =>
        {
            if ((DateTime.Now - _closedAt).TotalMilliseconds < 250) return;   // нажатие, которое только что закрыло палитру
            _input.Text = Theme.ToHex(Color);
            _popup.IsOpen = true;
        };
        UpdateView();
    }

    void UpdateView()
    {
        _swatch.Background = new SolidColorBrush(Color);
        _hex.Text = Theme.ToHex(Color);
    }

    void Pick(Color c)
    {
        Color = c;
        ColorChanged?.Invoke(this, EventArgs.Empty);
    }

    UIElement BuildPalette()
    {
        var box = new Border { CornerRadius = new CornerRadius(14), BorderThickness = new Thickness(1), Padding = new Thickness(12), Margin = new Thickness(8, 4, 8, 12) };
        box.SetResourceReference(Border.BackgroundProperty, "MenuBg");
        box.SetResourceReference(Border.BorderBrushProperty, "Divider");
        box.SetResourceReference(TextElement.FontFamilyProperty, "UiFont");
        box.SetResourceReference(TextElement.ForegroundProperty, "TextPrimary");
        box.Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 16, ShadowDepth = 3, Opacity = 0.35 };

        var stack = new StackPanel();

        // сетка: 12 оттенков в 8 вариантах яркости, два ряда приглушённых тонов и ряд серых
        const int hues = 12;
        var grid = new UniformGrid { Columns = hues };
        foreach (var l in new[] { 0.92, 0.82, 0.72, 0.62, 0.52, 0.42, 0.32, 0.22 })
            for (int i = 0; i < hues; i++) grid.Children.Add(Swatch(FromHsl(i * 360.0 / hues, 0.75, l)));
        foreach (var l in new[] { 0.72, 0.42 })
            for (int i = 0; i < hues; i++) grid.Children.Add(Swatch(FromHsl(i * 360.0 / hues, 0.32, l)));
        for (int i = 0; i < hues; i++)
        {
            byte g = (byte)Math.Round(255.0 * (hues - 1 - i) / (hues - 1));
            grid.Children.Add(Swatch(Color.FromRgb(g, g, g)));
        }
        stack.Children.Add(grid);

        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 0) };
        row.Children.Add(_input);
        var ok = new Button { Content = "OK", Margin = new Thickness(8, 0, 0, 0), Padding = new Thickness(14, 5, 14, 5) };
        ok.Click += (_, _) => ApplyInput();
        row.Children.Add(ok);
        stack.Children.Add(row);
        _input.KeyDown += (_, e) => { if (e.Key == Key.Enter) { ApplyInput(); e.Handled = true; } };

        box.Child = stack;
        return box;
    }

    void ApplyInput()
    {
        var t = _input.Text.Trim();
        if (!t.StartsWith("#")) t = "#" + t;
        try
        {
            var c = (Color)ColorConverter.ConvertFromString(t);
            Pick(Color.FromRgb(c.R, c.G, c.B));
            _popup.IsOpen = false;
        }
        catch { _input.SelectAll(); }   // неверный код: оставляем поле для исправления
    }

    FrameworkElement Swatch(Color c)
    {
        var b = new Border
        {
            Width = 24, Height = 24, Margin = new Thickness(2), CornerRadius = new CornerRadius(7),
            Background = new SolidColorBrush(c), Cursor = Cursors.Hand, ToolTip = Theme.ToHex(c),
            BorderThickness = new Thickness(1)
        };
        b.SetResourceReference(Border.BorderBrushProperty, "Divider");
        b.MouseLeftButtonUp += (_, _) => { Pick(c); _popup.IsOpen = false; };
        return b;
    }

    static Color FromHsl(double h, double s, double l)
    {
        double c = (1 - Math.Abs(2 * l - 1)) * s;
        double x = c * (1 - Math.Abs(h / 60 % 2 - 1));
        double m = l - c / 2;
        (double r, double g, double b) = h switch
        {
            < 60 => (c, x, 0.0),
            < 120 => (x, c, 0.0),
            < 180 => (0.0, c, x),
            < 240 => (0.0, x, c),
            < 300 => (x, 0.0, c),
            _ => (c, 0.0, x)
        };
        return Color.FromRgb((byte)Math.Round((r + m) * 255), (byte)Math.Round((g + m) * 255), (byte)Math.Round((b + m) * 255));
    }
}
