using System;

namespace SyncFrame.Core.Models
{
    public class ScrcpyCapabilities
    {
        public string Version { get; set; }
        public bool HasUhid { get; set; }
        public bool HasNewDisplay { get; set; }
        public bool HasNoWindow { get; set; }
        public bool HasH265 { get; set; }
        public bool HasCameraSource { get; set; }
        public bool HasVdName { get; set; }
        public bool HasNoVdDestroy { get; set; }
        public bool HasNoVdSysDec { get; set; }
        public bool HasKeepActive { get; set; }
        public bool HasFlexDisplay { get; set; }
        public bool HasListApps { get; set; }
        public bool HasDisplayImePolicy { get; set; }
        public bool HasGamepadUhid { get; set; }
        public bool HasMouseUhid { get; set; }
        public bool HasVdDesktopMode { get; set; }
        public bool HasPushTarget { get; set; }

        public ScrcpyCapabilities()
        {
            Version = "";
            HasUhid = true;
            HasNewDisplay = true;
            HasNoWindow = true;
            HasH265 = true;
            HasCameraSource = true;
            HasNoVdSysDec = true;
            HasDisplayImePolicy = true;
        }
    }

    public class DeviceCapabilities
    {
        public bool Detected { get; set; }
        public string Target { get; set; }
        public string Model { get; set; }
        public string Brand { get; set; }
        public string AndroidVer { get; set; }
        public int Sdk { get; set; }
        public string Chipset { get; set; }
        public bool IsMediaTek { get; set; }
        public bool IsHyperOS { get; set; }
        public string HyperOsVer { get; set; }
        public bool AdbInputOk { get; set; }
        public bool HasDisplayPowerCmd { get; set; }
        public bool HasUhid { get; set; }
        public bool HasNewDisplay { get; set; }
        public bool HasCameraSource { get; set; }
        public bool HasAudioForward { get; set; }
        public int ProbeRttMs { get; set; }

        public DeviceCapabilities()
        {
            Target = "";
            Model = "Android Device";
            Brand = "";
            AndroidVer = "";
            Chipset = "";
            HyperOsVer = "";
            AdbInputOk = true;
            HasUhid = true;
            HasNewDisplay = true;
            HasCameraSource = true;
            HasAudioForward = true;
            ProbeRttMs = -1;
        }

        public string ToSummaryString()
        {
            string osInfo = IsHyperOS ? (" | OS=" + HyperOsVer + " | AdbInput=" + AdbInputOk) : "";
            string socInfo = !string.IsNullOrEmpty(Chipset) ? (" | SoC=" + Chipset + (IsMediaTek ? "(MTK)" : "")) : "";
            return string.Format(
                "Device: {0} | Android {1} (SDK {2}){3}{4} | DisplayOff={5} | UHID={6} | Desktop={7} | Cam={8}",
                Model, AndroidVer, Sdk, osInfo, socInfo, HasDisplayPowerCmd, HasUhid, HasNewDisplay, HasCameraSource);
        }
    }
}
