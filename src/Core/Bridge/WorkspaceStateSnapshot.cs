using System;
using System.Collections.Generic;
using System.Web.Script.Serialization;

namespace SyncFrame.Core.Bridge
{
    public class BridgeMediaSnapshot
    {
        public bool Active { get; set; }
        public bool IsPlaying { get; set; }
        public string Title { get; set; }
        public string Artist { get; set; }
        public string PackageName { get; set; }
        public long PositionMs { get; set; }
        public long DurationMs { get; set; }
        public string CoverDataUri { get; set; }
        public string ActiveLyricLine { get; set; }

        public BridgeMediaSnapshot()
        {
            Title = "";
            Artist = "";
            PackageName = "";
            CoverDataUri = "";
            ActiveLyricLine = "";
        }
    }

    public class BridgeChromaticSnapshot
    {
        public bool MusicSyncEnabled { get; set; }
        public bool GlassLightMotionEnabled { get; set; }
        public bool FloorReflectionEnabled { get; set; }
        public string PrimaryHex { get; set; }
        public string SecondaryHex { get; set; }
        public string WallpaperKey { get; set; }
        public double WallpaperDim { get; set; }
        public double GlassLightIntensity { get; set; }
        public int GlassBlurRadius { get; set; }
        public string GlassCapsuleBg { get; set; }
        public string GlassSheetBg { get; set; }

        public BridgeChromaticSnapshot()
        {
            MusicSyncEnabled = true;
            GlassLightMotionEnabled = true;
            FloorReflectionEnabled = true;
            PrimaryHex = "#FF38BDF8";
            SecondaryHex = "#FF8B5CF6";
            WallpaperKey = "DEFAULT";
            WallpaperDim = 0.08;
            GlassLightIntensity = 0.75;
            GlassBlurRadius = 24;
            GlassCapsuleBg = "#CC14111B";
            GlassSheetBg = "#E4120F18";
        }
    }

    public class BridgeOpenWindowItem
    {
        public string PackageName { get; set; }
        public string Label { get; set; }
        public string WindowMode { get; set; }
    }

    public class BridgeNotificationSummary
    {
        public string PackageName { get; set; }
        public string AppName { get; set; }
        public string Title { get; set; }
        public string Text { get; set; }
        public string OtpCode { get; set; }
    }

    /// <summary>
    /// Stage 3 UI-Agnostic State Contract for SyncFrame (shared across WPF & Next-Gen WebView2 Pilot).
    /// Serializes cleanly to compact JSON via `ToJson()` for zero-copy WebView2 `PostWebMessageAsJson` streaming!
    /// </summary>
    public class WorkspaceStateSnapshot
    {
        public string ProtocolVersion { get; set; }
        public string AppVersion { get; set; }
        public string DeviceModel { get; set; }
        public string ConnectionState { get; set; }
        public bool CompanionConnected { get; set; }
        public int BatteryLevel { get; set; }
        public double BatteryTempC { get; set; }
        public string ChargeSource { get; set; }
        public bool PhoneScreenOff { get; set; }
        public bool LayoutLocked { get; set; }
        public string ThemeSkin { get; set; }
        public string DockPosition { get; set; }
        public string AudioRoute { get; set; }
        public string CallAnswerMode { get; set; }
        public string IncomingCallState { get; set; }
        public string IncomingCaller { get; set; }
        public string LiveActivityTitle { get; set; }
        public string LiveActivitySub { get; set; }
        public int SuperHubCount { get; set; }
        public bool GamingGamepadUhid { get; set; }
        public int VolumePercent { get; set; }
        public int AppDpi { get; set; }
        public BridgeChromaticSnapshot Chromatics { get; set; }
        public BridgeMediaSnapshot Media { get; set; }
        public List<BridgeOpenWindowItem> OpenWindows { get; set; }
        public List<BridgeNotificationSummary> Notifications { get; set; }
        public List<string> ClipboardHistory { get; set; }

        public WorkspaceStateSnapshot()
        {
            ProtocolVersion = "1.0";
            AppVersion = "v0.4.0-rc1";
            ThemeSkin = "Glass";
            DeviceModel = "Android Device";
            ConnectionState = "Idle";
            ChargeSource = "Battery";
            DockPosition = "Bottom";
            AudioRoute = "PC";
            CallAnswerMode = "Phone";
            IncomingCallState = "IDLE";
            IncomingCaller = "";
            LiveActivityTitle = "";
            LiveActivitySub = "";
            VolumePercent = 80;
            AppDpi = 160;
            Chromatics = new BridgeChromaticSnapshot();
            Media = new BridgeMediaSnapshot();
            OpenWindows = new List<BridgeOpenWindowItem>();
            Notifications = new List<BridgeNotificationSummary>();
            ClipboardHistory = new List<string>();
        }

        public string ToJson()
        {
            JavaScriptSerializer ser = new JavaScriptSerializer { MaxJsonLength = 8 * 1024 * 1024 };
            return ser.Serialize(this);
        }
    }

    public class BridgeCommandResult
    {
        public bool Ok { get; set; }
        public string Command { get; set; }
        public string Message { get; set; }

        public string ToJson()
        {
            JavaScriptSerializer ser = new JavaScriptSerializer();
            return ser.Serialize(this);
        }
    }
}
