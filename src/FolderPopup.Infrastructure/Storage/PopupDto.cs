using System.Collections.Generic;
using System.Linq;
using FolderPopup.Domain;

namespace FolderPopup.Infrastructure
{
    // Формат popup.json. Имена полей и значения Kind совместимы с версией 1.x/2.x: старые данные читаются как есть.
    internal sealed class ItemDto
    {
        public string Id { get; set; } = "";
        public string Name { get; set; } = "";
        public string Kind { get; set; } = "file";
        public string Target { get; set; } = "";
        public string Args { get; set; } = "";
        public string WorkDir { get; set; } = "";
        public string Source { get; set; } = "";
    }

    internal sealed class PopupDto
    {
        public string Id { get; set; } = "";
        public string Name { get; set; } = "";
        public int Version { get; set; } = 2;
        public int Revision { get; set; }
        public List<ItemDto> Items { get; set; } = new List<ItemDto>();
        public List<string> Hidden { get; set; } = new List<string>();
        public Dictionary<string, string> Aliases { get; set; } = new Dictionary<string, string>();

        public static ItemKind ParseKind(string? k) => (k ?? "").ToLowerInvariant() switch
        {
            "folder" => ItemKind.Folder,
            "app" => ItemKind.App,
            "link" => ItemKind.Link,
            "startapp" => ItemKind.StartApp,
            _ => ItemKind.File
        };

        public static string KindName(ItemKind k) => k.ToString().ToLowerInvariant();

        public Popup ToDomain(string id)
        {
            var p = new Popup(id, "");
            p.RestoreName(Name ?? "");
            p.Schema = Version;
            p.Revision = Revision;
            var seen = new HashSet<string>();
            foreach (var i in Items ?? new List<ItemDto>())
            {
                var itemId = string.IsNullOrEmpty(i.Id) ? PopupItem.NewId() : i.Id;
                if (!seen.Add(itemId)) continue;                       // дубль Id в файле: оставляем первый
                p.Add(new PopupItem(itemId, i.Name, ParseKind(i.Kind), i.Target, i.Args, i.WorkDir, i.Source));
            }
            foreach (var h in Hidden ?? new List<string>()) p.RestoreHidden(h);
            foreach (var kv in Aliases ?? new Dictionary<string, string>()) p.RestoreAlias(kv.Key, kv.Value);
            return p;
        }

        public static PopupDto FromDomain(Popup p) => new PopupDto
        {
            Id = p.Id,
            Name = p.Name,
            Version = Popup.CurrentSchema,
            Revision = p.Revision,
            Items = p.Items.Select(i => new ItemDto
            {
                Id = i.Id, Name = i.Name, Kind = KindName(i.Kind), Target = i.Target,
                Args = i.Args, WorkDir = i.WorkDir, Source = i.Source
            }).ToList(),
            Hidden = p.Hidden.OrderBy(x => x, System.StringComparer.Ordinal).ToList(),
            Aliases = p.Aliases.ToDictionary(kv => kv.Key, kv => kv.Value)
        };
    }
}
