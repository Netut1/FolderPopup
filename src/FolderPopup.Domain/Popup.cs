using System;
using System.Collections.Generic;
using System.Linq;

namespace FolderPopup.Domain
{
    public enum DomainErrorCode { InvalidName, ItemNotFound }

    public sealed class DomainException : Exception
    {
        public DomainException(DomainErrorCode code, string? detail = null) : base(detail ?? code.ToString())
        { Code = code; }

        public DomainErrorCode Code { get; }
    }

    /// <summary>
    /// Попап: имя и упорядоченный список ссылок. Правила (уникальность, скрытые, свои названия)
    /// живут здесь, а не в окнах.
    /// </summary>
    public sealed class Popup
    {
        public const int CurrentSchema = 3;
        const int MaxAliasLength = 200;

        readonly List<PopupItem> _items = new List<PopupItem>();
        readonly HashSet<string> _hidden = new HashSet<string>(StringComparer.Ordinal);
        readonly Dictionary<string, string> _aliases = new Dictionary<string, string>(StringComparer.Ordinal);

        public Popup(string id, string name)
        {
            Id = id ?? throw new ArgumentNullException(nameof(id));
            Name = name ?? "";
            Schema = CurrentSchema;
        }

        public static string NewId() => Guid.NewGuid().ToString("N").Substring(0, 8);

        public string Id { get; }
        public string Name { get; private set; }
        public int Schema { get; set; }

        /// <summary>Счётчик сохранений. Ведёт хранилище; нужен, чтобы устаревшая копия не затёрла чужие правки.</summary>
        public int Revision { get; set; }

        public IReadOnlyList<PopupItem> Items => _items;
        public IReadOnlyCollection<string> Hidden => _hidden;
        public IReadOnlyDictionary<string, string> Aliases => _aliases;

        public void Rename(string name)
        {
            var p = PopupName.Check(name);
            if (p != NameProblem.None) throw new DomainException(DomainErrorCode.InvalidName, p.ToString());
            Name = name.Trim();
        }

        /// <summary>Только для загрузки из хранилища: имя уже было принято раньше.</summary>
        public void RestoreName(string name) => Name = name;

        public PopupItem? Find(string itemId) => _items.FirstOrDefault(i => i.Id == itemId);

        /// <summary>Предел числа элементов в одном попапе (больше не помещается ни в сетку, ни в разумный список).</summary>
        public const int MaxItems = 500;

        public bool Contains(PopupItem item) => _items.Any(i => i.IsSameReferenceAs(item));

        /// <summary>Добавляет элемент; если такая же ссылка уже есть — возвращает существующую.</summary>
        public PopupItem Add(PopupItem item)
        {
            var same = _items.FirstOrDefault(i => i.IsSameReferenceAs(item));
            if (same != null) return same;
            _items.Add(item);
            return item;
        }

        public bool Remove(string itemId)
        {
            var it = Find(itemId);
            return it != null && _items.Remove(it);
        }

        /// <summary>Переставляет элемент на позицию index (после удаления из старой).</summary>
        public void Move(string itemId, int index)
        {
            var it = Find(itemId) ?? throw new DomainException(DomainErrorCode.ItemNotFound);
            _items.Remove(it);
            _items.Insert(Math.Max(0, Math.Min(index, _items.Count)), it);
        }

        // ----- содержимое реальных папок: скрытые и свои названия (файлы не меняются) -----

        public bool IsHidden(string path) => _hidden.Count > 0 && _hidden.Contains(PathKey.Of(path));
        public void Hide(string path) => _hidden.Add(PathKey.Of(path));
        public void Unhide(string path) => _hidden.Remove(PathKey.Of(path));

        public string? AliasOf(string path) =>
            _aliases.Count > 0 && _aliases.TryGetValue(PathKey.Of(path), out var n) ? n : null;

        public void SetAlias(string path, string? name)
        {
            var k = PathKey.Of(path);
            if (string.IsNullOrWhiteSpace(name)) _aliases.Remove(k);
            else _aliases[k] = name!.Trim().Length > MaxAliasLength ? name.Trim().Substring(0, MaxAliasLength) : name.Trim();
        }

        /// <summary>Только для загрузки из хранилища.</summary>
        public void RestoreHidden(string key) => _hidden.Add(key);
        public void RestoreAlias(string key, string value) => _aliases[key] = value;

        /// <summary>
        /// Оригинал переехал: обновляет все ссылки внутри попапа (элементы, скрытые, названия).
        /// Возвращает, сколько записей изменилось.
        /// </summary>
        public int Rebase(string oldPath, string newPath)
        {
            int n = 0;
            foreach (var it in _items.Where(i => i.PointsToPath))
            {
                var t = PathKey.Rebase(it.Target, oldPath, newPath);
                if (t != null) { it.Retarget(t); n++; }
            }

            string RebaseKey(string key)
            {
                // ключи — нижний регистр; префикс сравниваем так же
                var r = PathKey.Rebase(key, PathKey.Of(oldPath), PathKey.Of(newPath));
                return r ?? key;
            }

            foreach (var k in _hidden.ToList())
            {
                var nk = RebaseKey(k);
                if (nk != k) { _hidden.Remove(k); _hidden.Add(nk); n++; }
            }
            foreach (var kv in _aliases.ToList())
            {
                var nk = RebaseKey(kv.Key);
                if (nk != kv.Key) { _aliases.Remove(kv.Key); _aliases[nk] = kv.Value; n++; }
            }
            return n;
        }

        /// <summary>Есть ли в попапе элементы, чьи пути лежат внутри path.</summary>
        public bool References(string path) =>
            _items.Any(i => i.PointsToPath && PathKey.IsInside(i.Target, path));
    }
}
