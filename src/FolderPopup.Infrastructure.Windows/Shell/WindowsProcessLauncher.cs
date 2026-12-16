using System;
using System.Diagnostics;
using System.IO;
using FolderPopup.Application;
using FolderPopup.Domain;

namespace FolderPopup.Infrastructure.Windows
{
    /// <summary>Запуск через оболочку Windows (как двойной щелчок). Проверяет пути и не передаёт управляющие символы.</summary>
    public sealed class WindowsProcessLauncher : IProcessLauncher
    {
        public void Launch(PopupItem item, string runPath)
        {
            if (item.Kind == ItemKind.StartApp)
            {
                if (item.Target.IndexOfAny(new[] { '\0', '\r', '\n' }) >= 0) throw new InvalidOperationException("Недопустимый идентификатор приложения");
                Start(new ProcessStartInfo(StartAppsCatalog.ParsingName(item.Target)) { UseShellExecute = true });
                return;
            }

            if (runPath.IndexOf('\0') >= 0 || !Path.IsPathRooted(runPath)) throw new InvalidOperationException("Недопустимый путь");
            var psi = new ProcessStartInfo(runPath) { UseShellExecute = true };
            if (item.Kind == ItemKind.App)
            {
                if (item.Args.Length > 0) psi.Arguments = item.Args;
                if (item.WorkDir.Length > 0 && Directory.Exists(item.WorkDir)) psi.WorkingDirectory = item.WorkDir;
            }
            Start(psi);
        }

        /// <summary>Открыть файл или папку обычным способом (как двойной щелчок в Проводнике).</summary>
        public static void OpenPath(string path)
        {
            if (path.IndexOf('\0') >= 0 || !Path.IsPathRooted(path)) throw new InvalidOperationException("Недопустимый путь");
            Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }

        /// <summary>Показать в Проводнике (с выделением файла).</summary>
        public static void Reveal(string path)
        {
            if (path.IndexOf('\0') >= 0) return;
            var psi = new ProcessStartInfo("explorer.exe") { UseShellExecute = false };
            if (File.Exists(path)) { psi.ArgumentList.Add("/select,"); psi.ArgumentList.Add(path); }
            else psi.ArgumentList.Add(path.TrimEnd('\\'));
            Start(psi);
        }

        static void Start(ProcessStartInfo psi)
        {
            using var p = Process.Start(psi);   // дескриптор сразу освобождаем: процесс нам не принадлежит
        }
    }
}
