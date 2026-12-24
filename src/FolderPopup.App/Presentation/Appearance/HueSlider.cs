using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace FolderPopup.Presentation;

/// <summary>
/// Горизонтальная радужная полоса выбора оттенка.
/// </summary>
public sealed class HueSlider : FrameworkElement
{
    private double _hue;
    private bool _dragging;

    public event EventHandler? HueChanged;

    public double Hue
    {
        get => _hue;
        set
        {
            _hue = Math.Clamp(value, 0, 360);
            InvalidateVisual();
        }
    }

    public HueSlider()
    {
        Focusable = true;
        Cursor = Cursors.Hand;
        SnapsToDevicePixels = true;
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);

        double width = ActualWidth;
        double height = ActualHeight;
        if (width <= 0 || height <= 0)
            return;

        var gradient = new LinearGradientBrush
        {
            StartPoint = new Point(0, 0),
            EndPoint = new Point(1, 0)
        };

        for (int i = 0; i <= 6; i++)
        {
            gradient.GradientStops.Add(
                new GradientStop(ColorFromHsv(i * 60), i / 6.0));
        }

        var rect = new Rect(0, 1, width, Math.Max(1, height - 2));
        dc.DrawRoundedRectangle(gradient, null, rect, height / 2, height / 2);

        double markerX = (_hue / 360.0) * width;
        markerX = Math.Clamp(markerX, 7, Math.Max(7, width - 7));

        var markerRect = new Rect(
            markerX - 6,
            0,
            12,
            height);

        dc.DrawRoundedRectangle(
            new SolidColorBrush(Color.FromArgb(80, 0, 0, 0)),
            new Pen(Brushes.White, 2),
            markerRect,
            4,
            4);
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
        _hue = Math.Clamp(point.X / width, 0, 1) * 360;

        InvalidateVisual();
        HueChanged?.Invoke(this, EventArgs.Empty);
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
