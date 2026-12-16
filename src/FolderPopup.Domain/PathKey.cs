using System;

namespace FolderPopup.Domain
{
    /// <summary>
    /// Чистая (без обращений к диску) нормализация путей. Ключ совместим со старым форматом данных:
    /// «без хвостовых слэшей, в нижнем регистре» — по нему хранятся Hidden и Aliases.
    /// </summary>
    public static class PathKey
    {
        public static string Of(string path) => Trim(path).ToLowerInvariant();

        public static string Trim(string path) => (path ?? "").TrimEnd('\\', '/');

        public static bool Equal(string a, string b) =>
            string.Equals(Canon(a), Canon(b), StringComparison.OrdinalIgnoreCase);

        /// <summary>path лежит внутри folder или это та же папка.</summary>
        public static bool IsInside(string path, string folder)
        {
            var p = Canon(path) + "\\";
            var f = Canon(folder) + "\\";
            return f.Length > 1 && p.StartsWith(f, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>path строго внутри folder (не сама папка).</summary>
        public static bool IsStrictlyInside(string path, string folder) => IsInside(path, folder) && !Equal(path, folder);

        /// <summary>Заменяет префикс oldRoot на newRoot, если path внутри oldRoot; иначе null.</summary>
        public static string? Rebase(string path, string oldRoot, string newRoot)
        {
            if (!IsInside(path, oldRoot)) return null;
            var rest = Trim(path).Substring(Trim(oldRoot).Length);
            return Trim(newRoot) + rest;
        }

        /// <summary>Родительская папка без обращения к диску (null для корня).</summary>
        public static string? Parent(string path)
        {
            var t = Trim(path);
            int i = Math.Max(t.LastIndexOf('\\'), t.LastIndexOf('/'));
            if (i <= 0) return null;
            if (i == 2 && t.Length > 1 && t[1] == ':') return t.Substring(0, 3);   // C:\x -> C:\
            return t.Substring(0, i);
        }

        public static string LeafName(string path)
        {
            var t = Trim(path);
            int i = Math.Max(t.LastIndexOf('\\'), t.LastIndexOf('/'));
            return i >= 0 ? t.Substring(i + 1) : t;
        }

        /// <summary>Корень диска: «C:», «C:\», «/» или UNC-корень не считаем обычной папкой.</summary>
        public static bool IsDriveRoot(string path)
        {
            var t = Trim(path);
            if (t.Length == 0) return true;                                   // был «/» или «\»
            if (t.Length == 2 && t[1] == ':') return true;                    // «C:»
            return false;
        }

        /// <summary>Склеивает папку и имя тем разделителем, который уже есть в пути (по умолчанию «\»).</summary>
        public static string Combine(string dir, string name)
        {
            var d = Trim(dir);
            char sep = d.IndexOf('\\') >= 0 ? '\\' : d.IndexOf('/') >= 0 ? '/' : '\\';
            return d + sep + name;
        }

        static string Canon(string path) => Trim((path ?? "").Replace('/', '\\'));
    }
}
