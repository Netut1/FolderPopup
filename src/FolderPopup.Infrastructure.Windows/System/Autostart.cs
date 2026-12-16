using System;
using Microsoft.Win32;

namespace FolderPopup.Infrastructure.Windows
{
    /// <summary>Запуск вместе с Windows: обычный ключ автозапуска текущего пользователя.</summary>
    public static class Autostart
    {
        const string KeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string ValueName = "FolderPopup";

        public static bool IsEnabled()
        {
            try { using var k = Registry.CurrentUser.OpenSubKey(KeyPath); return k?.GetValue(ValueName) is string; }
            catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException) { return false; }
        }

        public static bool Set(bool enabled, string exePath)
        {
            try
            {
                using var k = Registry.CurrentUser.CreateSubKey(KeyPath);
                if (enabled) k.SetValue(ValueName, "\"" + exePath + "\" --background");
                else k.DeleteValue(ValueName, false);
                return true;
            }
            catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException) { return false; }
        }
    }
}
