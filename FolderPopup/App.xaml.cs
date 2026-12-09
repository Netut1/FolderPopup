using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
namespace FolderPopup;

public partial class App : Application
{
    // Главное окно может быть открыто только одно: второй запуск лишь показывает уже открытое окно
    static Mutex? _mutex;
    static EventWaitHandle? _showEvent;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        // Неожиданная ошибка в интерфейсе не должна закрывать программу: записываем её в журнал и продолжаем
        DispatcherUnhandledException += (_, ex) =>
        {
            try
            {
                Directory.CreateDirectory(Config.Dir);
                File.AppendAllText(Path.Combine(Config.Dir, "error.log"), DateTime.Now.ToString("s") + "\n" + ex.Exception + "\n\n");
            }
            catch { }
            ex.Handled = true;
            if (Windows.Count == 0) Shutdown();   // окон не осталось: не оставляем невидимый процесс
        };
        Theme.Apply();   // подключаем светлую или тёмную палитру
        var a = e.Args;

        // Деинсталляция: убираем ярлыки попапов с рабочего стола и все данные
        if (a.Length == 1 && a[0] == "--cleanup")
        {
            ShortcutHelper.DeleteAllOurs();
            try { Directory.Delete(Config.Dir, true); } catch { }
            Shutdown();
            return;
        }

        // После установки или обновления: привязываем ярлыки к этой программе (в том числе от версии 1.x)
        if (a.Length == 1 && a[0] == "--repair")
        {
            Importer.RepairAll();
            Shutdown();
            return;
        }

        // Установщик: закрепить на панели задач (по выбору пользователя)
        if (a.Length == 1 && a[0] == "--pin-taskbar")
        {
            Tools.PinToTaskbar();
            Shutdown();
            return;
        }

        // Служебные режимы для меню попапа (свойства, архивы)
        if (a.Length == 2 && a[0] == "--props") { Tools.ShowProperties(a[1]); Shutdown(); return; }
        if (a.Length == 2 && a[0] == "--zip") { Tools.Zip(a[1]); Shutdown(); return; }
        if (a.Length == 2 && a[0] == "--rar") { Tools.Rar(a[1]); Shutdown(); return; }

        // Ярлык попапа: FolderPopup.exe --open <id> [перетащенные файлы...]
        if (a.Length >= 2 && a[0] == "--open")
        {
            var p = Store.Load(a[1]);
            if (p == null && Directory.Exists(a[1]))
                p = Importer.ImportOne(a[1]);   // ярлык старой версии (--open "путь к папке"): обновляем «на лету»
            if (p == null)
            {
                MessageBox.Show(L.T("Попап не найден. Откройте Folder Popup и нажмите «Создать / обновить ярлыки»."), "Folder Popup");
                Shutdown();
                return;
            }

            var dropped = a.Skip(2).ToList();
            if (dropped.Count > 0)   // файлы перетащили на ярлык попапа
            {
                ShutdownMode = ShutdownMode.OnExplicitShutdown;   // окна с вопросами не должны завершать программу
                DropFlow.AddDropped(p, dropped, null);
                ShortcutHelper.Create(p);
                Shutdown();
                return;
            }

            new PopupWindow(p).Show();
            return;
        }

        // Главное окно: только одна копия
        if (!AcquireSingleInstance())
        {
            Shutdown();
            return;
        }
        var main = new MainWindow();
        MainWindow = main;
        main.Show();
        StartShowListener();
    }

    static bool AcquireSingleInstance()
    {
        try
        {
            _mutex = new Mutex(true, "FolderPopup.Main.Instance", out bool created);
            _showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, "FolderPopup.Main.Show");
            if (created) return true;
            try { _showEvent.Set(); } catch { }   // просим уже открытое окно показаться
            return false;
        }
        catch { return true; }   // если не получилось создать мьютекс, лучше запуститься, чем не запуститься
    }

    // Ждём сигнала от второго запуска и выводим окно на передний план
    void StartShowListener()
    {
        var ev = _showEvent;
        if (ev == null) return;
        var t = new Thread(() =>
        {
            while (true)
            {
                try { ev.WaitOne(); } catch { return; }
                try { Dispatcher.Invoke(BringMainToFront); } catch { return; }
            }
        });
        t.IsBackground = true;
        t.Start();
    }

    void BringMainToFront()
    {
        var w = MainWindow;
        if (w == null) return;
        if (w.WindowState == WindowState.Minimized) w.WindowState = WindowState.Normal;
        w.Show();
        w.Topmost = true;    // Windows не даёт чужим процессам забирать фокус, поэтому на миг делаем окно «поверх всех»
        w.Topmost = false;
        w.Activate();
        w.Focus();
    }
}
