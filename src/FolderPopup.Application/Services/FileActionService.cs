using System;
using System.Linq;
using FolderPopup.Domain;

namespace FolderPopup.Application
{
    /// <summary>
    /// Все действия, которые меняют ОРИГИНАЛЫ на диске (переименовать, переместить, убрать в корзину программы).
    /// Каждое: проверка безопасности пути → операция → запись в журнал → возможность отмены.
    /// Удаления навсегда здесь нет вообще: «удалить» значит переложить в корзину программы (её можно восстановить).
    /// </summary>
    public sealed class FileActionService
    {
        readonly IFileOperations _ops;
        readonly IFileSystem _fs;
        readonly IOperationJournal _journal;
        readonly PathSafetyPolicy _policy;
        readonly PopupService _popups;
        readonly string _trashRoot;

        public FileActionService(IFileOperations ops, IFileSystem fs, IOperationJournal journal,
                                 PathSafetyPolicy policy, PopupService popups, string trashRoot)
        {
            _ops = ops; _fs = fs; _journal = journal; _policy = policy; _popups = popups; _trashRoot = trashRoot;
        }

        // ---------- можно ли ----------

        /// <summary>Можно ли менять сам файл на диске у этого элемента (иначе только подпись в попапе).</summary>
        public bool CanTouchOriginal(PopupItem item) =>
            item.Kind is ItemKind.File or ItemKind.Folder && Exists(item.Target) && _policy.IsAllowed(item.Target);

        bool Exists(string p) => _fs.FileExists(p) || _fs.DirectoryExists(p);

        void Guard(string path)
        {
            if (!Exists(path)) throw new OperationException(ErrorCode.NotFound, "Не найдено: " + path);
            if (_policy.Check(path) != SafetyVerdict.Allowed)
                throw new OperationException(ErrorCode.ProtectedPath, "Защищённое место: " + path);
        }

        // ---------- переименование оригинала ----------

        /// <summary>Переименовывает файл/папку на диске и обновляет ссылки во ВСЕХ попапах. Возвращает запись журнала.</summary>
        public JournalEntry RenameOriginal(string path, string newName)
        {
            path = PathKey.Trim(path);
            Guard(path);
            if (PopupName.CheckFileName(newName) != NameProblem.None)
                throw new OperationException(ErrorCode.InvalidName, "Недопустимое имя");
            newName = newName.Trim();

            var parent = PathKey.Parent(path) ?? throw new OperationException(ErrorCode.ProtectedPath, "Корень диска");
            var dest = Combine(parent, newName);

            // регистр меняется на том же имени (a -> A) — это допустимое переименование, а не «уже существует»
            bool caseOnly = string.Equals(PathKey.LeafName(path), newName, StringComparison.OrdinalIgnoreCase)
                            && PathKey.LeafName(path) != newName;
            if (!caseOnly && Exists(dest)) throw new OperationException(ErrorCode.AlreadyExists, "Уже есть: " + dest);
            if (PathKey.LeafName(path) == newName) return Record(JournalKind.Rename, path, path, noop: true);

            return Execute(JournalKind.Rename, path, dest);
        }

        // ---------- перемещение оригинала ----------

        public JournalEntry MoveOriginal(string path, string destDir)
        {
            path = PathKey.Trim(path);
            destDir = PathKey.Trim(destDir);
            Guard(path);
            if (!_fs.DirectoryExists(destDir)) throw new OperationException(ErrorCode.NotFound, "Папка не найдена: " + destDir);
            if (_policy.Check(destDir) is SafetyVerdict.SystemLocation or SafetyVerdict.OwnData)
                throw new OperationException(ErrorCode.ProtectedPath, "Нельзя перемещать сюда: " + destDir);
            if (_fs.DirectoryExists(path) && PathKey.IsInside(destDir, path))
                throw new OperationException(ErrorCode.InsideItself, "Нельзя переместить папку внутрь самой себя");

            var parent = PathKey.Parent(path);
            if (parent != null && PathKey.Equal(parent, destDir))
                return Record(JournalKind.Move, path, path, noop: true);   // уже там

            var dest = UniquePath(destDir, PathKey.LeafName(path), _fs.DirectoryExists(path));
            return Execute(JournalKind.Move, path, dest);
        }

        // ---------- корзина программы ----------

        /// <summary>«Удаление» оригинала: перекладывает в корзину программы; Undo возвращает на место.</summary>
        public JournalEntry TrashOriginal(string path)
        {
            path = PathKey.Trim(path);
            Guard(path);
            _fs.CreateDirectory(_trashRoot);
            var slot = Combine(_trashRoot, Guid.NewGuid().ToString("N").Substring(0, 12));
            _fs.CreateDirectory(slot);
            var dest = Combine(slot, PathKey.LeafName(path));
            return Execute(JournalKind.Trash, path, dest);
        }

        // ---------- отмена ----------

        /// <summary>Откатывает операцию из журнала: возвращает оригинал и ссылки на прежнее место.</summary>
        public void Undo(string entryId)
        {
            var e = _journal.Find(entryId) ?? throw new OperationException(ErrorCode.NotFound, "Операция не найдена");
            if (e.Undone) throw new OperationException(ErrorCode.NotFound, "Уже отменена");
            if (!Exists(e.To)) throw new OperationException(ErrorCode.NotFound, "Файл уже изменён: " + e.To);
            if (Exists(e.From) && !IsCaseOnly(e)) throw new OperationException(ErrorCode.AlreadyExists, "Место занято: " + e.From);

            var parent = PathKey.Parent(e.From);
            if (parent != null && !_fs.DirectoryExists(parent))
                throw new OperationException(ErrorCode.NotFound, "Исходной папки больше нет: " + parent);

            Wrap(() => _ops.Move(e.To, e.From));
            _popups.RetargetEverywhere(e.To, e.From);
            _journal.MarkUndone(e.Id);
        }

        static bool IsCaseOnly(JournalEntry e) =>
            e.Kind == JournalKind.Rename && string.Equals(e.From, e.To, StringComparison.OrdinalIgnoreCase);

        // ---------- внутренности ----------

        JournalEntry Execute(JournalKind kind, string from, string to)
        {
            Wrap(() => _ops.Move(from, to));
            var entry = Record(kind, from, to, noop: false);
            // Файл уже на новом месте. Если обновление ссылок не удалось, операцию откатываем, чтобы ссылки не «повисли».
            try { _popups.RetargetEverywhere(from, to); }
            catch
            {
                try { _ops.Move(to, from); _journal.MarkUndone(entry.Id); } catch { /* журнал хранит запись, откат можно повторить вручную */ }
                throw;
            }
            return entry;
        }

        JournalEntry Record(JournalKind kind, string from, string to, bool noop)
        {
            var e = new JournalEntry { Kind = kind, From = from, To = to, Undone = noop };
            if (!noop) _journal.Append(e);
            return e;
        }

        static void Wrap(Action a)
        {
            try { a(); }
            catch (OperationException) { throw; }
            catch (Exception ex) { throw new OperationException(ErrorCode.Io, ex.Message, ex); }
        }

        static string Combine(string dir, string name) => PathKey.Combine(dir, name);

        string UniquePath(string dir, string name, bool isDir)
        {
            var p = Combine(dir, name);
            if (!Exists(p)) return p;
            int dot = isDir ? -1 : name.LastIndexOf('.');
            var stem = dot > 0 ? name.Substring(0, dot) : name;
            var ext = dot > 0 ? name.Substring(dot) : "";
            for (int n = 2; ; n++)
            {
                p = Combine(dir, stem + " (" + n + ")" + ext);
                if (!Exists(p)) return p;
            }
        }
    }
}
