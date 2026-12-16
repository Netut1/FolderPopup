using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using FolderPopup.Application;
using FolderPopup.Domain;

namespace FolderPopup.Presentation;

/// <summary>Добавление перетащенных файлов в попап: ссылки в попап, оригиналы с рабочего стола по правилам хранилища.</summary>
public static class DropFlow
{
    static bool IsShortcut(string path)
    {
        var e = Path.GetExtension(path);
        return e.Equals(".lnk", StringComparison.OrdinalIgnoreCase) || e.Equals(".url", StringComparison.OrdinalIgnoreCase);
    }

    static string UserDesktop => Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);

    static bool OnUserDesktop(string path)
    {
        var parent = PathKey.Parent(PathKey.Trim(path));
        return parent != null && PathKey.Equal(parent, UserDesktop);
    }

    // С другого диска перенос превращается в копирование с проверкой: большие файлы не трогаем, остаётся ссылка
    static bool TooBigToMove(string path, string vaultRoot, int limitMb)
    {
        var a = Path.GetPathRoot(path) ?? "";
        var b = Path.GetPathRoot(vaultRoot) ?? "";
        if (string.Equals(a, b, StringComparison.OrdinalIgnoreCase)) return false;
        long limit = (long)limitMb * 1024 * 1024, sum = 0;
        try
        {
            if (File.Exists(path)) return new FileInfo(path).Length > limit;
            foreach (var f in new DirectoryInfo(path).EnumerateFiles("*", SearchOption.AllDirectories))
            {
                sum += f.Length;
                if (sum > limit) return true;
            }
            return false;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return true; }
    }

    /// <summary>
    /// Возвращает число добавленных элементов или -1, если пользователь отменил. keepInPlace (Shift): оригиналы не переносим.
    /// Порядок такой: добавили в попап и сохранили; затем переносим оригиналы; затем убираем ярлыки.
    /// </summary>
    public static int AddDropped(PopupSession session, IEnumerable<string> paths, Window? owner, bool keepInPlace = false)
    {
        var S = AppServices.Instance;
        var st = AppSettings.Current;
        var popup = session.Popup;

        var list = paths.Select(x => PathKey.Trim(x)).Where(x => x.Length > 0)
                        .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (list.Count == 0) return 0;

        var onDesk = list.Where(OnUserDesktop).ToList();
        var links = onDesk.Where(IsShortcut).ToList();
        var vaultRoot = AppServices.VaultRoot();

        // кандидаты на перенос: файлы и папки (не программы, не ярлыки) прямо на рабочем столе
        var candidates = onDesk.Where(p => !IsShortcut(p)
                                           && !p.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
                                           && S.Policy.IsAllowed(p)
                                           && !S.Vault.IsInVault(p)
                                           && !TooBigToMove(p, vaultRoot, st.VaultCrossVolumeLimitMb)).ToList();

        bool deleteLinks = false;
        if (links.Count > 0)
        {
            var c = DropDialogs.AskShortcuts(owner, links.Select(Path.GetFileNameWithoutExtension).Select(x => x ?? "").ToList());
            if (c == ShortcutChoice.Cancel) return -1;
            deleteLinks = c == ShortcutChoice.Delete;
        }

        bool move = candidates.Count > 0 && st.VaultEnabled && !keepInPlace;
        if (move && !st.VaultNoticeShown)
        {
            while (true)
            {
                var c = DropDialogs.AskVault(owner, vaultRoot, UserDesktop.IndexOf("OneDrive", StringComparison.OrdinalIgnoreCase) >= 0);
                if (c == DropDialogs.VaultChoice.Cancel) return -1;
                if (c == DropDialogs.VaultChoice.ChangeFolder)
                {
                    var d = DropDialogs.PickFolder(owner, vaultRoot, L.T("Где хранить перенесённые файлы?"));
                    if (d == null) continue;
                    if (S.Policy.Check(d) is SafetyVerdict.SystemLocation or SafetyVerdict.OwnData or SafetyVerdict.DriveRoot)
                    {
                        Dlg.Show(owner, L.T("Эту папку нельзя использовать для хранения."), "Folder Popup");
                        continue;
                    }
                    st.VaultRoot = d; vaultRoot = d;
                    continue;   // покажем окно ещё раз уже с новой папкой
                }
                if (c == DropDialogs.VaultChoice.KeepAlways) { st.VaultEnabled = false; move = false; }
                st.VaultNoticeShown = true;
                st.Save();
                break;
            }
        }

        var errors = new List<string>();
        var res = S.Items.Add(popup.Id, list);   // сначала ссылки: если дальше что-то пойдёт не так, файл остаётся на месте
        var added = res.Added;

        if (move)
            foreach (var it in added.Where(i => i.Kind is ItemKind.File or ItemKind.Folder
                                                 && candidates.Contains(i.Target, StringComparer.OrdinalIgnoreCase)))
            {
                try { S.Vault.Store(it.Target, popup.Name); }
                catch (Exception ex) when (ex is OperationException or IOException or UnauthorizedAccessException)
                { errors.Add(it.Name + ": " + ErrorText.Of(ex)); }
            }

        if (deleteLinks)
            foreach (var f in links)
            {
                try { S.Files.TrashOriginal(f); }
                catch (Exception ex) when (ex is OperationException or IOException or UnauthorizedAccessException)
                { errors.Add(Path.GetFileName(f) + ": " + ErrorText.Of(ex)); }
            }

        if (res.Failed.Count > 0)
            Dlg.Show(owner, L.T("Не удалось добавить в попап:") + "\n" + string.Join("\n", res.Failed), "Folder Popup");
        if (errors.Count > 0)
            Dlg.Show(owner, L.T("Не удалось обработать оригиналы (они остались на месте):") + "\n\n" + string.Join("\n", errors), "Folder Popup");
        return added.Count;
    }
}
