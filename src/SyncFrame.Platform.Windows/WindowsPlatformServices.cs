using System.Diagnostics;
using System.Runtime.InteropServices;
using SyncFrame.Core;
using SyncFrame.Platform.Abstractions;

namespace SyncFrame.Platform.Windows;

public sealed class WindowsProcessJobGuard : IPlatformProcessGuard
{
    private const uint JobObjectExtendedLimitInfo = 9;
    private const uint LimitKillOnJobClose = 0x2000;
    private IntPtr _jobHandle;

    public bool IsInitialized => _jobHandle != IntPtr.Zero;

    public WindowsProcessJobGuard()
    {
        if (!OperatingSystem.IsWindows()) return;
        _jobHandle = CreateJobObject(IntPtr.Zero, null);
        if (_jobHandle == IntPtr.Zero) return;
        var info = new JobObjectExtendedLimitInformation
        {
            BasicLimitInformation = new JobObjectBasicLimitInformation { LimitFlags = LimitKillOnJobClose }
        };
        int len = Marshal.SizeOf<JobObjectExtendedLimitInformation>();
        IntPtr ptr = Marshal.AllocHGlobal(len);
        try
        {
            Marshal.StructureToPtr(info, ptr, false);
            SetInformationJobObject(_jobHandle, JobObjectExtendedLimitInfo, ptr, (uint)len);
        }
        finally { Marshal.FreeHGlobal(ptr); }
    }

    public bool Attach(Process process)
    {
        if (_jobHandle == IntPtr.Zero || process.HasExited) return false;
        try { return AssignProcessToJobObject(_jobHandle, process.Handle); }
        catch { return false; }
    }

    public void Dispose()
    {
        if (_jobHandle != IntPtr.Zero) { CloseHandle(_jobHandle); _jobHandle = IntPtr.Zero; }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct JobObjectBasicLimitInformation
    {
        public long PerProcessUserTimeLimit, PerJobUserTimeLimit;
        public uint LimitFlags;
        public UIntPtr MinimumWorkingSetSize, MaximumWorkingSetSize;
        public uint ActiveProcessLimit;
        public UIntPtr Affinity;
        public uint PriorityClass, SchedulingClass;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct IoCounters { public ulong ReadOperationCount, WriteOperationCount, OtherOperationCount, ReadTransferCount, WriteTransferCount, OtherTransferCount; }

    [StructLayout(LayoutKind.Sequential)]
    private struct JobObjectExtendedLimitInformation
    {
        public JobObjectBasicLimitInformation BasicLimitInformation;
        public IoCounters IoInfo;
        public UIntPtr ProcessMemoryLimit, JobMemoryLimit, PeakProcessMemoryUsed, PeakJobMemoryUsed;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr CreateJobObject(IntPtr lpJobAttributes, string? lpName);
    [DllImport("kernel32.dll")] private static extern bool SetInformationJobObject(IntPtr hJob, uint infoClass, IntPtr lpInfo, uint cbLen);
    [DllImport("kernel32.dll")] private static extern bool AssignProcessToJobObject(IntPtr hJob, IntPtr hProcess);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr hObject);
}

public sealed class WindowsInputInjector : IPlatformInputInjector
{
    private const uint InputMouse = 0, InputKeyboard = 1;
    private const uint MouseMove = 0x0001, LeftDown = 0x0002, LeftUp = 0x0004, RightDown = 0x0008, RightUp = 0x0010, Wheel = 0x0800, VirtualDesk = 0x4000, Absolute = 0x8000;
    private const uint KeyUp = 0x0002, KeyUnicode = 0x0004;

    [StructLayout(LayoutKind.Sequential)] private struct Input { public uint Type; public InputUnion U; }
    [StructLayout(LayoutKind.Explicit)] private struct InputUnion { [FieldOffset(0)] public MouseInput Mi; [FieldOffset(0)] public KeybdInput Ki; }
    [StructLayout(LayoutKind.Sequential)] private struct MouseInput { public int Dx, Dy; public uint MouseData, DwFlags, Time; public IntPtr DwExtraInfo; }
    [StructLayout(LayoutKind.Sequential)] private struct KeybdInput { public ushort WVk, WScan; public uint DwFlags, Time; public IntPtr DwExtraInfo; }

    [DllImport("user32.dll", SetLastError = true)] private static extern uint SendInput(uint nInputs, Input[] pInputs, int cbSize);

    public void MoveMouseRelative(double dx, double dy, double sensitivity = 1.0)
    {
        double s = Math.Clamp(sensitivity, 0.3, 3.0);
        int ix = (int)Math.Round(dx * s), iy = (int)Math.Round(dy * s);
        if (ix == 0 && iy == 0) return;
        Input[] inp = [new Input { Type = InputMouse, U = new InputUnion { Mi = new MouseInput { Dx = ix, Dy = iy, DwFlags = MouseMove } } }];
        try { SendInput(1, inp, Marshal.SizeOf<Input>()); } catch { }
    }

    public void MoveMouseAbsoluteNormalized(double normX, double normY)
    {
        int ax = (int)Math.Round(Math.Clamp(normX, 0.0, 1.0) * 65535.0);
        int ay = (int)Math.Round(Math.Clamp(normY, 0.0, 1.0) * 65535.0);
        Input[] inp = [new Input { Type = InputMouse, U = new InputUnion { Mi = new MouseInput { Dx = ax, Dy = ay, DwFlags = MouseMove | Absolute | VirtualDesk } } }];
        try { SendInput(1, inp, Marshal.SizeOf<Input>()); } catch { }
    }

    public void ClickMouse(bool rightButton)
    {
        Input[] inp =
        [
            new Input { Type = InputMouse, U = new InputUnion { Mi = new MouseInput { DwFlags = rightButton ? RightDown : LeftDown } } },
            new Input { Type = InputMouse, U = new InputUnion { Mi = new MouseInput { DwFlags = rightButton ? RightUp : LeftUp } } }
        ];
        try { SendInput(2, inp, Marshal.SizeOf<Input>()); } catch { }
    }

    public void ScrollMouse(int deltaY)
    {
        if (deltaY == 0) return;
        Input[] inp = [new Input { Type = InputMouse, U = new InputUnion { Mi = new MouseInput { DwFlags = Wheel, MouseData = unchecked((uint)deltaY) } } }];
        try { SendInput(1, inp, Marshal.SizeOf<Input>()); } catch { }
    }

    public void InjectUnicodeText(string text)
    {
        if (string.IsNullOrEmpty(text)) return;
        var list = new List<Input>(Math.Min(text.Length, 1024) * 2);
        foreach (char ch in text.Take(1024))
        {
            if (ch == '\r') continue;
            list.Add(new Input { Type = InputKeyboard, U = new InputUnion { Ki = new KeybdInput { WScan = ch, DwFlags = KeyUnicode } } });
            list.Add(new Input { Type = InputKeyboard, U = new InputUnion { Ki = new KeybdInput { WScan = ch, DwFlags = KeyUnicode | KeyUp } } });
        }
        if (list.Count > 0) try { SendInput((uint)list.Count, [.. list], Marshal.SizeOf<Input>()); } catch { }
    }
}

public sealed class WindowsSystemService : IPlatformSystemService
{
    public string PlatformName => "Windows";

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
    private struct MemoryStatusEx { public uint DwLength, DwMemoryLoad; public ulong UllTotalPhys, UllAvailPhys, UllTotalPageFile, UllAvailPageFile, UllTotalVirtual, UllAvailVirtual, UllAvailExtendedVirtual; }

    [DllImport("user32.dll", SetLastError = true)][return: MarshalAs(UnmanagedType.Bool)] private static extern bool LockWorkStation();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern uint RegisterClipboardFormat(string lpszFormat);
    [DllImport("user32.dll")][return: MarshalAs(UnmanagedType.Bool)] private static extern bool IsClipboardFormatAvailable(uint format);
    [DllImport("user32.dll", SetLastError = true)][return: MarshalAs(UnmanagedType.Bool)] private static extern bool OpenClipboard(IntPtr hWndNewOwner);
    [DllImport("user32.dll", SetLastError = true)][return: MarshalAs(UnmanagedType.Bool)] private static extern bool CloseClipboard();
    [DllImport("user32.dll", SetLastError = true)][return: MarshalAs(UnmanagedType.Bool)] private static extern bool EmptyClipboard();
    [DllImport("user32.dll", SetLastError = true)] private static extern IntPtr SetClipboardData(uint uFormat, IntPtr hMem);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern IntPtr GlobalAlloc(uint uFlags, UIntPtr dwBytes);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern IntPtr GlobalLock(IntPtr hMem);
    [DllImport("kernel32.dll", SetLastError = true)][return: MarshalAs(UnmanagedType.Bool)] private static extern bool GlobalUnlock(IntPtr hMem);
    [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)][return: MarshalAs(UnmanagedType.Bool)] private static extern bool GlobalMemoryStatusEx(ref MemoryStatusEx lpBuffer);

    private static readonly uint CfExcludeMonitor = OperatingSystem.IsWindows() ? RegisterClipboardFormat("ExcludeClipboardContentFromMonitorProcessing") : 0;

    public bool LockWorkstation() { try { return LockWorkStation(); } catch { return false; } }
    public bool IsClipboardMarkedPrivate() { try { return CfExcludeMonitor != 0 && IsClipboardFormatAvailable(CfExcludeMonitor); } catch { return false; } }

    public bool SetClipboardText(string text)
    {
        if (!OperatingSystem.IsWindows() || text is null) return false;
        try
        {
            if (!OpenClipboard(IntPtr.Zero)) return false;
            try
            {
                EmptyClipboard();
                byte[] bytes = System.Text.Encoding.Unicode.GetBytes(text + "\0");
                IntPtr hMem = GlobalAlloc(0x0002u, (UIntPtr)bytes.Length);
                if (hMem == IntPtr.Zero) return false;
                IntPtr ptr = GlobalLock(hMem);
                if (ptr == IntPtr.Zero) return false;
                try { Marshal.Copy(bytes, 0, ptr, bytes.Length); }
                finally { GlobalUnlock(hMem); }
                return SetClipboardData(13u /* CF_UNICODETEXT */, hMem) != IntPtr.Zero;
            }
            finally { CloseClipboard(); }
        }
        catch { return false; }
    }

    public bool ClearClipboard()
    {
        if (!OperatingSystem.IsWindows()) return false;
        try
        {
            if (!OpenClipboard(IntPtr.Zero)) return false;
            try { return EmptyClipboard(); }
            finally { CloseClipboard(); }
        }
        catch { return false; }
    }

    public (bool Ok, int RamPct, double UsedGb, double TotalGb) GetMemoryStats()
    {
        try
        {
            var ms = new MemoryStatusEx { DwLength = (uint)Marshal.SizeOf<MemoryStatusEx>() };
            if (GlobalMemoryStatusEx(ref ms) && ms.UllTotalPhys > 0)
                return (true, (int)ms.DwMemoryLoad, (ms.UllTotalPhys - ms.UllAvailPhys) / 1073741824.0, ms.UllTotalPhys / 1073741824.0);
        }
        catch { }
        return (false, 0, 0, 0);
    }

    public string GetDownloadsDirectory() => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
    public string GetScansDirectory() => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "SyncFrame Scans");

    public void OpenPathInFileManager(string fileOrFolderPath, bool selectFile = false)
    {
        try
        {
            string args = selectFile ? $"/select,\"{fileOrFolderPath}\"" : $"\"{fileOrFolderPath}\"";
            Process.Start(new ProcessStartInfo("explorer.exe", args) { UseShellExecute = true });
        }
        catch { }
    }
}

public sealed class WindowsScrcpyHost : IDisposable
{
    private readonly IPlatformProcessGuard _guard;
    private readonly Lock _lock = new();
    private Process? _proc;
    public string ScrcpyExePath { get; }
    public string AdbExePath { get; }
    public bool HasBinaries => File.Exists(ScrcpyExePath) && File.Exists(AdbExePath);
    public bool IsRunning { get { lock (_lock) return _proc is { HasExited: false }; } }

    public WindowsScrcpyHost(IPlatformProcessGuard guard, string? startDir = null)
    {
        _guard = guard;
        string root = ResolveAppRoot(startDir ?? AppContext.BaseDirectory);
        ScrcpyExePath = Path.Combine(root, "app", "bin", "scrcpy.exe");
        AdbExePath = Path.Combine(root, "app", "bin", "adb.exe");
    }

    public static string ResolveAppRoot(string startDir)
    {
        string cur = Path.GetFullPath(startDir);
        for (int i = 0; i < 6; i++)
        {
            if (File.Exists(Path.Combine(cur, "app", "bin", "scrcpy.exe")) || Directory.Exists(Path.Combine(cur, "app", "assets")))
                return cur;
            string? p = Path.GetDirectoryName(cur);
            if (string.IsNullOrEmpty(p) || p == cur) break;
            cur = p;
        }
        return Path.GetFullPath(startDir);
    }

    public bool Launch(ScrcpyLaunchPlan plan)
    {
        if (!File.Exists(ScrcpyExePath)) return false;
        Stop();
        lock (_lock)
        {
            return TrySpawnLocked(plan.PrimaryArgs, plan.HideWindow, plan.BoostAudioPriority) ||
                   (!string.IsNullOrWhiteSpace(plan.FallbackArgs) && TrySpawnLocked(plan.FallbackArgs, plan.HideWindow, plan.BoostAudioPriority));
        }
    }

    public void Stop()
    {
        Process? p;
        lock (_lock) { p = _proc; _proc = null; }
        if (p is null) return;
        try { if (!p.HasExited) { p.Kill(entireProcessTree: true); } } catch { }
        finally { p.Dispose(); }
    }

    private bool TrySpawnLocked(string args, bool hide, bool boostAudio)
    {
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = ScrcpyExePath, Arguments = args,
                WorkingDirectory = Path.GetDirectoryName(ScrcpyExePath) ?? "",
                UseShellExecute = false, CreateNoWindow = hide, RedirectStandardError = true
            };
            var p = Process.Start(psi);
            if (p is null) return false;
            _guard.Attach(p);
            if (boostAudio) try { p.PriorityClass = ProcessPriorityClass.AboveNormal; } catch { }
            _proc = p;
            return true;
        }
        catch { return false; }
    }

    public void Dispose() => Stop();
}

public sealed class WindowsWasapiMixer : IPlatformAudioMixer
{
    private readonly Dictionary<int, float> _volumes = new();
    public bool SupportsExclusiveBitPerfect => OperatingSystem.IsWindows();
    public bool SetProcessVolume(int processId, float volume0To1) { _volumes[processId] = Math.Clamp(volume0To1, 0f, 1f); return true; }
    public float GetProcessVolume(int processId) => _volumes.GetValueOrDefault(processId, 1.0f);
}
