using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shell;
namespace FolderPopup.Presentation;

// Системный фон окна (слюда Windows 11) для стиля «Windows 11». На старых системах и при картинке на фоне
// окно рисуется обычной заливкой темы. Окно следит за сменой стиля и темы само.
public static class WindowBackdrop
{
    public static bool MicaAvailable => Environment.OSVersion.Version.Build >= 22621;

    public static void Attach(Window w)
    {
        void Update() => Apply(w);
        void Handler() { if (w.IsLoaded || new WindowInteropHelper(w).Handle != IntPtr.Zero) w.Dispatcher.BeginInvoke(new Action(Update)); }
        w.SourceInitialized += (_, _) => Update();
        w.PreviewKeyDown += AltF4;   // без системного меню Alt+F4 сам не сработает
        StyleManager.Changed += Handler;
        Theme.Applied += Handler;
        w.Closed += (_, _) => { StyleManager.Changed -= Handler; Theme.Applied -= Handler; };
        if (new WindowInteropHelper(w).Handle != IntPtr.Zero) Update();
    }

    static void AltF4(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.System && e.SystemKey == Key.F4 && sender is Window w) { e.Handled = true; w.Close(); }
    }

    // Когда фон окна системный (слюда или акрил), DWM рисует поверх него системные кнопки заголовка. Они не нажимаются
    // (у окна своя шапка), поэтому на время системного фона снимается стиль системного меню: кнопки пропадают.
    static void SetSystemButtons(IntPtr h, bool visible)
    {
        int style = NativeApp.GetWindowLong(h, NativeApp.GWL_STYLE);
        int want = visible ? style | NativeApp.WS_SYSMENU : style & ~NativeApp.WS_SYSMENU;
        if (want == style) return;
        NativeApp.SetWindowLong(h, NativeApp.GWL_STYLE, want);
        NativeApp.SetWindowPos(h, IntPtr.Zero, 0, 0, 0, 0, NativeApp.SWP_NOMOVE | NativeApp.SWP_NOSIZE | NativeApp.SWP_NOZORDER
                                                          | NativeApp.SWP_NOACTIVATE | NativeApp.SWP_FRAMECHANGED);
    }

    static bool _warned;

    static void Apply(Window w)
    {
        try
        {
            var h = new WindowInteropHelper(w).Handle;
            if (h == IntPtr.Zero) return;
            var src = HwndSource.FromHwnd(h);
            var chrome = WindowChrome.GetWindowChrome(w);
            var fill = StyleManager.Current.WindowFill;
            bool mica = MicaAvailable && (fill == "mica" || fill == "acrylic") && !Theme.HasAppImage;

            if (Environment.OSVersion.Version.Build >= 22000)
            {
                int dark = Theme.IsLight ? 0 : 1;
                NativeApp.DwmSetWindowAttribute(h, 20, ref dark, 4);
            }
            if (mica)
            {
                if (src?.CompositionTarget != null) src.CompositionTarget.BackgroundColor = Colors.Transparent;
                if (chrome != null) chrome.GlassFrameThickness = new Thickness(-1);
                int t = fill == "acrylic" ? 3 : 2;   // 3 = акрил, 2 = слюда
                NativeApp.DwmSetWindowAttribute(h, 38, ref t, 4);
                SetSystemButtons(h, false);
                w.SetResourceReference(Window.BackgroundProperty, "WindowBgMica");
            }
            else
            {
                if (MicaAvailable)
                {
                    int t = 1;   // без системного фона
                    NativeApp.DwmSetWindowAttribute(h, 38, ref t, 4);
                }
                if (chrome != null) chrome.GlassFrameThickness = new Thickness(0);
                SetSystemButtons(h, true);
                if (src?.CompositionTarget != null) src.CompositionTarget.BackgroundColor = Colors.Black;
                w.SetResourceReference(Window.BackgroundProperty, "WindowBg");
            }
        }
        catch (Exception ex)
        {
            if (!_warned) { _warned = true; App.LogError(ex); }   // фон окна второстепенен: сбой не должен ронять окно
        }
    }
}
