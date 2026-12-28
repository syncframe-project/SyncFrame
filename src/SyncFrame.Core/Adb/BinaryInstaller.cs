using System.Diagnostics;
using System.IO.Compression;
using System.Net.Http;
using System.Text.Json;

namespace SyncFrame.Core;

public static class BinaryInstaller
{
    public const string LatestScrcpyReleaseApi = "https://api.github.com/repos/Genymobile/scrcpy/releases/latest";

    private static readonly HttpClient Http = CreateHttpClient();

    private static HttpClient CreateHttpClient()
    {
        var c = new HttpClient { Timeout = TimeSpan.FromMinutes(3) };
        c.DefaultRequestHeaders.UserAgent.ParseAdd("SyncFrame/0.5.1");
        c.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return c;
    }

    public static string? ParseOfficialWin64ZipUrl(string releaseJson)
    {
        if (string.IsNullOrWhiteSpace(releaseJson)) return null;
        try
        {
            using var doc = JsonDocument.Parse(releaseJson);
            if (!doc.RootElement.TryGetProperty("assets", out var assets) || assets.ValueKind != JsonValueKind.Array)
                return null;
            foreach (var item in assets.EnumerateArray())
            {
                string name = item.TryGetProperty("name", out var nEl) ? (nEl.GetString() ?? "") : "";
                string url = item.TryGetProperty("browser_download_url", out var uEl) ? (uEl.GetString() ?? "") : "";
                if (name.Contains("scrcpy-win64-", StringComparison.OrdinalIgnoreCase) &&
                    name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) &&
                    url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                {
                    return url;
                }
            }
        }
        catch { }
        return null;
    }

    public static async Task<(bool Success, string Message)> DownloadAndInstallOfficialScrcpyAsync(
        string targetBinDir,
        IProgress<(int Percent, string Status)>? progress = null,
        CancellationToken ct = default)
    {
        string safeStageRoot = Path.Combine(SafeUpdateVerifier.ResolveSafeUpdatesDirectory(), "scrcpy_stage_" + Guid.NewGuid().ToString("N")[..6]);
        string zipPath = Path.Combine(safeStageRoot, "scrcpy_win64.zip");
        string extractDir = Path.Combine(safeStageRoot, "extracted");

        try
        {
            Directory.CreateDirectory(safeStageRoot);
            progress?.Report((6, "در حال دریافت لینک رسمی آخرین نسخه scrcpy + adb از گیت‌هاب..."));
            string json = await Http.GetStringAsync(LatestScrcpyReleaseApi, ct);
            string? dlUrl = ParseOfficialWin64ZipUrl(json);
            if (string.IsNullOrEmpty(dlUrl))
                return (false, "لینک رسمی scrcpy-win64 در ریلیز گیت‌هاب یافت نشد.");

            progress?.Report((14, "در حال دانلود بسته رسمی scrcpy + adb..."));
            using (var resp = await Http.GetAsync(dlUrl, HttpCompletionOption.ResponseHeadersRead, ct))
            {
                resp.EnsureSuccessStatusCode();
                long total = resp.Content.Headers.ContentLength ?? -1L;
                await using Stream rs = await resp.Content.ReadAsStreamAsync(ct);
                await using var fs = new FileStream(zipPath, FileMode.Create, FileAccess.Write, FileShare.None, 65536, useAsync: true);
                byte[] buf = new byte[65536];
                long done = 0;
                int n;
                while ((n = await rs.ReadAsync(buf, ct)) > 0)
                {
                    await fs.WriteAsync(buf.AsMemory(0, n), ct);
                    done += n;
                    if (total > 0)
                    {
                        int pct = 14 + (int)((done * 68) / total);
                        progress?.Report((Math.Min(82, pct), $"دانلود scrcpy + adb... {done / 1048576.0:F1} / {total / 1048576.0:F1} MB"));
                    }
                }
            }

            progress?.Report((86, "در حال استخراج و تایید adb.exe و scrcpy.exe..."));
            ZipFile.ExtractToDirectory(zipPath, extractDir, overwriteFiles: true);

            string payloadRoot = extractDir;
            string[] subDirs = Directory.GetDirectories(extractDir);
            if (subDirs.Length == 1 && File.Exists(Path.Combine(subDirs[0], "adb.exe")))
                payloadRoot = subDirs[0];

            string stagedAdb = Path.Combine(payloadRoot, "adb.exe");
            string stagedSc = Path.Combine(payloadRoot, "scrcpy.exe");
            if (!File.Exists(stagedAdb) || !File.Exists(stagedSc))
                return (false, "فایل‌های adb.exe و scrcpy.exe داخل آرشیو یافت نشدند.");

            // Quick version sanity check
            using (var p = Process.Start(new ProcessStartInfo { FileName = stagedAdb, Arguments = "version", UseShellExecute = false, CreateNoWindow = true }))
            {
                if (p is not null) await p.WaitForExitAsync(ct);
            }

            progress?.Report((94, "در حال نصب در app\\bin\\..."));
            Directory.CreateDirectory(targetBinDir);
            foreach (string src in Directory.GetFiles(payloadRoot))
            {
                string dst = Path.Combine(targetBinDir, Path.GetFileName(src));
                File.Copy(src, dst, overwrite: true);
            }

            progress?.Report((100, "✓ آخرین نسخه رسمی scrcpy و adb نصب شد!"));
            return (true, "✓ Official scrcpy + adb installed into app\\bin\\");
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
        finally
        {
            try { if (Directory.Exists(safeStageRoot)) Directory.Delete(safeStageRoot, recursive: true); } catch { }
        }
    }
}
