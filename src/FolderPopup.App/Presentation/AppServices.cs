using System;
using System.Collections.Generic;
using System.IO;
using FolderPopup.Application;
using FolderPopup.Domain;
using FolderPopup.Infrastructure;
using FolderPopup.Infrastructure.Windows;

namespace FolderPopup.Presentation;

/// <summary>
/// Корень композиции: здесь, и только здесь, собирается граф объектов (без DI-контейнера).
/// Окна получают готовые сервисы и ничего не создают сами.
/// </summary>
public sealed class AppServices
{
    public static AppServices Instance { get; private set; } = null!;
    public static void Init() => Instance = new AppServices();

    public static string ExePath { get; } = Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "FolderPopup.exe");

    public JsonPopupRepository Repo { get; }
    public PopupService Popups { get; }
    public ItemService Items { get; }
    public FileActionService Files { get; }
    public LaunchService Launch { get; }
    public IStartAppsCatalog StartApps { get; }
    public IDesktopShortcuts Shortcuts { get; }
    public ILinkStore Links { get; }
    public IOperationJournal Journal { get; }
    public IconService Icons { get; }
    public PathSafetyPolicy Policy { get; }
    public VaultService Vault { get; }

    AppServices()
    {
        Directory.CreateDirectory(Config.PopupsDir);
        Repo = new JsonPopupRepository(Config.PopupsDir, new HmacSigner(Config.KeyFile));
        Popups = new PopupService(Repo);
        Links = new FileLinkStore(Config.PopupsDir);
        Journal = new JsonlOperationJournal(Config.JournalFile);
        Policy = SystemPaths.CreatePolicy(Config.Dir);
        StartApps = new StartAppsCatalog();
        Items = new ItemService(Popups, new WindowsItemResolver(StartApps, ExePath), Links);
        Files = new FileActionService(new ManagedFileOperations(), new FileSystemProbe(), Journal, Policy, Popups, Config.TrashDir);
        Vault = new VaultService(VaultRoot, Files, new FileSystemProbe());
        Launch = new LaunchService(Repo, new FileSystemProbe(), new WindowsProcessLauncher(), RunPath);
        Shortcuts = new DesktopShortcutService(ExePath,
            new[] { Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                    Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory) },
            id => Repo.Load(id) != null);
        Icons = new IconService(Links);
    }

    /// <summary>Корень хранилища оригиналов: из настроек либо %USERPROFILE%\FolderPopup.</summary>
    public static string VaultRoot()
    {
        var r = AppSettings.Current.VaultRoot;
        return r.Length > 0 ? r : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "FolderPopup");
    }

    /// <summary>Что реально запускать/открывать: копия ярлыка внутри данных попапа, идентификатор «Пуск» или путь.</summary>
    public string RunPath(Popup popup, PopupItem item) => item.Kind switch
    {
        ItemKind.Link => Links.PathOf(popup.Id, item.Target),
        _ => item.Target
    };

    /// <summary>Где лежит оригинал (для «Открыть расположение»); null — места нет (приложения «Пуск»).</summary>
    public string? OriginalPath(Popup popup, PopupItem item)
    {
        if (item.Kind == ItemKind.StartApp) return null;
        if (item.Kind == ItemKind.Link)
            return item.Source.Length > 0 && File.Exists(item.Source) ? item.Source : RunPath(popup, item);
        return item.Target;
    }

    public bool Exists(Popup popup, PopupItem item) => item.Kind switch
    {
        ItemKind.StartApp => StartApps.Exists(item.Target),
        ItemKind.Folder => Directory.Exists(item.Target),
        _ => File.Exists(RunPath(popup, item))
    };

    /// <summary>Пересобирает иконку ярлыка на рабочем столе, если изменился состав попапа или иконки.</summary>
    public void RefreshShortcut(Popup popup)
    {
        try
        {
            var ico = Icons.BuildDesktopIcon(popup);
            if (Shortcuts.NeedsIcon(popup, ico)) Shortcuts.Create(popup, ico);
            Icons.CleanupDesktopIcons(popup, ico);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException) { }
    }

    public void RefreshShortcutAsync(Popup popup) => Sta.Run(() => RefreshShortcut(popup));
}

/// <summary>Короткие фоновые задачи в STA-потоке (COM, рисование иконок).</summary>
public static class Sta
{
    public static void Run(Action work)
    {
        var t = new System.Threading.Thread(() => { try { work(); } catch { } }) { IsBackground = true, Name = "STA-task" };
        t.SetApartmentState(System.Threading.ApartmentState.STA);
        t.Start();
    }
}
