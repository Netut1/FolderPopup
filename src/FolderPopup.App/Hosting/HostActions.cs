using System;
using System.Threading.Tasks;
using System.Windows;
using FolderPopup.Infrastructure.Windows;

namespace FolderPopup.Presentation;

/// <summary>Действия «Свойства» и «Сжать». Раньше для них запускался отдельный процесс; теперь всё выполняет резидентная программа.</summary>
public static class HostActions
{
    static readonly ArchiveService Archives = new();

    public static void ShowProperties(string path)
    {
        if (!ShellVerbs.ShowProperties(path))
            Dlg.Show(null, L.T("Не удалось открыть свойства:") + "\n" + path, "Folder Popup");
    }

    public static async void Pack(bool rar, string path)
    {
        try
        {
            var arc = await Task.Run(() => rar ? Archives.Rar(path) : Archives.Zip(path));
            WindowsProcessLauncher.Reveal(arc);
        }
        catch (ArchiveService.WinRarMissingException)
        {
            Dlg.Show(null, L.T("WinRAR не найден. Установите WinRAR, чтобы создавать RAR-архивы."), "Folder Popup");
        }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException)
        {
            Dlg.Show(null, L.T("Не удалось создать архив:") + "\n" + ex.Message, "Folder Popup");
        }
    }
}
