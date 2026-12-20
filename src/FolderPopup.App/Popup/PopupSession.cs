using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using FolderPopup.Application;
using FolderPopup.Domain;
using FolderPopup.Infrastructure.Windows;

namespace FolderPopup.Presentation;

/// <summary>Ячейка попапа: элемент попапа (наши данные) либо содержимое реальной папки.</summary>
public sealed class Entry
{
    public string Name = "";
    public PopupItem? Item;
    public string FullPath = "";
    public bool IsDir;
}

public enum OpenOutcome { Done, Navigated, Missing, NeedsConfirmation, Failed }

public sealed class OpResult
{
    public bool Ok { get; init; }
    public string Message { get; init; } = "";
    /// <summary>Запись журнала, если действие можно отменить.</summary>
    public string? UndoId { get; init; }
    public static OpResult Success(string? undoId = null) => new() { Ok = true, UndoId = undoId };
    public static OpResult Fail(string msg) => new() { Ok = false, Message = msg };
}

/// <summary>
/// Логика одного окна попапа без WPF: что показываем, как ходим по папкам, что делают действия.
/// Окно только рисует и вызывает методы; все изменения данных идут через сервисы ядра.
/// </summary>
public sealed class PopupSession
{
    public const int Cols = 4, Rows = 4, PageSize = Cols * Rows;

    readonly AppServices _s;
    readonly Stack<string?> _back = new();

    public string PopupId { get; }
    public Popup Popup { get; private set; }
    public string? Folder { get; private set; }               // null = корень попапа
    public List<Entry> Entries { get; private set; } = new();
    public bool CanGoBack => _back.Count > 0;

    /// <summary>В реальной папке показываем не больше стольких записей: больше не нужно и тормозит окно.</summary>
    public const int MaxFolderEntries = 500;
    public bool Truncated { get; private set; }

    public PopupSession(AppServices s, Popup popup) { _s = s; Popup = popup; PopupId = popup.Id; Build(); }

    public string Title
    {
        get
        {
            if (Folder == null) return Popup.Name;
            var n = PathKey.LeafName(Folder);
            return n.Length > 0 ? n : Folder;
        }
    }

    // ---------- что показываем ----------

    /// <summary>Перечитывает попап с диска (другое окно могло его изменить). false — попап удалён.</summary>
    public bool Reload()
    {
        var fresh = _s.Repo.Load(PopupId);
        if (fresh == null) return false;
        Popup = fresh;
        Build();
        return true;
    }

    public void Show(string? folder) { Folder = folder; Build(); }
    public void Enter(string folder) { _back.Push(Folder); Show(folder); }
    public bool GoBack() { if (_back.Count == 0) return false; Show(_back.Pop()); return true; }

    void Build()
    {
        if (Folder == null)
            Entries = Popup.Items.Select(i => new Entry { Name = i.Name, Item = i, IsDir = i.Kind == ItemKind.Folder }).ToList();
        else
            Entries = ListDir(Folder).Where(p => !Popup.IsHidden(p)).Take(MaxFolderEntries + 1).Select(p =>
            {
                bool dir = Directory.Exists(p);
                return new Entry
                {
                    Name = Popup.AliasOf(p) ?? (dir ? Path.GetFileName(p) : Path.GetFileNameWithoutExtension(p)),
                    FullPath = p, IsDir = dir
                };
            }).ToList();

        Truncated = Folder != null && Entries.Count > MaxFolderEntries;
        if (Truncated) Entries.RemoveRange(MaxFolderEntries, Entries.Count - MaxFolderEntries);
    }

    /// <summary>Содержимое реальной папки без скрытых файлов.</summary>
    public static List<string> ListDir(string folder)
    {
        try
        {
            return new DirectoryInfo(folder).EnumerateFileSystemInfos()
                .Where(i => !i.Attributes.HasFlag(FileAttributes.Hidden))
                .OrderBy(i => i.Name, StringComparer.CurrentCultureIgnoreCase)
                .Select(i => i.FullName).ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return new(); }
    }

    public bool IsMissing(Entry en) => en.Item != null && !_s.Exists(Popup, en.Item);

    /// <summary>Путь к реальному файлу или папке; null — пути нет (приложения из «Пуск»).</summary>
    public string? FsPath(Entry en)
    {
        var it = en.Item;
        if (it == null) return en.FullPath;
        return it.Kind == ItemKind.StartApp ? null : _s.RunPath(Popup, it);
    }

    // ---------- открыть ----------

    public OpenOutcome Open(Entry en, bool confirmed, out string message)
    {
        message = "";
        var it = en.Item;
        try
        {
            if (it != null)
            {
                if (it.Kind == ItemKind.Folder)
                {
                    if (!Directory.Exists(it.Target)) return OpenOutcome.Missing;
                    Enter(it.Target);
                    return OpenOutcome.Navigated;
                }
                return _s.Launch.Launch(Popup, it, confirmed) switch
                {
                    LaunchOutcome.Launched => OpenOutcome.Done,
                    LaunchOutcome.NeedsConfirmation => OpenOutcome.NeedsConfirmation,
                    _ => OpenOutcome.Missing
                };
            }
            if (en.IsDir) { Enter(en.FullPath); return OpenOutcome.Navigated; }
            WindowsProcessLauncher.OpenPath(en.FullPath);
            return OpenOutcome.Done;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            message = ex.Message;
            return OpenOutcome.Failed;
        }
    }

    public void Trust() => _s.Launch.Trust(Popup);

    // ---------- изменения (все через сервисы) ----------

    OpResult Run(Func<string?> work, bool refreshShortcut = true)
    {
        try
        {
            var undo = work();
            Reload();
            if (refreshShortcut) _s.RefreshShortcutAsync(Popup);
            return OpResult.Success(undo);
        }
        catch (Exception ex) when (ex is OperationException or DomainException or IOException or UnauthorizedAccessException)
        {
            Reload();
            return OpResult.Fail(ErrorText.Of(ex));
        }
    }

    public OpResult RemoveItem(string itemId) => Run(() =>
    {
        _s.Items.Remove(PopupId, itemId);
        _s.Icons.Delete(PopupId, itemId);
        return null;
    });

    public bool CanRenameOnDisk(PopupItem it) => _s.Files.CanTouchOriginal(it);
    public bool CanRenameOnDisk(Entry en) => en.Item != null ? CanRenameOnDisk(en.Item) : _s.Policy.IsAllowed(en.FullPath);

    /// <summary>Новое название элемента; при onDisk переименовывается и сам файл/папка (с журналом и отменой).</summary>
    public OpResult Relabel(PopupItem it, string name, bool onDisk) => Run(() =>
    {
        string? undo = null;
        if (onDisk && _s.Files.CanTouchOriginal(it))
        {
            var ext = it.Kind == ItemKind.File ? Path.GetExtension(it.Target) : "";
            undo = _s.Files.RenameOriginal(it.Target, name + ext).Id;
        }
        _s.Items.Relabel(PopupId, it.Id, name);
        return undo;
    }, refreshShortcut: false);

    /// <summary>Своё название для файла из реальной папки (alias) либо переименование на диске.</summary>
    public OpResult RenamePath(Entry en, string name, bool onDisk) => Run(() =>
    {
        if (onDisk)
        {
            var ext = en.IsDir ? "" : Path.GetExtension(en.FullPath);
            return _s.Files.RenameOriginal(en.FullPath, name + ext).Id;
        }
        var real = en.IsDir ? Path.GetFileName(en.FullPath) : Path.GetFileNameWithoutExtension(en.FullPath);
        _s.Popups.Update(PopupId, p => p.SetAlias(en.FullPath, name.Trim() == real ? null : name.Trim()));
        return null;
    }, refreshShortcut: false);

    public OpResult HidePath(string path) => Run(() => { _s.Popups.Update(PopupId, p => p.Hide(path)); return null; }, false);

    public OpResult Relocate(PopupItem it, string newPath) => Run(() =>
    {
        _s.Popups.Update(PopupId, p => p.Find(it.Id)?.Retarget(newPath));
        _s.Icons.Delete(PopupId, it.Id);
        return null;
    });

    /// <summary>Порядок элементов в корне попапа.</summary>
    public OpResult Reorder(string dragId, string targetId, bool after) => Run(() =>
    {
        _s.Popups.Update(PopupId, p =>
        {
            var target = p.Find(targetId); var item = p.Find(dragId);
            if (target == null || item == null || ReferenceEquals(target, item)) return;
            var without = p.Items.Where(i => i.Id != dragId).ToList();
            int ti = without.FindIndex(i => i.Id == targetId);
            p.Move(dragId, ti + (after ? 1 : 0));
        });
        return null;
    });

    /// <summary>«Закинуть» элемент в папку-элемент: файл или папка переезжают (журнал + отмена), у программы создаётся ярлык.</summary>
    public OpResult MoveItemInto(PopupItem item, PopupItem folder) => Run(() =>
    {
        var dest = folder.Target;
        if (!Directory.Exists(dest)) throw new OperationException(ErrorCode.NotFound, "Папка не найдена: " + dest);
        if (_s.Policy.Check(dest) is SafetyVerdict.SystemLocation or SafetyVerdict.OwnData or SafetyVerdict.DriveRoot && item.Kind is ItemKind.App or ItemKind.Link)
            throw new OperationException(ErrorCode.ProtectedPath, "Защищённое место: " + dest);

        string? undo = null;
        switch (item.Kind)
        {
            case ItemKind.File:
            case ItemKind.Folder:
                undo = _s.Files.MoveOriginal(item.Target, dest).Id;
                break;
            case ItemKind.Link:
            {
                var run = _s.RunPath(Popup, item);
                File.Copy(run, ShortcutFiles.Unique(dest, ShortcutFiles.Safe(item.Name), Path.GetExtension(run)));
                break;
            }
            case ItemKind.App:
                ShortcutFiles.CreateForApp(dest, item.Name, item.Target, item.Args, item.WorkDir);
                break;
            default:
                throw new OperationException(ErrorCode.NotAllowedForKind, "Приложение из «Пуск»");
        }
        _s.Items.Remove(PopupId, item.Id);   // теперь элемент лежит внутри папки, а не в корне попапа
        _s.Icons.Delete(PopupId, item.Id);
        return undo;
    });

    /// <summary>Перемещает реальные файлы в папку (внутри открытой папки попапа). Возвращает ошибки по каждому файлу.</summary>
    public OpResult MovePaths(IEnumerable<string> paths, string destFolder)
    {
        var errors = new List<string>();
        string? lastUndo = null;
        foreach (var f in paths)
        {
            try { lastUndo = _s.Files.MoveOriginal(f, destFolder).Id; }
            catch (Exception ex) when (ex is OperationException or IOException or UnauthorizedAccessException)
            { errors.Add(PathKey.LeafName(f) + ": " + ErrorText.Of(ex)); }
        }
        Reload();
        return errors.Count == 0 ? OpResult.Success(lastUndo) : OpResult.Fail(string.Join("\n", errors));
    }

    public string DesktopDir => Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);

    public string? ParentOfCurrent => Folder == null ? null : PathKey.Parent(Folder);

    public bool IsOnDesktop(string path)
    {
        var parent = PathKey.Parent(PathKey.Trim(path));
        return parent != null && (PathKey.Equal(parent, DesktopDir) ||
               PathKey.Equal(parent, Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory)));
    }

    // ---------- иконки ----------

    public void EnsureIcons(Action<PopupItem> onIcon, Func<bool> cancelled)
    {
        var missing = Popup.Items.Where(i => !_s.Icons.Has(Popup, i)).ToList();
        if (missing.Count == 0) return;
        _s.Icons.EnsureInBackground(Popup, missing, 8, it => { onIcon(it); }, cancelled);
    }
}
