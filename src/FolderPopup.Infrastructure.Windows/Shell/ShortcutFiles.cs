using System.IO;

namespace FolderPopup.Infrastructure.Windows
{
    /// <summary>Обычные ярлыки .lnk, которые создаются по явной просьбе пользователя в выбранной им папке.</summary>
    public static class ShortcutFiles
    {
        public static string CreateForApp(string dir, string name, string target, string args, string workDir)
        {
            var lnk = Unique(dir, Safe(name), ".lnk");
            ShellLink.Write(lnk, new ShellLinkData { Target = target, Arguments = args, WorkingDirectory = workDir });
            return lnk;
        }

        public static string Unique(string dir, string name, string ext)
        {
            var p = Path.Combine(dir, name + ext);
            int n = 2;
            while (File.Exists(p) || Directory.Exists(p)) p = Path.Combine(dir, name + " (" + n++ + ")" + ext);
            return p;
        }

        public static string Safe(string name)
        {
            foreach (var c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
            return name.Length > 0 ? name : "item";
        }
    }
}
