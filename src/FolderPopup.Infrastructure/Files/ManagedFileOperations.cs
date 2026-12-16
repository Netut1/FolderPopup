using System;
using System.IO;
using FolderPopup.Application;

namespace FolderPopup.Infrastructure
{
    public sealed class FileSystemProbe : IFileSystem
    {
        public bool FileExists(string path) => File.Exists(path);
        public bool DirectoryExists(string path) => Directory.Exists(path);
        public bool IsReparsePoint(string path)
        {
            try { return File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
        }
        public void CreateDirectory(string path) => Directory.CreateDirectory(path);
    }

    /// <summary>
    /// Перемещение без побочных эффектов. На одном диске — обычное переименование ФС (атомарно, ничего не теряется).
    /// Между дисками — копия → проверка числа файлов и размера → только потом удаление исходника.
    /// Папки со ссылками (junction/symlink) между дисками не двигаем вообще: копирование прошло бы внутрь по ссылке.
    /// </summary>
    public sealed class ManagedFileOperations : IFileOperations
    {
        public void Move(string from, string to)
        {
            from = from.TrimEnd('\\', '/');
            to = to.TrimEnd('\\', '/');
            bool isDir = Directory.Exists(from);
            if (!isDir && !File.Exists(from)) throw new FileNotFoundException("Не найдено", from);
            if (Directory.Exists(to) || File.Exists(to))
            {
                // допускаем только смену регистра имени (a -> A) на том же месте
                if (!string.Equals(from, to, StringComparison.OrdinalIgnoreCase) || string.Equals(from, to, StringComparison.Ordinal))
                    throw new IOException("Назначение уже существует: " + to);
            }

            if (SameVolume(from, to))
            {
                if (isDir) Directory.Move(from, to); else File.Move(from, to);
                return;
            }

            if (!isDir)
            {
                File.Copy(from, to, false);
                if (new FileInfo(from).Length != new FileInfo(to).Length)
                {
                    File.Delete(to);
                    throw new IOException("Копия не совпала по размеру, исходный файл не тронут.");
                }
                File.Delete(from);
                return;
            }

            if (ContainsReparsePoint(from))
                throw new IOException("Папка содержит ссылки (junction/symlink); между дисками такие папки не переносятся.");

            var (files, bytes) = CopyTree(from, to);
            var (f2, b2) = Count(to);
            if (files != f2 || bytes != b2)
            {
                try { Directory.Delete(to, true); } catch { }
                throw new IOException("Копия не совпала с оригиналом, исходная папка не тронута.");
            }
            Directory.Delete(from, true);
        }

        static bool SameVolume(string a, string b) =>
            string.Equals(Path.GetPathRoot(Path.GetFullPath(a)), Path.GetPathRoot(Path.GetFullPath(b)),
                          StringComparison.OrdinalIgnoreCase);

        static bool ContainsReparsePoint(string dir)
        {
            foreach (var e in new DirectoryInfo(dir).EnumerateFileSystemInfos("*", SearchOption.AllDirectories))
                if (e.Attributes.HasFlag(FileAttributes.ReparsePoint)) return true;
            return false;
        }

        static (long files, long bytes) CopyTree(string src, string dst)
        {
            long files = 0, bytes = 0;
            Directory.CreateDirectory(dst);
            foreach (var f in Directory.GetFiles(src))
            {
                var d = Path.Combine(dst, Path.GetFileName(f));
                File.Copy(f, d, false);
                files++; bytes += new FileInfo(d).Length;
            }
            foreach (var sub in Directory.GetDirectories(src))
            {
                var (f, b) = CopyTree(sub, Path.Combine(dst, Path.GetFileName(sub)));
                files += f; bytes += b;
            }
            return (files, bytes);
        }

        static (long files, long bytes) Count(string dir)
        {
            long n = 0, b = 0;
            foreach (var f in new DirectoryInfo(dir).EnumerateFiles("*", SearchOption.AllDirectories)) { n++; b += f.Length; }
            return (n, b);
        }
    }
}
