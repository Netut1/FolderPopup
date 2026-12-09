using System;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
namespace FolderPopup;

// Проверка новой версии на GitHub и запуск установщика из релиза
public static class Updater
{
    // ВПИШИ СВОЁ: ник/репозиторий на GitHub, например "ник/FolderPopup" (репозиторий должен быть публичным)
    const string Repo = "Netut1/FolderPopup";

    static readonly HttpClient Http = CreateClient();

    static HttpClient CreateClient()
    {
        var c = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
        c.DefaultRequestHeaders.UserAgent.ParseAdd("FolderPopup-Updater");
        return c;
    }

    public record ReleaseInfo(Version Version, string PageUrl, string? InstallerUrl, string? InstallerName);

    // Версия этой программы берётся из <Version> в .csproj
    public static Version Current
    {
        get
        {
            var v = typeof(Updater).Assembly.GetName().Version ?? new Version(0, 0);
            return new Version(v.Major, v.Minor, Math.Max(0, v.Build));
        }
    }

    public static async Task<ReleaseInfo?> GetLatestAsync()
    {
        try
        {
            var json = await Http.GetStringAsync($"https://api.github.com/repos/{Repo}/releases/latest");
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            var tag = (root.GetProperty("tag_name").GetString() ?? "").TrimStart('v', 'V');
            if (!Version.TryParse(tag, out var ver)) return null;

            string? url = null, name = null;
            if (root.TryGetProperty("assets", out var assets))
                foreach (var a in assets.EnumerateArray())
                {
                    var n = a.GetProperty("name").GetString() ?? "";
                    if (n.StartsWith("FolderPopup-Setup", StringComparison.OrdinalIgnoreCase) &&
                        n.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                    {
                        name = n;
                        url = a.GetProperty("browser_download_url").GetString();
                        break;
                    }
                }
            return new ReleaseInfo(ver, root.GetProperty("html_url").GetString() ?? "", url, name);
        }
        catch { return null; }
    }

    // true, если пользователь согласился и установщик запущен (программу нужно закрыть)
    public static async Task<bool> CheckAndOfferAsync(Window owner, bool silent)
    {
        if (Repo == "USER/REPO")
        {
            if (!silent) MessageBox.Show(owner, L.T("В файле Updater.cs не указан репозиторий GitHub (константа Repo)."), "Folder Popup");
            return false;
        }

        var rel = await GetLatestAsync();
        if (rel == null)
        {
            if (!silent) MessageBox.Show(owner, L.T("Не удалось проверить обновления. Проверьте подключение к интернету."), "Folder Popup");
            return false;
        }
        if (rel.Version <= Current)
        {
            if (!silent) MessageBox.Show(owner, L.F("У вас последняя версия ({0}).", Current), "Folder Popup");
            return false;
        }

        var r = MessageBox.Show(owner, L.F("Доступна версия {0} (у вас {1}).\nСкачать и установить сейчас?", rel.Version, Current),
            "Folder Popup", MessageBoxButton.YesNo, MessageBoxImage.Information);
        if (r != MessageBoxResult.Yes) return false;

        if (rel.InstallerUrl == null || rel.InstallerName == null)
        {
            Process.Start(new ProcessStartInfo(rel.PageUrl) { UseShellExecute = true });   // установщика в релизе нет: открываем страницу
            return false;
        }

        try
        {
            Mouse.OverrideCursor = Cursors.Wait;
            var file = Path.Combine(Path.GetTempPath(), rel.InstallerName);
            using (var resp = await Http.GetAsync(rel.InstallerUrl, HttpCompletionOption.ResponseHeadersRead))
            {
                resp.EnsureSuccessStatusCode();
                await using var fs = File.Create(file);
                await resp.Content.CopyToAsync(fs);
            }
            Process.Start(new ProcessStartInfo(file) { UseShellExecute = true });
            return true;
        }
        catch
        {
            MessageBox.Show(owner, L.T("Не удалось скачать установщик. Откроется страница релиза."), "Folder Popup");
            try { Process.Start(new ProcessStartInfo(rel.PageUrl) { UseShellExecute = true }); } catch { }
            return false;
        }
        finally { Mouse.OverrideCursor = null; }
    }
}
