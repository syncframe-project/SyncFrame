using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

namespace SyncFrame.Core.Native
{
    public static class Win32Native
    {
        [StructLayout(LayoutKind.Sequential)]
        public struct RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
            public int Width { get { return Right - Left; } }
            public int Height { get { return Bottom - Top; } }
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct POINT
        {
            public int X;
            public int Y;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct AccentPolicy
        {
            public int AccentState;
            public int AccentFlags;
            public int GradientColor;
            public int AnimationId;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct WindowCompositionAttributeData
        {
            public int Attribute;
            public IntPtr Data;
            public int SizeOfData;
        }

        public const int SW_HIDE = 0;
        public const int SW_SHOWNORMAL = 1;
        public const int SW_MINIMIZE = 6;
        public const int SW_RESTORE = 9;

        public const uint SWP_NOSIZE = 0x0001;
        public const uint SWP_NOMOVE = 0x0002;
        public const uint SWP_NOACTIVATE = 0x0010;
        public static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
        public static readonly IntPtr HWND_NOTOPMOST = new IntPtr(-2);

        private const byte KEYEVENTF_KEYUP = 0x0002;

        [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);
        [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr hWnd);
        [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr hWnd);
        [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hWnd);
        [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll", SetLastError = true)] public static extern bool MoveWindow(IntPtr hWnd, int X, int Y, int nWidth, int nHeight, bool bRepaint);
        [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hWnd);
        [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);
        [DllImport("user32.dll")] public static extern bool GetCursorPos(out POINT lpPoint);
        [DllImport("user32.dll")] public static extern int GetSystemMetrics(int nIndex);
        [DllImport("user32.dll")] public static extern int SetWindowCompositionAttribute(IntPtr hwnd, ref WindowCompositionAttributeData data);
        [DllImport("dwmapi.dll")] public static extern int DwmSetWindowAttribute(IntPtr hwnd, int dwAttribute, ref int pvAttribute, int cbAttribute);
        [DllImport("gdi32.dll")]  public static extern IntPtr CreateRoundRectRgn(int nLeftRect, int nTopRect, int nRightRect, int nBottomRect, int nWidthEllipse, int nHeightEllipse);
        [DllImport("gdi32.dll")]  public static extern bool DeleteObject(IntPtr hObject);
        [DllImport("user32.dll")] public static extern int SetWindowRgn(IntPtr hWnd, IntPtr hRgn, bool bRedraw);
        [DllImport("user32.dll")] public static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, UIntPtr dwExtraInfo);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindow(string lpClassName, string lpWindowName);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr LoadImage(IntPtr hinst, string lpszName, uint uType, int cxDesired, int cyDesired, uint fuLoad);
        [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll", EntryPoint = "SetClassLong")] private static extern uint SetClassLong32(IntPtr hWnd, int nIndex, int dwNewLong);
        [DllImport("user32.dll", EntryPoint = "SetClassLongPtr")] private static extern IntPtr SetClassLongPtr64(IntPtr hWnd, int nIndex, IntPtr dwNewLong);
        [DllImport("user32.dll")] private static extern bool ChangeWindowMessageFilterEx(IntPtr hWnd, uint msg, uint action, IntPtr pChangeFilterStruct);
        [DllImport("user32.dll", SetLastError = true)] public static extern bool AddClipboardFormatListener(IntPtr hwnd);
        [DllImport("user32.dll", SetLastError = true)] public static extern bool RemoveClipboardFormatListener(IntPtr hwnd);
        public const int WM_CLIPBOARDUPDATE = 0x031D;
        public const int WM_HOTKEY = 0x0312;
        public const uint VK_MEDIA_NEXT_TRACK = 0xB0;
        public const uint VK_MEDIA_PREV_TRACK = 0xB1;
        public const uint VK_MEDIA_PLAY_PAUSE = 0xB3;

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        private static void SetClassLongPtrSafe(IntPtr hWnd, int nIndex, IntPtr newVal)
        {
            if (IntPtr.Size == 8) SetClassLongPtr64(hWnd, nIndex, newVal);
            else SetClassLong32(hWnd, nIndex, newVal.ToInt32());
        }

        /// <summary>
        /// Allows Windows Explorer Drag & Drop messages even across UIPI elevation boundaries.
        /// </summary>
        public static void EnableDragDropFilter(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return;
            try
            {
                ChangeWindowMessageFilterEx(hwnd, 0x0233, 1, IntPtr.Zero); // WM_DROPFILES
                ChangeWindowMessageFilterEx(hwnd, 0x004A, 1, IntPtr.Zero); // WM_COPYDATA
                ChangeWindowMessageFilterEx(hwnd, 0x0049, 1, IntPtr.Zero); // WM_COPYGLOBALDATA
            }
            catch { }
        }
        private static IntPtr _cachedSmallIcon = IntPtr.Zero;
        private static IntPtr _cachedBigIcon = IntPtr.Zero;

        /// <summary>
        /// Harmonizes any external Win32 / scrcpy SDL window with SyncFrame Lumina design:
        /// - Forces Windows 11/10 Dark Titlebar (DWMWA_USE_IMMERSIVE_DARK_MODE = 20)
        /// - Rounded Corners (DWMWA_WINDOW_CORNER_PREFERENCE = 33)
        /// - Deep Lumina Obsidian Caption Bar (#0A1122 via DWMWA_CAPTION_COLOR = 35)
        /// - Crisp White Title Text (DWMWA_TEXT_COLOR = 36)
        /// - Live Chromatic Accent Border (DWMWA_BORDER_COLOR = 34)
        /// </summary>
        public static void ApplyLuminaWindowChrome(IntPtr hwnd, string accentHex)
        {
            if (hwnd == IntPtr.Zero || !IsWindow(hwnd)) return;
            try
            {
                int dark = 1;
                DwmSetWindowAttribute(hwnd, 20, ref dark, sizeof(int));
                int corner = 2;
                DwmSetWindowAttribute(hwnd, 33, ref corner, sizeof(int));

                // Win32 COLORREF is 0x00BBGGRR: Obsidian #0A1122 -> 0x0022110A
                int captionBgr = 0x0022110A;
                DwmSetWindowAttribute(hwnd, 35, ref captionBgr, sizeof(int));
                int textBgr = 0x00FFF8F0;
                DwmSetWindowAttribute(hwnd, 36, ref textBgr, sizeof(int));

                byte r, g, b;
                ColorMath.ParseRgb(string.IsNullOrEmpty(accentHex) ? "#FF38BDF8" : accentHex, out r, out g, out b);
                int borderBgr = (b << 16) | (g << 8) | r;
                DwmSetWindowAttribute(hwnd, 34, ref borderBgr, sizeof(int));
            }
            catch { }
        }

        public static void ApplyWindowIconAndChromeAsync(Func<IntPtr> getHwnd, Func<bool> isAlive, string icoPath, string accentHex)
        {
            if (getHwnd == null) return;
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    for (int attempt = 0; attempt < 30; attempt++)
                    {
                        if (isAlive != null && !isAlive()) return;
                        IntPtr h = getHwnd();
                        if (h != IntPtr.Zero && IsWindow(h))
                        {
                            ApplyWindowIcon(h, icoPath);
                            ApplyLuminaWindowChrome(h, accentHex);
                            // Re-apply once 450ms later in case SDL resets its window icon right after initial paint!
                            System.Threading.Thread.Sleep(450);
                            if (IsWindow(h))
                            {
                                ApplyWindowIcon(h, icoPath);
                                ApplyLuminaWindowChrome(h, accentHex);
                            }
                            return;
                        }
                        System.Threading.Thread.Sleep(120);
                    }
                }
                catch { }
            });
        }

        public static void ApplyWindowIcon(IntPtr hwnd, string icoPath)
        {
            if (hwnd == IntPtr.Zero || !IsWindow(hwnd) || string.IsNullOrEmpty(icoPath) || !File.Exists(icoPath)) return;
            try
            {
                int smSz = Math.Max(24, GetSystemMetrics(49)); // SM_CXSMICON (DPI-aware)
                int bgSz = Math.Max(64, GetSystemMetrics(11)); // SM_CXICON -> pick high-res 128/256 frame!
                if (_cachedSmallIcon == IntPtr.Zero) _cachedSmallIcon = LoadImage(IntPtr.Zero, icoPath, 1, smSz, smSz, 0x0010);
                if (_cachedBigIcon == IntPtr.Zero) _cachedBigIcon = LoadImage(IntPtr.Zero, icoPath, 1, 256, 256, 0x0010);
                if (_cachedBigIcon == IntPtr.Zero) _cachedBigIcon = LoadImage(IntPtr.Zero, icoPath, 1, bgSz, bgSz, 0x0010);
                if (_cachedSmallIcon != IntPtr.Zero)
                {
                    SendMessage(hwnd, 0x0080, IntPtr.Zero, _cachedSmallIcon);
                    SetClassLongPtrSafe(hwnd, -34, _cachedSmallIcon); // GCLP_HICONSM
                }
                if (_cachedBigIcon != IntPtr.Zero)
                {
                    SendMessage(hwnd, 0x0080, new IntPtr(1), _cachedBigIcon);
                    SetClassLongPtrSafe(hwnd, -14, _cachedBigIcon); // GCLP_HICON
                }
                SetWindowPos(hwnd, IntPtr.Zero, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | 0x0004 | 0x0020);
            }
            catch { }
        }

        [DllImport("shell32.dll")]
        private static extern int SHGetKnownFolderPath([MarshalAs(UnmanagedType.LPStruct)] Guid rfid, uint dwFlags, IntPtr hToken, out IntPtr ppszPath);

        private static readonly Guid FOLDERID_Downloads = new Guid("374DE290-123F-4565-9164-39C4925E467B");
        private static readonly Guid FOLDERID_Videos = new Guid("18989B1D-99B5-455B-841C-AB7C74E4DDFC");
        private static readonly Guid FOLDERID_Pictures = new Guid("33E28130-4E1E-4676-835A-98395C3BC3BB");

        public static string GetKnownFolder(Guid id, string fallbackSub)
        {
            IntPtr pPath = IntPtr.Zero;
            try
            {
                if (SHGetKnownFolderPath(id, 0, IntPtr.Zero, out pPath) == 0 && pPath != IntPtr.Zero)
                {
                    string s = Marshal.PtrToStringUni(pPath);
                    if (!string.IsNullOrEmpty(s)) return s;
                }
            }
            catch { }
            finally
            {
                if (pPath != IntPtr.Zero) Marshal.FreeCoTaskMem(pPath);
            }
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), fallbackSub);
        }

        public static string GetDownloadsPath() { return GetKnownFolder(FOLDERID_Downloads, "Downloads"); }
        public static string GetVideosPath() { return GetKnownFolder(FOLDERID_Videos, "Videos"); }
        public static string GetPicturesPath() { return GetKnownFolder(FOLDERID_Pictures, "Pictures"); }

        public static void SetDwmGlass(IntPtr hwnd, bool enableGlass)
        {
            if (hwnd == IntPtr.Zero) return;
            try
            {
                int dark = 1;
                DwmSetWindowAttribute(hwnd, 20, ref dark, sizeof(int));
                int corner = 2;
                DwmSetWindowAttribute(hwnd, 33, ref corner, sizeof(int));

                AccentPolicy accent = new AccentPolicy();
                // AccentState 3 = ACCENT_ENABLE_BLURBEHIND with GradientColor=0:
                // True hardware DWM frosted glass blur where wallpaper & underlying windows visibly shine through!
                accent.AccentState = enableGlass ? 3 : 0;
                accent.AccentFlags = 0;
                accent.GradientColor = 0;
                accent.AnimationId = 0;

                int size = Marshal.SizeOf(accent);
                IntPtr ptr = Marshal.AllocHGlobal(size);
                try
                {
                    Marshal.StructureToPtr(accent, ptr, false);
                    WindowCompositionAttributeData data = new WindowCompositionAttributeData();
                    data.Attribute = 19;
                    data.SizeOfData = size;
                    data.Data = ptr;
                    SetWindowCompositionAttribute(hwnd, ref data);
                }
                finally
                {
                    Marshal.FreeHGlobal(ptr);
                }

                if (!enableGlass) SetWindowRgn(hwnd, IntPtr.Zero, true);
            }
            catch { }
        }

        public static void SetDwmGlassStyle(IntPtr hwnd, bool enableGlass, string style, double opacity = 0.50, string tintHex = "#080B12", int blurRadius = 18)
        {
            if (hwnd == IntPtr.Zero) return;
            if (!enableGlass) { SetDwmGlass(hwnd, false); return; }

            string mode = string.IsNullOrWhiteSpace(style) ? "Acrylic" : style.Trim();
            if (string.Equals(mode, "Blur", StringComparison.OrdinalIgnoreCase))
            {
                SetDwmGlass(hwnd, blurRadius > 0);
                return;
            }

            try
            {
                int dark = 1;
                DwmSetWindowAttribute(hwnd, 20, ref dark, sizeof(int));
                int corner = 2;
                DwmSetWindowAttribute(hwnd, 33, ref corner, sizeof(int));

                if (string.Equals(mode, "Mica", StringComparison.OrdinalIgnoreCase))
                {
                    byte ar, ag, ab;
                    ColorMath.ParseRgb(ColorMath.GetWindowsAccentHex(), out ar, out ag, out ab);
                    byte mr = (byte)((18 * 82 + ar * 18) / 100);
                    byte mg = (byte)((22 * 82 + ag * 18) / 100);
                    byte mb = (byte)((32 * 82 + ab * 18) / 100);
                    double clMica = Math.Max(0.15, Math.Min(1.0, opacity));
                    int mAlpha = Math.Max(148, Math.Min(232, (int)Math.Round(148 + clMica * 82)));
                    int mAbgr = (mAlpha << 24) | (mb << 16) | (mg << 8) | mr;
                    AccentPolicy micaAcc = new AccentPolicy { AccentState = blurRadius > 0 ? 4 : 2, AccentFlags = 2, GradientColor = mAbgr, AnimationId = 0 };
                    int mSz = Marshal.SizeOf(micaAcc);
                    IntPtr mPtr = Marshal.AllocHGlobal(mSz);
                    try
                    {
                        Marshal.StructureToPtr(micaAcc, mPtr, false);
                        WindowCompositionAttributeData mData = new WindowCompositionAttributeData { Attribute = 19, SizeOfData = mSz, Data = mPtr };
                        SetWindowCompositionAttribute(hwnd, ref mData);
                    }
                    finally { Marshal.FreeHGlobal(mPtr); }
                    return;
                }

                if (IsWindows11OrGreater())
                {
                    int autoBd = 0;
                    DwmSetWindowAttribute(hwnd, 38, ref autoBd, sizeof(int));
                }

                byte r, g, b;
                ColorMath.ParseRgb(string.IsNullOrWhiteSpace(tintHex) ? "#080B12" : tintHex, out r, out g, out b);
                double clOp = Math.Max(0.15, Math.Min(1.0, opacity));
                int blurBoost = Math.Max(0, Math.Min(36, blurRadius));
                bool isCrystal = string.Equals(mode, "Crystal", StringComparison.OrdinalIgnoreCase);

                AccentPolicy accent = new AccentPolicy();
                if (isCrystal)
                {
                    // Crystal Glass: crisp optical transparency (AccentState 3 light glass blur when ON, AccentState 2 clear tint when OFF)
                    // Distinct from heavy matte Acrylic!
                    int cAlpha = Math.Max(26, Math.Min(115, (int)Math.Round(24 + clOp * 76)));
                    accent.AccentState = (blurBoost > 0) ? 3 : 2;
                    accent.AccentFlags = (blurBoost > 0) ? 0 : 2;
                    accent.GradientColor = (blurBoost > 0) ? 0 : ((cAlpha << 24) | (b << 16) | (g << 8) | r);
                    accent.AnimationId = 0;
                }
                else
                {
                    // Acrylic: rich frosted matte blur (AccentState 4)
                    int alphaVal = Math.Max(78, Math.Min(232, (int)Math.Round(72 + clOp * 145 + blurBoost * 0.40)));
                    accent.AccentState = (blurBoost > 0) ? 4 : 2;
                    accent.AccentFlags = 2;
                    accent.GradientColor = (alphaVal << 24) | (b << 16) | (g << 8) | r;
                    accent.AnimationId = 0;
                }

                int size = Marshal.SizeOf(accent);
                IntPtr ptr = Marshal.AllocHGlobal(size);
                try
                {
                    Marshal.StructureToPtr(accent, ptr, false);
                    WindowCompositionAttributeData data = new WindowCompositionAttributeData();
                    data.Attribute = 19;
                    data.SizeOfData = size;
                    data.Data = ptr;
                    SetWindowCompositionAttribute(hwnd, ref data);
                }
                finally { Marshal.FreeHGlobal(ptr); }
            }
            catch
            {
                SetDwmGlass(hwnd, true);
            }
        }

        public static void SetDwmGlassDynamic(IntPtr hwnd, bool enableGlass, bool dragLightweight, int blurRadius = 24)
        {
            if (hwnd == IntPtr.Zero) return;
            if (!enableGlass) { SetDwmGlass(hwnd, false); return; }
            if (!dragLightweight && blurRadius > 0) { SetDwmGlass(hwnd, true); return; }
            try
            {
                AccentPolicy accent = new AccentPolicy();
                accent.AccentState = 2;
                accent.AccentFlags = 2;
                accent.GradientColor = dragLightweight ? unchecked((int)0x980A0C12) : unchecked((int)0x400A0C12);
                accent.AnimationId = 0;

                int size = Marshal.SizeOf(accent);
                IntPtr ptr = Marshal.AllocHGlobal(size);
                try
                {
                    Marshal.StructureToPtr(accent, ptr, false);
                    WindowCompositionAttributeData data = new WindowCompositionAttributeData();
                    data.Attribute = 19;
                    data.SizeOfData = size;
                    data.Data = ptr;
                    SetWindowCompositionAttribute(hwnd, ref data);
                }
                finally { Marshal.FreeHGlobal(ptr); }
            }
            catch { }
        }

        public static void SetClickThroughOverlay(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return;
            try
            {
                int exStyle = GetWindowLong(hwnd, -20);
                SetWindowLong(hwnd, -20, exStyle | 0x20 | 0x80000 | 0x80 | 0x08000000);
            }
            catch { }
        }

        [DllImport("user32.dll", SetLastError = true)]
        private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool LockWorkStation();

        private static bool? _isWin11Cached = null;
        public static bool IsWindows11OrGreater()
        {
            if (_isWin11Cached.HasValue) return _isWin11Cached.Value;
            try
            {
                using (Microsoft.Win32.RegistryKey k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion"))
                {
                    if (k != null)
                    {
                        string buildStr = Convert.ToString(k.GetValue("CurrentBuildNumber")) ?? "";
                        int build;
                        if (int.TryParse(buildStr, out build) && build >= 22000)
                        {
                            _isWin11Cached = true;
                            return true;
                        }
                    }
                }
            }
            catch { }
            _isWin11Cached = false;
            return false;
        }

        public static bool LockWindowsPc()
        {
            try { return LockWorkStation(); } catch { return false; }
        }

        public static void ClipRoundedGlass(IntPtr hwnd, int widthPx, int heightPx, int radiusPx)
        {
            if (hwnd == IntPtr.Zero || widthPx < 12 || heightPx < 12) return;
            // On Windows 11 (Build >= 22000), DWMWA_WINDOW_CORNER_PREFERENCE=2 already clips corners on GPU;
            // skipping legacy GDI SetWindowRgn keeps DWM frosted glass 100% hardware-accelerated & butter-smooth during DragMove!
            if (IsWindows11OrGreater()) return;
            try
            {
                int diam = Math.Max(4, radiusPx * 2);
                IntPtr rgn = CreateRoundRectRgn(0, 0, widthPx + 1, heightPx + 1, diam, diam);
                if (rgn != IntPtr.Zero)
                {
                    if (SetWindowRgn(hwnd, rgn, true) == 0)
                    {
                        DeleteObject(rgn);
                    }
                }
            }
            catch { }
        }

        public static void SetTopmost(IntPtr hwnd, bool topmost)
        {
            if (hwnd == IntPtr.Zero || !IsWindow(hwnd)) return;
            SetWindowPos(hwnd, topmost ? HWND_TOPMOST : HWND_NOTOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
        }

        public static void SendAltShiftKey(IntPtr targetHwnd, byte vk)
        {
            try
            {
                if (targetHwnd != IntPtr.Zero && IsWindow(targetHwnd)) SetForegroundWindow(targetHwnd);
                Thread.Sleep(35);
                keybd_event(0x12, 0, 0, UIntPtr.Zero); // ALT down
                keybd_event(0x10, 0, 0, UIntPtr.Zero); // SHIFT down
                keybd_event(vk, 0, 0, UIntPtr.Zero);
                Thread.Sleep(25);
                keybd_event(vk, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
                keybd_event(0x10, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
                keybd_event(0x12, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
            }
            catch { }
        }

        public static void SendAltKey(IntPtr targetHwnd, byte vk)
        {
            try
            {
                if (targetHwnd != IntPtr.Zero && IsWindow(targetHwnd)) SetForegroundWindow(targetHwnd);
                Thread.Sleep(35);
                keybd_event(0x12, 0, 0, UIntPtr.Zero); // ALT down
                keybd_event(vk, 0, 0, UIntPtr.Zero);
                Thread.Sleep(25);
                keybd_event(vk, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
                keybd_event(0x12, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
            }
            catch { }
        }

        public static void SendWinCtrlV()
        {
            try
            {
                keybd_event(0x5B, 0, 0, UIntPtr.Zero); // LWIN
                keybd_event(0x11, 0, 0, UIntPtr.Zero); // CTRL
                keybd_event(0x56, 0, 0, UIntPtr.Zero); // V
                Thread.Sleep(30);
                keybd_event(0x56, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
                keybd_event(0x11, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
                keybd_event(0x5B, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
            }
            catch { }
        }


        [DllImport("user32.dll")] public static extern bool GetClientRect(IntPtr hWnd, out RECT lpRect);
        [DllImport("user32.dll")] public static extern bool ClientToScreen(IntPtr hWnd, ref POINT lpPoint);
        [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr hWnd, IntPtr hdcBlt, uint nFlags);

        public static byte[] CaptureWindowPngBytes(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero || !IsWindow(hwnd)) return null;
            try
            {
                RECT cr;
                if (!GetClientRect(hwnd, out cr) || cr.Width < 16 || cr.Height < 16) return null;
                POINT pt = new POINT { X = 0, Y = 0 };
                ClientToScreen(hwnd, ref pt);

                using (System.Drawing.Bitmap bmp = new System.Drawing.Bitmap(cr.Width, cr.Height, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
                {
                    using (System.Drawing.Graphics g = System.Drawing.Graphics.FromImage(bmp))
                    {
                        // CopyFromScreen captures GPU/SDL/OpenGL surfaces cleanly when visible
                        g.CopyFromScreen(pt.X, pt.Y, 0, 0, new System.Drawing.Size(cr.Width, cr.Height), System.Drawing.CopyPixelOperation.SourceCopy);
                    }
                    using (MemoryStream ms = new MemoryStream())
                    {
                        bmp.Save(ms, System.Drawing.Imaging.ImageFormat.Png);
                        return ms.ToArray();
                    }
                }
            }
            catch { return null; }
        }

        public static void SendCtrlV(IntPtr targetHwnd)
        {
            try
            {
                if (targetHwnd != IntPtr.Zero && IsWindow(targetHwnd)) SetForegroundWindow(targetHwnd);
                Thread.Sleep(40);
                keybd_event(0x11, 0, 0, UIntPtr.Zero); // CTRL
                keybd_event(0x56, 0, 0, UIntPtr.Zero); // V
                Thread.Sleep(25);
                keybd_event(0x56, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
                keybd_event(0x11, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
            }
            catch { }
        }

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        [DllImport("user32.dll")]
        private static extern IntPtr GetKeyboardLayout(uint idThread);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        private struct MEMORYSTATUSEX
        {
            public uint dwLength;
            public uint dwMemoryLoad;
            public ulong ullTotalPhys;
            public ulong ullAvailPhys;
            public ulong ullTotalPageFile;
            public ulong ullAvailPageFile;
            public ulong ullTotalVirtual;
            public ulong ullAvailVirtual;
            public ulong ullAvailExtendedVirtual;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX lpBuffer);

        public static int GetForegroundKeyboardLangId(out uint pid)
        {
            pid = 0;
            try
            {
                IntPtr fg = GetForegroundWindow();
                if (fg == IntPtr.Zero) return 0;
                uint tid = GetWindowThreadProcessId(fg, out pid);
                if (tid == 0) return 0;
                IntPtr hkl = GetKeyboardLayout(tid);
                return (int)(hkl.ToInt64() & 0xFFFFL);
            }
            catch { return 0; }
        }

        public static bool GetSystemMemoryStats(out int loadPct, out double usedGb, out double totalGb)
        {
            loadPct = 0; usedGb = 0; totalGb = 0;
            try
            {
                MEMORYSTATUSEX ms = new MEMORYSTATUSEX();
                ms.dwLength = (uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX));
                if (GlobalMemoryStatusEx(ref ms) && ms.ullTotalPhys > 0)
                {
                    loadPct = (int)ms.dwMemoryLoad;
                    totalGb = ms.ullTotalPhys / (1024.0 * 1024.0 * 1024.0);
                    usedGb = (ms.ullTotalPhys - ms.ullAvailPhys) / (1024.0 * 1024.0 * 1024.0);
                    return true;
                }
            }
            catch { }
            return false;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct JOBOBJECT_BASIC_LIMIT_INFORMATION
        {
            public long PerProcessUserTimeLimit;
            public long PerJobUserTimeLimit;
            public uint LimitFlags;
            public UIntPtr MinimumWorkingSetSize;
            public UIntPtr MaximumWorkingSetSize;
            public uint ActiveProcessLimit;
            public UIntPtr Affinity;
            public uint PriorityClass;
            public uint SchedulingClass;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct IO_COUNTERS
        {
            public ulong ReadOperationCount;
            public ulong WriteOperationCount;
            public ulong OtherOperationCount;
            public ulong ReadTransferCount;
            public ulong WriteTransferCount;
            public ulong OtherTransferCount;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct JOBOBJECT_EXTENDED_LIMIT_INFORMATION
        {
            public JOBOBJECT_BASIC_LIMIT_INFORMATION BasicLimitInformation;
            public IO_COUNTERS IoInfo;
            public UIntPtr ProcessMemoryLimit;
            public UIntPtr JobMemoryLimit;
            public UIntPtr PeakProcessMemoryUsed;
            public UIntPtr PeakJobMemoryUsed;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr CreateJobObject(IntPtr lpJobAttributes, string lpName);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetInformationJobObject(IntPtr hJob, int infoType, IntPtr lpJobObjectInfo, uint cbJobObjectInfoLength);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool AssignProcessToJobObject(IntPtr hJob, IntPtr hProcess);

        private static readonly object _jobLock = new object();
        private static IntPtr _appJobHandle = IntPtr.Zero;
        private const uint JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE = 0x2000;
        private const int JobObjectExtendedLimitInformation = 9;

        /// <summary>
        /// Assigns a spawned child process (e.g. scrcpy.exe) to SyncFrame's Windows Job Object so the OS
        /// automatically kills all child processes if SyncFrame exits or is force-terminated (zero orphan leaks!).
        /// </summary>
        public static bool AssignProcessToAppJob(System.Diagnostics.Process proc)
        {
            if (proc == null) return false;
            try
            {
                if (proc.HasExited) return false;
                lock (_jobLock)
                {
                    if (_appJobHandle == IntPtr.Zero)
                    {
                        IntPtr h = CreateJobObject(IntPtr.Zero, null);
                        if (h != IntPtr.Zero)
                        {
                            JOBOBJECT_EXTENDED_LIMIT_INFORMATION info = new JOBOBJECT_EXTENDED_LIMIT_INFORMATION();
                            info.BasicLimitInformation.LimitFlags = JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE;
                            int sz = Marshal.SizeOf(typeof(JOBOBJECT_EXTENDED_LIMIT_INFORMATION));
                            IntPtr ptr = Marshal.AllocHGlobal(sz);
                            try
                            {
                                Marshal.StructureToPtr(info, ptr, false);
                                if (SetInformationJobObject(h, JobObjectExtendedLimitInformation, ptr, (uint)sz))
                                    _appJobHandle = h;
                            }
                            finally { Marshal.FreeHGlobal(ptr); }
                        }
                    }
                    if (_appJobHandle != IntPtr.Zero)
                    {
                        return AssignProcessToJobObject(_appJobHandle, proc.Handle);
                    }
                }
            }
            catch { }
            return false;
        }

    }

    public sealed class SingleInstanceGuard : IDisposable
    {
        private Mutex _mutex;
        public bool IsFirstInstance { get; private set; }

        public SingleInstanceGuard(string mutexName)
        {
            bool created = false;
            try
            {
                _mutex = new Mutex(true, mutexName, out created);
                IsFirstInstance = created;
            }
            catch
            {
                IsFirstInstance = true;
            }
        }

        public static void FocusExistingWindow(string windowTitle)
        {
            try
            {
                IntPtr h = Win32Native.FindWindow(null, windowTitle);
                if (h != IntPtr.Zero)
                {
                    if (Win32Native.IsIconic(h)) Win32Native.ShowWindow(h, Win32Native.SW_RESTORE);
                    Win32Native.SetForegroundWindow(h);
                }
            }
            catch { }
        }

        public void Dispose()
        {
            if (_mutex != null)
            {
                try
                {
                    if (IsFirstInstance) _mutex.ReleaseMutex();
                }
                catch { }
                try { _mutex.Dispose(); } catch { }
                _mutex = null;
            }
        }

    }
}
