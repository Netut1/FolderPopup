using System;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using FolderPopup.Infrastructure.Windows;

namespace FolderPopup.Presentation;

/// <summary>Окна и вопросы вокруг обновления. Скачивание и проверка (SHA-256, подпись) делает GitHubUpdateClient.</summary>
public static class UpdateFlow
{
    // ВПИШИ СВОЁ: ник/репозиторий на GitHub, например "ник/FolderPopup" (репозиторий должен быть публичным)
    const string Repo = "Netut1/FolderPopup";

    static readonly GitHubUpdateClient Client = new(Repo, Config.UpdatesDir);

    public static Version Current
    {
        get
        {
            var v = typeof(UpdateFlow).Assembly.GetName().Version ?? new Version(0, 0);
            return new Version(v.Major, v.Minor, Math.Max(0, v.Build));
        }
    }

    public static Task<ReleaseInfo?> GetLatestAsync() => Client.GetLatestAsync();

    // true, если установщик запущен и программу нужно закрыть
    public static async Task<bool> CheckAndOfferAsync(Window owner, bool silent)
    {
        var rel = await GetLatestAsync();
        if (rel == null)
        {
            if (!silent) Dlg.Show(owner, L.T("Не удалось проверить обновления. Проверьте подключение к интернету."), "Folder Popup");
            return false;
        }
        if (rel.Version <= Current)
        {
            if (!silent) Dlg.Show(owner, L.F("У вас последняя версия ({0}).", Current), "Folder Popup");
            return false;
        }
        var r = Dlg.Show(owner, L.F("Доступна версия {0} (у вас {1}).\nСкачать и установить сейчас?", rel.Version, Current),
            "Folder Popup", MessageBoxButton.YesNo, MessageBoxImage.Information);
        return r == MessageBoxResult.Yes && await InstallAsync(rel, owner);
    }

    public static async Task<bool> InstallAsync(ReleaseInfo rel, Window owner)
    {
        if (rel.InstallerUrl == null || Config.Portable) { OpenPage(rel); return false; }   // портативную копию заменяют вручную

        DownloadResult res;
        try
        {
            Mouse.OverrideCursor = Cursors.Wait;
            res = await Client.DownloadVerifiedAsync(rel);
        }
        finally { Mouse.OverrideCursor = null; }

        if (!res.Ok)
        {
            Dlg.Show(owner, FailureText(res.Failure), "Folder Popup");
            if (res.Failure is DownloadFailure.NoDigest or DownloadFailure.Network or DownloadFailure.UnexpectedHost) OpenPage(rel);
            return false;
        }

        // запускаем только после явного согласия, с честным описанием проверки
        var note = res.Signature == SignatureState.Valid
            ? L.T("Контрольная сумма и цифровая подпись установщика проверены.")
            : L.T("Контрольная сумма совпала с указанной в релизе. Цифровой подписи у установщика нет.");
        var ok = Dlg.Show(owner, note + "\n" + L.T("Запустить установщик сейчас?"), "Folder Popup",
                          MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes;
        if (!ok) return false;
        try { Process.Start(new ProcessStartInfo(res.Path!) { UseShellExecute = true })?.Dispose(); return true; }
        catch (System.ComponentModel.Win32Exception) { return false; }   // пользователь отказал в запуске (UAC)
    }

    static string FailureText(DownloadFailure f) => f switch
    {
        DownloadFailure.NoDigest => L.T("В релизе нет контрольной суммы установщика, автоматическая установка отключена. Откроется страница релиза."),
        DownloadFailure.DigestMismatch => L.T("Контрольная сумма скачанного файла не совпала с релизом. Файл удалён, установка отменена."),
        DownloadFailure.BadSignature => L.T("Цифровая подпись установщика недействительна. Файл удалён, установка отменена."),
        DownloadFailure.TooLarge => L.T("Файл установщика слишком большой. Установка отменена."),
        DownloadFailure.UnexpectedHost => L.T("Адрес установщика не относится к GitHub. Откроется страница релиза."),
        _ => L.T("Не удалось скачать установщик. Откроется страница релиза.")
    };

    static void OpenPage(ReleaseInfo rel)
    {
        try { if (rel.PageUrl.StartsWith("https://github.com/", StringComparison.OrdinalIgnoreCase))
                  Process.Start(new ProcessStartInfo(rel.PageUrl) { UseShellExecute = true })?.Dispose(); }
        catch (System.ComponentModel.Win32Exception) { }
    }
}
