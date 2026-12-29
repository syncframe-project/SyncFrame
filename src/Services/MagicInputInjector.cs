using System;
using System.Runtime.InteropServices;

namespace SyncFrame.Services
{
    public static class MagicInputInjector
    {
        private const uint INPUT_MOUSE = 0;
        private const uint INPUT_KEYBOARD = 1;

        private const uint MOUSEEVENTF_MOVE = 0x0001;
        private const uint MOUSEEVENTF_LEFTDOWN = 0x0002;
        private const uint MOUSEEVENTF_LEFTUP = 0x0004;
        private const uint MOUSEEVENTF_RIGHTDOWN = 0x0008;
        private const uint MOUSEEVENTF_RIGHTUP = 0x0010;
        private const uint MOUSEEVENTF_MIDDLEDOWN = 0x0020;
        private const uint MOUSEEVENTF_MIDDLEUP = 0x0040;
        private const uint MOUSEEVENTF_WHEEL = 0x0800;
        private const uint MOUSEEVENTF_HWHEEL = 0x1000;
        private const uint MOUSEEVENTF_VIRTUALDESK = 0x4000;
        private const uint MOUSEEVENTF_ABSOLUTE = 0x8000;

        private const uint KEYEVENTF_KEYUP = 0x0002;
        private const uint KEYEVENTF_UNICODE = 0x0004;

        [StructLayout(LayoutKind.Sequential)]
        private struct INPUT
        {
            public uint type;
            public INPUTUNION U;
        }

        [StructLayout(LayoutKind.Explicit)]
        private struct INPUTUNION
        {
            [FieldOffset(0)] public MOUSEINPUT mi;
            [FieldOffset(0)] public KEYBDINPUT ki;
            [FieldOffset(0)] public HARDWAREINPUT hi;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MOUSEINPUT
        {
            public int dx;
            public int dy;
            public uint mouseData;
            public uint dwFlags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct KEYBDINPUT
        {
            public ushort wVk;
            public ushort wScan;
            public uint dwFlags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct HARDWAREINPUT
        {
            public uint uMsg;
            public ushort wParamL;
            public ushort wParamH;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct POINT
        {
            public int X;
            public int Y;
        }

        [DllImport("user32.dll", SetLastError = true)]
        private static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool GetCursorPos(out POINT lpPoint);

        public static void MoveRelative(double dx, double dy, double sensitivity = 1.0)
        {
            double s = Math.Max(0.3, Math.Min(3.0, sensitivity));
            int ix = (int)Math.Round(dx * s);
            int iy = (int)Math.Round(dy * s);
            if (ix == 0 && iy == 0) return;

            INPUT[] inp = new INPUT[1];
            inp[0].type = INPUT_MOUSE;
            inp[0].U.mi.dx = ix;
            inp[0].U.mi.dy = iy;
            inp[0].U.mi.dwFlags = MOUSEEVENTF_MOVE;
            try { SendInput(1, inp, Marshal.SizeOf(typeof(INPUT))); } catch { }
        }

        public static void MoveAbsoluteNormalized(double normX, double normY)
        {
            double cx = Math.Max(0.0, Math.Min(1.0, normX));
            double cy = Math.Max(0.0, Math.Min(1.0, normY));
            INPUT[] inp = new INPUT[1];
            inp[0].type = INPUT_MOUSE;
            inp[0].U.mi.dx = (int)Math.Round(cx * 65535.0);
            inp[0].U.mi.dy = (int)Math.Round(cy * 65535.0);
            inp[0].U.mi.dwFlags = MOUSEEVENTF_MOVE | MOUSEEVENTF_ABSOLUTE | MOUSEEVENTF_VIRTUALDESK;
            try { SendInput(1, inp, Marshal.SizeOf(typeof(INPUT))); } catch { }
        }

        public static void MouseButton(string button, string action)
        {
            string b = (button ?? "left").Trim().ToLowerInvariant();
            string a = (action ?? "click").Trim().ToLowerInvariant();
            uint downFlag = MOUSEEVENTF_LEFTDOWN;
            uint upFlag = MOUSEEVENTF_LEFTUP;
            if (b == "right") { downFlag = MOUSEEVENTF_RIGHTDOWN; upFlag = MOUSEEVENTF_RIGHTUP; }
            else if (b == "middle") { downFlag = MOUSEEVENTF_MIDDLEDOWN; upFlag = MOUSEEVENTF_MIDDLEUP; }

            if (a == "down") { SendMouseFlags(downFlag, 0); }
            else if (a == "up") { SendMouseFlags(upFlag, 0); }
            else if (a == "double") { SendMouseFlags(downFlag, 0); SendMouseFlags(upFlag, 0); SendMouseFlags(downFlag, 0); SendMouseFlags(upFlag, 0); }
            else { SendMouseFlags(downFlag, 0); SendMouseFlags(upFlag, 0); }
        }

        public static void MouseScroll(int deltaY, int deltaX = 0)
        {
            if (deltaY != 0) SendMouseFlags(MOUSEEVENTF_WHEEL, unchecked((uint)deltaY));
            if (deltaX != 0) SendMouseFlags(MOUSEEVENTF_HWHEEL, unchecked((uint)deltaX));
        }

        private static void SendMouseFlags(uint flags, uint mouseData)
        {
            INPUT[] inp = new INPUT[1];
            inp[0].type = INPUT_MOUSE;
            inp[0].U.mi.dwFlags = flags;
            inp[0].U.mi.mouseData = mouseData;
            try { SendInput(1, inp, Marshal.SizeOf(typeof(INPUT))); } catch { }
        }

        public static bool SendShortcut(string shortcutName)
        {
            if (string.IsNullOrWhiteSpace(shortcutName)) return false;
            string k = shortcutName.Trim().ToLowerInvariant();
            switch (k)
            {
                case "slide_next": case "right": SendVk(0x27); return true;
                case "slide_prev": case "left":  SendVk(0x25); return true;
                case "up":        SendVk(0x26); return true;
                case "down":      SendVk(0x28); return true;
                case "page_down": SendVk(0x22); return true;
                case "page_up":   SendVk(0x21); return true;
                case "enter":     SendVk(0x0D); return true;
                case "backspace": SendVk(0x08); return true;
                case "tab":       SendVk(0x09); return true;
                case "esc":       SendVk(0x1B); return true;
                case "space":     SendVk(0x20); return true;
                case "f5":        SendVk(0x74); return true;
                case "blackout":  SendVk(0x42); return true;
                case "copy":      SendCombo(0x11, 0x43); return true;
                case "paste":     SendCombo(0x11, 0x56); return true;
                case "undo":      SendCombo(0x11, 0x5A); return true;
                case "select_all":SendCombo(0x11, 0x41); return true;
                case "alt_tab":   SendCombo(0x12, 0x09); return true;
                case "win_d":     SendCombo(0x5B, 0x44); return true;
                default:          return false;
            }
        }

        public static void InjectUnicodeText(string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            int len = Math.Min(text.Length, 1024);
            INPUT[] inputs = new INPUT[len * 2];
            int idx = 0;
            for (int i = 0; i < len; i++)
            {
                char ch = text[i];
                if (ch == '\r') continue;
                if (ch == '\n')
                {
                    inputs[idx].type = INPUT_KEYBOARD; inputs[idx].U.ki.wVk = 0x0D; idx++;
                    inputs[idx].type = INPUT_KEYBOARD; inputs[idx].U.ki.wVk = 0x0D; inputs[idx].U.ki.dwFlags = KEYEVENTF_KEYUP; idx++;
                    continue;
                }
                inputs[idx].type = INPUT_KEYBOARD; inputs[idx].U.ki.wScan = ch; inputs[idx].U.ki.dwFlags = KEYEVENTF_UNICODE; idx++;
                inputs[idx].type = INPUT_KEYBOARD; inputs[idx].U.ki.wScan = ch; inputs[idx].U.ki.dwFlags = KEYEVENTF_UNICODE | KEYEVENTF_KEYUP; idx++;
            }
            if (idx > 0)
            {
                try { SendInput((uint)idx, inputs, Marshal.SizeOf(typeof(INPUT))); } catch { }
            }
        }

        private static void SendVk(ushort vk)
        {
            INPUT[] inp = new INPUT[2];
            inp[0].type = INPUT_KEYBOARD; inp[0].U.ki.wVk = vk;
            inp[1].type = INPUT_KEYBOARD; inp[1].U.ki.wVk = vk; inp[1].U.ki.dwFlags = KEYEVENTF_KEYUP;
            try { SendInput(2, inp, Marshal.SizeOf(typeof(INPUT))); } catch { }
        }

        private static void SendCombo(ushort modVk, ushort keyVk)
        {
            INPUT[] inp = new INPUT[4];
            inp[0].type = INPUT_KEYBOARD; inp[0].U.ki.wVk = modVk;
            inp[1].type = INPUT_KEYBOARD; inp[1].U.ki.wVk = keyVk;
            inp[2].type = INPUT_KEYBOARD; inp[2].U.ki.wVk = keyVk; inp[2].U.ki.dwFlags = KEYEVENTF_KEYUP;
            inp[3].type = INPUT_KEYBOARD; inp[3].U.ki.wVk = modVk; inp[3].U.ki.dwFlags = KEYEVENTF_KEYUP;
            try { SendInput(4, inp, Marshal.SizeOf(typeof(INPUT))); } catch { }
        }
    }
}
