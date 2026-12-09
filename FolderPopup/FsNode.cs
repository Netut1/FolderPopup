using System;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
namespace FolderPopup;

// Строка дерева для содержимого реальной папки (папки и файлы внутри элемента-папки попапа).
// Содержимое читается лениво: только когда строку раскрывают.
public class FsNode
{
    const int MaxEntries = 300;
    bool _loaded, _expanded;

    public string Name { get; }
    public string Path { get; }
    public bool IsDir { get; }
    public bool Selected { get; set; }
    public ObservableCollection<FsNode>? Children { get; }

    public string Glyph => IsDir ? "" : "";   // значки «папка» и «документ»

    public string SizeText
    {
        get
        {
            if (IsDir) return "";
            try
            {
                long n = new FileInfo(Path).Length;
                return n < 1024 * 1024 ? $"{Math.Max(1, n / 1024)} {L.T("КБ")}" : $"{n / 1024.0 / 1024.0:F1} {L.T("МБ")}";
            }
            catch { return ""; }
        }
    }

    public FsNode(string path, bool isDir, string? name = null)
    {
        Path = path;
        IsDir = isDir;
        Name = name ?? (System.IO.Path.GetFileName(path.TrimEnd('\\', '/')) is { Length: > 0 } n ? n : path);
        if (isDir) Children = new ObservableCollection<FsNode> { new FsNode(path, false, "…") { IsPlaceholder = true } };
    }

    public bool IsPlaceholder { get; private set; }

    public bool Expanded
    {
        get => _expanded;
        set { _expanded = value; if (value) Load(); }
    }

    // Читает содержимое папки (скрытые и системные файлы пропускаются)
    public void Load()
    {
        if (_loaded || !IsDir || Children == null) return;
        _loaded = true;
        Children.Clear();
        try
        {
            var di = new DirectoryInfo(Path);
            var skip = FileAttributes.Hidden | FileAttributes.System;
            var dirs = di.EnumerateDirectories().Where(d => (d.Attributes & skip) == 0).OrderBy(d => d.Name, StringComparer.CurrentCultureIgnoreCase);
            var files = di.EnumerateFiles().Where(f => (f.Attributes & skip) == 0).OrderBy(f => f.Name, StringComparer.CurrentCultureIgnoreCase);
            int count = 0;
            foreach (var d in dirs) { if (count++ >= MaxEntries) break; Children.Add(new FsNode(d.FullName, true)); }
            foreach (var f in files) { if (count++ >= MaxEntries) break; Children.Add(new FsNode(f.FullName, false)); }
        }
        catch { }
    }
}
