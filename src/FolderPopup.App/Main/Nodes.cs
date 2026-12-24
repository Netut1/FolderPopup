using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Windows.Media;
using FolderPopup.Domain;

namespace FolderPopup.Presentation;

/// <summary>Строки дерева главного окна. Раскрытие и выделение хранятся в самих объектах.</summary>
public abstract class TreeNode
{
    public bool Expanded { get; set; }
    public bool Selected { get; set; }
}

public sealed class PopupNode : TreeNode
{
    string? _size;
    public Popup Popup { get; }
    public string Id => Popup.Id;
    public string Name => Popup.Name;
    public string IdText => L.T("ui.id") + ": " + Popup.Id;
    public string SizeText => _size ??= Format(DataSize(Popup.Id));
    public ObservableCollection<ItemNode> Items { get; }

    public PopupNode(Popup popup)
    {
        Popup = popup;
        Items = new ObservableCollection<ItemNode>(popup.Items.Select(i => new ItemNode(popup, i)));
    }

    // Размер данных попапа (иконки и копии ярлыков), не оригиналов
    static long DataSize(string id)
    {
        try { return new DirectoryInfo(Path.Combine(Config.PopupsDir, id)).EnumerateFiles("*", SearchOption.AllDirectories).Sum(f => f.Length); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return 0; }
    }

    internal static string Format(long n) =>
        n < 1024 * 1024 ? $"{Math.Max(1, n / 1024)} {L.T("ui.kb")}" : $"{n / 1024.0 / 1024.0:F1} {L.T("ui.mb")}";
}

public sealed class ItemNode : TreeNode
{
    public Popup Owner { get; }
    public PopupItem Item { get; }
    public string Id => Item.Id;
    public string Name => Item.Name;
    public ImageSource? Icon => AppServices.Instance.Icons.LoadSmall(IconService.IconPath(Owner.Id, Item.Id), 40);
    public string KindText => Item.Kind switch
    {
        ItemKind.Folder => L.T("ui.folder"), ItemKind.App => L.T("ui.program"), ItemKind.StartApp => L.T("ui.app"),
        ItemKind.Link => L.T("ui.shortcut"), _ => L.T("ui.file")
    };
    public ObservableCollection<FsNode>? Children { get; }

    public ItemNode(Popup owner, PopupItem item)
    {
        Owner = owner; Item = item;
        if (item.Kind == ItemKind.Folder) Children = new ObservableCollection<FsNode> { FsNode.Placeholder(owner, item.Target) };
    }
}

/// <summary>Содержимое реальной папки внутри элемента-папки; читается лениво, при раскрытии.</summary>
public sealed class FsNode : TreeNode
{
    const int MaxEntries = 300;
    bool _loaded, _expanded;
    public string Name { get; }
    public Popup Owner { get; }
    public string Path { get; }
    public bool IsDir { get; }
    public bool IsPlaceholder { get; private init; }
    public ObservableCollection<FsNode>? Children { get; }
    public string Glyph => IsDir ? "\uE8B7" : "\uE8A5";

    public string SizeText
    {
        get
        {
            if (IsDir || IsPlaceholder) return "";
            try { return PopupNode.Format(new FileInfo(Path).Length); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return ""; }
        }
    }

    public FsNode(Popup owner, string path, bool isDir, string? name = null)
    {
        Owner = owner; Path = path; IsDir = isDir;
        Name = name ?? owner.AliasOf(path) ?? (System.IO.Path.GetFileName(path.TrimEnd('\\', '/')) is { Length: > 0 } n ? n : path);
        if (isDir) Children = new ObservableCollection<FsNode> { Placeholder(owner, path) };
    }

    public static FsNode Placeholder(Popup owner, string path) => new FsNode(owner, path, false, "…") { IsPlaceholder = true };

    public new bool Expanded
    {
        get => _expanded;
        set { _expanded = value; if (value) Load(); }
    }

    void Load()
    {
        if (_loaded || !IsDir || Children == null) return;
        _loaded = true;
        Children.Clear();
        try
        {
            var di = new DirectoryInfo(Path);
            var skip = FileAttributes.Hidden | FileAttributes.System;
            int count = 0;
            foreach (var d in di.EnumerateDirectories().Where(x => (x.Attributes & skip) == 0).OrderBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase))
            {
                if (Owner.IsHidden(d.FullName)) continue;
                if (count++ >= MaxEntries) break;
                Children.Add(new FsNode(Owner, d.FullName, true));
            }
            foreach (var f in di.EnumerateFiles().Where(x => (x.Attributes & skip) == 0).OrderBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase))
            {
                if (Owner.IsHidden(f.FullName)) continue;
                if (count++ >= MaxEntries) break;
                Children.Add(new FsNode(Owner, f.FullName, false));
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}
