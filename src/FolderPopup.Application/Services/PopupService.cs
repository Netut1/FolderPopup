using System;
using System.Collections.Generic;
using System.Linq;
using FolderPopup.Domain;

namespace FolderPopup.Application
{
    /// <summary>Создание, переименование, удаление попапов и обновление ссылок между ними.</summary>
    public sealed class PopupService
    {
        readonly IPopupRepository _repo;
        public PopupService(IPopupRepository repo) { _repo = repo; }

        public LoadReport LoadAll() => _repo.LoadAll();

        public bool NameTaken(string name, string? exceptId = null) =>
            _repo.LoadAll().Popups.Any(p => p.Id != exceptId &&
                string.Equals(p.Name, name.Trim(), StringComparison.CurrentCultureIgnoreCase));

        static void Require(string name)
        {
            if (PopupName.Check(name) != NameProblem.None)
                throw new OperationException(ErrorCode.InvalidName, "Недопустимое имя попапа");
        }

        public Popup Create(string name)
        {
            Require(name);
            if (NameTaken(name)) throw new OperationException(ErrorCode.NameTaken, "Попап с таким названием уже есть");
            var p = new Popup(Popup.NewId(), name.Trim());
            _repo.Save(p);
            return p;
        }

        public Popup Rename(string id, string name)
        {
            Require(name);
            if (NameTaken(name, id)) throw new OperationException(ErrorCode.NameTaken, "Попап с таким названием уже есть");
            return Update(id, p => p.Rename(name));
        }

        /// <summary>Читает свежую версию, применяет правку и сохраняет; при конфликте повторяет (правки не теряются).</summary>
        public Popup Update(string id, Action<Popup> mutate)
        {
            for (int attempt = 0; ; attempt++)
            {
                var p = _repo.Load(id) ?? throw new OperationException(ErrorCode.NotFound, "Попап не найден");
                mutate(p);
                try { _repo.Save(p); return p; }
                catch (OperationException ex) when (ex.Code == ErrorCode.Concurrency && attempt < 4) { }
            }
        }

        public void Delete(string id) => _repo.Delete(id);

        /// <summary>
        /// Оригинал переименовали/переместили: все попапы, которые на него ссылались, получают новый путь.
        /// Возвращает число изменённых попапов.
        /// </summary>
        public int RetargetEverywhere(string oldPath, string newPath)
        {
            int changed = 0;
            foreach (var p in _repo.LoadAll().Popups)
            {
                bool touches = p.References(oldPath) ||
                               p.Hidden.Any(h => PathKey.IsInside(h, oldPath)) ||
                               p.Aliases.Keys.Any(k => PathKey.IsInside(k, oldPath));
                if (!touches) continue;
                Update(p.Id, x => x.Rebase(oldPath, newPath));
                changed++;
            }
            return changed;
        }
    }
}
