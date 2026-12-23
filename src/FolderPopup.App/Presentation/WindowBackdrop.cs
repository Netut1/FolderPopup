using System;
using System.Windows;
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
        StyleManager.Changed += Handler;
        Theme.Applied += Handler;
        w.Closed += (_, _) => { StyleManager.Changed -= Handler; Theme.Applied -= Handler; };
        if (new WindowInteropHelper(w).Handle != IntPtr.Zero) Update();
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
            bool mica = MicaAvailable && StyleManager.Current.WindowFill == "mica" && !Theme.HasAppImage;

            if (Environment.OSVersion.Version.Build >= 22000)
            {
                int dark = Theme.IsLight ? 0 : 1;
                NativeApp.DwmSetWindowAttribute(h, 20, ref dark, 4);
            }
            if (mica)
            {
                if (src?.CompositionTarget != null) src.CompositionTarget.BackgroundColor = Colors.Transparent;
                if (chrome != null) chrome.GlassFrameThickness = new Thickness(-1);
                int t = 2;   // слюда
                NativeApp.DwmSetWindowAttribute(h, 38, ref t, 4);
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
