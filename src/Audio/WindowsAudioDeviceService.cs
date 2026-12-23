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
