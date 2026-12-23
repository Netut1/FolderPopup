using System;
using System.Collections.Generic;
using System.Text;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace FolderPopup.Presentation;

/// <summary>
/// Двумерное HSV-поле: X = насыщенность, Y = яркость.
/// Самостоятельно обрабатывает перетаскивание маркера.
/// </summary>
public sealed class HsvColorField : FrameworkElement
{
    private double _hue;
    private double _saturation = 1;
    private double _value = 1;
    private bool _dragging;

    public event EventHandler? ColorPositionChanged;

    public double Hue
    {
        get => _hue;
        set
        {
            _hue = ((value % 360) + 360) % 360;
            InvalidateVisual();
        }
    }

    public double Saturation => _saturation;
    public double Value => _value;

    public HsvColorField()
    {
        Focusable = true;
        Cursor = Cursors.Cross;
        SnapsToDevicePixels = true;
    }

    public void SetPosition(double saturation, double value)
    {
        _saturation = Math.Clamp(saturation, 0, 1);
        _value = Math.Clamp(value, 0, 1);
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);

        double width = ActualWidth;
        double height = ActualHeight;
        if (width <= 0 || height <= 0)
            return;

        var rect = new Rect(0, 0, width, height);
        var rounded = new RectangleGeometry(rect, 8, 8);

        dc.PushClip(rounded);

        Color pureHue = ColorFromHsv(_hue);
        dc.DrawRectangle(new SolidColorBrush(pureHue), null, rect);

        var whiteBrush = new LinearGradientBrush(
            Colors.White,
            Color.FromArgb(0, 255, 255, 255),
            new Point(0, 0),
            new Point(1, 0));
        dc.DrawRectangle(whiteBrush, null, rect);

        var blackBrush = new LinearGradientBrush(
            Colors.Transparent,
            Colors.Black,
            new Point(0, 0),
            new Point(0, 1));
        dc.DrawRectangle(blackBrush, null, rect);

        dc.Pop();

        // Тень и контур маркера.
        double markerX = _saturation * width;
        double markerY = (1 - _value) * height;
        var marker = new Point(
            Math.Clamp(markerX, 7, Math.Max(7, width - 7)),
            Math.Clamp(markerY, 7, Math.Max(7, height - 7)));

        dc.DrawEllipse(
            Brushes.Transparent,
            new Pen(new SolidColorBrush(Color.FromArgb(100, 0, 0, 0)), 4),
            marker,
            7,
            7);

        dc.DrawEllipse(
            Brushes.Transparent,
            new Pen(Brushes.White, 2),
            marker,
            6,
            6);
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        Focus();
        _dragging = true;
        CaptureMouse();
        UpdateFromPoint(e.GetPosition(this));
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_dragging && e.LeftButton == MouseButtonState.Pressed)
            UpdateFromPoint(e.GetPosition(this));
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (_dragging)
        {
            _dragging = false;
            ReleaseMouseCapture();
            e.Handled = true;
        }
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        _dragging = false;
    }

    private void UpdateFromPoint(Point point)
    {
        double width = Math.Max(1, ActualWidth);
        double height = Math.Max(1, ActualHeight);

        _saturation = Math.Clamp(point.X / width, 0, 1);
        _value = 1 - Math.Clamp(point.Y / height, 0, 1);

        InvalidateVisual();
        ColorPositionChanged?.Invoke(this, EventArgs.Empty);
    }

    private static Color ColorFromHsv(double hue)
    {
        hue = ((hue % 360) + 360) % 360;
        double x = 1 - Math.Abs((hue / 60.0 % 2) - 1);

        (double r, double g, double b) = hue switch
        {
            < 60 => (1.0, x, 0.0),
            < 120 => (x, 1.0, 0.0),
            < 180 => (0.0, 1.0, x),
            < 240 => (0.0, x, 1.0),
            < 300 => (x, 0.0, 1.0),
            _ => (1.0, 0.0, x)
        };

        return Color.FromRgb(
            (byte)Math.Round(r * 255),
            (byte)Math.Round(g * 255),
            (byte)Math.Round(b * 255));
    }
}
