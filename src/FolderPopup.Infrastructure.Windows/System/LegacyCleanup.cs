using System;
using Microsoft.Win32;

namespace FolderPopup.Infrastructure.Windows
{
    /// <summary>
    /// Версии 1.x для закрепления на панели задач временно писали в реестр глагол для ВСЕХ файлов
    /// (HKCU\Software\Classes\*\shell\FolderPopupPinTemp). Если процесс прерывали, глагол оставался в меню Проводника.
    /// В версии 2 такого приёма нет совсем; здесь только уборка следа от старых версий.
    /// </summary>
    public static class LegacyCleanup
    {
        public static bool RemoveStalePinVerb()
        {
            try
            {
                using var k = Registry.CurrentUser.OpenSubKey(@"Software\Classes\*\shell\FolderPopupPinTemp");
                if (k == null) return false;
            }
            catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException) { return false; }

            try { Registry.CurrentUser.DeleteSubKeyTree(@"Software\Classes\*\shell\FolderPopupPinTemp", false); return true; }
            catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException) { return false; }
        }
    }
}
