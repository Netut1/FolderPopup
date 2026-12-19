using System;
using FolderPopup.Domain;

namespace FolderPopup.Application
{
    /// <summary>
    /// «Хранилище» оригиналов, снятых с рабочего стола: &lt;корень&gt;\&lt;название попапа&gt;\файл.
    /// Все перемещения идут через FileActionService, поэтому защищены проверкой путей, пишутся в журнал и отменяются.
    /// Хранилище никогда не удаляется программой: при удалении попапа файлы остаются на диске или возвращаются на стол.
    /// </summary>
    public sealed class VaultService
    {
        readonly Func<string> _root;
        readonly FileActionService _files;
        readonly IFileSystem _fs;

        public VaultService(Func<string> root, FileActionService files, IFileSystem fs)
        { _root = root; _files = files; _fs = fs; }

        public string Root => PathKey.Trim(_root());

        public string FolderFor(string popupName) => PathKey.Combine(Root, popupName);

        public bool IsInVault(string path) => PathKey.IsStrictlyInside(path, Root);

        /// <summary>Переносит оригинал в папку попапа. Ссылки во всех попапах обновляются.</summary>
        public JournalEntry Store(string path, string popupName)
        {
            var dir = FolderFor(popupName);
            if (!_fs.DirectoryExists(dir)) _fs.CreateDirectory(dir);
            return _files.MoveOriginal(path, dir);
        }

        /// <summary>Попап переименован: папка с файлами получает новое имя, ссылки следуют за ней. Нет папки: ничего не делаем.</summary>
        public JournalEntry? RenamePopupFolder(string oldName, string newName)
        {
            var old = FolderFor(oldName);
            if (!_fs.DirectoryExists(old)) return null;
            return _files.RenameOriginal(old, newName);
        }

        /// <summary>Возвращает оригинал в указанную папку (обычно на рабочий стол).</summary>
        /// <param name="detach">Убрать записи об этом файле из попапов; «Отменить» вернёт файл и записи.</param>
        public JournalEntry Return(string path, string destDir, bool detach = false) => _files.MoveOriginal(path, destDir, detach);

        public bool HasFiles(string popupName)
        {
            var d = FolderFor(popupName);
            return _fs.DirectoryExists(d);
        }
    }
}
