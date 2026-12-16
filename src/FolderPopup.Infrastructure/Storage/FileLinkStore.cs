using System;
using System.IO;
using FolderPopup.Application;

namespace FolderPopup.Infrastructure
{
    /// <summary>Копии ярлыков внутри данных попапа: Popups\&lt;id&gt;\links\&lt;имя&gt;.</summary>
    public sealed class FileLinkStore : ILinkStore
    {
        readonly string _popupsRoot;
        public FileLinkStore(string popupsRoot) { _popupsRoot = popupsRoot; }

        public string PathOf(string popupId, string fileName)
        {
            if (!JsonPopupRepository.IsValidId(popupId)) throw new ArgumentException("popupId");
            // только имя файла: «..\..\x» не пройдёт
            if (fileName != Path.GetFileName(fileName) || fileName.Length == 0) throw new ArgumentException("fileName");
            return Path.Combine(_popupsRoot, popupId, "links", fileName);
        }

        public void Copy(string popupId, string fileName, string sourcePath)
        {
            var dest = PathOf(popupId, fileName);
            Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
            File.Copy(sourcePath, dest, true);
        }

        public void Delete(string popupId, string fileName)
        {
            var p = PathOf(popupId, fileName);
            if (File.Exists(p)) File.Delete(p);
        }
    }
}
