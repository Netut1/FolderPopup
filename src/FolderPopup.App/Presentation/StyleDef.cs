using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media.Animation;
namespace FolderPopup.Presentation;

// Стиль оформления: правила вида (формы, размеры, рамки, анимации, фон окон). Цвета задаёт тема, стиль их не трогает.
// Значения стиля «Наш» совпадают с тем, что было в программе до версии 1.4: внешний вид не меняется.
public sealed class StyleDef
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";          // русский текст: ключ перевода
    public string Description { get; init; } = "";

    // скругления по ролям элементов
    public double RButton { get; init; } = 18;
    public double RTitleBtn { get; init; } = 8;
    public double RInput { get; init; } = 12;
    public double RCheck { get; init; } = 6;
    public double RThumb { get; init; } = 4;
    public double RMenu { get; init; } = 12;
    public double RMenuItem { get; init; } = 8;
    public double RRow { get; init; } = 10;
    public double RPill { get; init; } = 14;
    public double RCard { get; init; } = 14;
    public double RHeader { get; init; } = 16;
    public double RChip { get; init; } = 9;
    public double RCell { get; init; } = 12;
    public double RTile { get; init; } = 18;

    // кнопки и рамки
    public Thickness BtnPad { get; init; } = new(14, 6, 14, 6);
    public double BtnBorderW { get; init; } = 0;
    public double InputBorderW { get; init; } = 1;
    public double CardBorderW { get; init; } = 1;

    // полупрозрачность карточек поверх фона (0..255)
    public byte CardAlphaLight { get; init; } = 0x66;
    public byte CardAlphaDark { get; init; } = 0x14;

    // фон окон: theme = заливка темы; flat = сплошной цвет; mica = системная слюда Windows 11; acrylic = системный акрил
    // (на системах без поддержки действует заливка темы)
    public string WindowFill { get; init; } = "theme";
    public byte MicaTintLight { get; init; } = 0x99;
    public byte MicaTintDark { get; init; } = 0xB3;

    // попап: acrylic = системный акрил; none = плотная заливка цветом темы; PopupTint = насколько заливка темой проступает поверх акрила
    public string PopupBackdrop { get; init; } = "acrylic";
    // слои поверх фона попапа: none | elevation (тональная подкладка) | stroke (тонкая рамка) | sheen (жидкое стекло) | gloss (Aero)
    public string PopupOverlay { get; init; } = "none";
    // скругление углов окна попапа (системный параметр): 1 = прямые, 2 = обычные, 3 = малые
    public int PopupCorner { get; init; } = 2;
    public byte PopupTint { get; init; } = 0;
    public int CellW { get; init; } = 92;
    public int CellH { get; init; } = 100;

    // анимации (мс); 0 = без анимации
    public int AnimMs { get; init; } = 160;         // панели интерфейса
    public int PopupAnimMs { get; init; } = 0;      // появление попапа
    public int PageAnimMs { get; init; } = 0;       // листание страниц попапа
    public string Ease { get; init; } = "none";     // none | cubic | quint

    public IEasingFunction? Easing => Ease switch
    {
        "cubic" => new CubicEase { EasingMode = EasingMode.EaseOut },
        "quint" => new QuinticEase { EasingMode = EasingMode.EaseOut },
        _ => null
    };
}

public static class StyleManager
{
    public static readonly StyleDef Ours = new()
    {
        Id = "ours", Name = "Наш", Description = "Привычный вид программы: «таблетки», мягкое стекло."
    };

    public static readonly StyleDef Material3 = new()
    {
        Id = "m3", Name = "Material Design 3",
        Description = "Крупные скругления, тональные поверхности без рамок, плавные анимации.",
        RButton = 20, RTitleBtn = 12, RInput = 12, RCheck = 5, RThumb = 4, RMenu = 14, RMenuItem = 12, RRow = 18,
        RPill = 18, RCard = 24, RHeader = 28, RChip = 8, RCell = 20, RTile = 24,
        BtnPad = new Thickness(22, 9, 22, 9), BtnBorderW = 0, InputBorderW = 1, CardBorderW = 0,
        CardAlphaLight = 0x99, CardAlphaDark = 0x26,
        WindowFill = "flat", PopupBackdrop = "none", PopupTint = 0xF2, PopupOverlay = "elevation", CellW = 96, CellH = 104,
        AnimMs = 250, PopupAnimMs = 250, PageAnimMs = 180, Ease = "cubic"
    };

    public static readonly StyleDef Win11 = new()
    {
        Id = "win11", Name = "Windows 11",
        Description = "Строгие углы, тонкие рамки, слюда и акрил, быстрые анимации Fluent.",
        RButton = 4, RTitleBtn = 4, RInput = 4, RCheck = 4, RThumb = 3, RMenu = 8, RMenuItem = 4, RRow = 4,
        RPill = 4, RCard = 8, RHeader = 8, RChip = 4, RCell = 6, RTile = 8,
        BtnPad = new Thickness(12, 5, 12, 5), BtnBorderW = 1, InputBorderW = 1, CardBorderW = 1,
        CardAlphaLight = 0x80, CardAlphaDark = 0x0D,
        WindowFill = "mica", PopupBackdrop = "acrylic", PopupTint = 0x30, PopupOverlay = "stroke",
        AnimMs = 167, PopupAnimMs = 167, PageAnimMs = 120, Ease = "quint"
    };

    public static readonly StyleDef Liquid = new()
    {
        Id = "liquid", Name = "Жидкое стекло",
        Description = "Прозрачные стеклянные панели с сильным размытием, бликами и крупными скруглениями.",
        RButton = 22, RTitleBtn = 14, RInput = 16, RCheck = 7, RThumb = 6, RMenu = 18, RMenuItem = 12, RRow = 16,
        RPill = 20, RCard = 26, RHeader = 30, RChip = 12, RCell = 22, RTile = 26,
        BtnPad = new Thickness(20, 8, 20, 8), BtnBorderW = 1, InputBorderW = 1, CardBorderW = 1,
        CardAlphaLight = 0x55, CardAlphaDark = 0x1F,
        WindowFill = "acrylic", MicaTintLight = 0x66, MicaTintDark = 0x7A,
        PopupBackdrop = "acrylic", PopupTint = 0x1C, PopupOverlay = "sheen", CellW = 98, CellH = 106,
        AnimMs = 300, PopupAnimMs = 320, PageAnimMs = 220, Ease = "quint"
    };

    public static readonly StyleDef Aero = new()
    {
        Id = "aero", Name = "Aero",
        Description = "Стекло Windows 7: полупрозрачные окна с бликом, тонкие рамки, небольшие скругления.",
        RButton = 3, RTitleBtn = 3, RInput = 2, RCheck = 2, RThumb = 2, RMenu = 3, RMenuItem = 3, RRow = 3,
        RPill = 3, RCard = 6, RHeader = 6, RChip = 3, RCell = 5, RTile = 6,
        BtnPad = new Thickness(14, 4, 14, 4), BtnBorderW = 1, InputBorderW = 1, CardBorderW = 1,
        CardAlphaLight = 0x70, CardAlphaDark = 0x1A,
        WindowFill = "acrylic", MicaTintLight = 0x99, MicaTintDark = 0xA8,
        PopupBackdrop = "acrylic", PopupTint = 0x50, PopupOverlay = "gloss", PopupCorner = 3,
        AnimMs = 120, PopupAnimMs = 150, PageAnimMs = 100, Ease = "cubic"
    };

    public static IReadOnlyList<StyleDef> All { get; } = new[] { Ours, Material3, Win11, Liquid, Aero };

    public static StyleDef Current { get; private set; } = Ours;

    // Стиль изменился: открытые окна обновляют фон и размеры
    public static event Action? Changed;

    public static StyleDef Resolve() =>
        All.FirstOrDefault(s => s.Id == AppSettings.Current.StyleId) ?? Ours;

    // Записывает значения выбранного стиля в ресурсы приложения: все окна подхватывают их сразу (DynamicResource)
    public static void Apply()
    {
        var s = Current = Resolve();
        var r = System.Windows.Application.Current.Resources;
        CornerRadius C(double v) => new(v);
        r["RButton"] = C(s.RButton); r["RTitleBtn"] = C(s.RTitleBtn); r["RInput"] = C(s.RInput);
        r["RCheck"] = C(s.RCheck); r["RThumb"] = C(s.RThumb); r["RMenu"] = C(s.RMenu);
        r["RMenuItem"] = C(s.RMenuItem); r["RRow"] = C(s.RRow); r["RPill"] = C(s.RPill);
        r["RCard"] = C(s.RCard); r["RHeader"] = C(s.RHeader); r["RChip"] = C(s.RChip);
        r["RCell"] = C(s.RCell); r["RTile"] = C(s.RTile);
        r["BtnPad"] = s.BtnPad;
        r["BtnBorderW"] = new Thickness(s.BtnBorderW);
        r["InputBorderW"] = new Thickness(s.InputBorderW);
        r["CardBorderW"] = new Thickness(s.CardBorderW);
        Theme.Apply();   // карточки и фон окон зависят от стиля
        Changed?.Invoke();
    }
}
