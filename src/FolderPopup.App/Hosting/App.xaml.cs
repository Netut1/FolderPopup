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
        if (cmd.Action == HostAction.OpenPopup && MonitorHelper.TryGetCursor(out var cx, out var cy))
        { cmd.CursorX = cx; cmd.CursorY = cy; }   // курсор запоминаем сразу: пока процесс стартует, мышь может уйти

        if (cmd.Action == HostAction.Cleanup) { RunCleanup(); Shutdown(); return; }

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
        Theme.Apply();   // подключаем светлую или тёмную палитру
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
    static void RunCleanup()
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
        try { Directory.Delete(Config.Dir, true); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    // После установки или обновления: привязываем существующие ярлыки к этой программе
    static void RunRepair()
    {
        var s = AppServices.Instance;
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
