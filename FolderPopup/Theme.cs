using System;
using System.Windows;
using Microsoft.Win32;
namespace FolderPopup;

public static class Theme
{
    // true, если у Windows включена светлая тема приложений
    public static bool IsLight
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

    // Подключает палитру светлой или тёмной темы; вызывается при запуске приложения
    public static void Apply()
    {
        try
        {
            var dict = new ResourceDictionary
            {
                Source = new Uri(IsLight ? "Themes/Light.xaml" : "Themes/Dark.xaml", UriKind.Relative)
            };
            Application.Current.Resources.MergedDictionaries.Add(dict);
        }
        catch { }
    }
}
