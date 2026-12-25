using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace FolderPopup.Application
{
    /// <summary>Логотип приложения Store из файлов пакета: те же картинки, из которых Windows рисует значок, но без плашки.</summary>
    public static class StoreLogo
    {
        /// <summary>Путь логотипа внутри пакета по AppxManifest.xml; null — не найден.</summary>
        public static string? LogoPath(string manifestXml, string appId)
        {
            try
            {
                var doc = XDocument.Parse(manifestXml);
                var app = doc.Descendants().FirstOrDefault(e => e.Name.LocalName == "Application" &&
                            string.Equals((string?)e.Attribute("Id"), appId, StringComparison.OrdinalIgnoreCase));
                var visual = app?.Elements().FirstOrDefault(e => e.Name.LocalName == "VisualElements");
                return (string?)visual?.Attribute("Square44x44Logo") ?? (string?)visual?.Attribute("Square150x150Logo");
            }
            catch (XmlException) { return null; }
        }

        /// <summary>Лучший из вариантов файла логотипа: крупнее и без плашки, без режимов высокой контрастности.</summary>
        public static string? PickBest(IEnumerable<string> files, string logoPath)
        {
            var name = logoPath.Substring(logoPath.LastIndexOfAny(new[] { '\\', '/' }) + 1);
            int dot = name.LastIndexOf('.');
            if (dot < 0) return null;
            var stem = name.Substring(0, dot);
            var ext = name.Substring(dot);
            string? best = null;
            double bestScore = -1;
            foreach (var f in files)
            {
                var file = f.Substring(f.LastIndexOfAny(new[] { '\\', '/' }) + 1);
                if (!file.EndsWith(ext, StringComparison.OrdinalIgnoreCase)) continue;
                if (!file.Equals(name, StringComparison.OrdinalIgnoreCase) && !file.StartsWith(stem + ".", StringComparison.OrdinalIgnoreCase)) continue;
                if (f.Contains("contrast-", StringComparison.OrdinalIgnoreCase)) continue;
                double score = 44;
                var m = Regex.Match(f, @"targetsize-(\d+)", RegexOptions.IgnoreCase);
                if (m.Success) score = double.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
                else if ((m = Regex.Match(f, @"scale-(\d+)", RegexOptions.IgnoreCase)).Success)
                    score = 44 * double.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture) / 100;
                if (file.Contains("altform-lightunplated", StringComparison.OrdinalIgnoreCase)) score += 0.3;
                else if (file.Contains("altform-unplated", StringComparison.OrdinalIgnoreCase)) score += 0.6;
                if (score > bestScore) { best = f; bestScore = score; }
            }
            return best;
        }
    }
}
