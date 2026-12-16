using System;
using FolderPopup.Domain;

namespace FolderPopup.Application
{
    public enum LaunchOutcome { Launched, NeedsConfirmation, Missing }

    public interface IProcessLauncher
    {
        void Launch(PopupItem item, string runPath);
    }

    /// <summary>
    /// Запуск элемента. Если popup.json правили вне программы, а элемент — приложение (с аргументами),
    /// просим подтверждение. Подпись защищает от случайной порчи и «тихих» правок; от вредоносной программы
    /// того же пользователя она не защита, и мы этого не обещаем.
    /// </summary>
    public sealed class LaunchService
    {
        readonly IPopupRepository _repo;
        readonly IFileSystem _fs;
        readonly IProcessLauncher _launcher;
        readonly Func<Popup, PopupItem, string> _runPath;

        public LaunchService(IPopupRepository repo, IFileSystem fs, IProcessLauncher launcher,
                             Func<Popup, PopupItem, string> runPath)
        { _repo = repo; _fs = fs; _launcher = launcher; _runPath = runPath; }

        public LaunchOutcome Launch(Popup popup, PopupItem item, bool confirmed = false)
        {
            var run = _runPath(popup, item);
            bool exists = item.Kind switch
            {
                ItemKind.StartApp => true,
                ItemKind.Folder => _fs.DirectoryExists(run),
                _ => _fs.FileExists(run)
            };
            if (!exists) return LaunchOutcome.Missing;

            bool risky = item.Kind is ItemKind.App or ItemKind.Link or ItemKind.StartApp;
            if (risky && !confirmed && _repo.GetIntegrity(popup.Id) == IntegrityState.Tampered)
                return LaunchOutcome.NeedsConfirmation;

            _launcher.Launch(item, run);
            return LaunchOutcome.Launched;
        }

        /// <summary>Пользователь подтвердил: текущее содержимое считаем доверенным.</summary>
        public void Trust(Popup popup) => _repo.Reseal(popup.Id);
    }
}
