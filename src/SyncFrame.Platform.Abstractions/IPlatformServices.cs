using System.Diagnostics;
using SyncFrame.Core;

namespace SyncFrame.Platform.Abstractions;

public interface IPlatformInputInjector
{
    void MoveMouseRelative(double dx, double dy, double sensitivity = 1.0);
    void MoveMouseAbsoluteNormalized(double normX, double normY);
    void ClickMouse(bool rightButton);
    void ScrollMouse(int deltaY);
    void InjectUnicodeText(string text);
}

public interface IPlatformSystemService
{
    string PlatformName { get; }
    bool LockWorkstation();
    bool IsClipboardMarkedPrivate();
    (bool Ok, int RamPct, double UsedGb, double TotalGb) GetMemoryStats();
    string GetDownloadsDirectory();
    string GetScansDirectory();
    void OpenPathInFileManager(string fileOrFolderPath, bool selectFile = false);
}

public interface IPlatformProcessGuard : IDisposable
{
    bool IsInitialized { get; }
    bool Attach(Process process);
}

public interface IPlatformVirtualDragOut
{
    bool IsSupported { get; }
    bool BeginVirtualFileDrag(IntPtr windowHandle, IReadOnlyList<PhoneFileEntry> files, Func<PhoneFileEntry, CancellationToken, Task<string?>> materializeAsync);
}

public interface IPlatformAudioMixer
{
    bool SupportsExclusiveBitPerfect { get; }
    bool SetProcessVolume(int processId, float volume0To1);
    float GetProcessVolume(int processId);
}
