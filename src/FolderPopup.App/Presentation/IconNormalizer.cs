using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Px = (int b, int g, int r, int a);
namespace FolderPopup.Presentation;

// Приводит «маленькие» иконки к общему размеру.
// Некоторые программы имеют только крошечную иконку (16-48 px): Windows рисует её по центру большой
// прозрачной картинки, часто ещё и в тонкой рамке. Здесь рамка и пустые поля отрезаются,
// а сама картинка растягивается так же, как заполняют квадрат обычные иконки.
// Обычные (полноразмерные) иконки возвращаются без изменений.
public static class IconNormalizer
{
    const double Fill = 0.84;        // какую часть квадрата занимает иконка после растягивания
    const double SmallRatio = 0.7;   // содержимое меньше 70% стороны — иконка считается маленькой

    public static BitmapSource Normalize(BitmapSource src, int size)
    {
        try
        {
            var conv = new FormatConvertedBitmap(src, PixelFormats.Pbgra32, null, 0);
            int w = conv.PixelWidth, h = conv.PixelHeight;
            if (w < 8 || h < 8) return src;

            var px = new byte[w * h * 4];
            conv.CopyPixels(px, w * 4, 0);

            var content = FindSmallContent(px, w, h);
            if (content != null) return Render(conv, content.Value, size);

            // Иконка пришла в родном маленьком размере (без рамки): просто растягиваем целиком
            if (Math.Max(w, h) < size * 3 / 4) return Render(conv, new Int32Rect(0, 0, w, h), size, 1.0);
            return src;
        }
        catch { return src; }
    }

    static BitmapSource Render(BitmapSource img, Int32Rect r, int size, double fill = Fill)
    {
        var crop = new CroppedBitmap(img, r);
        double k = size * fill / Math.Max(r.Width, r.Height);
        double dw = r.Width * k, dh = r.Height * k;
        var dv = new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(dv, BitmapScalingMode.Fant);
        using (var dc = dv.RenderOpen())
            dc.DrawImage(crop, new Rect((size - dw) / 2, (size - dh) / 2, dw, dh));
        var rtb = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(dv);
        rtb.Freeze();
        return rtb;
    }

    static Px P(byte[] px, int w, int x, int y)
    {
        int i = (y * w + x) * 4;
        return (px[i], px[i + 1], px[i + 2], px[i + 3]);
    }

    static int Dist(Px a, Px b) =>
        Math.Max(Math.Max(Math.Abs(a.b - b.b), Math.Abs(a.g - b.g)), Math.Max(Math.Abs(a.r - b.r), Math.Abs(a.a - b.a)));

    // Пиксели контура на расстоянии d от края (углы пропускаем: они могут быть скруглены)
    static List<Px>? Ring(byte[] px, int w, int h, int d)
    {
        int x0 = d, y0 = d, x1 = w - 1 - d, y1 = h - 1 - d;
        if (x1 - x0 < 16 || y1 - y0 < 16) return null;
        var pts = new List<Px>();
        for (int x = x0 + 4; x < x1 - 3; x++) { pts.Add(P(px, w, x, y0)); pts.Add(P(px, w, x, y1)); }
        for (int y = y0 + 4; y < y1 - 3; y++) { pts.Add(P(px, w, x0, y)); pts.Add(P(px, w, x1, y)); }
        return pts;
    }

    // Контур «однотонный»: почти все пиксели видимы и мало отличаются друг от друга
    static bool Uniform(List<Px>? pts, out Px avg)
    {
        avg = default;
        if (pts == null || pts.Count == 0) return false;
        var vis = pts.Where(p => p.a >= 24).ToList();
        if (vis.Count < 0.95 * pts.Count) return false;
        if (vis.Max(p => p.b) - vis.Min(p => p.b) > 40) return false;
        if (vis.Max(p => p.g) - vis.Min(p => p.g) > 40) return false;
        if (vis.Max(p => p.r) - vis.Min(p => p.r) > 40) return false;
        if (vis.Max(p => p.a) - vis.Min(p => p.a) > 40) return false;
        avg = ((int)vis.Average(p => p.b), (int)vis.Average(p => p.g), (int)vis.Average(p => p.r), (int)vis.Average(p => p.a));
        return true;
    }

    // Область маленького содержимого (без рамки) или null, если иконку трогать не нужно
    static Int32Rect? FindSmallContent(byte[] px, int w, int h)
    {
        // 1. Тонкая рамка по периметру (1-3 px), отличающаяся от внутренней части
        int inset = 0;
        for (int d = 0; d < 3; d++)
        {
            var pts = Ring(px, w, h, d);
            if (pts == null) break;
            if (!Uniform(pts, out var col)) continue;

            int t = 1;
            while (d + t < 5)
            {
                var more = Ring(px, w, h, d + t);
                if (!Uniform(more, out var c2) || Dist(c2, col) > 24) break;
                t++;
            }
            int ins = d + t;

            // Если внутри тот же цвет, что и у «рамки», это сплошная плитка иконки, а не рамка
            int same = 0, total = 0;
            for (int x = ins + 2; x < w - ins - 2; x += 3)
                for (int y = ins + 2; y < h - ins - 2; y += 3)
                {
                    total++;
                    if (Dist(P(px, w, x, y), col) <= 24) same++;
                }
            if (total > 0 && same > total / 2) break;

            inset = ins;
            break;
        }

        // 2. Фон внутри рамки: должен быть прозрачным, иначе это плитка иконки и её не трогаем
        int x0 = inset, y0 = inset, x1 = w - inset, y1 = h - inset;
        var corners = new[]
        {
            P(px, w, x0 + 1, y0 + 1), P(px, w, x1 - 2, y0 + 1),
            P(px, w, x0 + 1, y1 - 2), P(px, w, x1 - 2, y1 - 2)
        };
        var bg = corners.OrderBy(p => p.a).ThenBy(p => p.b).ThenBy(p => p.g).ThenBy(p => p.r).ElementAt(1);
        if (bg.a >= 24) return null;

        // 3. Границы того, что нарисовано
        int minX = w, minY = h, maxX = -1, maxY = -1;
        for (int y = y0; y < y1; y++)
            for (int x = x0; x < x1; x++)
            {
                var p = P(px, w, x, y);
                if (p.a < 24 || Dist(p, bg) <= 40) continue;
                if (x < minX) minX = x;
                if (x > maxX) maxX = x;
                if (y < minY) minY = y;
                if (y > maxY) maxY = y;
            }
        if (maxX < 0) return null;

        int cw = maxX - minX + 1, ch = maxY - minY + 1;
        if (Math.Max(cw, ch) >= SmallRatio * Math.Min(w, h)) return null;   // обычная иконка
        return new Int32Rect(minX, minY, cw, ch);
    }
}
