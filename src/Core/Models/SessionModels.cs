using System;

namespace SyncFrame.Core.Models
{
    public enum SessionState
    {
        Idle,
        Connecting,
        Starting,
        Active,
        Recovering,
        Disconnecting,
        Cleanup
    }

    public enum DisconnectReason
    {
        None,
        UserIntentional,
        DeviceDisconnected,
        TransportError,
        ProcessCrash
    }

    public class AdbResult
    {
        public bool Success { get; set; }
        public int ExitCode { get; set; }
        public string Output { get; set; }
        public string Error { get; set; }
        public bool TimedOut { get; set; }
        public long DurationMs { get; set; }
        public bool UsedDirectTcp { get; set; }

        public AdbResult()
        {
            ExitCode = -1;
            Output = "";
            Error = "";
        }
    }

    public class DiscoveredDevice
    {
        public string Serial { get; set; }
        public string Address { get; set; }
        public string Model { get; set; }
        public string Source { get; set; }

        public string DisplayText
        {
            get
            {
                if (!string.IsNullOrEmpty(Model)) return Model + " (" + Address + ")";
                return Address;
            }
        }
    }

    public class StreamQualityPlan
    {
        public string Preset { get; set; }
        public int RttMs { get; set; }
        public string PrimaryVideoArgs { get; set; }
        public string SafeH264Args { get; set; }
        public string Rescue720Args { get; set; }
        public bool UsedMtkProfile { get; set; }
        public string Label { get; set; }

        public StreamQualityPlan()
        {
            Preset = "Balanced";
            RttMs = -1;
            PrimaryVideoArgs = "";
            SafeH264Args = "";
            Rescue720Args = "";
            Label = "Balanced";
        }
    }

    public class ScrcpyLaunchPlan
    {
        public string Mode { get; set; }
        public string PrimaryArgs { get; set; }
        public string FallbackArgs { get; set; }
        public string RescueArgs { get; set; }
        public bool HideWindow { get; set; }
        public int ProbeMs { get; set; }

        public ScrcpyLaunchPlan()
        {
            Mode = "Mirror";
            PrimaryArgs = "";
            FallbackArgs = "";
            RescueArgs = "";
            ProbeMs = 380;
        }
    }

    public class DisplayPowerReading
    {
        public string Wakefulness { get; set; }
        public string DisplayState { get; set; }
        public bool IsKeyguardLocked { get; set; }

        public bool? IsAwake
        {
            get
            {
                if (!string.IsNullOrEmpty(Wakefulness))
                {
                    string wk = Wakefulness.ToLowerInvariant();
                    if (wk == "awake" || wk == "dreaming") return true;
                    if (wk == "asleep" || wk == "dozing") return false;
                }
                return null;
            }
        }

        public bool? IsPanelOn
        {
            get
            {
                if (!string.IsNullOrEmpty(DisplayState))
                {
                    string ds = DisplayState.ToLowerInvariant();
                    if (ds == "on" || ds == "on_suspend" || ds == "vr") return true;
                    if (ds == "off" || ds == "doze" || ds == "doze_suspend") return false;
                }
                if (!string.IsNullOrEmpty(Wakefulness))
                {
                    string wk = Wakefulness.ToLowerInvariant();
                    if (wk == "awake" || wk == "dreaming") return true;
                    if (wk == "asleep" || wk == "dozing") return false;
                }
                return null;
            }
        }
    }

    public class MdnsEndpoint
    {
        public string ServiceType { get; set; }
        public string InstanceName { get; set; }
        public string HostName { get; set; }
        public string IpAddress { get; set; }
        public int Port { get; set; }
        public DateTime LastSeen { get; set; }
    }

    public class QrPairingInfo
    {
        public string ServiceName { get; set; }
        public string Password { get; set; }
        public string Payload { get; set; }
    }
}
