using System;
using System.Collections.Generic;
using System.IO;
using FolderPopup.Application;
using FolderPopup.Domain;

namespace FolderPopup.Infrastructure.Windows
{
    /// <summary>
    /// Ярлыки попапов на рабочем столе. «Наш» ярлык узнаётся по метке в описании («FolderPopup:&lt;id&gt;»), а не по имени exe:
    /// чужие ярлыки на похожие программы мы не трогаем.
    /// Закреплённые на панели задач копии не переписываем: Проводник держит их у себя, подмена файла может сбросить закрепление.
    /// </summary>
    public sealed class DesktopShortcutService : IDesktopShortcuts
    {
        public const string Marker = "FolderPopup:";

        readonly string _exePath;
        readonly string[] _desktopDirs;
        readonly Func<string, bool> _popupExists;

        public DesktopShortcutService(string exePath, IEnumerable<string> desktopDirs, Func<string, bool> popupExists)
        {
            _exePath = exePath;
            _desktopDirs = new List<string>(desktopDirs).ToArray();
            _popupExists = popupExists;
        }

        string Desktop => _desktopDirs[0];
        string LnkPath(Popup p) => Path.Combine(Desktop, p.Name + ".lnk");

        /// <summary>Наш ли ярлык: метка версии 2 или, для версии 1.x, «--open &lt;id&gt;» на наш exe либо на существующий попап.</summary>
        public bool IsOurs(string lnk)
        {
            var d = ShellLink.Read(lnk);
            if (d == null) return false;
            if (d.Description.StartsWith(Marker, StringComparison.Ordinal)) return true;
            if (!d.Arguments.StartsWith("--open ", StringComparison.Ordinal)) return false;

            var exe = Path.GetFileName(d.Target);
            if (string.Equals(exe, Path.GetFileName(_exePath), StringComparison.OrdinalIgnoreCase)) return true;
            if (string.Equals(exe, "FolderPopup.exe", StringComparison.OrdinalIgnoreCase)) return true;
            var id = d.Arguments.Substring(7).Trim().Trim('"');
            return JsonPopupRepository.IsValidId(id) && _popupExists(id);
        }

        /// <summary>
        /// После установки или обновления: все наши ярлыки с «--open …» (в том числе версии 1.x с путём к папке и от удалённой копии программы)
        /// привязываются к этой программе. resolve по тексту после «--open» возвращает попап (либо null — ярлык не трогаем).
        /// Закреплённые на панели задач копии не переписываем. Возвращает число перепривязанных ярлыков.
        /// </summary>
        public int RepairAll(Func<string, Popup?> resolve, Func<Popup, string> icon, ISet<string>? covered)
        {
            int n = 0;
            foreach (var dir in _desktopDirs)
            {
                List<string> files;
                try { files = new List<string>(Directory.EnumerateFiles(dir, "*.lnk")); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { continue; }

                foreach (var lnk in files)
                {
                    try
                    {
                        var d = ShellLink.Read(lnk);
                        if (d == null || !d.Arguments.StartsWith("--open", StringComparison.Ordinal)) continue;
                        if (!IsOurs(lnk)) continue;
                        var arg = d.Arguments.Substring(6).Trim().Trim('"');
                        var p = resolve(arg);
                        if (p == null) continue;
                        ShellLink.Write(lnk, new ShellLinkData
                        {
                            Target = _exePath, Arguments = "--open " + p.Id,
                            IconPath = icon(p), IconIndex = 0, Description = Marker + p.Id
                        });
                        ShellLink.NotifyChanged(lnk, dir);
                        n++; covered?.Add(p.Id);
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException) { }
                }
            }
            return n;
        }

        public bool NameBusy(string name)
        {
            var lnk = Path.Combine(Desktop, name + ".lnk");
            return File.Exists(lnk) && !IsOurs(lnk);
        }

        public bool Create(Popup popup, string iconPath)
        {
            var lnk = LnkPath(popup);
            if (File.Exists(lnk) && !IsOurs(lnk)) return false;   // чужой ярлык не затираем

            ShellLink.Write(lnk, new ShellLinkData
            {
                Target = _exePath,
                Arguments = "--open " + popup.Id,
                IconPath = iconPath,
                IconIndex = 0,
                Description = Marker + popup.Id
            });
            ShellLink.NotifyChanged(lnk, Desktop);
            return true;
        }

        public bool Exists(Popup popup) { var l = LnkPath(popup); return File.Exists(l) && IsOurs(l); }

        public bool NeedsIcon(Popup popup, string iconPath)
        {
            var lnk = LnkPath(popup);
            if (!File.Exists(lnk) || !IsOurs(lnk)) return false;
            var d = ShellLink.Read(lnk);
            return d == null || !d.IconPath.StartsWith(iconPath, StringComparison.OrdinalIgnoreCase);
        }

        public void Delete(Popup popup)
        {
            try
            {
                var lnk = LnkPath(popup);
                if (File.Exists(lnk) && IsOurs(lnk)) { File.Delete(lnk); ShellLink.NotifyChanged(lnk, Desktop); }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }

        public void DeleteAllOurs()
        {
            foreach (var dir in _desktopDirs)
            {
                try
                {
                    foreach (var f in Directory.EnumerateFiles(dir, "*.lnk"))
                        if (IsOurs(f)) { try { File.Delete(f); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
                    ShellLink.NotifyChanged(dir, dir);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            }
        }
    }
}
