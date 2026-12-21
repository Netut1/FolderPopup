using System;
using System.IO;

namespace FolderPopup.Infrastructure
{
    /// <summary>
    /// Что сделать с данными программы при установке поверх прежних. Данные никогда не удаляются:
    /// «заново» означает «старые уходят в соседнюю папку-копию», так что вернуть их можно вручную.
    /// </summary>
    public static class DataBackup
    {
        /// <summary>mode: keep — ничего; backup — копия рядом, данные остаются; fresh — старые данные переносятся в копию, программа стартует с чистого листа.
        /// Возвращает путь к копии либо null.</summary>
        public static string? Run(string dataDir, string mode, DateTime now)
        {
            if (mode != "backup" && mode != "fresh") return null;
            if (!Directory.Exists(dataDir)) return null;

            var dest = UniqueName(dataDir.TrimEnd('\\', '/') + ".backup-" + now.ToString("yyyyMMdd-HHmmss"));
            if (mode == "fresh") Directory.Move(dataDir, dest);
            else CopyDir(dataDir, dest);
            return dest;
        }

        static string UniqueName(string basePath)
        {
            var p = basePath;
            for (int i = 2; Directory.Exists(p) || File.Exists(p); i++) p = basePath + "-" + i;
            return p;
        }

        static void CopyDir(string from, string to)
        {
            Directory.CreateDirectory(to);
            foreach (var f in Directory.EnumerateFiles(from))
            {
                var name = Path.GetFileName(f);
                if (name == ".lock" || name.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase)) continue;   // служебные файлы копировать не нужно
                try { File.Copy(f, Path.Combine(to, name), false); }
                catch (IOException) { }                       // занятый файл пропускаем: копия остальных данных всё равно нужна
                catch (UnauthorizedAccessException) { }
            }
            foreach (var d in Directory.EnumerateDirectories(from))
            {
                if ((File.GetAttributes(d) & FileAttributes.ReparsePoint) != 0) continue;   // по ссылкам внутрь не заходим
                CopyDir(d, Path.Combine(to, Path.GetFileName(d)));
            }
        }
    }
}
