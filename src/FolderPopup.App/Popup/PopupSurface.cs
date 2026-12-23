using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
namespace FolderPopup.Presentation;

// Поверхность попапа: как фон рисуется поверх рабочего стола, зависит от стиля.
// Системный фон (акрил или сплошная заливка) задаёт окно, а здесь лежат слои поверх него: тональная подкладка,
// тонкая рамка, блики. Слои не принимают мышь и лежат под содержимым попапа.
internal static class PopupSurface
{
    public static double CornerRadius(StyleDef st) => st.PopupCorner switch { 1 => 0, 3 => 4, _ => 8 };

    static Color W(byte a) => Color.FromArgb(a, 255, 255, 255);
    static Color K(byte a) => Color.FromArgb(a, 0, 0, 0);

    static LinearGradientBrush Grad(Point from, Point to, params (double at, Color c)[] stops)
    {
        var g = new LinearGradientBrush { StartPoint = from, EndPoint = to };
        foreach (var (at, c) in stops) g.GradientStops.Add(new GradientStop(c, at));
        g.Freeze();
        return g;
    }

    public static List<UIElement> Layers(StyleDef st, bool light, double? radius = null)
    {
        var list = new List<UIElement>();
        double r = radius ?? CornerRadius(st);
        var cr = new CornerRadius(r);
        Border Layer(Brush? bg, Brush? border = null, double bw = 0, double inset = 0) => new()
        {
            Background = bg, BorderBrush = border, BorderThickness = new Thickness(bw),
            CornerRadius = inset > 0 ? new CornerRadius(System.Math.Max(0, r - inset)) : cr,
            Margin = new Thickness(inset), IsHitTestVisible = false
        };
        Brush Solid(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }

        switch (st.PopupOverlay)
        {
            case "elevation":   // Material 3: тональная поверхность, акцент слегка подкрашивает заливку
            {
                var a = light ? Color.FromRgb(0x4A, 0x7F, 0xC1) : Color.FromRgb(0x2B, 0x62, 0xB5);
                list.Add(Layer(Solid(Color.FromArgb(light ? (byte)0x1A : (byte)0x2A, a.R, a.G, a.B))));
                break;
            }
            case "stroke":      // Windows 11: тонкая внутренняя рамка
                list.Add(Layer(null, Solid(light ? K(0x2E) : W(0x30)), 1));
                break;
            case "sheen":       // жидкое стекло: верхний блик, светящаяся кромка, мягкий блик в углу
                list.Add(Layer(Grad(new Point(0, 0), new Point(0, 1),
                    (0.0, W(light ? (byte)0x66 : (byte)0x3C)), (0.35, W(0x14)), (0.55, W(0x00)), (1.0, W(light ? (byte)0x24 : (byte)0x10)))));
                var caustic = new RadialGradientBrush { Center = new Point(0.12, 0.0), GradientOrigin = new Point(0.12, 0.0), RadiusX = 0.7, RadiusY = 0.6 };
                caustic.GradientStops.Add(new GradientStop(W(light ? (byte)0x70 : (byte)0x48), 0));
                caustic.GradientStops.Add(new GradientStop(W(0x00), 1));
                caustic.Freeze();
                list.Add(Layer(caustic));
                list.Add(Layer(null, Grad(new Point(0, 0), new Point(1, 1),
                    (0.0, W(0xB4)), (0.35, W(0x30)), (0.65, W(0x18)), (1.0, W(0x78))), 1.5));
                break;
            case "gloss":       // Aero: диагональные блики по стеклу и двойная рамка (тёмная снаружи, светлая внутри)
                list.Add(Layer(Grad(new Point(0, 0), new Point(1, 1),
                    (0.0, W(light ? (byte)0x58 : (byte)0x3A)), (0.30, W(0x12)), (0.31, W(0x00)), (0.55, W(0x00)),
                    (0.56, W(0x16)), (0.72, W(0x00)), (1.0, W(0x00)))));
                list.Add(Layer(null, Solid(K(light ? (byte)0x58 : (byte)0x99)), 1));
                list.Add(Layer(null, Solid(W(light ? (byte)0xB0 : (byte)0x66)), 1, 1));
                break;
        }
        return list;
    }
}
