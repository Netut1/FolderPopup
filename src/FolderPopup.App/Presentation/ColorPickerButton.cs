using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;

namespace FolderPopup.Presentation;

/// <summary>
/// Кнопка выбора цвета с HSV-полем, полосой оттенков и полями HEX/RGB.
/// Все три класса находятся в одном файле, но элементы управления разделены.
/// </summary>
public class ColorPickerButton : Button
{
    public static readonly DependencyProperty ColorProperty =
        DependencyProperty.Register(
            nameof(Color),
            typeof(Color),
            typeof(ColorPickerButton),
            new FrameworkPropertyMetadata(
                Colors.White,
                FrameworkPropertyMetadataOptions.BindsTwoWayByDefault,
                OnColorPropertyChanged));

    public Color Color
    {
        get => (Color)GetValue(ColorProperty);
        set => SetValue(ColorProperty, value);
    }

    /// <summary>Вызывается, когда пользователь меняет выбранный цвет.</summary>
    public event EventHandler? ColorChanged;

    private readonly Border _swatch = new()
    {
        Width = 20,
        Height = 20,
        CornerRadius = new CornerRadius(7),
        BorderThickness = new Thickness(1)
    };

    private readonly TextBlock _hexLabel = new()
    {
        Margin = new Thickness(10, 0, 0, 0),
        VerticalAlignment = VerticalAlignment.Center
    };

    private readonly Popup _popup;

    private readonly HsvColorField _colorField;
    private readonly HueSlider _hueSlider;

    private readonly TextBox _hexInput;
    private readonly TextBox _redInput;
    private readonly TextBox _greenInput;
    private readonly TextBox _blueInput;

    private bool _settingColorFromPicker;
    private bool _syncingText;
    private DateTime _closedAt = DateTime.MinValue;

    public bool IsOpen => _popup.IsOpen;

    public ColorPickerButton()
    {
        _swatch.SetResourceReference(Border.BorderBrushProperty, "Divider");

        var content = new StackPanel
        {
            Orientation = Orientation.Horizontal
        };
        content.Children.Add(_swatch);
        content.Children.Add(_hexLabel);

        Content = content;
        Padding = new Thickness(12, 7, 16, 7);
        HorizontalContentAlignment = HorizontalAlignment.Left;

        _colorField = new HsvColorField
        {
            Width = 230,
            Height = 130,
            Margin = new Thickness(0, 0, 0, 10)
        };

        _hueSlider = new HueSlider
        {
            Width = 230,
            Height = 18,
            Margin = new Thickness(0, 0, 0, 10)
        };

        _hexInput = CreateInput(7);
        _redInput = CreateInput(3);
        _greenInput = CreateInput(3);
        _blueInput = CreateInput(3);

        _colorField.ColorPositionChanged += (_, _) =>
        {
            ApplyPickerColor(HsvToColor(
                _hueSlider.Hue,
                _colorField.Saturation,
                _colorField.Value));
        };

        _hueSlider.HueChanged += (_, _) =>
        {
            _colorField.Hue = _hueSlider.Hue;

            ApplyPickerColor(HsvToColor(
                _hueSlider.Hue,
                _colorField.Saturation,
                _colorField.Value));
        };

        _hexInput.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                ApplyHex();
                e.Handled = true;
            }
        };
        _hexInput.LostFocus += (_, _) => ApplyHex();

        foreach (var input in new[] { _redInput, _greenInput, _blueInput })
        {
            input.KeyDown += (_, e) =>
            {
                if (e.Key == Key.Enter)
                {
                    ApplyRgb();
                    e.Handled = true;
                }
            };
            input.LostFocus += (_, _) => ApplyRgb();
        }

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
            // Не открываем палитру повторно кликом, который только что её закрыл.
            if ((DateTime.Now - _closedAt).TotalMilliseconds < 250)
                return;

            SyncPickerFromColor(Color);
            _popup.IsOpen = true;
        };

        UpdateView();
    }

    private static void OnColorPropertyChanged(
        DependencyObject d,
        DependencyPropertyChangedEventArgs e)
    {
        ((ColorPickerButton)d).UpdateView();
    }

    private TextBox CreateInput(int maxLength)
    {
        var input = new TextBox
        {
            Height = 30,
            MaxLength = maxLength,
            Padding = new Thickness(8, 4, 8, 4),
            VerticalContentAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0),
            BorderThickness = new Thickness(1)
        };

        // Цвета текста и фона берутся из темы приложения,
        // а не из выбранного пользователем цвета.
        input.SetResourceReference(Control.ForegroundProperty, "TextPrimary");
        input.SetResourceReference(Control.BackgroundProperty, "MenuBg");
        input.SetResourceReference(Control.BorderBrushProperty, "Divider");
        input.SetResourceReference(Control.FontFamilyProperty, "UiFont");

        return input;
    }

    private UIElement BuildPalette()
    {
        var box = new Border
        {
            CornerRadius = new CornerRadius(14),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(12),
            Margin = new Thickness(8, 4, 8, 12)
        };

        box.SetResourceReference(Border.BackgroundProperty, "MenuBg");
        box.SetResourceReference(Border.BorderBrushProperty, "Divider");
        box.SetResourceReference(TextElement.FontFamilyProperty, "UiFont");
        box.SetResourceReference(TextElement.ForegroundProperty, "TextPrimary");

        box.Effect = new System.Windows.Media.Effects.DropShadowEffect
        {
            BlurRadius = 16,
            ShadowDepth = 3,
            Opacity = 0.35
        };

        var stack = new StackPanel();

        stack.Children.Add(_colorField);
        stack.Children.Add(_hueSlider);

        _hexInput.Margin = new Thickness(0, 0, 0, 8);
        stack.Children.Add(_hexInput);

        var rgbGrid = new Grid();
        rgbGrid.ColumnDefinitions.Add(new ColumnDefinition());
        rgbGrid.ColumnDefinitions.Add(new ColumnDefinition());
        rgbGrid.ColumnDefinitions.Add(new ColumnDefinition());

        _redInput.Margin = new Thickness(0, 0, 3, 0);
        _greenInput.Margin = new Thickness(3, 0, 3, 0);
        _blueInput.Margin = new Thickness(3, 0, 0, 0);

        Grid.SetColumn(_redInput, 0);
        Grid.SetColumn(_greenInput, 1);
        Grid.SetColumn(_blueInput, 2);

        rgbGrid.Children.Add(CreateRgbCell(_redInput, "R"));
        Grid.SetColumn(rgbGrid.Children[rgbGrid.Children.Count - 1], 0);

        rgbGrid.Children.Add(CreateRgbCell(_greenInput, "G"));
        Grid.SetColumn(rgbGrid.Children[rgbGrid.Children.Count - 1], 1);

        rgbGrid.Children.Add(CreateRgbCell(_blueInput, "B"));
        Grid.SetColumn(rgbGrid.Children[rgbGrid.Children.Count - 1], 2);

        stack.Children.Add(rgbGrid);
        box.Child = stack;

        return box;
    }

    private UIElement CreateRgbCell(TextBox input, string channel)
    {
        input.Padding = new Thickness(21, 4, 6, 4);

        var cell = new Grid();
        cell.Children.Add(input);

        var label = new TextBlock
        {
            Text = channel,
            Margin = new Thickness(7, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Left,
            IsHitTestVisible = false
        };
        label.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondary");

        cell.Children.Add(label);
        return cell;
    }

    private void UpdateView()
    {
        _swatch.Background = new SolidColorBrush(Color);
        _hexLabel.Text = ToHex(Color);

        // Если цвет меняется самим HSV-редактором, его координаты уже точные.
        // Не пересчитываем их из округлённого RGB — иначе маркеры могут дрожать.
        if (!_settingColorFromPicker)
            SyncPickerFromColor(Color);

        SyncTextFields(Color);
    }

    private void ApplyPickerColor(Color color)
    {
        _settingColorFromPicker = true;
        try
        {
            Color = color;
        }
        finally
        {
            _settingColorFromPicker = false;
        }

        // На случай, если WPF не вызвал callback из-за равенства значений.
        _swatch.Background = new SolidColorBrush(Color);
        _hexLabel.Text = ToHex(Color);
        SyncTextFields(Color);

        ColorChanged?.Invoke(this, EventArgs.Empty);
    }

    private void SyncPickerFromColor(Color color)
    {
        ColorToHsv(color, out double hue, out double saturation, out double value);

        // У серого/чёрного цвета оттенок математически не определён.
        // Оставляем предыдущий оттенок, чтобы ползунок не прыгал к красному.
        if (saturation > 0.0001)
            _hueSlider.Hue = hue;

        _colorField.Hue = _hueSlider.Hue;
        _colorField.SetPosition(saturation, value);
    }

    private void SyncTextFields(Color color)
    {
        if (_hexInput is null)
            return;

        _syncingText = true;
        try
        {
            _hexInput.Text = ToHex(color);
            _redInput.Text = color.R.ToString(CultureInfo.InvariantCulture);
            _greenInput.Text = color.G.ToString(CultureInfo.InvariantCulture);
            _blueInput.Text = color.B.ToString(CultureInfo.InvariantCulture);
        }
        finally
        {
            _syncingText = false;
        }
    }

    private void ApplyHex()
    {
        if (_syncingText)
            return;

        string text = _hexInput.Text.Trim();
        if (!text.StartsWith("#", StringComparison.Ordinal))
            text = "#" + text;

        if (text.Length != 7)
        {
            SyncTextFields(Color);
            return;
        }

        try
        {
            var converted = ColorConverter.ConvertFromString(text);
            if (converted is Color parsed)
                SetManuallyEnteredColor(Color.FromRgb(parsed.R, parsed.G, parsed.B));
            else
                SyncTextFields(Color);
        }
        catch
        {
            SyncTextFields(Color);
        }
    }

    private void ApplyRgb()
    {
        if (_syncingText)
            return;

        if (byte.TryParse(_redInput.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out byte r) &&
            byte.TryParse(_greenInput.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out byte g) &&
            byte.TryParse(_blueInput.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out byte b))
        {
            SetManuallyEnteredColor(Color.FromRgb(r, g, b));
        }
        else
        {
            SyncTextFields(Color);
        }
    }

    private void SetManuallyEnteredColor(Color color)
    {
        _settingColorFromPicker = false;
        Color = color;
        ColorChanged?.Invoke(this, EventArgs.Empty);
    }

    private static string ToHex(Color color) =>
        $"#{color.R:X2}{color.G:X2}{color.B:X2}";

    private static Color HsvToColor(double hue, double saturation, double value)
    {
        hue = ((hue % 360) + 360) % 360;
        saturation = Math.Clamp(saturation, 0, 1);
        value = Math.Clamp(value, 0, 1);

        double chroma = value * saturation;
        double x = chroma * (1 - Math.Abs((hue / 60.0 % 2) - 1));
        double m = value - chroma;

        (double r, double g, double b) = hue switch
        {
            < 60 => (chroma, x, 0.0),
            < 120 => (x, chroma, 0.0),
            < 180 => (0.0, chroma, x),
            < 240 => (0.0, x, chroma),
            < 300 => (x, 0.0, chroma),
            _ => (chroma, 0.0, x)
        };

        return Color.FromRgb(
            ToByte((r + m) * 255),
            ToByte((g + m) * 255),
            ToByte((b + m) * 255));
    }

    private static byte ToByte(double value) =>
        (byte)Math.Clamp((int)Math.Round(value), 0, 255);

    private static void ColorToHsv(
        Color color,
        out double hue,
        out double saturation,
        out double value)
    {
        double r = color.R / 255.0;
        double g = color.G / 255.0;
        double b = color.B / 255.0;

        double max = Math.Max(r, Math.Max(g, b));
        double min = Math.Min(r, Math.Min(g, b));
        double delta = max - min;

        hue = 0;

        if (delta > 0)
        {
            if (max == r)
                hue = 60 * (((g - b) / delta) % 6);
            else if (max == g)
                hue = 60 * (((b - r) / delta) + 2);
            else
                hue = 60 * (((r - g) / delta) + 4);
        }

        if (hue < 0)
            hue += 360;

        saturation = max <= 0 ? 0 : delta / max;
        value = max;
    }
}
