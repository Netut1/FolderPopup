using System;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace FolderPopup.Infrastructure.Windows
{
    /// <summary>
    /// Пункт «Создать → Попап» в контекстном меню проводника (как для документов Word или txt).
    /// Windows добавляет в меню «Создать» типы файлов с подключом ShellNew; значение Command вместо создания файла
    /// запускает программу с параметром --new. Всё записывается только в раздел текущего пользователя.
    /// </summary>
    public static class ExplorerNewMenu
    {
        public const string Extension = ".fpopup";            // служебное расширение: файлы с ним не создаются
        public const string ProgId = "FolderPopup.NewItem";

        static string ExtKey => @"Software\Classes\" + Extension;
        static string ProgKey => @"Software\Classes\" + ProgId;

        [DllImport("shell32.dll")] static extern void SHChangeNotify(int eventId, uint flags, IntPtr a, IntPtr b);

        public static bool IsEnabled()
        {
            try
            {
                using var k = Registry.CurrentUser.OpenSubKey(ExtKey + @"\ShellNew");
                return k?.GetValue("Command") is string;
            }
            catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException) { return false; }
        }

        /// <summary>Команда, которую запускает проводник: путь к программе и --new.</summary>
        public static string BuildCommand(string exePath) => "\"" + exePath + "\" --new";

        public static bool Enable(string exePath, string title)
        {
            try
            {
                using (var ext = Registry.CurrentUser.CreateSubKey(ExtKey))
                {
                    // чужое расширение с таким именем не перехватываем
                    if (ext.GetValue(null) is string cur && cur.Length > 0 && cur != ProgId) return false;
                    ext.SetValue(null, ProgId);
                    using var sn = ext.CreateSubKey("ShellNew");
                    sn.SetValue("Command", BuildCommand(exePath));
                    sn.SetValue("IconPath", exePath + ",0");
                }
                using (var prog = Registry.CurrentUser.CreateSubKey(ProgKey))
                {
                    prog.SetValue(null, title);                                   // это название видно в меню «Создать»
                    using var ic = prog.CreateSubKey("DefaultIcon");
                    ic.SetValue(null, exePath + ",0");
                }
                Notify();
                return true;
            }
            catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException) { return false; }
        }

        public static void Disable()
        {
            try
            {
                using (var ext = Registry.CurrentUser.OpenSubKey(ExtKey))
                {
                    // удаляем только свои записи
                    if (ext != null && ext.GetValue(null) is string cur && cur != ProgId) return;
                }
                Registry.CurrentUser.DeleteSubKeyTree(ExtKey, false);
                Registry.CurrentUser.DeleteSubKeyTree(ProgKey, false);
                Notify();
            }
            catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or ArgumentException) { }
        }

        static void Notify()
        {
            try { SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero); }   // SHCNE_ASSOCCHANGED: проводник перечитывает типы файлов
            catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException) { }
        }
    }
}
