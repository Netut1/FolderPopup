using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
namespace FolderPopup.Presentation;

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

        Dlg.Attach(w);
        w.ShowDialog();
        return result;
    }

    static string Short(string path)
    {
        var n = Path.GetFileName(path.TrimEnd('\\', '/'));
        return n.Length > 0 ? n : path;
    }

    public enum VaultChoice { Cancel, Move, KeepAlways, ChangeFolder }

    // Один раз объясняем, что произойдёт с файлами с рабочего стола
    public static VaultChoice AskVault(Window? owner, string vaultDir, bool desktopInOneDrive)
    {
        string text = L.F("Файлы и папки с рабочего стола будут перенесены в папку попапа:\n{0}\n\nИх можно вернуть на рабочий стол в любой момент, действие можно отменить. Программы и ярлыки остаются на месте.", vaultDir);
        if (desktopInOneDrive)
            text += "\n\n" + L.T("Внимание: рабочий стол синхронизируется с OneDrive. Перенесённые файлы выйдут из облака и его резервной копии.");

        return Choose(owner, "Folder Popup", text,
            (L.T("Переносить в эту папку"), 1, true, null),
            (L.T("Выбрать другую папку…"), 3, false, null),
            (L.T("Ничего не переносить, только ссылки"), 2, false, null)) switch
        {
            1 => VaultChoice.Move,
            2 => VaultChoice.KeepAlways,
            3 => VaultChoice.ChangeFolder,
            _ => VaultChoice.Cancel
        };
    }

    // Ярлыки с рабочего стола: программа, на которую они ссылаются, добавляется в попап, а сам ярлык можно убрать
    public static ShortcutChoice AskShortcuts(Window? owner, IList<string> names)
    {
        string what = names.Count == 1 ? "«" + names[0] + "»" : L.F("ярлыков: {0}", names.Count);
        string text = L.F("Добавляется в попап: {0}.\nПрограмма, на которую ссылается ярлык, окажется в попапе. Что сделать с самим ярлыком на рабочем столе?", what);
        return Choose(owner, "Folder Popup", text,
            (L.T("Убрать ярлык с рабочего стола"), 1, true, L.T("Ярлык попадёт в корзину программы, его можно вернуть")),
            (L.T("Оставить на рабочем столе"), 2, false, null)) switch
        {
            1 => ShortcutChoice.Delete,
            2 => ShortcutChoice.Keep,
            _ => ShortcutChoice.Cancel
        };
    }

    // Окно выбора папки (проводник)
    public static string? PickFolder(Window? owner, string? lastDir, string? title = null)
    {
        var d = new OpenFolderDialog { Title = title ?? L.T("Выберите папку") };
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

