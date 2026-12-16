using System;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace FolderPopup.Infrastructure.Windows
{
    public sealed class ReleaseInfo
    {
        public Version Version { get; set; } = new Version(0, 0);
        public string PageUrl { get; set; } = "";
        public string? InstallerUrl { get; set; }
        public string? InstallerName { get; set; }
        /// <summary>SHA-256 из метаданных релиза GitHub (поле digest). Без него автоустановку не делаем.</summary>
        public string? InstallerSha256 { get; set; }
    }

    public enum DownloadFailure { None, NoDigest, DigestMismatch, BadSignature, TooLarge, Network, UnexpectedHost }

    public sealed class DownloadResult
    {
        public string? Path { get; set; }
        public DownloadFailure Failure { get; set; }
        public SignatureState Signature { get; set; }
        public bool Ok => Failure == DownloadFailure.None && Path != null;
    }

    /// <summary>
    /// Проверка обновлений на GitHub. Установщик скачивается в личную папку (не в общий %TEMP%) со случайным именем,
    /// сверяется с SHA-256 из релиза и проверяется на подпись. Запуск — только по решению пользователя, не здесь.
    /// </summary>
    public sealed class GitHubUpdateClient
    {
        const long MaxInstallerBytes = 300L * 1024 * 1024;
        readonly string _repo;
        readonly string _workDir;
        readonly HttpClient _http;

        public GitHubUpdateClient(string repo, string workDir, HttpClient? http = null)
        {
            _repo = repo;
            _workDir = workDir;
            _http = http ?? CreateClient();
        }

        static HttpClient CreateClient()
        {
            var c = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
            c.DefaultRequestHeaders.UserAgent.ParseAdd("FolderPopup-Updater");
            return c;
        }

        public async Task<ReleaseInfo?> GetLatestAsync(CancellationToken ct = default)
        {
            try
            {
                using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                cts.CancelAfter(TimeSpan.FromSeconds(20));
                var json = await _http.GetStringAsync($"https://api.github.com/repos/{_repo}/releases/latest", cts.Token).ConfigureAwait(false);
                return ParseRelease(json);
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException) { return null; }
        }

        public static ReleaseInfo? ParseRelease(string json)
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            var tag = (root.GetProperty("tag_name").GetString() ?? "").TrimStart('v', 'V');
            if (!Version.TryParse(tag, out var ver)) return null;

            var rel = new ReleaseInfo { Version = ver, PageUrl = root.GetProperty("html_url").GetString() ?? "" };
            if (root.TryGetProperty("assets", out var assets))
                foreach (var a in assets.EnumerateArray())
                {
                    var n = a.GetProperty("name").GetString() ?? "";
                    if (!n.StartsWith("FolderPopup-Setup", StringComparison.OrdinalIgnoreCase) ||
                        !n.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) continue;
                    rel.InstallerName = n;
                    rel.InstallerUrl = a.GetProperty("browser_download_url").GetString();
                    if (a.TryGetProperty("digest", out var d) && d.ValueKind == JsonValueKind.String)
                    {
                        var s = d.GetString() ?? "";
                        if (s.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase)) rel.InstallerSha256 = s.Substring(7).Trim().ToLowerInvariant();
                    }
                    break;
                }
            return rel;
        }

        /// <summary>Скачивает и проверяет. Файл при любой неудаче удаляется.</summary>
        public async Task<DownloadResult> DownloadVerifiedAsync(ReleaseInfo rel, CancellationToken ct = default)
        {
            if (rel.InstallerUrl == null || rel.InstallerName == null)
                return new DownloadResult { Failure = DownloadFailure.Network };
            if (string.IsNullOrEmpty(rel.InstallerSha256))
                return new DownloadResult { Failure = DownloadFailure.NoDigest };

            // только HTTPS и только github.com (редирект на CDN GitHub обрабатывает HttpClient, но исходный адрес должен быть наш)
            if (!Uri.TryCreate(rel.InstallerUrl, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps ||
                !(uri.Host.Equals("github.com", StringComparison.OrdinalIgnoreCase)))
                return new DownloadResult { Failure = DownloadFailure.UnexpectedHost };

            CleanOldDownloads();
            var dir = Path.Combine(_workDir, Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            var file = Path.Combine(dir, Path.GetFileName(rel.InstallerName));
            try
            {
                string hash;
                using (var resp = await _http.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false))
                {
                    resp.EnsureSuccessStatusCode();
                    if (resp.Content.Headers.ContentLength is long len && len > MaxInstallerBytes)
                        return Fail(dir, DownloadFailure.TooLarge);
                    using var sha = SHA256.Create();
                    long total = 0;
                    await using (var src = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false))
                    await using (var dst = new FileStream(file, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    {
                        var buf = new byte[81920];
                        int n;
                        while ((n = await src.ReadAsync(buf, 0, buf.Length, ct).ConfigureAwait(false)) > 0)
                        {
                            total += n;
                            if (total > MaxInstallerBytes) return Fail(dir, DownloadFailure.TooLarge);
                            sha.TransformBlock(buf, 0, n, null, 0);
                            await dst.WriteAsync(buf, 0, n, ct).ConfigureAwait(false);
                        }
                        sha.TransformFinalBlock(Array.Empty<byte>(), 0, 0);
                    }
                    hash = Convert.ToHexString(sha.Hash!).ToLowerInvariant();
                }

                if (!string.Equals(hash, rel.InstallerSha256, StringComparison.Ordinal))
                    return Fail(dir, DownloadFailure.DigestMismatch);

                var sig = AuthenticodeVerifier.Verify(file);
                if (sig == SignatureState.Invalid) return Fail(dir, DownloadFailure.BadSignature, sig);
                return new DownloadResult { Path = file, Signature = sig };
            }
            catch (Exception ex) when (ex is HttpRequestException or IOException or TaskCanceledException)
            {
                return Fail(dir, DownloadFailure.Network);
            }
        }

        static DownloadResult Fail(string dir, DownloadFailure f, SignatureState s = SignatureState.Unsigned)
        {
            try { Directory.Delete(dir, true); } catch { }
            return new DownloadResult { Failure = f, Signature = s };
        }

        void CleanOldDownloads()
        {
            try
            {
                if (!Directory.Exists(_workDir)) return;
                foreach (var d in Directory.EnumerateDirectories(_workDir))
                    if (Directory.GetCreationTimeUtc(d) < DateTime.UtcNow.AddDays(-7)) { try { Directory.Delete(d, true); } catch { } }
            }
            catch (IOException) { }
        }
    }
}
