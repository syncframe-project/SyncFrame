using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace SyncFrame.Core;

public sealed record PhoneAudioTrack(
    string RemotePath,
    string FileName,
    string Title,
    string Artist,
    string Album,
    string FolderName,
    long SizeBytes,
    string LocalCachePath,
    string RemoteLrcPath = "");

/// <summary>
/// Scans Android phone music folders (/sdcard/Music, /sdcard/Download) via Direct ADB,
/// caches selected tracks locally for bit-perfect WASAPI + 10-Band EQ playback, and resolves sidecar `.lrc` lyrics!
/// </summary>
public sealed class PhoneAudioLibraryService
{
    private static readonly string[] SupportedExts = [".flac", ".mp3", ".m4a", ".wav", ".ogg", ".opus", ".aac"];
    private readonly AdbClient _adb;

    public PhoneAudioLibraryService(AdbClient adb) => _adb = adb;

    public async Task<List<PhoneAudioTrack>> ScanPhoneMusicAsync(string targetSerial, string cacheDir, string remoteRoot = "/sdcard/Music", CancellationToken ct = default)
    {
        var tracks = new List<PhoneAudioTrack>();
        if (string.IsNullOrWhiteSpace(targetSerial)) return tracks;
        string safeRoot = AdbClient.IsSafePhonePath(remoteRoot) ? remoteRoot : "/sdcard/Music";

        // Fast recursive find for audio + sidecar .lrc files
        var (ok, output) = await _adb.ShellAsync(targetSerial,
            $"find \"{safeRoot}\" -maxdepth 4 -type f \\( -iname '*.flac' -o -iname '*.mp3' -o -iname '*.m4a' -o -iname '*.wav' -o -iname '*.ogg' -o -iname '*.lrc' \\) 2>/dev/null | head -n 600", ct);
        if (!ok || string.IsNullOrWhiteSpace(output)) return tracks;

        return ParseFindOutput(output, cacheDir);
    }

    public static List<PhoneAudioTrack> ParseFindOutput(string rawFindOutput, string cacheDir)
    {
        var lrcMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var audioPaths = new List<string>();

        foreach (string line in rawFindOutput.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            string p = line.Trim();
            if (!p.StartsWith('/')) continue;
            string ext = Path.GetExtension(p).ToLowerInvariant();
            if (ext == ".lrc")
            {
                string stem = p[..^4];
                lrcMap[stem] = p;
            }
            else if (SupportedExts.Contains(ext))
            {
                audioPaths.Add(p);
            }
        }

        var result = new List<PhoneAudioTrack>(audioPaths.Count);
        foreach (string p in audioPaths)
        {
            string fileName = Path.GetFileName(p);
            string baseNoExt = Path.GetFileNameWithoutExtension(p);
            string stem = p[..^Path.GetExtension(p).Length];
            string folder = Path.GetFileName(Path.GetDirectoryName(p.Replace('\\', '/')) ?? "Music");
            string title = baseNoExt, artist = folder;
            int dash = baseNoExt.IndexOf(" - ", StringComparison.Ordinal);
            if (dash > 0)
            {
                artist = baseNoExt[..dash].Trim();
                title = baseNoExt[(dash + 3)..].Trim();
            }

            string hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(p)))[..12].ToLowerInvariant();
            string localPath = Path.Combine(cacheDir, $"{hash}_{SanitizeFileName(fileName)}");
            string lrcRemote = lrcMap.GetValueOrDefault(stem, "");
            result.Add(new PhoneAudioTrack(p, fileName, title, artist, folder, folder, 0, localPath, lrcRemote));
        }

        result.Sort((a, b) => StringComparer.OrdinalIgnoreCase.Compare(a.Title, b.Title));
        return result;
    }

    public async Task<(bool Success, string LocalPath, string Error)> EnsureTrackCachedAsync(
        string targetSerial,
        PhoneAudioTrack track,
        IProgress<TransferProgressInfo>? progress = null,
        CancellationToken ct = default)
    {
        if (File.Exists(track.LocalCachePath) && new FileInfo(track.LocalCachePath).Length > 1024)
            return (true, track.LocalCachePath, "");

        string? dir = Path.GetDirectoryName(track.LocalCachePath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

        var (ok, err) = await _adb.DownloadFileAsync(targetSerial, track.RemotePath, track.LocalCachePath, track.SizeBytes, progress, ct);
        return (ok, ok ? track.LocalCachePath : "", err);
    }

    public async Task<string?> LoadRemoteSidecarLyricsAsync(string targetSerial, PhoneAudioTrack track, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(track.RemoteLrcPath) || string.IsNullOrWhiteSpace(targetSerial)) return null;
        string tmp = track.LocalCachePath + ".lrc";
        if (File.Exists(tmp)) return await File.ReadAllTextAsync(tmp, Encoding.UTF8, ct);
        var (ok, _) = await _adb.DownloadFileAsync(targetSerial, track.RemoteLrcPath, tmp, 0, null, ct);
        return ok && File.Exists(tmp) ? await File.ReadAllTextAsync(tmp, Encoding.UTF8, ct) : null;
    }

    private static string SanitizeFileName(string name)
    {
        char[] invalid = Path.GetInvalidFileNameChars();
        return new string(name.Select(c => invalid.Contains(c) ? '_' : c).ToArray());
    }
}
