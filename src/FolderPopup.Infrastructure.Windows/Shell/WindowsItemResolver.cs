using System;
using System.IO;
using System.Linq;
using FolderPopup.Application;
using FolderPopup.Domain;

namespace FolderPopup.Infrastructure.Windows
{
    /// <summary>
    /// Что за элемент перетащили: папка, файл, программа, ярлык (читаем его цель), приложение «Пуск» или копия ярлыка.
    /// Причины отказа — машинные коды (self-shortcut, not-found, error:...): текст подбирает интерфейс.
    /// </summary>
    public sealed class WindowsItemResolver : IItemResolver
    {
        readonly IStartAppsCatalog _startApps;
        readonly string _selfExe;

        public WindowsItemResolver(IStartAppsCatalog startApps, string selfExe)
        { _startApps = startApps; _selfExe = selfExe; }

        public ResolvedItem? Resolve(string path, out string reason)
        {
            reason = "";
            try
            {
                var id = PopupItem.NewId();

                // приложение из меню «Пуск», выбранное в списке: shell:AppsFolder\<id>
                if (path.StartsWith(StartAppsCatalog.Prefix, StringComparison.OrdinalIgnoreCase))
                {
                    var appId = path.Substring(StartAppsCatalog.Prefix.Length);
                    var found = _startApps.List().FirstOrDefault(a => string.Equals(a.AppId, appId, StringComparison.OrdinalIgnoreCase));
                    if (found == null) { reason = "not-found"; return null; }
                    return new ResolvedItem(new PopupItem(id, found.Name, ItemKind.StartApp, found.AppId, source: path),
                                            iconSource: StartAppsCatalog.ParsingName(found.AppId));
                }

                if (Directory.Exists(path))
                {
                    var n = Path.GetFileName(path.TrimEnd('\\', '/'));
                    return new ResolvedItem(new PopupItem(id, n.Length > 0 ? n : path, ItemKind.Folder, path, source: path));
                }
                if (!File.Exists(path)) { reason = "not-found"; return null; }

                var ext = Path.GetExtension(path).ToLowerInvariant();
                var name = Path.GetFileNameWithoutExtension(path);

                if (ext == ".url")
                    return new ResolvedItem(new PopupItem(id, name, ItemKind.Link, id + ext, source: path), linkSource: path);

                if (ext == ".lnk")
                {
                    var d = ShellLink.Read(path);
                    if (d == null) { reason = "error:unreadable-shortcut"; return null; }
                    if (string.Equals(d.Target, _selfExe, StringComparison.OrdinalIgnoreCase)) { reason = "self-shortcut"; return null; }

                    if (d.Target.Length > 0 && File.Exists(d.Target))
                    {
                        // у ярлыка нет своей иконки: берём иконку программы (без стрелки ярлыка)
                        var il = d.IconPath.Trim();
                        string? iconSource = il.Length == 0 ? d.Target : null;
                        return new ResolvedItem(new PopupItem(id, name, ItemKind.App, d.Target, d.Arguments, d.WorkingDirectory, path), iconSource: iconSource);
                    }
                    if (d.Target.Length > 0 && Directory.Exists(d.Target))
                        return new ResolvedItem(new PopupItem(id, name, ItemKind.Folder, d.Target, source: path));

                    // Store-приложения: ищем такое же в «Пуске» и ссылаемся напрямую
                    var app = _startApps.FindByName(name);
                    if (app != null)
                        return new ResolvedItem(new PopupItem(id, name, ItemKind.StartApp, app.AppId, source: path),
                                                iconSource: StartAppsCatalog.ParsingName(app.AppId));
                    return new ResolvedItem(new PopupItem(id, name, ItemKind.Link, id + ext, source: path), linkSource: path);
                }

                return new ResolvedItem(new PopupItem(id, name, ext == ".exe" ? ItemKind.App : ItemKind.File, path, source: path));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                reason = "error:" + ex.Message;
                return null;
            }
        }
    }
}
