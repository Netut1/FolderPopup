using System;
using System.Collections.Generic;
using System.Linq;
using FolderPopup.Domain;

namespace FolderPopup.Application
{
    /// <summary>Что получилось из перетащенного пути (определяет слой Windows: читает .lnk, ищет в «Пуск»).</summary>
    public interface IItemResolver
    {
        /// <summary>null + reason — добавить нельзя.</summary>
        ResolvedItem? Resolve(string path, out string reason);
    }

    public sealed class AddResult
    {
        public List<PopupItem> Added { get; } = new List<PopupItem>();
        public List<string> Failed { get; } = new List<string>();
    }

    /// <summary>Добавление и удаление элементов. Только ссылки: оригиналы здесь не двигаются никогда.</summary>
    public sealed class ItemService
    {
        readonly PopupService _popups;
        readonly IItemResolver _resolver;
        readonly ILinkStore _links;
        public ItemService(PopupService popups, IItemResolver resolver, ILinkStore links)
        { _popups = popups; _resolver = resolver; _links = links; }

        public AddResult Add(string popupId, IEnumerable<string> paths)
        {
            var res = new AddResult();
            var resolved = new List<ResolvedItem>();
            foreach (var raw in paths.Select(PathKey.Trim).Where(s => s.Length > 0)
                                     .Distinct(StringComparer.OrdinalIgnoreCase))
            {
                var it = _resolver.Resolve(raw, out var reason);
                if (it == null) res.Failed.Add(PathKey.LeafName(raw) + (reason.Length > 0 ? " (" + reason + ")" : ""));
                else resolved.Add(it);
            }
            if (resolved.Count == 0) return res;

            // копии ярлыков кладём до сохранения: если сохранение не удастся, лишние копии убираем
            var copied = new List<ResolvedItem>();
            try
            {
                foreach (var r in resolved.Where(r => r.LinkSource != null))
                {
                    _links.Copy(popupId, r.Item.Target, r.LinkSource!);
                    copied.Add(r);
                }
                // одно сохранение на всю пачку
                var rejected = new List<ResolvedItem>();
                _popups.Update(popupId, p =>
                {
                    res.Added.Clear();
                    rejected.Clear();
                    foreach (var r in resolved)
                    {
                        // сверх предела не добавляем, но уже имеющуюся ссылку принимаем как есть
                        if (!p.Contains(r.Item) && p.Items.Count >= Popup.MaxItems) { rejected.Add(r); continue; }
                        res.Added.Add(p.Add(r.Item));
                    }
                });
                foreach (var r in rejected)
                {
                    res.Failed.Add(r.Item.Name + " (лимит " + Popup.MaxItems + " элементов)");
                    if (r.LinkSource != null) { try { _links.Delete(popupId, r.Item.Target); } catch { } }
                    copied.Remove(r);
                }
            }
            catch
            {
                foreach (var r in copied) { try { _links.Delete(popupId, r.Item.Target); } catch { } }
                throw;
            }
            return res;
        }

        /// <summary>Убирает только ссылку и нашу копию ярлыка. Оригинал не затрагивается.</summary>
        public void Remove(string popupId, string itemId)
        {
            PopupItem? removed = null;
            _popups.Update(popupId, p => { removed = p.Find(itemId); p.Remove(itemId); });
            if (removed?.Kind == ItemKind.Link) { try { _links.Delete(popupId, removed.Target); } catch { } }
        }

        public void Relabel(string popupId, string itemId, string name) =>
            _popups.Update(popupId, p => (p.Find(itemId) ?? throw new OperationException(ErrorCode.NotFound, "Элемент не найден")).Relabel(name));
    }
}
