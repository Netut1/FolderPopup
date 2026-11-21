using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Windows.Media;
using System.Threading.Tasks;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using Microsoft.Win32;
namespace FolderPopup;

public partial class MainWindow : Window
{
    List<PopupDef> _popups = new();

    public MainWindow()
    {
        InitializeComponent();
        SourceInitialized += OnSourceInit;
        Reload();
        Loaded += async (_, _) => { OfferImport(); await AutoCheckUpdatesAsync(); };   // импорт из версии 1.x и проверка обновлений раз в сутки
    }

    // ---------- оформление окна ----------

    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int v, int size);
    [DllImport("dwmapi.dll")] static extern int DwmExtendFrameIntoClientArea(IntPtr h, ref MARGINS m);
    [StructLayout(LayoutKind.Sequential)] struct MARGINS { public int L, R, T, B; }

    // Windows 11: матовое стекло (акрил) и скруглённые углы; на Windows 10 обычный фон
    void OnSourceInit(object? s, EventArgs e)
    {
        var h = new WindowInteropHelper(this).Handle;
        if (Environment.OSVersion.Version.Build >= 22621)
        {
            HwndSource.FromHwnd(h).CompositionTarget.BackgroundColor = Colors.Transparent;
            var m = new MARGINS { L = -1, R = -1, T = -1, B = -1 };
            DwmExtendFrameIntoClientArea(h, ref m);
            int v = Theme.IsLight ? 0 : 1; DwmSetWindowAttribute(h, 20, ref v, 4);   // тема окна
            v = 3;                         DwmSetWindowAttribute(h, 38, ref v, 4);   // акрил
            v = 2;                         DwmSetWindowAttribute(h, 33, ref v, 4);   // скруглённые углы
        }
        else Background = (Brush)FindResource("BgSolid");
    }

    void TitleBar_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Left) DragMove();
    }

    void Min_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    void Close_Click(object sender, RoutedEventArgs e) => Close();

    // Перечитывает попапы с диска; раскрытые строки остаются раскрытыми
    void Reload(string? expandId = null)
    {
        var open = _popups.Where(x => x.Expanded).Select(x => x.Id).ToHashSet();
        _popups = Store.LoadAll();
        foreach (var x in _popups) x.Expanded = open.Contains(x.Id) || x.Id == expandId;
        Tree.ItemsSource = null;
        Tree.ItemsSource = _popups;
        EmptyHint.Visibility = _popups.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    void Info(string text) => MessageBox.Show(this, text, "Folder Popup");

    // Попап, к которому относится выделенная строка (сам попап или его элемент)
    PopupDef? NeedPopup()
    {
        var p = Tree.SelectedItem switch { PopupDef d => d, PopupItem i => i.Owner, _ => null };
        if (p == null) Info("Сначала выберите попап в списке.");
        return p;
    }

    // Проверка названия; возвращает текст ошибки или null
    string? CheckName(string name, PopupDef? except = null)
    {
        if (Store.BadName(name)) return "Название не должно быть пустым и содержать символы \\ / : * ? \" < > |";
        if (Store.NameTaken(name, except)) return "Попап с таким названием уже есть.";
        if (ShortcutHelper.NameBusy(name)) return "На рабочем столе уже есть другой ярлык с таким именем. Выберите другое название.";
        return null;
    }

    void Create_Click(object sender, RoutedEventArgs e)
    {
        var name = Prompt.Ask(this, "Название попапа");
        if (name == null) return;
        var err = CheckName(name);
        if (err != null) { Info(err); return; }

        var p = Store.Create(name);
        ShortcutHelper.Create(p);
        Reload(p.Id);
    }

    void Rename_Click(object sender, RoutedEventArgs e)
    {
        var p = NeedPopup();
        if (p == null) return;
        var name = Prompt.Ask(this, "Новое название", p.Name);
        if (name == null || name == p.Name) return;
        var err = CheckName(name, p);
        if (err != null) { Info(err); return; }

        ShortcutHelper.Delete(p);   // убираем ярлык со старым именем
        p.Name = name;
        Store.Save(p);
        ShortcutHelper.Create(p);
        Reload(p.Id);
    }

    void AddFiles_Click(object sender, RoutedEventArgs e)
    {
        var p = NeedPopup();
        if (p == null) return;
        var d = new OpenFileDialog
        {
            Multiselect = true,
            DereferenceLinks = false,   // ярлыки берём как есть, а не их цели
            Title = "Что добавить в попап: файлы, программы, ярлыки"
        };
        if (d.ShowDialog(this) == true) AddPaths(p, d.FileNames);
    }

    void AddFolder_Click(object sender, RoutedEventArgs e)
    {
        var p = NeedPopup();
        if (p == null) return;
        var d = new OpenFolderDialog { Multiselect = true, Title = "Какие папки добавить в попап" };
        if (d.ShowDialog(this) == true) AddPaths(p, d.FolderNames);
    }

    void AddPaths(PopupDef p, IEnumerable<string> paths)
    {
        var added = new List<PopupItem>();
        Mouse.OverrideCursor = Cursors.Wait;
        try
        {
            foreach (var path in paths)
            {
                var it = Store.AddItem(p, path);
                if (it != null) added.Add(it);
            }
        }
        finally { Mouse.OverrideCursor = null; }

        // Если иконку не удалось получить сразу, ждём её в фоне (до минуты)
        var pending = added.Where(i => !File.Exists(i.IconPath)).ToList();
        if (pending.Count > 0)
            Store.EnsureIconsBackground(p, pending, 60, _ => Dispatcher.InvokeAsync(() =>
            {
                var fresh = Store.Load(p.Id);
                if (fresh != null) ShortcutHelper.Refresh(fresh);
                Reload(p.Id);
            }));

        ShortcutHelper.Refresh(p);
        Reload(p.Id);
    }

    // Проверка обновлений на GitHub не чаще раза в сутки
    async Task AutoCheckUpdatesAsync()
    {
        var stamp = Path.Combine(Config.Dir, "update.check");
        try
        {
            if (File.Exists(stamp) && (DateTime.UtcNow - File.GetLastWriteTimeUtc(stamp)).TotalHours < 24) return;
            Directory.CreateDirectory(Config.Dir);
            File.WriteAllText(stamp, DateTime.UtcNow.ToString("O"));
        }
        catch { }
        if (await Updater.CheckAndOfferAsync(this, silent: true)) Application.Current.Shutdown();
    }

    async void Update_Click(object sender, RoutedEventArgs e)
    {
        if (await Updater.CheckAndOfferAsync(this, silent: false)) Application.Current.Shutdown();
    }

    // Выбор приложений из меню «Пуск» (запускаются напрямую, без ярлыков)
    void AddApps_Click(object sender, RoutedEventArgs e)
    {
        var p = NeedPopup();
        if (p == null) return;
        var picked = AppPicker.Pick(this);
        if (picked == null || picked.Count == 0) return;

        var added = new List<PopupItem>();
        Mouse.OverrideCursor = Cursors.Wait;
        try
        {
            foreach (var a in picked)
            {
                var it = StartApps.Add(p, a);
                if (it != null) added.Add(it);
            }
        }
        finally { Mouse.OverrideCursor = null; }

        var pending = added.Where(i => !File.Exists(i.IconPath)).ToList();
        if (pending.Count > 0)   // иконку не удалось получить сразу: ждём её в фоне (до минуты)
            Store.EnsureIconsBackground(p, pending, 60, _ => Dispatcher.InvokeAsync(() =>
            {
                var fresh = Store.Load(p.Id);
                if (fresh != null) ShortcutHelper.Refresh(fresh);
                Reload(p.Id);
            }));

        ShortcutHelper.Refresh(p);
        Reload(p.Id);
    }

    void OfferImport()
    {
        if (!Importer.Pending) return;
        var folders = Importer.LegacyFolders();
        var r = MessageBox.Show(this,
            $"Найдены попапы из прошлой версии: {folders.Count}.\nСоздать из них новые попапы? Старые папки не изменятся: их содержимое добавится как ссылки.",
            "Folder Popup", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (r == MessageBoxResult.Yes)
        {
            Importer.Run(folders);
            Reload();
            Info("Готово. Проверьте новые попапы; старые папки можно удалить, когда убедитесь, что всё на месте.");
        }
        else Importer.MarkDone();
    }

    void Import_Click(object sender, RoutedEventArgs e)
    {
        var folders = Importer.LegacyFolders();
        if (folders.Count == 0) { Info("Старых попапов (папок из версии 1.x) не найдено."); return; }
        if (MessageBox.Show(this,
                $"Создать попапы из старых папок ({folders.Count})?\nСодержимое добавится как ссылки, сами папки не изменятся.",
                "Folder Popup", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        int n = Importer.Run(folders);
        Reload();
        Info($"Готово: обработано папок: {n}.");
    }

    void RemoveItem_Click(object sender, RoutedEventArgs e)
    {
        if (Tree.SelectedItem is not PopupItem it || it.Owner == null)
        {
            Info("Выберите элемент внутри попапа (раскройте попап стрелкой).");
            return;
        }
        var p = it.Owner;
        Store.RemoveItem(p, it);   // удаляется только наша запись и наша иконка
        ShortcutHelper.Refresh(p);
        Reload(p.Id);
    }

    void DeletePopup_Click(object sender, RoutedEventArgs e)
    {
        var p = NeedPopup();
        if (p == null) return;

        var links = p.Items.Where(i => i.Kind == "link").ToList();
        var msg = $"Удалить попап «{p.Name}» вместе с его иконками и данными?\nФайлы и программы, на которые он ссылается, останутся на месте.";
        if (links.Count == 0)
        {
            if (MessageBox.Show(this, msg, "Folder Popup", MessageBoxButton.YesNo, MessageBoxImage.Question)
                != MessageBoxResult.Yes) return;
        }
        else
        {
            var r = MessageBox.Show(this,
                msg + $"\n\nВ нём есть ярлыки ({links.Count}), которые хранятся только внутри попапа. Вернуть их на рабочий стол?\n\nДа: вернуть и удалить\nНет: удалить без возврата\nОтмена: не удалять",
                "Folder Popup", MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
            if (r == MessageBoxResult.Cancel) return;
            if (r == MessageBoxResult.Yes) RestoreLinks(links);
        }

        ShortcutHelper.Delete(p);
        Store.DeleteData(p);
        Reload();
    }

    static void RestoreLinks(List<PopupItem> links)
    {
        var desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        foreach (var it in links)
        {
            var ext = Path.GetExtension(it.RunPath);
            var dest = Path.Combine(desktop, it.Name + ext);
            int n = 2;
            while (File.Exists(dest)) dest = Path.Combine(desktop, $"{it.Name} ({n++}){ext}");
            try { File.Copy(it.RunPath, dest); } catch { }
        }
    }

    void Apply_Click(object sender, RoutedEventArgs e)
    {
        var busy = new List<string>();
        Mouse.OverrideCursor = Cursors.Wait;
        try
        {
            Importer.RepairAll();   // старые ярлыки (в том числе от версии 1.x) привязываем к этой программе
            _popups = Store.LoadAll();
            foreach (var p in _popups)
            {
                foreach (var it in p.Items) Store.EnsureIcon(p, it);   // догружаем недостающие иконки
                if (!ShortcutHelper.Create(p)) busy.Add(p.Name);
            }
        }
        finally { Mouse.OverrideCursor = null; }

        Reload();
        Info(busy.Count == 0
            ? "Готово: ярлыки на рабочем столе обновлены."
            : "Не удалось обновить ярлыки: на рабочем столе уже есть другие ярлыки с такими именами:\n" + string.Join(", ", busy));
    }
}
