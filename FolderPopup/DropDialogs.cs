using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
namespace FolderPopup;

public enum DesktopChoice { Cancel, Keep, MoveLast, Choose }
public enum ShortcutChoice { Cancel, Delete, Keep }
public enum TakeOutChoice { Cancel, Desktop, Up }

// Диалоги для перетаскивания. Кнопки здесь те же «таблетки», что и везде (общий стиль из Styles.xaml)
public static class DropDialogs
{
    // Окно с текстом и вертикальным списком кнопок; возвращает номер нажатой кнопки или 0 (отмена / закрытие)
    static int Choose(Window? owner, string title, string text, params (string label, int id, bool accent, string? tip)[] options)
    {
        int result = 0;
        var panel = new StackPanel { Margin = new Thickness(20), MinWidth = 340, MaxWidth = 420 };
        panel.Children.Add(new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 16) });

        var w = new Window
        {
            Title = title,
            Content = panel,
            SizeToContent = SizeToContent.WidthAndHeight,
            ResizeMode = ResizeMode.NoResize,
            ShowInTaskbar = owner == null,
            Topmost = owner == null || owner.Topmost
        };
        if (owner != null) { w.Owner = owner; w.WindowStartupLocation = WindowStartupLocation.CenterOwner; }
        else w.WindowStartupLocation = WindowStartupLocation.CenterScreen;

        foreach (var o in options)
        {
            var b = new Button { Content = o.label, Margin = new Thickness(0, 0, 0, 8), ToolTip = o.tip };
            if (o.accent) b.IsDefault = true;   // акцентная кнопка (стиль берётся из IsDefault)
            int id = o.id;
            b.Click += (_, _) => { result = id; w.Close(); };
            panel.Children.Add(b);
        }
        var cancel = new Button { Content = L.T("Отмена"), IsCancel = true };
        cancel.Click += (_, _) => { result = 0; w.Close(); };
        panel.Children.Add(cancel);

        w.ShowDialog();
        return result;
    }

    static string Short(string path)
    {
        var n = Path.GetFileName(path.TrimEnd('\\', '/'));
        return n.Length > 0 ? n : path;
    }

    // Что делать с оригиналами, которые перетащили с рабочего стола в попап
    public static DesktopChoice AskDesktopMove(Window? owner, IList<string> names, string? lastDir)
    {
        string what = names.Count == 1 ? "«" + names[0] + "»" : L.F("объектов: {0}", names.Count);
        string text = L.F("Добавляется в попап: {0}.\nКуда переместить оригинал с рабочего стола?", what);

        var opts = new List<(string label, int id, bool accent, string? tip)>();
        bool hasLast = !string.IsNullOrEmpty(lastDir) && Directory.Exists(lastDir);
        if (hasLast) opts.Add((L.F("Переместить в «{0}»", Short(lastDir!)), 1, true, lastDir));
        opts.Add((L.T("Выбрать папку…"), 2, !hasLast, null));
        opts.Add((L.T("Оставить на рабочем столе"), 3, false, null));

        return Choose(owner, "Folder Popup", text, opts.ToArray()) switch
        {
            1 => DesktopChoice.MoveLast,
            2 => DesktopChoice.Choose,
            3 => DesktopChoice.Keep,
            _ => DesktopChoice.Cancel
        };
    }

    // Ярлыки с рабочего стола: программа, на которую они ссылаются, добавляется в попап, а сам ярлык можно убрать
    public static ShortcutChoice AskShortcuts(Window? owner, IList<string> names)
    {
        string what = names.Count == 1 ? "«" + names[0] + "»" : L.F("ярлыков: {0}", names.Count);
        string text = L.F("Добавляется в попап: {0}.\nПрограмма, на которую ссылается ярлык, окажется в попапе. Что сделать с самим ярлыком на рабочем столе?", what);
        return Choose(owner, "Folder Popup", text,
            (L.T("Удалить ярлык с рабочего стола"), 1, true, null),
            (L.T("Оставить на рабочем столе"), 2, false, null)) switch
        {
            1 => ShortcutChoice.Delete,
            2 => ShortcutChoice.Keep,
            _ => ShortcutChoice.Cancel
        };
    }

    // Окно выбора папки (проводник), начиная с последнего выбранного места
    public static string? PickFolder(Window? owner, string? lastDir)
    {
        var d = new OpenFolderDialog { Title = L.T("Куда переместить оригинал?") };
        if (!string.IsNullOrEmpty(lastDir) && Directory.Exists(lastDir)) d.InitialDirectory = lastDir;
        bool? ok = owner != null ? d.ShowDialog(owner) : d.ShowDialog();
        return ok == true ? d.FolderName : null;
    }

    // Вынесли элемент из папки наружу: на рабочий стол или на уровень выше
    public static TakeOutChoice AskTakeOut(Window? owner, string itemName, string? parentName)
    {
        var opts = new List<(string label, int id, bool accent, string? tip)>
        {
            (L.T("На рабочий стол"), 1, true, null)
        };
        if (parentName != null) opts.Add((L.F("На уровень выше ({0})", parentName), 2, false, null));

        return Choose(owner, "Folder Popup", L.F("Куда переместить «{0}»?", itemName), opts.ToArray()) switch
        {
            1 => TakeOutChoice.Desktop,
            2 => TakeOutChoice.Up,
            _ => TakeOutChoice.Cancel
        };
    }
}

// Добавление перетащенных файлов в попап
public static class DropFlow
{
    static bool IsShortcut(string path)
    {
        var e = Path.GetExtension(path);
        return e.Equals(".lnk", StringComparison.OrdinalIgnoreCase) || e.Equals(".url", StringComparison.OrdinalIgnoreCase);
    }

    static void DeleteFile(string path)
    {
        var fi = new FileInfo(path);
        if (!fi.Exists) return;
        if (fi.IsReadOnly) fi.IsReadOnly = false;
        fi.Delete();
    }

    // Добавляет пути в попап. Для оригиналов на рабочем столе спрашивает, что с ними делать:
    // ярлыки и всё остальное обсуждаются в разных окнах. Порядок такой: добавили в попап -> сохранили -> убрали с рабочего стола.
    // Возвращает число добавленных элементов или -1, если операцию отменили
    public static int AddDropped(PopupDef p, IEnumerable<string> paths, Window? owner)
    {
        var list = paths.Select(x => x.TrimEnd('\\', '/')).Where(x => x.Length > 0)
                        .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (list.Count == 0) return 0;

        var onDesk = list.Where(FsOps.IsOnDesktop).ToList();
        var links = onDesk.Where(IsShortcut).ToList();
        var others = onDesk.Where(x => !IsShortcut(x)).ToList();
        var st = AppSettings.Current;
        string? destDir = null;
        bool deleteLinks = false;

        if (links.Count > 0)
        {
            var c = DropDialogs.AskShortcuts(owner, links.Select(x => Path.GetFileNameWithoutExtension(x)).ToList());
            if (c == ShortcutChoice.Cancel) return -1;
            deleteLinks = c == ShortcutChoice.Delete;
        }

        if (others.Count > 0)
        {
            while (true)
            {
                var c = DropDialogs.AskDesktopMove(owner, others.Select(x => Path.GetFileName(x) ?? "").ToList(), st.LastMoveDir);
                if (c == DesktopChoice.Cancel) return -1;
                if (c == DesktopChoice.Keep) break;
                if (c == DesktopChoice.MoveLast) { destDir = st.LastMoveDir; break; }

                var d = DropDialogs.PickFolder(owner, st.LastMoveDir);
                if (d == null) continue;   // папку не выбрали: возвращаемся к вопросу
                destDir = d;
                st.LastMoveDir = d;
                st.Save();
                break;
            }
        }

        int count = 0;
        bool changed = false;
        var errors = new List<string>();
        var delete = new List<string>();   // ярлыки, которые уже в попапе и теперь не нужны на рабочем столе
        var failed = new List<string>();   // что добавить не удалось (и почему): молчать об этом нельзя
        foreach (var path in list)
        {
            var it = Store.AddItem(p, path);
            if (it == null)
            {
                failed.Add(Path.GetFileName(path) + (Store.LastError.Length > 0 ? " (" + Store.LastError + ")" : ""));
                continue;
            }
            count++;
            if (!onDesk.Contains(path, StringComparer.OrdinalIgnoreCase)) continue;

            if (IsShortcut(path)) { if (deleteLinks) delete.Add(path); continue; }
            if (destDir == null) continue;
            try
            {
                var np = FsOps.MoveInto(path, destDir);
                it.Source = np;
                if (it.Kind is "file" or "folder" or "app") it.Target = np;
                changed = true;
            }
            catch (Exception ex) { errors.Add(Path.GetFileName(path) + ": " + ex.Message); }
        }
        if (changed) Store.Save(p);

        // всё добавлено и сохранено (главное окно увидит изменения само): теперь убираем ярлыки
        foreach (var f in delete)
        {
            try { DeleteFile(f); }
            catch (Exception ex) { errors.Add(Path.GetFileName(f) + ": " + ex.Message); }
        }

        if (failed.Count > 0)
            MessageBox.Show(L.T("Не удалось добавить в попап:") + "\n" + string.Join("\n", failed), "Folder Popup");
        if (errors.Count > 0)
            MessageBox.Show(L.T("Не удалось обработать оригиналы (они остались на месте):") + "\n\n" + string.Join("\n", errors),
                            "Folder Popup");
        return count;
    }
}
