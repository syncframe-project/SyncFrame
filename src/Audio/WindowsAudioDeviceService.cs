using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace SyncFrame.Audio
{
    public static class WindowsAudioDeviceService
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct WAVEOUTCAPS
        {
            public ushort wMid;
            public ushort wPid;
            public uint vDriverVersion;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
            public string szPname;
            public uint dwFormats;
            public ushort wChannels;
            public ushort wReserved1;
            public uint dwSupport;
        }

        [DllImport("winmm.dll")]
        private static extern uint waveOutGetNumDevs();

        [DllImport("winmm.dll", CharSet = CharSet.Unicode)]
        private static extern uint waveOutGetDevCaps(IntPtr uDeviceID, ref WAVEOUTCAPS pwoc, uint cbwoc);

        // =========================================================================
        // WASAPI Core Audio COM Interop: Per-Process Audio Session Volume (scrcpy)
        // =========================================================================
        [ComImport]
        [Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
        private class MMDeviceEnumeratorComObject { }

        [Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDeviceEnumerator
        {
            int NotImpl1();
            [PreserveSig] int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice ppDevice);
        }

        [Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDevice
        {
            [PreserveSig] int Activate(ref Guid iid, int dwClsCtx, IntPtr pActivationParams, [MarshalAs(UnmanagedType.IUnknown)] out object ppInterface);
        }

        [Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioSessionManager2
        {
            int NotImpl1();
            int NotImpl2();
            [PreserveSig] int GetSessionEnumerator(out IAudioSessionEnumerator SessionEnum);
        }

        [Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioSessionEnumerator
        {
            [PreserveSig] int GetCount(out int SessionCount);
            [PreserveSig] int GetSession(int SessionCount, out IAudioSessionControl2 Session);
        }

        [Guid("bfb7ff88-7239-4fc9-8fa2-07c950be9c6d"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioSessionControl2
        {
            // IAudioSessionControl (9 methods before IAudioSessionControl2)
            [PreserveSig] int GetState(out int pRetVal);
            [PreserveSig] int GetDisplayName([MarshalAs(UnmanagedType.LPWStr)] out string pRetVal);
            [PreserveSig] int SetDisplayName([MarshalAs(UnmanagedType.LPWStr)] string Value, ref Guid EventContext);
            [PreserveSig] int GetIconPath([MarshalAs(UnmanagedType.LPWStr)] out string pRetVal);
            [PreserveSig] int SetIconPath([MarshalAs(UnmanagedType.LPWStr)] string Value, ref Guid EventContext);
            [PreserveSig] int GetGroupingParam(out Guid pRetVal);
            [PreserveSig] int SetGroupingParam(ref Guid Override, ref Guid EventContext);
            [PreserveSig] int RegisterAudioSessionNotification(IntPtr NewNotifications);
            [PreserveSig] int UnregisterAudioSessionNotification(IntPtr NewNotifications);
            // IAudioSessionControl2
            [PreserveSig] int GetSessionIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string pRetVal);
            [PreserveSig] int GetSessionInstanceIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string pRetVal);
            [PreserveSig] int GetProcessId(out uint pRetVal);
            [PreserveSig] int IsSystemSoundsSession();
            [PreserveSig] int SetDuckingPreference(bool optOut);
        }

        [Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface ISimpleAudioVolume
        {
            [PreserveSig] int SetMasterVolume(float fLevel, ref Guid EventContext);
            [PreserveSig] int GetMasterVolume(out float pfLevel);
            [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool bMute, ref Guid EventContext);
            [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool pbMute);
        }

        private static readonly Guid IID_IAudioSessionManager2 = new Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F");

        /// <summary>
        /// Sets the Windows Core Audio session volume (0.0 .. 1.0) for a specific process ID (e.g., scrcpy.exe).
        /// Keeps Android phone speaker 100% untouched!
        /// </summary>
        public static bool SetProcessAudioVolume(int pid, float level01)
        {
            if (pid <= 0) return false;
            float clamped = Math.Max(0.0f, Math.Min(1.0f, level01));
            IMMDeviceEnumerator devEnum = null;
            IMMDevice device = null;
            IAudioSessionManager2 mgr = null;
            IAudioSessionEnumerator sessEnum = null;
            try
            {
                devEnum = (IMMDeviceEnumerator)(new MMDeviceEnumeratorComObject());
                if (devEnum.GetDefaultAudioEndpoint(0, 1, out device) != 0 || device == null) return false;
                Guid iid = IID_IAudioSessionManager2;
                object obj;
                if (device.Activate(ref iid, 23, IntPtr.Zero, out obj) != 0 || obj == null) return false;
                mgr = obj as IAudioSessionManager2;
                if (mgr == null) return false;
                if (mgr.GetSessionEnumerator(out sessEnum) != 0 || sessEnum == null) return false;

                int count;
                sessEnum.GetCount(out count);
                bool applied = false;
                Guid ctx = Guid.Empty;
                for (int i = 0; i < count; i++)
                {
                    IAudioSessionControl2 ctl = null;
                    try
                    {
                        if (sessEnum.GetSession(i, out ctl) == 0 && ctl != null)
                        {
                            uint spid;
                            if (ctl.GetProcessId(out spid) == 0 && spid == (uint)pid)
                            {
                                ISimpleAudioVolume vol = ctl as ISimpleAudioVolume;
                                if (vol != null)
                                {
                                    vol.SetMasterVolume(clamped, ref ctx);
                                    vol.SetMute(clamped <= 0.001f, ref ctx);
                                    applied = true;
                                }
                            }
                        }
                    }
                    finally { if (ctl != null) Marshal.ReleaseComObject(ctl); }
                }
                return applied;
            }
            catch { return false; }
            finally
            {
                if (sessEnum != null) try { Marshal.ReleaseComObject(sessEnum); } catch { }
                if (mgr != null) try { Marshal.ReleaseComObject(mgr); } catch { }
                if (device != null) try { Marshal.ReleaseComObject(device); } catch { }
                if (devEnum != null) try { Marshal.ReleaseComObject(devEnum); } catch { }
            }
        }

        public static float GetProcessAudioVolume(int pid, float fallback = 0.80f)
        {
            if (pid <= 0) return fallback;
            IMMDeviceEnumerator devEnum = null;
            IMMDevice device = null;
            IAudioSessionManager2 mgr = null;
            IAudioSessionEnumerator sessEnum = null;
            try
            {
                devEnum = (IMMDeviceEnumerator)(new MMDeviceEnumeratorComObject());
                if (devEnum.GetDefaultAudioEndpoint(0, 1, out device) != 0 || device == null) return fallback;
                Guid iid = IID_IAudioSessionManager2;
                object obj;
                if (device.Activate(ref iid, 23, IntPtr.Zero, out obj) != 0 || obj == null) return fallback;
                mgr = obj as IAudioSessionManager2;
                if (mgr == null || mgr.GetSessionEnumerator(out sessEnum) != 0 || sessEnum == null) return fallback;

                int count;
                sessEnum.GetCount(out count);
                for (int i = 0; i < count; i++)
                {
                    IAudioSessionControl2 ctl = null;
                    try
                    {
                        if (sessEnum.GetSession(i, out ctl) == 0 && ctl != null)
                        {
                            uint spid;
                            if (ctl.GetProcessId(out spid) == 0 && spid == (uint)pid)
                            {
                                ISimpleAudioVolume vol = ctl as ISimpleAudioVolume;
                                float lv;
                                if (vol != null && vol.GetMasterVolume(out lv) == 0) return lv;
                            }
                        }
                    }
                    finally { if (ctl != null) Marshal.ReleaseComObject(ctl); }
                }
                return fallback;
            }
            catch { return fallback; }
            finally
            {
                if (sessEnum != null) try { Marshal.ReleaseComObject(sessEnum); } catch { }
                if (mgr != null) try { Marshal.ReleaseComObject(mgr); } catch { }
                if (device != null) try { Marshal.ReleaseComObject(device); } catch { }
                if (devEnum != null) try { Marshal.ReleaseComObject(devEnum); } catch { }
            }
        }

        public static List<string> ListOutputDevices()
        {
            List<string> list = new List<string>();
            try
            {
                uint count = waveOutGetNumDevs();
                uint cb = (uint)Marshal.SizeOf(typeof(WAVEOUTCAPS));
                for (uint i = 0; i < count; i++)
                {
                    WAVEOUTCAPS caps = new WAVEOUTCAPS();
                    if (waveOutGetDevCaps(new IntPtr(i), ref caps, cb) == 0 && !string.IsNullOrWhiteSpace(caps.szPname))
                    {
                        list.Add(caps.szPname.Trim());
                    }
                }
            }
            catch { }
            return list;
        }

        public static void OpenWindowsOutputPicker()
        {
            try { Process.Start("ms-settings:apps-volume"); }
            catch
            {
                try { Process.Start("mmsys.cpl"); } catch { }
            }
        }
    }
}
