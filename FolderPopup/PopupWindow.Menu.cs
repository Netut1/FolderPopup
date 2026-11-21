using System;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
namespace FolderPopup;

// Меню по правой кнопке: свои действия вместо родного меню Windows
public partial class PopupWindow
{
    static readonly string[] Runnable = { ".exe", ".bat", ".cmd", ".msi", ".lnk", ".com" };

    // Путь к реальному файлу или папке; null, если пути нет (приложения из «Пуска»)
    static string? FsPath(Entry en)
    {
        var it = en.Item;
        if (it == null) return en.FullPath;
        if (it.Kind == "startapp") return null;
        return it.Kind == "link" ? it.RunPath : it.Target;
    }

    static bool CanRunAsAdmin(Entry en)
    {
        var it = en.Item;
        if (it != null && (it.Kind == "app" || it.Kind == "link")) return true;
        var p = FsPath(en);
        return p != null && File.Exists(p) && Runnable.Contains(Path.GetExtension(p).ToLowerInvariant());
    }

    ContextMenu BuildMenu(Entry en)
    {
        var m = new ContextMenu();
        void Add(string header, Action act)
        {
            var mi = new MenuItem { Header = header };
            mi.Click += (_, _) => act();
            m.Items.Add(mi);
        }

        var it = en.Item;
        var path = FsPath(en);

        Add("Открыть", () => OnClick(en));
        if (CanRunAsAdmin(en)) Add("Открыть от имени администратора", () => RunAsAdmin(en));
        m.Items.Add(new Separator());

        if (path != null)
        {
            Add("Копировать", () => CopyToClipboard(path));
            if (it == null || it.Kind is "file" or "folder" or "app") Add("Сжать в ZIP", () => StartHelper("--zip", path));
        }
        if (it != null) Add("Переименовать…", () => RenameItem(it));   // меняется только название в попапе
        if (path != null) Add("Свойства", () => StartHelper("--props", path));

        if (it != null)
        {
            if (it.Kind != "startapp") Add("Показать расположение оригинала", () => Reveal(OriginalPath(it)));
            m.Items.Add(new Separator());
            Add("Убрать из попапа", () => RemoveItem(it));   // удаляется только наша запись и наша иконка
        }
        else Add("Показать в Проводнике", () => Reveal(en.FullPath));

        m.Opened += (_, _) => _busy = true;
        m.Closed += (_, _) =>
        {
            _busy = false;
            Dispatcher.InvokeAsync(() => { if (!_closed && !_busy && !IsActive) CloseSafe(); });
        };
        return m;
    }

    void RunAsAdmin(Entry en)
    {
        var it = en.Item;
        var path = FsPath(en);
        if (path == null) return;
        try
        {
            var psi = new ProcessStartInfo(path) { UseShellExecute = true, Verb = "runas" };
            if (it != null && it.Kind == "app")
            {
                if (it.Args.Length > 0) psi.Arguments = it.Args;
                if (Directory.Exists(it.WorkDir)) psi.WorkingDirectory = it.WorkDir;
            }
            Process.Start(psi);
            CloseSafe();
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223) { }   // отказ в окне UAC
        catch (Exception ex) { Info($"Не удалось запустить от имени администратора:\n{ex.Message}"); }
    }

    // Копирует файл или папку в буфер обмена, как в Проводнике (потом можно вставить через Ctrl+V)
    void CopyToClipboard(string path)
    {
        try
        {
            Clipboard.SetFileDropList(new StringCollection { path });
            Clipboard.Flush();
            CloseSafe();
        }
        catch (Exception ex) { Info("Не удалось скопировать:\n" + ex.Message); }
    }

    // Переименование только внутри попапа: настоящий файл не трогаем
    void RenameItem(PopupItem it)
    {
        _busy = true;
        try
        {
            var name = Prompt.Ask(this, "Новое название", it.Name);
            if (string.IsNullOrWhiteSpace(name) || name == it.Name) return;
            it.Name = name;
            Store.Save(_popup);
            ShowLocation(_folder);
        }
        finally { _busy = false; if (!_closed) Activate(); }
    }

    // Свойства и архивирование выполняются в отдельном процессе, который не закрывается вместе с попапом
    void StartHelper(string mode, string path)
    {
        try
        {
            Process.Start(new ProcessStartInfo(Environment.ProcessPath!, $"{mode} \"{path}\"") { UseShellExecute = false });
            CloseSafe();
        }
        catch (Exception ex) { Info(ex.Message); }
    }
}
