using System.Diagnostics;
using SyncFrame.Core;
using SyncFrame.Platform.Abstractions;

namespace SyncFrame.Platform.Linux;

public sealed class LinuxProcessGuard : IPlatformProcessGuard
{
    public bool IsInitialized => OperatingSystem.IsLinux();
    public bool Attach(Process process) => process is { HasExited: false };
    public void Dispose() { }
}

public sealed class LinuxSystemService : IPlatformSystemService
{
    public string PlatformName => "Linux";
    public bool LockWorkstation() => false;
    public bool IsClipboardMarkedPrivate() => false;
    public bool SetClipboardText(string text) => false;
    public bool ClearClipboard() => false;
    public (bool Ok, int RamPct, double UsedGb, double TotalGb) GetMemoryStats() => (false, 0, 0, 0);
    public string GetDownloadsDirectory() => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
    public string GetScansDirectory() => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Pictures", "SyncFrame Scans");
    public void OpenPathInFileManager(string fileOrFolderPath, bool selectFile = false)
    {
        try { Process.Start(new ProcessStartInfo("xdg-open", fileOrFolderPath) { UseShellExecute = false }); } catch { }
    }
}
