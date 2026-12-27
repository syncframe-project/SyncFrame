using System.Diagnostics;
using SyncFrame.Core;

namespace SyncFrame.Win32;

/// <summary>
/// Permanent .NET 10 scrcpy v5.2 Process Host:
/// Locates `app\bin\scrcpy.exe`, launches sessions hidden/windowed cleanly, attaches every child process
/// to `ProcessJobGuard` (zero orphan scrcpy processes), and elevates audio-only bridges to `AboveNormal`.
/// </summary>
public sealed class ScrcpyProcessHost : IDisposable
{
    private readonly ProcessJobGuard _jobGuard;
    private readonly Lock _lock = new();
    private Process? _activeProc;
    private string _activeMode = "None";

    public string ScrcpyExePath { get; }
    public string AdbExePath { get; }
    public bool HasBinaries => File.Exists(ScrcpyExePath) && File.Exists(AdbExePath);
    public bool IsRunning { get { lock (_lock) return _activeProc is { HasExited: false }; } }
    public string ActiveMode { get { lock (_lock) return IsRunning ? _activeMode : "None"; } }

    public ScrcpyProcessHost(ProcessJobGuard jobGuard, string? appBaseDir = null)
    {
        _jobGuard = jobGuard;
        string root = ResolveRepoOrInstallRoot(appBaseDir ?? AppContext.BaseDirectory);
        ScrcpyExePath = Path.Combine(root, "app", "bin", "scrcpy.exe");
        AdbExePath = Path.Combine(root, "app", "bin", "adb.exe");
    }

    public static string ResolveRepoOrInstallRoot(string startDir)
    {
        string cur = Path.GetFullPath(startDir);
        for (int i = 0; i < 6; i++)
        {
            if (File.Exists(Path.Combine(cur, "app", "bin", "scrcpy.exe")) ||
                Directory.Exists(Path.Combine(cur, "app", "assets")))
            {
                return cur;
            }
            string? parent = Path.GetDirectoryName(cur);
            if (string.IsNullOrEmpty(parent) || parent == cur) break;
            cur = parent;
        }
        return Path.GetFullPath(startDir);
    }

    public bool Launch(ScrcpyLaunchPlan plan)
    {
        if (!File.Exists(ScrcpyExePath)) return false;
        Stop();

        lock (_lock)
        {
            if (!TrySpawnLocked(plan.PrimaryArgs, plan.HideWindow, plan.BoostAudioPriority))
            {
                if (string.IsNullOrWhiteSpace(plan.FallbackArgs) ||
                    !TrySpawnLocked(plan.FallbackArgs, plan.HideWindow, plan.BoostAudioPriority))
                {
                    return false;
                }
            }
            _activeMode = plan.Mode;
            return true;
        }
    }

    public void Stop()
    {
        Process? p;
        lock (_lock)
        {
            p = _activeProc;
            _activeProc = null;
            _activeMode = "None";
        }
        if (p is null) return;
        try
        {
            if (!p.HasExited)
            {
                try { p.CloseMainWindow(); p.WaitForExit(600); } catch { }
                if (!p.HasExited) { p.Kill(entireProcessTree: true); }
            }
        }
        catch { }
        finally { p.Dispose(); }
    }

    private bool TrySpawnLocked(string args, bool hideWindow, bool boostAudio)
    {
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = ScrcpyExePath,
                Arguments = args,
                WorkingDirectory = Path.GetDirectoryName(ScrcpyExePath) ?? "",
                UseShellExecute = false,
                CreateNoWindow = hideWindow,
                RedirectStandardError = true
            };
            var p = Process.Start(psi);
            if (p is null) return false;
            _jobGuard.Attach(p);
            if (boostAudio)
            {
                try { p.PriorityClass = ProcessPriorityClass.AboveNormal; } catch { }
            }
            _activeProc = p;
            return true;
        }
        catch
        {
            return false;
        }
    }

    public void Dispose() => Stop();
}
