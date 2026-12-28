using System.Diagnostics;
using System.IO.Compression;
using System.Security.Cryptography;

namespace SyncFrame.Core;

public sealed record UpdateVerificationResult(bool Verified, string ActualSha256, string ExpectedSha256, string Error);

public sealed record StagedUpdatePlan(bool Valid, string Kind, string PayloadRoot, string StagingDir, string Error);

/// <summary>
/// Antivirus-Safe Local &amp; Online Self-Update Engine (.NET 10):
/// - Stages strictly inside `%LocalAppData%\SyncFrame\updates\` (NEVER `%TEMP%`!).
/// - Supports BOTH Portable ZIPs (`SyncFrame.exe`) AND Source ZIPs (`SyncFrame.sln` + `src/`).
/// - Zero hidden PowerShell `-ExecutionPolicy Bypass`; updates via pure managed C# self-apply helper (`--apply-update`).
/// - Always preserves `app\bin\` (`adb.exe`, `scrcpy.exe`), `.git`, `docs\screenshots` &amp; user settings!
/// </summary>
public static class SafeUpdateVerifier
{
    public static string ResolveSafeUpdatesDirectory()
    {
        string localApp = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrWhiteSpace(localApp))
            localApp = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return Path.Combine(localApp, "SyncFrame", "updates");
    }

    public static bool IsSafeStagingPath(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return false;
        string full = Path.GetFullPath(path);
        string temp = Path.GetFullPath(Path.GetTempPath()).TrimEnd(Path.DirectorySeparatorChar);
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
                map[Path.GetFileName(parts[^1].TrimStart('*'))] = parts[0].ToLowerInvariant();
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

    public static StagedUpdatePlan StageAndInspectZip(string zipPath)
    {
        if (string.IsNullOrWhiteSpace(zipPath) || !File.Exists(zipPath))
            return new StagedUpdatePlan(false, "", "", "", "ZIP file not found.");

        string stageDir = Path.Combine(ResolveSafeUpdatesDirectory(), "pkg_" + DateTime.Now.ToString("yyyyMMdd_HHmmss"));
        string extractDir = Path.Combine(stageDir, "extracted");
        Directory.CreateDirectory(extractDir);
        ZipFile.ExtractToDirectory(zipPath, extractDir, overwriteFiles: true);

        string? root = DetectPayloadRoot(extractDir, out string kind);
        if (string.IsNullOrEmpty(root) || string.IsNullOrEmpty(kind))
            return new StagedUpdatePlan(false, "", "", stageDir, "Invalid SyncFrame ZIP (no SyncFrame.exe or SyncFrame.sln found).");

        return new StagedUpdatePlan(true, kind, root, stageDir, "");
    }

    public static string? DetectPayloadRoot(string extractDir, out string kind)
    {
        kind = "";
        string[] candidates = [extractDir, .. Directory.GetDirectories(extractDir)];
        foreach (string dir in candidates)
        {
            if (File.Exists(Path.Combine(dir, "SyncFrame.exe"))) { kind = "Portable"; return dir; }
        }
        foreach (string dir in candidates)
        {
            if (File.Exists(Path.Combine(dir, "SyncFrame.sln")) && Directory.Exists(Path.Combine(dir, "src"))) { kind = "Source"; return dir; }
        }
        return null;
    }

    /// <summary>
    /// Pure managed C# file synchronizer executed in `--apply-update` mode from `%LocalAppData%\SyncFrame\updates\`!
    /// Zero PowerShell, zero cmd.exe, preserves `app\bin\` (`adb/scrcpy`), `.git` &amp; `docs\screenshots`!
    /// </summary>
    public static int ExecuteManagedSelfApply(int oldPid, string payloadRoot, string installRoot, string kind)
    {
        // 1. Wait cleanly for old process to exit
        for (int i = 0; i < 40 && oldPid > 0; i++)
        {
            try
            {
                using var p = Process.GetProcessById(oldPid);
                if (p.HasExited) break;
            }
            catch { break; }
            Thread.Sleep(250);
        }

        // 2. Copy updated files while preserving app/bin (adb.exe, scrcpy.exe), .git, docs/screenshots
        if (string.Equals(kind, "Portable", StringComparison.OrdinalIgnoreCase))
        {
            foreach (string f in Directory.GetFiles(payloadRoot))
            {
                string name = Path.GetFileName(f);
                CopyWithRetry(f, Path.Combine(installRoot, name));
            }
            CopyDirectoryPreservingBin(Path.Combine(payloadRoot, "app"), Path.Combine(installRoot, "app"));
        }
        else
        {
            string[] dirs = ["src", "companion", "packaging", ".github"];
            foreach (string d in dirs)
            {
                string s = Path.Combine(payloadRoot, d);
                if (Directory.Exists(s)) MirrorDirectoryManaged(s, Path.Combine(installRoot, d));
            }
            CopyDirectoryPreservingBin(Path.Combine(payloadRoot, "app"), Path.Combine(installRoot, "app"));
            string[] rootFiles = ["SyncFrame.sln", "Directory.Build.props", "Directory.Packages.props", "Build-SyncFrame.bat", "README.md", "CHANGELOG.md", "LICENSE", "NOTICE", "TRADEMARK.md", ".gitignore"];
            foreach (string rf in rootFiles)
            {
                string sf = Path.Combine(payloadRoot, rf);
                if (File.Exists(sf)) CopyWithRetry(sf, Path.Combine(installRoot, rf));
            }

            // Rebuild updated root SyncFrame.exe into sibling dist/local-upd (avoids MSBuild DefaultItemExcludes CS5001!)
            string outStage = Path.Combine(installRoot, "dist", "local-upd");
            Directory.CreateDirectory(outStage);
            var psi = new ProcessStartInfo
            {
                FileName = "dotnet",
                Arguments = $"publish \"{Path.Combine(installRoot, "src", "SyncFrame.Desktop", "SyncFrame.Desktop.csproj")}\" -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=false -p:PublishReadyToRun=false -p:DebugType=None -p:DebugSymbols=false -o \"{outStage}\"",
                WorkingDirectory = installRoot,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            using var buildProc = Process.Start(psi);
            buildProc?.WaitForExit();
            if (buildProc is null || buildProc.ExitCode != 0) return buildProc?.ExitCode ?? 1;
            foreach (string outFile in Directory.GetFiles(outStage))
            {
                string fn = Path.GetFileName(outFile);
                if (fn.Equals("SyncFrame.exe", StringComparison.OrdinalIgnoreCase) || fn.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
                    CopyWithRetry(outFile, Path.Combine(installRoot, fn));
            }
            try { Directory.Delete(outStage, recursive: true); } catch { }
        }

        // 3. Relaunch updated SyncFrame.exe from install root!
        string exe = Path.Combine(installRoot, "SyncFrame.exe");
        if (File.Exists(exe))
        {
            Process.Start(new ProcessStartInfo { FileName = exe, WorkingDirectory = installRoot, UseShellExecute = true });
        }
        return 0;
    }

    private static void CopyDirectoryPreservingBin(string srcApp, string dstApp)
    {
        if (!Directory.Exists(srcApp)) return;
        Directory.CreateDirectory(dstApp);
        foreach (string sub in new[] { "assets", "plugins" })
        {
            string s = Path.Combine(srcApp, sub);
            if (Directory.Exists(s)) MirrorDirectoryManaged(s, Path.Combine(dstApp, sub));
        }
        // Only update SyncFrameLink.apk inside app/bin — NEVER overwrite user's adb.exe or scrcpy.exe!
        string srcApk = Path.Combine(srcApp, "bin", "SyncFrameLink.apk");
        if (File.Exists(srcApk))
        {
            string dstBin = Path.Combine(dstApp, "bin");
            Directory.CreateDirectory(dstBin);
            CopyWithRetry(srcApk, Path.Combine(dstBin, "SyncFrameLink.apk"));
        }
    }

    private static void MirrorDirectoryManaged(string srcDir, string dstDir)
    {
        Directory.CreateDirectory(dstDir);
        foreach (string f in Directory.GetFiles(srcDir, "*", SearchOption.AllDirectories))
        {
            string rel = Path.GetRelativePath(srcDir, f);
            string dst = Path.Combine(dstDir, rel);
            string? parent = Path.GetDirectoryName(dst);
            if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);
            CopyWithRetry(f, dst);
        }
    }

    private static void CopyWithRetry(string src, string dst)
    {
        for (int i = 0; i < 12; i++)
        {
            try { File.Copy(src, dst, overwrite: true); return; }
            catch { Thread.Sleep(250); }
        }
        File.Copy(src, dst, overwrite: true);
    }
}
