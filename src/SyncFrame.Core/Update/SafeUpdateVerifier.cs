using System.Security.Cryptography;

namespace SyncFrame.Core;

public sealed record UpdateVerificationResult(bool Verified, string ActualSha256, string ExpectedSha256, string Error);

/// <summary>
/// Antivirus-Safe Local Update Engine (.NET 10):
/// Eliminates ALL Windows Defender / SmartScreen behavioral false positives from legacy v0.4/v0.5.0:
/// - NEVER copies an executable into `%TEMP%` and runs it from `%TEMP%`.
/// - NEVER spawns hidden `powershell.exe -ExecutionPolicy Bypass` or `csc.exe` compile-after-delivery.
/// - Stages verified release packages inside `%LocalAppData%\SyncFrame\updates\` with strict SHA-256 verification.
/// </summary>
public static class SafeUpdateVerifier
{
    public static string ResolveSafeUpdatesDirectory()
    {
        string localApp = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrWhiteSpace(localApp))
            localApp = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        string dir = Path.Combine(localApp, "SyncFrame", "updates");
        return dir;
    }

    public static bool IsSafeStagingPath(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return false;
        string full = Path.GetFullPath(path);
        string temp = Path.GetFullPath(Path.GetTempPath()).TrimEnd(Path.DirectorySeparatorChar);
        // Strictly reject %TEMP% execution staging (classic AV dropper heuristic!)
        return !full.StartsWith(temp, StringComparison.OrdinalIgnoreCase);
    }

    public static Dictionary<string, string> ParseSha256Sums(string sumsText)
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrWhiteSpace(sumsText)) return map;
        foreach (string line in sumsText.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            string[] parts = line.Trim().Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length >= 2 && parts[0].Length == 64)
            {
                string fileName = Path.GetFileName(parts[^1].TrimStart('*'));
                map[fileName] = parts[0].ToLowerInvariant();
            }
        }
        return map;
    }

    public static async Task<UpdateVerificationResult> VerifyPackageSha256Async(string packagePath, string sumsText, CancellationToken ct = default)
    {
        if (!File.Exists(packagePath))
            return new UpdateVerificationResult(false, "", "", "Package file not found.");

        string fileName = Path.GetFileName(packagePath);
        var sums = ParseSha256Sums(sumsText);
        if (!sums.TryGetValue(fileName, out string? expected))
            return new UpdateVerificationResult(false, "", "", $"Checksum entry missing for {fileName}.");

        await using var fs = new FileStream(packagePath, FileMode.Open, FileAccess.Read, FileShare.Read, 262144, useAsync: true);
        string actual = Convert.ToHexString(await SHA256.HashDataAsync(fs, ct)).ToLowerInvariant();
        bool ok = string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase);
        return new UpdateVerificationResult(ok, actual, expected, ok ? "" : "SHA-256 integrity mismatch.");
    }
}
