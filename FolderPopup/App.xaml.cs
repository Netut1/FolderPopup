using System;
using System.IO;
using System.Linq;
using System.Windows;
namespace FolderPopup;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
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

        // Служебные режимы для меню попапа (свойства, архив)
        if (a.Length == 2 && a[0] == "--props") { Tools.ShowProperties(a[1]); Shutdown(); return; }
        if (a.Length == 2 && a[0] == "--zip") { Tools.Zip(a[1]); Shutdown(); return; }

        // Ярлык попапа: FolderPopup.exe --open <id> [перетащенные файлы...]
        if (a.Length >= 2 && a[0] == "--open")
        {
            var p = Store.Load(a[1]);
            if (p == null && Directory.Exists(a[1]))
                p = Importer.ImportOne(a[1]);   // ярлык старой версии (--open "путь к папке"): обновляем «на лету»
            if (p == null)
            {
                MessageBox.Show("Попап не найден. Откройте Folder Popup и нажмите «Создать / обновить ярлыки».", "Folder Popup");
                Shutdown();
                return;
            }

            var dropped = a.Skip(2).ToList();
            if (dropped.Count > 0)   // файлы перетащили на ярлык попапа
            {
                foreach (var d in dropped)
                    if (Store.AddItem(p, d) != null) Store.RemoveDroppedOriginal(d);
                ShortcutHelper.Create(p);
                Shutdown();
                return;
            }

            new PopupWindow(p).Show();
        }
        else new MainWindow().Show();
    }
}
