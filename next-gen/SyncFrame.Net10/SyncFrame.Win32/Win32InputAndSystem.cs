using System.Runtime.InteropServices;

namespace SyncFrame.Win32;

/// <summary>
/// Permanent .NET 10 Native Win32 Input &amp; System Interop:
/// - Relative &amp; 5-Point Absolute Mouse Positioning (`MOUSEEVENTF_ABSOLUTE | MOUSEEVENTF_VIRTUALDESK`)
/// - Layout-independent Persian/English Unicode Keyboard Injection (`KEYEVENTF_UNICODE`)
/// - Instant Remote PC Lock (`LockWorkStation`), System RAM Telemetry &amp; Windows Privacy Clipboard Detection.
/// </summary>
public static class Win32InputAndSystem
{
    private const uint InputMouse = 0;
    private const uint InputKeyboard = 1;
    private const uint MouseEventMove = 0x0001;
    private const uint MouseEventLeftDown = 0x0002;
    private const uint MouseEventLeftUp = 0x0004;
    private const uint MouseEventRightDown = 0x0008;
    private const uint MouseEventRightUp = 0x0010;
    private const uint MouseEventWheel = 0x0800;
    private const uint MouseEventVirtualDesk = 0x4000;
    private const uint MouseEventAbsolute = 0x8000;
    private const uint KeyEventKeyUp = 0x0002;
    private const uint KeyEventUnicode = 0x0004;

    [StructLayout(LayoutKind.Sequential)]
    private struct Input
    {
        public uint Type;
        public InputUnion U;
    }

    [StructLayout(LayoutKind.Explicit)]
    private struct InputUnion
    {
        [FieldOffset(0)] public MouseInput Mi;
        [FieldOffset(0)] public KeybdInput Ki;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MouseInput
    {
        public int Dx, Dy;
        public uint MouseData, DwFlags, Time;
        public IntPtr DwExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct KeybdInput
    {
        public ushort WVk, WScan;
        public uint DwFlags, Time;
        public IntPtr DwExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
    private struct MemoryStatusEx
    {
        public uint DwLength, DwMemoryLoad;
        public ulong UllTotalPhys, UllAvailPhys, UllTotalPageFile, UllAvailPageFile, UllTotalVirtual, UllAvailVirtual, UllAvailExtendedVirtual;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint nInputs, Input[] pInputs, int cbSize);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool LockWorkStation();

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern uint RegisterClipboardFormat(string lpszFormat);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsClipboardFormatAvailable(uint format);

    [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GlobalMemoryStatusEx(ref MemoryStatusEx lpBuffer);

    private static readonly uint CfExcludeMonitor = RegisterClipboardFormat("ExcludeClipboardContentFromMonitorProcessing");

    public static void MoveMouseRelative(double dx, double dy, double sensitivity = 1.0)
    {
        double s = Math.Clamp(sensitivity, 0.3, 3.0);
        int ix = (int)Math.Round(dx * s);
        int iy = (int)Math.Round(dy * s);
        if (ix == 0 && iy == 0) return;

        Input[] inp = [new Input { Type = InputMouse, U = new InputUnion { Mi = new MouseInput { Dx = ix, Dy = iy, DwFlags = MouseEventMove } } }];
        try { SendInput(1, inp, Marshal.SizeOf<Input>()); } catch { }
    }

    public static void MoveMouseAbsoluteNormalized(double normX, double normY)
    {
        int absX = (int)Math.Round(Math.Clamp(normX, 0.0, 1.0) * 65535.0);
        int absY = (int)Math.Round(Math.Clamp(normY, 0.0, 1.0) * 65535.0);
        Input[] inp =
        [
            new Input
            {
                Type = InputMouse,
                U = new InputUnion
                {
                    Mi = new MouseInput
                    {
                        Dx = absX,
                        Dy = absY,
                        DwFlags = MouseEventMove | MouseEventAbsolute | MouseEventVirtualDesk
                    }
                }
            }
        ];
        try { SendInput(1, inp, Marshal.SizeOf<Input>()); } catch { }
    }

    public static void ClickMouse(bool rightButton)
    {
        uint down = rightButton ? MouseEventRightDown : MouseEventLeftDown;
        uint up = rightButton ? MouseEventRightUp : MouseEventLeftUp;
        Input[] inp =
        [
            new Input { Type = InputMouse, U = new InputUnion { Mi = new MouseInput { DwFlags = down } } },
            new Input { Type = InputMouse, U = new InputUnion { Mi = new MouseInput { DwFlags = up } } }
        ];
        try { SendInput(2, inp, Marshal.SizeOf<Input>()); } catch { }
    }

    public static void ScrollMouse(int deltaY)
    {
        if (deltaY == 0) return;
        Input[] inp = [new Input { Type = InputMouse, U = new InputUnion { Mi = new MouseInput { DwFlags = MouseEventWheel, MouseData = unchecked((uint)deltaY) } } }];
        try { SendInput(1, inp, Marshal.SizeOf<Input>()); } catch { }
    }

    public static void InjectUnicodeText(string text)
    {
        if (string.IsNullOrEmpty(text)) return;
        int len = Math.Min(text.Length, 1024);
        var list = new List<Input>(len * 2);
        for (int i = 0; i < len; i++)
        {
            char ch = text[i];
            if (ch == '\r') continue;
            list.Add(new Input { Type = InputKeyboard, U = new InputUnion { Ki = new KeybdInput { WScan = ch, DwFlags = KeyEventUnicode } } });
            list.Add(new Input { Type = InputKeyboard, U = new InputUnion { Ki = new KeybdInput { WScan = ch, DwFlags = KeyEventUnicode | KeyEventKeyUp } } });
        }
        if (list.Count > 0)
        {
            try { SendInput((uint)list.Count, [.. list], Marshal.SizeOf<Input>()); } catch { }
        }
    }

    public static bool LockPc()
    {
        try { return LockWorkStation(); } catch { return false; }
    }

    public static bool IsClipboardMarkedPrivate()
    {
        try { return CfExcludeMonitor != 0 && IsClipboardFormatAvailable(CfExcludeMonitor); }
        catch { return false; }
    }

    public static (bool Ok, int RamPct, double UsedGb, double TotalGb) GetMemoryStats()
    {
        try
        {
            var ms = new MemoryStatusEx { DwLength = (uint)Marshal.SizeOf<MemoryStatusEx>() };
            if (GlobalMemoryStatusEx(ref ms) && ms.UllTotalPhys > 0)
            {
                double totalGb = ms.UllTotalPhys / (1024.0 * 1024.0 * 1024.0);
                double usedGb = (ms.UllTotalPhys - ms.UllAvailPhys) / (1024.0 * 1024.0 * 1024.0);
                return (true, (int)ms.DwMemoryLoad, usedGb, totalGb);
            }
        }
        catch { }
        return (false, 0, 0, 0);
    }
}
