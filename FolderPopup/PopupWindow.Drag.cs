using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
namespace FolderPopup;

// Перетаскивание в окне попапа:
//  - в корне попапа: изменить порядок или «закинуть» элемент в папку;
//  - внутри реальной папки: переместить в подпапку или вынести наружу (на рабочий стол / на уровень выше);
//  - файлы, перетащенные с рабочего стола (окно закреплено кнопкой 📌): добавляются в попап с вопросом об оригиналах
public partial class PopupWindow
{
    // ---------- источник ----------

    void StartDrag(Border cell, Entry en)
    {
        _dragEntry = en;
        _busy = true;
        _afterDrag = null;
        bool cancelled = false;
        QueryContinueDragEventHandler qcd = (_, e) => { if (e.EscapePressed) cancelled = true; };
        cell.QueryContinueDrag += qcd;
        var result = DragDropEffects.None;
        try
        {
            var data = new DataObject(DragFormat, en.Item?.Id ?? en.FullPath);
            result = DragDrop.DoDragDrop(cell, data, DragDropEffects.Move);
        }
        catch { }
        finally { cell.QueryContinueDrag -= qcd; StopFlip(); ClearHint(); }
        _dragEntry = null;

        try
        {
            // Работу делаем после окончания перетаскивания, когда клетки можно спокойно перерисовать
            if (_afterDrag != null) { var act = _afterDrag; _afterDrag = null; act(); }
            else if (result == DragDropEffects.None && !cancelled && _folder != null && OutsideWindow())
                TakeOut(en);   // отпустили вне окна: вынос из папки
        }
        finally { _busy = false; if (!_closed) Activate(); }
    }

    bool OutsideWindow()
    {
        GetCursorPos(out var pt);
        var dpi = VisualTreeHelper.GetDpi(this);
        double x = pt.X / dpi.DpiScaleX, y = pt.Y / dpi.DpiScaleY;
        return x < Left || x > Left + ActualWidth || y < Top || y > Top + ActualHeight;
    }

    // ---------- приёмник: клетки ----------

    // Что произойдёт, если отпустить над этой клеткой. mine = false: решает окно, а не клетка
    DropMode ModeFor(Border cell, Entry target, DragEventArgs e, out bool mine)
    {
        mine = false;
        bool targetIsFolder = target.IsDir && (target.Item == null || target.Item.Kind == "folder");

        if (e.Data.GetDataPresent(DragFormat))
        {
            mine = true;
            var d = _dragEntry;
            if (d == null || ReferenceEquals(d, target)) return DropMode.None;
            if (_folder != null) return targetIsFolder ? DropMode.Into : DropMode.None;   // в реальной папке порядок не меняется

            double x = cell.ActualWidth > 0 ? e.GetPosition(cell).X / cell.ActualWidth : 0.5;
            if (targetIsFolder && d.Item?.Kind != "startapp")
                return x < 0.22 ? DropMode.Before : x > 0.78 ? DropMode.After : DropMode.Into;   // по краям порядок, в центре «внутрь»
            return x < 0.5 ? DropMode.Before : DropMode.After;
        }

        if (e.Data.GetDataPresent(DataFormats.FileDrop) && _folder != null && targetIsFolder)
        {
            mine = true;
            return DropMode.Into;
        }
        return DropMode.None;
    }

    void Cell_DragOver(Border cell, Entry target, DragEventArgs e)
    {
        var mode = ModeFor(cell, target, e, out bool mine);
        if (!mine) return;   // внешние файлы в корень попапа обработает окно
        e.Handled = true;
        e.Effects = mode == DropMode.None ? DragDropEffects.None
                  : e.Data.GetDataPresent(DragFormat) ? DragDropEffects.Move : DragDropEffects.Copy;
        ShowHint(cell, mode);
        AutoFlip(e);
    }

    void Cell_Drop(Border cell, Entry target, DragEventArgs e)
    {
        var mode = ModeFor(cell, target, e, out bool mine);
        ClearHint();
        StopFlip();
        if (!mine) return;
        e.Handled = true;
        if (mode == DropMode.None) return;

        if (e.Data.GetDataPresent(DragFormat))
        {
            var d = _dragEntry;
            if (d == null) return;
            string? dragId = d.Item?.Id, targetId = target.Item?.Id;
            string dragPath = d.FullPath, targetPath = target.FullPath;
            bool root = _folder == null;
            _afterDrag = () => { if (root) RootDrop(dragId, targetId, mode); else MoveMany(new[] { dragPath }, targetPath); };
        }
        else if (e.Data.GetDataPresent(DataFormats.FileDrop))
        {
            e.Effects = DragDropEffects.Copy;
            var files = (string[])e.Data.GetData(DataFormats.FileDrop)!;
            var dest = target.FullPath;
            Dispatcher.InvokeAsync(() => ExternalDrop(files, dest));
        }
    }

    // ---------- приёмник: всё окно ----------

    void Window_DragOver(object sender, DragEventArgs e)
    {
        e.Handled = true;
        // Файлы снаружи только копируем: оригиналами (убрать, переместить) занимаемся сами. Если ответить «перемещение»,
        // Проводник после броска сам удалит исходные файлы раньше, чем мы успеем их добавить в попап
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        ClearHint();
        AutoFlip(e);
    }

    void Window_DragLeave(object sender, DragEventArgs e)
    {
        ClearHint();
        StopFlip();
    }

    void Window_Drop(object sender, DragEventArgs e)
    {
        e.Handled = true;
        ClearHint();
        StopFlip();
        if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;
        e.Effects = DragDropEffects.Copy;   // см. Window_DragOver
        var files = (string[])e.Data.GetData(DataFormats.FileDrop)!;
        var folder = _folder;
        Dispatcher.InvokeAsync(() => ExternalDrop(files, folder));   // Проводник ждёт ответа, поэтому работаем уже после Drop
    }

    // Файлы пришли снаружи: в корень попапа (добавляем) или в реальную папку (перемещаем)
    void ExternalDrop(string[] files, string? folder)
    {
        _busy = true;
        try
        {
            ExternalDropCore(files, folder);
        }
        catch (Exception ex) { Info(L.F("Не удалось выполнить перетаскивание:\n{0}", ex.Message)); }   // ошибка не должна пропадать молча
        finally { _busy = false; if (!_closed) Activate(); }
    }

    void ExternalDropCore(string[] files, string? folder)
    {
        {
            if (folder == null)
            {
                SyncFromDisk();
                int n = DropFlow.AddDropped(_popup, files, this);
                if (n > 0)
                {
                    ShowLocation(null);
                    ShowPage(int.MaxValue, force: true);   // показываем последнюю страницу, где появились новые элементы
                    EnsureIcons();
                    RefreshShortcutIcon();
                }
            }
            else MoveMany(files, folder);
        }
    }

    // ---------- операции ----------

    // Порядок элементов в корне попапа или перенос в папку
    void RootDrop(string? dragId, string? targetId, DropMode mode)
    {
        if (dragId == null || targetId == null) return;
        SyncFromDisk();
        var item = _popup.Items.FirstOrDefault(i => i.Id == dragId);
        var target = _popup.Items.FirstOrDefault(i => i.Id == targetId);
        if (item == null || target == null || item == target) { RefreshView(); return; }

        if (mode == DropMode.Into) { MoveItemIntoFolder(item, target); return; }

        _popup.Items.Remove(item);
        int ti = _popup.Items.IndexOf(target);
        if (mode == DropMode.After) ti++;
        _popup.Items.Insert(ti, item);
        Store.Save(_popup);
        RefreshView();
        RefreshShortcutIcon();
    }

    static string SafeName(string name)
    {
        foreach (var c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
        return name.Length > 0 ? name : "item";
    }

    // «Закинуть» элемент попапа внутрь папки: файл или папка переезжают физически, у программ создаётся ярлык
    void MoveItemIntoFolder(PopupItem item, PopupItem folderItem)
    {
        var dest = folderItem.Target;
        try
        {
            if (!Directory.Exists(dest)) throw new DirectoryNotFoundException(L.T("Папка не найдена:") + "\n" + dest);
            switch (item.Kind)
            {
                case "file":
                case "folder":
                    FsOps.MoveInto(item.Target, dest);
                    break;
                case "link":
                    File.Copy(item.RunPath, FsOps.UniquePath(dest, SafeName(item.Name) + Path.GetExtension(item.RunPath), false));
                    break;
                case "app":
                    FsOps.CreateShortcut(FsOps.UniquePath(dest, SafeName(item.Name) + ".lnk", false), item.Target, item.Args, item.WorkDir);
                    break;
                default:
                    Info(L.T("Приложение из меню «Пуск» нельзя поместить в папку."));
                    return;
            }
        }
        catch (Exception ex)
        {
            Info(L.F("Не удалось переместить «{0}»:\n{1}", item.Name, ex.Message));
            return;
        }

        Store.RemoveItem(_popup, item);   // теперь элемент лежит внутри папки, а не в корне попапа
        RefreshView();
        RefreshShortcutIcon();
    }

    // Перемещает реальные файлы в папку (внутри открытой папки попапа)
    void MoveMany(IEnumerable<string> paths, string destFolder)
    {
        var errors = new List<string>();
        foreach (var f in paths)
        {
            try { FsOps.MoveInto(f, destFolder); }
            catch (Exception ex) { errors.Add(Path.GetFileName(f.TrimEnd('\\')) + ": " + ex.Message); }
        }
        RefreshView();
        if (errors.Count > 0) Info(L.T("Не удалось переместить:") + "\n" + string.Join("\n", errors));
    }

    // Элемент вынесли из открытой папки за пределы окна: спрашиваем, куда его положить
    void TakeOut(Entry en)
    {
        var cur = _folder;
        if (cur == null) return;
        var parent = Path.GetDirectoryName(cur.TrimEnd('\\'));
        string? parentName = null;
        if (!string.IsNullOrEmpty(parent))
        {
            var n = Path.GetFileName(parent.TrimEnd('\\'));
            parentName = n.Length > 0 ? n : parent;
        }

        var c = DropDialogs.AskTakeOut(this, en.Name, parentName);
        string? dest = c == TakeOutChoice.Desktop ? FsOps.Desktop : c == TakeOutChoice.Up ? parent : null;
        if (dest == null) return;

        try { FsOps.MoveInto(en.FullPath, dest); }
        catch (Exception ex) { Info(L.F("Не удалось переместить «{0}»:\n{1}", en.Name, ex.Message)); }
        RefreshView();
    }

    // ---------- подсказки при перетаскивании ----------

    void ShowHint(Border cell, DropMode mode)
    {
        if (_hintCell != null && _hintCell != cell) ClearHint();
        if (mode == DropMode.None) { ClearHint(); return; }

        _hintCell = cell;
        cell.BorderBrush = (Brush)FindResource("Accent");
        switch (mode)
        {
            case DropMode.Before: cell.BorderThickness = new Thickness(3, 0, 0, 0); cell.Background = Brushes.Transparent; break;
            case DropMode.After: cell.BorderThickness = new Thickness(0, 0, 3, 0); cell.Background = Brushes.Transparent; break;
            default: cell.BorderThickness = new Thickness(2); cell.Background = (Brush)FindResource("AccentSoft"); break;
        }
    }

    void ClearHint()
    {
        if (_hintCell == null) return;
        _hintCell.BorderThickness = new Thickness(0);
        _hintCell.Background = Brushes.Transparent;
        _hintCell = null;
    }

    // Если держать элемент у левого или правого края, страницы листаются
    void AutoFlip(DragEventArgs e)
    {
        double x = e.GetPosition(this).X;
        int dir = x < 28 ? -1 : x > ActualWidth - 28 ? 1 : 0;
        if (dir == 0) { StopFlip(); return; }
        if (_flipTimer != null && _flipDir == dir) return;

        StopFlip();
        _flipDir = dir;
        _flipTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) };
        _flipTimer.Tick += (_, _) => ShowPage(_page + _flipDir);
        _flipTimer.Start();
    }

    void StopFlip()
    {
        _flipTimer?.Stop();
        _flipTimer = null;
        _flipDir = 0;
    }
}
