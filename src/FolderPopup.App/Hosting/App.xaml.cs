using System;
using System.IO;
using System.Windows;
using FolderPopup.Application;
using FolderPopup.Infrastructure.Windows;

namespace FolderPopup.Presentation;

public partial class App : System.Windows.Application
{
    InstanceChannel? _channel;
    HostCoordinator? _host;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        ShutdownMode = ShutdownMode.OnExplicitShutdown;   // программа живёт в трее, пока пользователь не выберет «Выход»

        // Неожиданная ошибка в интерфейсе не должна закрывать резидентную программу: пишем в журнал и продолжаем
        DispatcherUnhandledException += (_, ex) => { LogError(ex.Exception); ex.Handled = true; };

        var cmd = HostCommand.Parse(e.Args);
        if (cmd.Action is HostAction.OpenPopup or HostAction.OpenLegacy && MonitorHelper.TryGetCursor(out var cx, out var cy))
        { cmd.CursorX = cx; cmd.CursorY = cy; }   // курсор запоминаем сразу: пока процесс стартует, мышь может уйти

        if (cmd.Action == HostAction.Cleanup) { RunCleanup(cmd.Purge); Shutdown(); return; }
        if (cmd.Action == HostAction.Configure) { RunConfigure(cmd); Shutdown(); return; }

        _channel = InstanceChannel.Acquire();
        if (!_channel.IsHost)
        {
            // Уже работает резидентный процесс: передаём ему команду и завершаемся
            if (cmd.Action != HostAction.None && !InstanceChannel.Send(cmd, 6000))
                MessageBox.Show("Folder Popup не отвечает. Закройте его в диспетчере задач и запустите заново.", "Folder Popup",
                                MessageBoxButton.OK, MessageBoxImage.Warning);
            Shutdown();
            return;
        }

        AppServices.Init();
        StyleManager.Apply();   // правила вида выбранного стиля и светлая или тёмная палитра
        LegacyCleanup.RemoveStalePinVerb();

        if (cmd.Action == HostAction.Repair) { RunRepair(); Shutdown(); return; }

        _host = new HostCoordinator(this);
        _channel.StartServer(c => Dispatcher.BeginInvoke(new Action(() => _host!.Handle(c))));
        _host.Handle(cmd);
        DataMigration.RunInBackground(AppServices.Instance);   // после обновления один раз приводит данные к новому формату
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _host?.Dispose();
        _channel?.Dispose();
        base.OnExit(e);
    }

    // Деинсталляция: останавливаем работающую программу, убираем ярлыки попапов и данные программы.
    // Папка с перенесёнными файлами не трогается никогда.
    static void RunCleanup(bool purge)
    {
        if (!InstanceChannel.Acquire().IsHost)
        {
            InstanceChannel.Send(new HostCommand { Action = HostAction.Quit }, 3000);
            InstanceChannel.WaitUntilFree(8000);
        }
        try
        {
            var shortcuts = new DesktopShortcutService(AppServices.ExePath,
                new[] { Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                        Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory) }, _ => false);
            shortcuts.DeleteAllOurs();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException) { }
        try { FolderPopup.Infrastructure.Windows.Autostart.Set(false, AppServices.ExePath); } catch { }
        try { FolderPopup.Infrastructure.Windows.ExplorerNewMenu.Disable(); } catch { }
        // Данные программы стираются только по явному выбору пользователя (--purge); папка с перенесёнными файлами не трогается никогда
        if (purge)
            try { Directory.Delete(Config.Dir, true); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    // Установщик: язык, автозапуск и что делать со старыми данными. Данные не удаляются, а только копируются или откладываются в копию.
    static void RunConfigure(HostCommand c)
    {
        try
        {
            if (!InstanceChannel.Acquire().IsHost) { InstanceChannel.Send(new HostCommand { Action = HostAction.Quit }, 3000); InstanceChannel.WaitUntilFree(8000); }
            FolderPopup.Infrastructure.DataBackup.Run(Config.Dir, c.DataMode, DateTime.Now);
            if (c.Lang.Length > 0) { AppSettings.Current.Language = c.Lang; AppSettings.Current.Save(); }
            if (c.Autostart is bool on) FolderPopup.Infrastructure.Windows.Autostart.Set(on, AppServices.ExePath);
            if (c.ExplorerNew is bool nm)
            {
                AppSettings.Current.ExplorerNew = nm;
                AppSettings.Current.Save();
                if (nm) FolderPopup.Infrastructure.Windows.ExplorerNewMenu.Enable(AppServices.ExePath, L.T("Попап"));
                else FolderPopup.Infrastructure.Windows.ExplorerNewMenu.Disable();
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { LogError(ex); }
    }

    // После установки или обновления: привязываем существующие ярлыки к этой программе
    static void RunRepair()
    {
        var s = AppServices.Instance;
        var covered = new System.Collections.Generic.HashSet<string>();
        try { s.RepairShortcuts(covered); }   // в том числе ярлыки версии 1.x (--open путь) и от удалённой копии программы
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { LogError(ex); }
        foreach (var p in s.Popups.LoadAll().Popups)
        {
            try
            {
                if (!s.Shortcuts.Exists(p)) continue;
                s.Shortcuts.Create(p, s.Icons.BuildDesktopIcon(p));   // новый путь к exe и актуальная иконка
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException) { }
        }
    }

    public static void LogError(Exception ex)
    {
        try
        {
            Directory.CreateDirectory(Config.Dir);
            File.AppendAllText(Config.ErrorLog, DateTime.Now.ToString("s") + "\n" + ex + "\n\n");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}
