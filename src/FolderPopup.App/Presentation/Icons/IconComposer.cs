using System;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using FolderPopup.Application;

namespace FolderPopup.Presentation;

/// <summary>Из найденных пикселей делает квадратную картинку. Ничего не угадывает: только размер, поля и плашка.</summary>
public static class IconComposer
{
    const double Fill = 0.84;      // такую часть квадрата занимает значок с большими пустыми полями
    const double Enough = 0.86;    // значок не меньше этого оставляем как есть

    public static BitmapSource FromPixels(PixelImage px, int size, bool plateForWhite = false)
    {
        var src = BitmapSource.Create(px.Width, px.Height, 96, 96, PixelFormats.Bgra32, null, px.Bgra, px.Width * 4);
        if (!px.TryBounds(out var x, out var y, out var w, out var h)) { src.Freeze(); return src; }

        bool plate = plateForWhite && px.IsWhiteGlyph();
        double side = Math.Max(px.Width, px.Height);
        BitmapSource part = src;
        double fill = plate ? 0.68 : 1.0;
        if (plate || Math.Max(w, h) < Enough * side)
        {
            part = new CroppedBitmap(src, new Int32Rect(x, y, w, h));
            if (!plate) fill = Fill;
        }
        double k = size * fill / Math.Max(part.PixelWidth, part.PixelHeight);
        double dw = part.PixelWidth * k, dh = part.PixelHeight * k;

        return Draw(size, dc =>
        {
            if (plate)
            {
                var accent = SystemParameters.WindowGlassColor;
                accent.A = 255;
                dc.DrawRoundedRectangle(new SolidColorBrush(accent), null, new Rect(size * 0.04, size * 0.04, size * 0.92, size * 0.92), size * 0.18, size * 0.18);
            }
            dc.DrawImage(part, new Rect((size - dw) / 2, (size - dh) / 2, dw, dh));
        });
    }

    /// <summary>PNG из пакета приложения Store.</summary>
    public static PixelImage? ReadFile(string path)
    {
        try
        {
            using var stream = File.OpenRead(path);
            var frame = BitmapDecoder.Create(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames[0];
            var bgra = new FormatConvertedBitmap(frame, PixelFormats.Bgra32, null, 0);
            var data = new byte[bgra.PixelWidth * bgra.PixelHeight * 4];
            bgra.CopyPixels(data, bgra.PixelWidth * 4, 0);
            return new PixelImage(bgra.PixelWidth, bgra.PixelHeight, data);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException or FileFormatException) { return null; }
    }

    /// <summary>Плитка с первой буквой: когда настоящего значка нет, пустого места не остаётся.</summary>
    public static BitmapSource Letter(string name, int size)
    {
        var text = "?";
        foreach (var c in name)
            if (char.IsLetterOrDigit(c)) { text = char.ToUpper(c, CultureInfo.CurrentCulture).ToString(); break; }

        uint hash = 2166136261;
        foreach (var c in name) hash = (hash ^ c) * 16777619;
        Color[] palette =
        {
            Color.FromRgb(0x4C, 0x6E, 0xF5), Color.FromRgb(0x12, 0x8C, 0x7E), Color.FromRgb(0xC2, 0x55, 0x1F),
            Color.FromRgb(0x8E, 0x44, 0xAD), Color.FromRgb(0xB0, 0x3A, 0x5B), Color.FromRgb(0x5D, 0x6D, 0x7E)
        };
        var back = new SolidColorBrush(palette[hash % (uint)palette.Length]);

        return Draw(size, dc =>
        {
            dc.DrawRoundedRectangle(back, null, new Rect(size * 0.08, size * 0.08, size * 0.84, size * 0.84), size * 0.18, size * 0.18);
            var ft = new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
                new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal),
                size * 0.46, Brushes.White, 1.0);
            dc.DrawText(ft, new Point((size - ft.Width) / 2, (size - ft.Height) / 2));
        });
    }

    static BitmapSource Draw(int size, Action<DrawingContext> draw)
    {
        var dv = new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(dv, BitmapScalingMode.HighQuality);
        using (var dc = dv.RenderOpen()) draw(dc);
        var rtb = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(dv);
        rtb.Freeze();
        return rtb;
    }
}
