using System;
using System.IO;
using System.Linq;

namespace FolderPopup.Domain
{
    public enum NameProblem { None, Empty, InvalidChars, Reserved, TrailingDotOrSpace, TooLong }

    /// <summary>Правила для имени попапа: оно же имя ярлыка на рабочем столе, поэтому как имя файла Windows.</summary>
    public static class PopupName
    {
        public const int MaxLength = 100;

        static readonly string[] Reserved =
        {
            "CON", "PRN", "AUX", "NUL",
            "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
            "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9"
        };

        // Windows-набор, а не Path.GetInvalidFileNameChars(): на других ОС он короче, а правило должно быть одинаковым.
        static readonly char[] Bad = { '\\', '/', ':', '*', '?', '"', '<', '>', '|' };

        public static NameProblem Check(string? name)
        {
            if (string.IsNullOrWhiteSpace(name)) return NameProblem.Empty;
            var n = name!;
            if (n.Length > MaxLength) return NameProblem.TooLong;
            if (n.IndexOfAny(Bad) >= 0 || n.Any(c => c < 32)) return NameProblem.InvalidChars;
            if (n.EndsWith(" ", StringComparison.Ordinal) || n.EndsWith(".", StringComparison.Ordinal)) return NameProblem.TrailingDotOrSpace;
            var stem = n.Split('.')[0].Trim();
            if (Reserved.Contains(stem.ToUpperInvariant())) return NameProblem.Reserved;
            return NameProblem.None;
        }

        public static bool IsValid(string? name) => Check(name) == NameProblem.None;

        /// <summary>То же правило для нового имени реального файла/папки при переименовании оригинала.</summary>
        public static NameProblem CheckFileName(string? name) => Check(name);
    }
}
