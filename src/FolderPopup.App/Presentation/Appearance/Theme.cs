using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Serialization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
namespace FolderPopup.Presentation;

// Пресет оформления: шрифт, цвет текста, заливка окна (градиент или один цвет), цвет значков, картинка на фон
public class ThemePreset
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..8];
    public string Name { get; set; } = "";
    public string Font { get; set; } = "";              // пусто = шрифт по умолчанию
    public string TextColor { get; set; } = "#FFFFFF";
    public string FillMode { get; set; } = "gradient";  // gradient | solid
    public string Color1 { get; set; } = "#1C212B";
    public string Color2 { get; set; } = "#142259";
    public string IconColor { get; set; } = "#E5EAF3";
    public string Image { get; set; } = "";             // путь к картинке для фона (необязательно)

    [JsonIgnore] public bool Builtin { get; set; }
    [JsonIgnore] public string DisplayKey { get; set; } = "";
    [JsonIgnore] public string DisplayName => Builtin ? L.T(DisplayKey) : Name;

    public ThemePreset Copy() => new()
    {
        Name = Name, Font = Font, TextColor = TextColor, FillMode = FillMode,
        Color1 = Color1, Color2 = Color2, IconColor = IconColor, Image = Image
    };
}

public static class Theme
{
    // Два встроенных пресета: тёмный (по мотивам панели задач Windows 11) и светлый (как в конвертере)
    public static readonly ThemePreset Dark = new()
    {
        Id = "dark", Name = "Dark", DisplayKey = "ui.dark", Builtin = true, TextColor = "#FFFFFF", FillMode = "gradient",
        Color1 = "#1C212B", Color2 = "#142259", IconColor = "#E5EAF3"
    };

    public static readonly ThemePreset Light = new()
    {
        Id = "light", Name = "Light", DisplayKey = "ui.light", Builtin = true, TextColor = "#0F172A", FillMode = "gradient",
        Color1 = "#E0F2FE", Color2 = "#BAE6FD", IconColor = "#1E293B"
    };

    // «Стандартный» пресет: цвета берутся из тёмной или светлой темы по выбранному режиму
    public static readonly ThemePreset Standard = new() { Id = "standard", Name = "Standard", DisplayKey = "ui.standard", Builtin = true };

    public static ThemePreset Current { get; private set; } = Dark;
    public static bool IsLight { get; private set; }               // выбранная тема светлая (по яркости заливки)
    public static Color TextColorValue { get; private set; } = Colors.White;

    // Единый список без деления на светлые и тёмные: «Стандартный» и свои пресеты
    public static IEnumerable<ThemePreset> All => new[] { Standard }.Concat(AppSettings.Current.Themes);

    public static event Action? Applied;

    // Режим темы: true = светлая. auto следует настройке Windows
    public static bool ModeIsLight()
    {
        var m = AppSettings.Current.ThemeMode;
        return m == "light" || (m != "dark" && SystemIsLight);
    }

    // Перенос настроек версии 1.3: выбранный тёмный/светлый пресет становится режимом, картинка пресета — фоном приложения
    public static void Migrate()
    {
        var s = AppSettings.Current;
        if (s.ThemeMode != "") return;
        var custom = s.Themes.FirstOrDefault(t => t.Id == s.ThemeId);
        if (custom != null)
        {
            s.ThemeMode = IsLightPreset(custom) ? "light" : "dark";
            if (string.IsNullOrEmpty(s.AppImage) && !string.IsNullOrEmpty(custom.Image)) s.AppImage = custom.Image;
        }
        else
        {
            s.ThemeMode = s.ThemeId is "dark" ? "dark" : s.ThemeId is "light" ? "light" : "auto";
            s.ThemeId = "standard";
        }
        s.Save();
    }

    // true, если у Windows включена светлая тема приложений
    public static bool SystemIsLight
    {
        get
        {
            try
            {
                using var k = Registry.CurrentUser.OpenSubKey(
                    @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
                var v = k?.GetValue("AppsUseLightTheme");
                return v is int i ? i == 1 : true;
            }
            catch { return true; }
        }
    }

    public static ThemePreset Resolve()
    {
        var id = AppSettings.Current.ThemeId;
        var custom = AppSettings.Current.Themes.FirstOrDefault(t => t.Id == id);
        return custom ?? (ModeIsLight() ? Light : Dark);
    }

    // ---------- цвета ----------

    public static Color ParseColor(string? hex, Color fallback)
    {
        try { if (!string.IsNullOrWhiteSpace(hex)) return (Color)ColorConverter.ConvertFromString(hex); }
        catch { }
        return fallback;
    }

    public static string ToHex(Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";

    static double Lum(Color c) => (0.299 * c.R + 0.587 * c.G + 0.114 * c.B) / 255.0;

    static Color Mix(Color a, Color b, double t) => Color.FromRgb(
        (byte)Math.Round(a.R + (b.R - a.R) * t),
        (byte)Math.Round(a.G + (b.G - a.G) * t),
        (byte)Math.Round(a.B + (b.B - a.B) * t));

    static Color WithAlpha(Color c, byte a) => Color.FromArgb(a, c.R, c.G, c.B);

    public static bool IsLightPreset(ThemePreset p)
    {
        var c1 = ParseColor(p.Color1, Colors.Black);
        var c2 = p.FillMode == "solid" ? c1 : ParseColor(p.Color2, c1);
        return Lum(Mix(c1, c2, 0.5)) >= 0.55;
    }

    // Заливка окна без картинки (используется и для плиток-превью пресетов)
    public static Brush BuildFill(ThemePreset p)
    {
        var c1 = ParseColor(p.Color1, Colors.Black);
        if (p.FillMode == "solid") { var s = new SolidColorBrush(c1); s.Freeze(); return s; }
        var c2 = ParseColor(p.Color2, c1);
        var g = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
        g.GradientStops.Add(new GradientStop(c1, 0));
        g.GradientStops.Add(new GradientStop(c2, 1));
        g.Freeze();
        return g;
    }

    static Brush Solid(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }
    static Brush Solid(string argb) => Solid((Color)ColorConverter.ConvertFromString(argb));

    // ---------- применение ----------

    static ResourceDictionary? _base, _baseLight, _baseDark;   // палитры читаются из XAML один раз
    static bool? _baseIsLight;
    static string _bgPath = "";                                // фон-картинка кэшируется, пока файл не сменился
    static long _bgStamp;
    static Brush? _bgBrush;

    // Применяет выбранный пресет ко всему приложению: все окна подхватывают его сразу (DynamicResource)
    public static void Apply()
    {
        try
        {
            Migrate();
            var p = Current = Resolve();
            bool light = IsLight = ModeIsLight();
            var st = StyleManager.Current;
            var res = System.Windows.Application.Current.Resources;

            // базовая палитра: цвета предупреждений, успеха и т.д.
            if (_baseIsLight != light)
            {
                if (_base != null) res.MergedDictionaries.Remove(_base);
                if (light) _baseLight ??= new ResourceDictionary { Source = new Uri("Themes/Light.xaml", UriKind.Relative) };
                else _baseDark ??= new ResourceDictionary { Source = new Uri("Themes/Dark.xaml", UriKind.Relative) };
                _base = light ? _baseLight : _baseDark;
                res.MergedDictionaries.Add(_base!);
                _baseIsLight = light;
            }

            var c1 = ParseColor(p.Color1, Colors.Black);
            var text = TextColorValue = ParseColor(p.TextColor, light ? Colors.Black : Colors.White);

            res["TextPrimary"] = Solid(text);
            res["TextSecondary"] = Solid(WithAlpha(text, 0xB3));
            res["TextTertiary"] = Solid(WithAlpha(text, 0x80));
            res["IconBrush"] = Solid(ParseColor(p.IconColor, text));

            // «стеклянные» панели поверх заливки, как в конвертере
            res["BgSolid"] = Solid(c1);
            res["GlassTint"] = Solid(light ? "#33FFFFFF" : "#33000000");
            res["CardBg"] = Solid(light ? Color.FromArgb(st.CardAlphaLight, 255, 255, 255) : Color.FromArgb(st.CardAlphaDark, 255, 255, 255));
            res["ControlBorder"] = Solid(light ? "#33000000" : "#33FFFFFF");
            res["Surface"] = Solid(light ? "#B3FFFFFF" : "#66000000");
            res["InputBg"] = Solid(light ? "#CCFFFFFF" : "#99000000");
            res["SurfaceHover"] = Solid(light ? "#99FFFFFF" : "#24FFFFFF");
            res["MenuBg"] = Solid(Mix(c1, Colors.White, light ? 0.65 : 0.10));
            res["Divider"] = Solid(light ? "#99FFFFFF" : "#26FFFFFF");

            res["Accent"] = Solid(light ? "#4A7FC1" : "#2B62B5");
            res["AccentHover"] = Solid(light ? "#5B90D3" : "#3B76CD");
            res["AccentSoft"] = Solid(light ? "#334A7FC1" : "#552B62B5");

            // фон окна: картинка приложения, если задана и открывается; иначе заливка (у стиля «flat» сплошная)
            Brush bg = st.WindowFill == "flat" ? Solid(c1) : BuildFill(p);
            var img = AppSettings.Current.AppImage;
            HasAppImage = false;
            if (!string.IsNullOrEmpty(img) && File.Exists(img))
            {
                try
                {
                    long stamp = File.GetLastWriteTimeUtc(img).Ticks;
                    if (_bgBrush == null || _bgPath != img || _bgStamp != stamp)
                    {
                        var ib = new ImageBrush(Backgrounds.Load(img, 1920)) { Stretch = Stretch.UniformToFill };
                        ib.Freeze();
                        _bgBrush = ib; _bgPath = img; _bgStamp = stamp;
                    }
                    bg = _bgBrush!;
                    HasAppImage = true;
                }
                catch { _bgBrush = null; }
            }
            else _bgBrush = null;
            res["WindowBg"] = bg;
            // полупрозрачная заливка для окон с системной слюдой: слюда видна сквозь неё
            res["WindowBgMica"] = Solid(Color.FromArgb(light ? st.MicaTintLight : st.MicaTintDark, c1.R, c1.G, c1.B));

            // шрифт: выбранный, а при нехватке символов запасной Segoe UI
            res["UiFont"] = new FontFamily(string.IsNullOrWhiteSpace(p.Font)
                ? "Segoe UI Variable Text, Segoe UI"
                : p.Font + ", Segoe UI");
        }
        catch { }
        Applied?.Invoke();
    }

    public static bool HasAppImage { get; private set; }
}
