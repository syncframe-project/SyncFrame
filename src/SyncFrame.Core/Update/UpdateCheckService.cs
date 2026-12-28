using System.Net.Http;
using System.Text.Json;

namespace SyncFrame.Core;

public sealed record UpdateCheckResult(
    bool Checked,
    bool UpdateAvailable,
    string LatestVersion,
    string ReleaseUrl,
    string ReleaseNotes,
    string ZipDownloadUrl,
    string ZipAssetName,
    long ZipSizeBytes,
    string ApkDownloadUrl,
    string ChecksumUrl)
{
    public bool CanSelfUpdate => UpdateAvailable && !string.IsNullOrWhiteSpace(ZipDownloadUrl);
}

/// <summary>
/// Async .NET 10 GitHub Releases Update Checker:
/// Specifically detects `SyncFrame_vX.Y.Z.zip` (as uploaded directly by maintainer),
/// Portable ZIPs, `SyncFrameLink.apk` (for auto-updating phone companion), and `SHA256SUMS.txt`!
/// </summary>
public static class UpdateCheckService
{
    public const string RepoUrl = "https://github.com/syncframe-project/SyncFrame";
    public const string ReleasesUrl = "https://github.com/syncframe-project/SyncFrame/releases";
    public const string LatestReleaseApi = "https://api.github.com/repos/syncframe-project/SyncFrame/releases/latest";

    private static readonly HttpClient Http = CreateHttp();

    private static HttpClient CreateHttp()
    {
        var c = new HttpClient { Timeout = TimeSpan.FromSeconds(8) };
        c.DefaultRequestHeaders.UserAgent.ParseAdd("SyncFrame/0.5.1");
        c.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return c;
    }

    public static bool TryParseSemVer(string? raw, out Version ver)
    {
        ver = new Version(0, 0, 0);
        if (string.IsNullOrWhiteSpace(raw)) return false;
        string s = raw.Trim();
        if (s.StartsWith("v", StringComparison.OrdinalIgnoreCase)) s = s[1..];
        int dash = s.IndexOf('-');
        if (dash > 0) s = s[..dash];
        string[] parts = s.Split('.');
        if (parts.Length < 2) return false;
        if (!int.TryParse(parts[0], out int maj) || !int.TryParse(parts[1], out int min)) return false;
        int pat = parts.Length >= 3 && int.TryParse(parts[2], out int pVal) ? pVal : 0;
        ver = new Version(Math.Max(0, maj), Math.Max(0, min), Math.Max(0, pat));
        return true;
    }

    public static bool IsNewerVersion(string currentVer, string latestVer)
        => TryParseSemVer(currentVer, out var c) && TryParseSemVer(latestVer, out var l) && l > c;

    public static UpdateCheckResult ParseReleaseJson(string currentVersion, string? json)
    {
        var empty = new UpdateCheckResult(false, false, "", ReleasesUrl, "", "", "", 0, "", "");
        if (string.IsNullOrWhiteSpace(json)) return empty;
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            string tag = root.TryGetProperty("tag_name", out var tEl) ? (tEl.GetString() ?? "").Trim() : "";
            if (string.IsNullOrEmpty(tag)) return empty;

            string html = root.TryGetProperty("html_url", out var hEl) ? (hEl.GetString() ?? ReleasesUrl).Trim() : ReleasesUrl;
            string body = root.TryGetProperty("body", out var bEl) ? (bEl.GetString() ?? "").Trim() : "";
            if (body.Length > 420) body = body[..420].TrimEnd() + "...";

            string bestZipUrl = "", bestZipName = "", apkUrl = "", sumUrl = "";
            long bestZipSize = 0;
            int bestScore = -1;

            if (root.TryGetProperty("assets", out var assets) && assets.ValueKind == JsonValueKind.Array)
            {
                foreach (var a in assets.EnumerateArray())
                {
                    string name = a.TryGetProperty("name", out var nEl) ? (nEl.GetString() ?? "").Trim() : "";
                    string url = a.TryGetProperty("browser_download_url", out var uEl) ? (uEl.GetString() ?? "").Trim() : "";
                    long sz = a.TryGetProperty("size", out var sEl) && sEl.TryGetInt64(out long sv) ? sv : 0L;
                    if (string.IsNullOrEmpty(name) || string.IsNullOrEmpty(url)) continue;

                    if (name.Contains("SHA256", StringComparison.OrdinalIgnoreCase) && name.EndsWith(".txt", StringComparison.OrdinalIgnoreCase))
                    {
                        sumUrl = url;
                        continue;
                    }
                    if (name.EndsWith(".apk", StringComparison.OrdinalIgnoreCase))
                    {
                        apkUrl = url;
                        continue;
                    }
                    if (name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                    {
                        // Prioritize `SyncFrame_vX.Y.Z.zip` & Portable ZIPs cleanly!
                        int score = 10;
                        if (name.StartsWith("SyncFrame", StringComparison.OrdinalIgnoreCase)) score += 30;
                        if (name.Contains("Portable", StringComparison.OrdinalIgnoreCase) || name.Contains("win-x64", StringComparison.OrdinalIgnoreCase)) score += 20;
                        if (name.Contains("Companion", StringComparison.OrdinalIgnoreCase)) score -= 25;
                        if (score > bestScore)
                        {
                            bestScore = score;
                            bestZipUrl = url;
                            bestZipName = name;
                            bestZipSize = sz;
                        }
                    }
                }
            }

            return new UpdateCheckResult(
                Checked: true,
                UpdateAvailable: IsNewerVersion(currentVersion, tag),
                LatestVersion: tag,
                ReleaseUrl: html,
                ReleaseNotes: body,
                ZipDownloadUrl: bestZipUrl,
                ZipAssetName: bestZipName,
                ZipSizeBytes: bestZipSize,
                ApkDownloadUrl: apkUrl,
                ChecksumUrl: sumUrl);
        }
        catch { return empty; }
    }

    public static async Task<UpdateCheckResult> CheckLatestAsync(string currentVersion, CancellationToken ct = default)
    {
        try
        {
            string json = await Http.GetStringAsync(LatestReleaseApi, ct);
            return ParseReleaseJson(currentVersion, json);
        }
        catch
        {
            return new UpdateCheckResult(false, false, "", ReleasesUrl, "", "", "", 0, "", "");
        }
    }

    public static async Task<bool> DownloadFileWithProgressAsync(
        string url,
        string destinationPath,
        IProgress<(int Percent, string Status)>? progress = null,
        CancellationToken ct = default)
    {
        try
        {
            string? dir = Path.GetDirectoryName(destinationPath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            using var resp = await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct);
            resp.EnsureSuccessStatusCode();
            long total = resp.Content.Headers.ContentLength ?? -1L;
            await using Stream rs = await resp.Content.ReadAsStreamAsync(ct);
            await using var fs = new FileStream(destinationPath, FileMode.Create, FileAccess.Write, FileShare.None, 65536, useAsync: true);
            byte[] buf = new byte[65536];
            long done = 0;
            int n;
            while ((n = await rs.ReadAsync(buf, ct)) > 0)
            {
                await fs.WriteAsync(buf.AsMemory(0, n), ct);
                done += n;
                if (total > 0)
                {
                    int pct = (int)Math.Min(100, (done * 100) / total);
                    progress?.Report((pct, $"دانلود {Path.GetFileName(destinationPath)}... {done / 1048576.0:F1} / {total / 1048576.0:F1} MB"));
                }
            }
            return File.Exists(destinationPath) && new FileInfo(destinationPath).Length > 0;
        }
        catch { return false; }
    }
}
