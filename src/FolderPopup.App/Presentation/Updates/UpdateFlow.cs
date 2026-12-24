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
            if (!silent) Dlg.Show(owner, L.T("ui.could_not_check_for_updates_check_your_internet_connection"), "Folder Popup");
            return false;
        }
        if (rel.Version <= Current)
        {
            if (!silent) Dlg.Show(owner, L.F("ui.you_have_the_latest_version_arg0", Current), "Folder Popup");
            return false;
        }
        var r = Dlg.Show(owner, L.F("ui.version_arg0_is_available_you_have_arg1_download_and_install_it_now", rel.Version, Current),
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
            ? L.T("ui.the_installer_checksum_and_digital_signature_were_verified")
            : L.T("ui.the_checksum_matches_the_release_the_installer_has_no_digital_signat");
        var ok = Dlg.Show(owner, note + "\n" + L.T("ui.run_the_installer_now"), "Folder Popup",
                          MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes;
        if (!ok) return false;
        try { Process.Start(new ProcessStartInfo(res.Path!) { UseShellExecute = true })?.Dispose(); return true; }
        catch (System.ComponentModel.Win32Exception) { return false; }   // пользователь отказал в запуске (UAC)
    }

    static string FailureText(DownloadFailure f) => f switch
    {
        DownloadFailure.NoDigest => L.T("ui.the_release_has_no_installer_checksum_so_automatic_installation_is_d"),
        DownloadFailure.DigestMismatch => L.T("ui.the_downloaded_file_checksum_does_not_match_the_release_the_file_was"),
        DownloadFailure.BadSignature => L.T("ui.the_installer_digital_signature_is_invalid_the_file_was_deleted_and"),
        DownloadFailure.TooLarge => L.T("ui.the_installer_file_is_too_large_installation_cancelled"),
        DownloadFailure.UnexpectedHost => L.T("ui.the_installer_address_is_not_on_github_the_release_page_will_open"),
        _ => L.T("ui.could_not_download_the_installer_the_release_page_will_open")
    };

    static void OpenPage(ReleaseInfo rel)
    {
        try { if (rel.PageUrl.StartsWith("https://github.com/", StringComparison.OrdinalIgnoreCase))
                  Process.Start(new ProcessStartInfo(rel.PageUrl) { UseShellExecute = true })?.Dispose(); }
        catch (System.ComponentModel.Win32Exception) { }
    }
}
