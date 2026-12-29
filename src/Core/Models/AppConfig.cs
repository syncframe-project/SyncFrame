using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace SyncFrame.Core.Models
{
    public class WorkspaceProfileConfig
    {
        public int ProfileSchemaVer { get; set; }
        public string Id { get; set; }
        public string Name { get; set; }
        public string Theme { get; set; }
        public string SeedHex { get; set; }
        public string GlassBackdropStyle { get; set; }
        public double DexGlassOpacity { get; set; }
        public int DexGlassBlurRadius { get; set; }
        public string Wallpaper { get; set; }
        public double DexWallpaperDim { get; set; }
        public double DexGlassLightIntensity { get; set; }
        public bool DexGlassLightMotion { get; set; }
        public bool DexGlassFloorReflection { get; set; }
        public bool GlobalMusicColorSync { get; set; }
        public string AudioRoute { get; set; }
        public string CallAnswerMode { get; set; }
        public string KeyboardMode { get; set; }
        public int DexAppDpi { get; set; }
        public bool GamingGamepadUhid { get; set; }
        public bool ScreenOff { get; set; }
        public bool MagicInputInDex { get; set; }
        public bool DexTaskbarAutoHide { get; set; }
        public bool EnableDnd { get; set; }
    }

    public class MonitorCalibrationEntry
    {
        public string MonitorKey { get; set; }
        public double EzX { get; set; }
        public double EzY { get; set; }
        public double EzZ { get; set; }
        public double ExX { get; set; }
        public double ExY { get; set; }
        public double ExZ { get; set; }
        public double EyX { get; set; }
        public double EyY { get; set; }
        public double EyZ { get; set; }
        public double LeftSpan { get; set; }
        public double RightSpan { get; set; }
        public double TopSpan { get; set; }
        public double BottomSpan { get; set; }
    }

    public class DeviceProfileEntry
    {
        public string Name { get; set; }
        public string Quality { get; set; }
        public bool UseH265 { get; set; }
        public bool ScreenOff { get; set; }
        public string DeskProfile { get; set; }

        public DeviceProfileEntry()
        {
            Name = "";
            Quality = "Auto";
            UseH265 = false;
            ScreenOff = false;
            DeskProfile = "1920x1080/160";
        }
    }

    public class SavedWindowPos
    {
        public double X { get; set; }
        public double Y { get; set; }
    }

    public class SavedPlaylist
    {
        public string Name { get; set; }
        public List<string> TrackPaths { get; set; }

        public SavedPlaylist()
        {
            Name = "Favorites";
            TrackPaths = new List<string>();
        }
    }

    public class DexDesktopItem
    {
        public string Id { get; set; }
        public string Kind { get; set; } // "System" | "App"
        public string Title { get; set; }
        public string PackageName { get; set; }
        public string IconKey { get; set; }
        public string AccentHex { get; set; }
        public double X { get; set; }
        public double Y { get; set; }

        public DexDesktopItem()
        {
            Id = "";
            Kind = "App";
            Title = "";
            PackageName = "";
            IconKey = "Apps";
            AccentHex = "#FF2563EB";
            X = 28;
            Y = 170;
        }
    }

    public class DexTodoItem
    {
        public string Text { get; set; }
        public bool Done { get; set; }

        public DexTodoItem()
        {
            Text = "";
            Done = false;
        }
    }

    public class DexPhoneWidgetPin
    {
        public int WidgetId { get; set; }
        public string Provider { get; set; }
        public string Label { get; set; }
        public double X { get; set; }
        public double Y { get; set; }
        public double W { get; set; }
        public double H { get; set; }

        public DexPhoneWidgetPin()
        {
            Provider = "";
            Label = "";
            X = 440;
            Y = 180;
            W = 280;
            H = 160;
        }
    }

    public class DexWidgetConfig
    {
        public string Id { get; set; }
        public bool Visible { get; set; }
        public double X { get; set; }  // Negative X = anchored from right edge
        public double Y { get; set; }  // Negative Y = anchored from bottom edge

        public DexWidgetConfig()
        {
            Id = "";
            Visible = true;
            X = 28;
            Y = 26;
        }
    }

    public class AppConfig
    {
        public const double DexCenterAnchorX = -9999.0;

        public int ConfigVersion { get; set; }
        public string Lang { get; set; }
        public string Theme { get; set; }
        public string SeedHex { get; set; }
        public string Quality { get; set; }
        public bool UseH265 { get; set; }
        public bool MtkAutoFix { get; set; }
        public bool ThermalGuard { get; set; }
        public bool ScreenOff { get; set; }
        public bool Borderless { get; set; }
        public bool KillAdbOnExit { get; set; }
        public bool QuietLog { get; set; }
        public bool WinNotifBridge { get; set; }
        public bool AutoClipSync { get; set; }
        public int DefaultPort { get; set; }
        public string MirrorDockEdge { get; set; }
        public string DeskProfile { get; set; }
        public string DeskBarPos { get; set; }
        public bool DeskIsolatedVd { get; set; }
        public bool DeskKeepApps { get; set; }
        public bool DeskFlexDisplay { get; set; }
        public bool DeskBarAutoHide { get; set; }
        public string DeskModeStyle { get; set; }      // "Workspace" | "ClassicBar"
        public string DexWallpaper { get; set; }       // "DEFAULT" | "AURORA" | "EMERALD" | "SUNSET" | "OBSIDIAN" | "MONET" | custom image path
        public double DexWallpaperDim { get; set; }
        public bool DexGridSnap { get; set; }
        public bool DexTaskbarAutoHide { get; set; }
        public bool GlobalMusicColorSync { get; set; }
        public bool DexGlassLightMotion { get; set; }
        public bool DexGlassFloorReflection { get; set; }
        public double DexGlassLightIntensity { get; set; }
        public int DexGlassBlurRadius { get; set; }
        public double DexGlassOpacity { get; set; }         // 0.15 (Crystal Clear) .. 1.0 (Deep Frosted Matte), default 0.50
        public string GlassBackdropStyle { get; set; }      // "Acrylic" | "Blur" | "Crystal" | "Mica"
        public bool PureBlackAmoled { get; set; }           // True #000000 AMOLED pitch-black mode (synced with Android)
        public string SharedFilesSaveFolder { get; set; }   // "" = SyncFrameData\downloads
        public string ScansSaveFolder { get; set; }         // "" = SyncFrameData\scans
        public string AudioCacheFolder { get; set; }        // "" = SyncFrameData\audio_cache
        public bool AudioBitPerfectMode { get; set; }       // Unity Gain DAC Direct Mode (no EQ)
        public bool AutoBackupToAppData { get; set; }       // Auto-mirror settings, connections & layouts to %LocalAppData%\SyncFrame
        public bool EnableMediaHotkeys { get; set; }        // Global Play/Pause/Next/Prev media hotkeys
        public string ActiveWorkspaceProfile { get; set; }
        public List<WorkspaceProfileConfig> WorkspaceProfiles { get; set; }
        public Dictionary<string, MonitorCalibrationEntry> MonitorCalibrationProfiles { get; set; }
        public Dictionary<string, long> ConfigKeyTimestamps { get; set; }
        public bool DexLayoutLocked { get; set; }
        public bool GamingGamepadUhid { get; set; }
        public bool StripShareExif { get; set; }
        public bool DeskVdDesktopMode { get; set; }
        public bool MagicInputInDex { get; set; }
        public double MagicSensitivity { get; set; }
        public bool MagicVolumeSlides { get; set; }
        public string MagicLaserColor { get; set; }
        public string EncryptionMode { get; set; }         // "Standard" | "StrictVault"
        public bool SensitiveClipboardFilter { get; set; }
        public int OtpAutoClearSec { get; set; }
        public Dictionary<string, string> PinnedDeviceFingerprints { get; set; }
        public string KeyboardMode { get; set; }        // "UHID" | "SDK"
        public string DexWorkspaceDockPos { get; set; } // "Bottom" | "Top"
        public string DexCalendarMode { get; set; }     // "Persian" | "Gregorian"
        public int DexAppDpi { get; set; }              // 110 | 120 | 140 | 160
        public string DexAiEngine { get; set; }        // "Gemini" | "Perplexity" | "ChatGPT"
        public string DexNoteText { get; set; }
        public string DexPhotoFramePath { get; set; }
        public string AudioRoute { get; set; }
        public string CallAnswerMode { get; set; }      // "Phone" | "PC"
        public string WebcamFacing { get; set; }
        public string WebcamSize { get; set; }
        public int WebcamFps { get; set; }
        public bool WebcamBorderless { get; set; }
        public bool WebcamObsAuto { get; set; }
        public string AudioMusicRoot { get; set; }
        public bool AudioPlayOnPc { get; set; }
        public bool AudioDynamicCoverTheme { get; set; }
        public double AudioVolume { get; set; }
        public bool AudioLibOpen { get; set; }
        public bool AudioLyricsOpen { get; set; }
        public int AudioCacheMaxMB { get; set; }
        public bool AudioCompactLyrics { get; set; }
        public bool AudioCoverLyrics { get; set; }
        public string AudioPcPlayer { get; set; }
        public string AudioPhonePlayerPkg { get; set; }
        public List<string> History { get; set; }
        public List<string> PinnedApps { get; set; }
        public List<SavedPlaylist> AudioPlaylists { get; set; }
        public List<string> AudioRecentTracks { get; set; }
        public List<DexDesktopItem> DexDesktopItems { get; set; }
        public List<DexWidgetConfig> DexWidgets { get; set; }
        public List<DexTodoItem> DexTodoItems { get; set; }
        public List<DexPhoneWidgetPin> DexPhoneWidgets { get; set; }
        public Dictionary<string, string> DexAppWindowModes { get; set; } // pkg -> "Desktop" | "Portrait"
        public Dictionary<string, DeviceProfileEntry> DeviceProfiles { get; set; }
        public Dictionary<string, SavedWindowPos> WinPositions { get; set; }

        public AppConfig()
        {
            ConfigVersion = 11;
            Lang = "EN";
            Theme = "Glass";
            SeedHex = "#6750A4";
            Quality = "Auto";
            UseH265 = false;
            MtkAutoFix = true;
            ThermalGuard = true;
            ScreenOff = false;
            Borderless = false;
            KillAdbOnExit = true;
            QuietLog = false;
            WinNotifBridge = true;
            AutoClipSync = true;
            DefaultPort = 5555;
            MirrorDockEdge = "Right";
            DeskProfile = "1920x1080/160";
            DeskBarPos = "Top";
            DeskIsolatedVd = false;
            DeskKeepApps = false;
            DeskFlexDisplay = true;
            DeskBarAutoHide = true;
            DeskModeStyle = "Workspace";
            DexWallpaper = "DEFAULT";
            DexWallpaperDim = 0.08;
            DexGridSnap = true;
            DexTaskbarAutoHide = false;
            GlobalMusicColorSync = true;
            DexGlassLightMotion = true;
            DexGlassFloorReflection = true;
            DexGlassLightIntensity = 0.75;
            DexGlassBlurRadius = 24;
            DexGlassOpacity = 0.50;
            GlassBackdropStyle = "Acrylic";
            PureBlackAmoled = false;
            SharedFilesSaveFolder = "";
            ScansSaveFolder = "";
            AudioCacheFolder = "";
            AudioBitPerfectMode = false;
            AutoBackupToAppData = true;
            EnableMediaHotkeys = true;
            ActiveWorkspaceProfile = "Work";
            WorkspaceProfiles = CreateDefaultWorkspaceProfiles();
            MonitorCalibrationProfiles = new Dictionary<string, MonitorCalibrationEntry>(StringComparer.OrdinalIgnoreCase);
            ConfigKeyTimestamps = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
            DexLayoutLocked = false;
            GamingGamepadUhid = false;
            StripShareExif = true;
            DeskVdDesktopMode = true;
            MagicInputInDex = false;
            MagicSensitivity = 1.0;
            MagicVolumeSlides = true;
            MagicLaserColor = "#FFEF4444";
            EncryptionMode = "Standard";
            SensitiveClipboardFilter = true;
            OtpAutoClearSec = 60;
            PinnedDeviceFingerprints = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            KeyboardMode = "UHID";
            DexWorkspaceDockPos = "Bottom";
            DexCalendarMode = "";
            DexAppDpi = 160;
            DexAiEngine = "Gemini";
            DexNoteText = "";
            DexPhotoFramePath = "";
            AudioRoute = "PC";
            CallAnswerMode = "Phone";
            WebcamFacing = "back";
            WebcamSize = "1920x1080";
            WebcamFps = 30;
            WebcamBorderless = false;
            WebcamObsAuto = false;
            AudioMusicRoot = "AUTO";
            AudioPlayOnPc = false;
            AudioDynamicCoverTheme = true;
            AudioVolume = 0.78;
            AudioLibOpen = true;
            AudioLyricsOpen = true;
            AudioCacheMaxMB = 500;
            AudioCompactLyrics = true;
            AudioCoverLyrics = false;
            AudioPcPlayer = "BuiltIn";
            AudioPhonePlayerPkg = "";
            History = new List<string>();
            PinnedApps = new List<string>();
            AudioPlaylists = new List<SavedPlaylist>();
            AudioRecentTracks = new List<string>();
            DexDesktopItems = new List<DexDesktopItem>();
            DexWidgets = new List<DexWidgetConfig>();
            DexTodoItems = new List<DexTodoItem>();
            DexPhoneWidgets = new List<DexPhoneWidgetPin>();
            DexAppWindowModes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            DeviceProfiles = new Dictionary<string, DeviceProfileEntry>(StringComparer.OrdinalIgnoreCase);
            WinPositions = new Dictionary<string, SavedWindowPos>(StringComparer.OrdinalIgnoreCase);
        }

        public static List<WorkspaceProfileConfig> CreateDefaultWorkspaceProfiles()
        {
            return new List<WorkspaceProfileConfig>
            {
                new WorkspaceProfileConfig { ProfileSchemaVer = 2, Id = "Work", Name = "Work & Focus", Theme = "Glass", SeedHex = "#38BDF8", GlassBackdropStyle = "Acrylic", DexGlassOpacity = 0.50, DexGlassBlurRadius = 18, Wallpaper = "DEFAULT", DexWallpaperDim = 0.14, DexGlassLightIntensity = 0.85, DexGlassLightMotion = true, DexGlassFloorReflection = true, GlobalMusicColorSync = true, AudioRoute = "PC", CallAnswerMode = "Phone", KeyboardMode = "UHID", DexAppDpi = 160, GamingGamepadUhid = false, ScreenOff = true, MagicInputInDex = false, DexTaskbarAutoHide = false, EnableDnd = true },
                new WorkspaceProfileConfig { ProfileSchemaVer = 2, Id = "Gaming", Name = "Gaming Low-Latency", Theme = "Material", SeedHex = "#A855F7", GlassBackdropStyle = "Acrylic", DexGlassOpacity = 0.72, DexGlassBlurRadius = 12, Wallpaper = "GLASS_OWL", DexWallpaperDim = 0.24, DexGlassLightIntensity = 0.65, DexGlassLightMotion = true, DexGlassFloorReflection = true, GlobalMusicColorSync = true, AudioRoute = "PC", CallAnswerMode = "Phone", KeyboardMode = "UHID", DexAppDpi = 160, GamingGamepadUhid = true, ScreenOff = true, MagicInputInDex = false, DexTaskbarAutoHide = true, EnableDnd = true },
                new WorkspaceProfileConfig { ProfileSchemaVer = 2, Id = "Media", Name = "Audiophile & Media", Theme = "Glass", SeedHex = "#F43F5E", GlassBackdropStyle = "Acrylic", DexGlassOpacity = 0.44, DexGlassBlurRadius = 24, Wallpaper = "GLASS_ROSE", DexWallpaperDim = 0.10, DexGlassLightIntensity = 1.0, DexGlassLightMotion = true, DexGlassFloorReflection = true, GlobalMusicColorSync = true, AudioRoute = "PC", CallAnswerMode = "Phone", KeyboardMode = "UHID", DexAppDpi = 180, GamingGamepadUhid = false, ScreenOff = true, MagicInputInDex = true, DexTaskbarAutoHide = false, EnableDnd = false }
            };
        }

        public void EnsureWorkspaceProfiles()
        {
            if (WorkspaceProfiles == null || WorkspaceProfiles.Count == 0)
            {
                WorkspaceProfiles = CreateDefaultWorkspaceProfiles();
            }
            else
            {
                // Auto-migrate legacy saved profiles (missing Theme / GlobalMusicColorSync / Glass fields -> defaulted to false/0!)
                List<WorkspaceProfileConfig> defs = CreateDefaultWorkspaceProfiles();
                for (int i = 0; i < WorkspaceProfiles.Count; i++)
                {
                    WorkspaceProfileConfig p = WorkspaceProfiles[i];
                    if (p == null) continue;
                    if (p.ProfileSchemaVer < 2 || string.IsNullOrWhiteSpace(p.Theme) || p.DexGlassOpacity < 0.15)
                    {
                        WorkspaceProfileConfig match = defs[0];
                        for (int d = 0; d < defs.Count; d++)
                        {
                            if (string.Equals(defs[d].Id, p.Id, StringComparison.OrdinalIgnoreCase)) { match = defs[d]; break; }
                        }
                        if (string.IsNullOrWhiteSpace(p.Theme)) p.Theme = match.Theme;
                        if (string.IsNullOrWhiteSpace(p.SeedHex)) p.SeedHex = match.SeedHex;
                        if (string.IsNullOrWhiteSpace(p.GlassBackdropStyle)) p.GlassBackdropStyle = match.GlassBackdropStyle;
                        if (p.DexGlassOpacity < 0.15 || p.DexGlassOpacity > 1.0) p.DexGlassOpacity = match.DexGlassOpacity;
                        if (p.DexGlassBlurRadius <= 0 || p.DexGlassBlurRadius > 36) p.DexGlassBlurRadius = match.DexGlassBlurRadius;
                        if (string.IsNullOrWhiteSpace(p.Wallpaper)) p.Wallpaper = match.Wallpaper;
                        if (p.DexGlassLightIntensity <= 0.0) p.DexGlassLightIntensity = match.DexGlassLightIntensity;
                        p.DexGlassLightMotion = true;
                        p.DexGlassFloorReflection = true;
                        p.GlobalMusicColorSync = true;
                        if (string.IsNullOrWhiteSpace(p.KeyboardMode)) p.KeyboardMode = "UHID";
                        if (string.IsNullOrWhiteSpace(p.CallAnswerMode)) p.CallAnswerMode = "Phone";
                        p.ProfileSchemaVer = 2;
                    }
                }
            }
            if (MonitorCalibrationProfiles == null) MonitorCalibrationProfiles = new Dictionary<string, MonitorCalibrationEntry>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrWhiteSpace(ActiveWorkspaceProfile)) ActiveWorkspaceProfile = "Work";
        }

        public void Normalize()
        {
            if (ConfigVersion < 5)
            {
                KillAdbOnExit = true;
                DeskIsolatedVd = false; // Allow full DeX freeform app resize handles while DeskKeepApps=false + Display #0 reset protect widgets
                DeskKeepApps = false;
                DeskFlexDisplay = true;
                if (string.IsNullOrWhiteSpace(AudioMusicRoot) || AudioMusicRoot == "/sdcard/Music") AudioMusicRoot = "AUTO";
                AudioLibOpen = true;
                AudioLyricsOpen = true;
                if (string.IsNullOrWhiteSpace(AudioPcPlayer)) AudioPcPlayer = "BuiltIn";
                ConfigVersion = 5;
            }
            if (ConfigVersion < 6)
            {
                WinNotifBridge = true;
                AutoClipSync = true;
                ConfigVersion = 6;
            }
            if (ConfigVersion < 7)
            {
                DeskBarAutoHide = true;
                ConfigVersion = 7;
            }
            if (ConfigVersion < 8)
            {
                DeskModeStyle = "Workspace";
                if (string.IsNullOrWhiteSpace(DexWallpaper)) DexWallpaper = "DEFAULT";
                DexWallpaperDim = 0.16;
                DexGridSnap = true;
                DexTaskbarAutoHide = false;
                if (string.IsNullOrWhiteSpace(DexAiEngine)) DexAiEngine = "Gemini";
                ConfigVersion = 8;
            }
            if (ConfigVersion < 9)
            {
                AudioPlayOnPc = false; // Always default to Phone Live streaming; user confirms explicitly to cache on PC!
                ConfigVersion = 9;
            }
            if (ConfigVersion < 10)
            {
                GlobalMusicColorSync = true;
                DexGlassLightMotion = true;
                DexWallpaper = "DEFAULT";
                DexWallpaperDim = 0.08;
                ConfigVersion = 10;
            }
            if (ConfigVersion < 11)
            {
                ApplyHarmoniousLuminaLayout(true);
                ConfigVersion = 11;
            }
            if (Lang != "FA" && Lang != "EN") Lang = "EN";
            if (Theme != "Glass" && Theme != "Material") Theme = "Glass";
            if (string.IsNullOrEmpty(SeedHex) || !SeedHex.StartsWith("#") || SeedHex.Length != 7) SeedHex = "#6750A4";
            if (Quality != "Auto" && Quality != "Low" && Quality != "Balanced" && Quality != "High") Quality = "Auto";
            if (DefaultPort < 1024 || DefaultPort > 65535) DefaultPort = 5555;
            if (MirrorDockEdge != "Left" && MirrorDockEdge != "Right" && MirrorDockEdge != "Top" && MirrorDockEdge != "Bottom") MirrorDockEdge = "Right";
            if (string.IsNullOrEmpty(DeskProfile)) DeskProfile = "1920x1080/160";
            if (DeskBarPos != "Top" && DeskBarPos != "Bottom") DeskBarPos = "Top";
            DeskModeStyle = "Workspace"; // Classic DeX Bar retired in v0.2.1; always route to Lumina DeX Workspace
            if (string.IsNullOrWhiteSpace(DexWallpaper)) DexWallpaper = "DEFAULT";
            if (DexWallpaperDim < 0.0 || DexWallpaperDim > 0.70) DexWallpaperDim = 0.16;
            if (DexAiEngine != "Gemini" && DexAiEngine != "Perplexity" && DexAiEngine != "ChatGPT") DexAiEngine = "Gemini";
            if (DexNoteText == null) DexNoteText = "";
            if (DexPhotoFramePath == null) DexPhotoFramePath = "";
            if (DexWorkspaceDockPos != "Top" && DexWorkspaceDockPos != "Bottom") DexWorkspaceDockPos = "Bottom";
            if (DexCalendarMode != "Persian" && DexCalendarMode != "Gregorian") DexCalendarMode = (Lang == "FA") ? "Persian" : "Gregorian";
            if (DexGlassLightIntensity < 0.0 || DexGlassLightIntensity > 1.5 || double.IsNaN(DexGlassLightIntensity)) DexGlassLightIntensity = 0.75;
            if (DexGlassBlurRadius < 0 || DexGlassBlurRadius > 36) DexGlassBlurRadius = 24;
            if (DexGlassOpacity < 0.15 || DexGlassOpacity > 1.0 || double.IsNaN(DexGlassOpacity)) DexGlassOpacity = 0.50;
            if (GlassBackdropStyle != "Acrylic" && GlassBackdropStyle != "Blur" && GlassBackdropStyle != "Crystal" && GlassBackdropStyle != "Mica") GlassBackdropStyle = "Acrylic";
            if (SharedFilesSaveFolder == null) SharedFilesSaveFolder = "";
            if (ScansSaveFolder == null) ScansSaveFolder = "";
            if (AudioCacheFolder == null) AudioCacheFolder = "";
            EnsureWorkspaceProfiles();
            if (ConfigKeyTimestamps == null) ConfigKeyTimestamps = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
            if (MagicSensitivity < 0.4 || MagicSensitivity > 2.5 || double.IsNaN(MagicSensitivity)) MagicSensitivity = 1.0;
            if (string.IsNullOrWhiteSpace(MagicLaserColor)) MagicLaserColor = "#FFEF4444";
            if (EncryptionMode != "Standard" && EncryptionMode != "StrictVault") EncryptionMode = "Standard";
            if (OtpAutoClearSec < 0 || OtpAutoClearSec > 300) OtpAutoClearSec = 60;
            if (PinnedDeviceFingerprints == null) PinnedDeviceFingerprints = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (KeyboardMode != "UHID" && KeyboardMode != "SDK") KeyboardMode = "UHID";
            if (DexAppDpi < 100 || DexAppDpi > 280) DexAppDpi = 160;
            if (DexPhoneWidgets == null) DexPhoneWidgets = new List<DexPhoneWidgetPin>();
            if (DexAppWindowModes == null) DexAppWindowModes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (WebcamFacing != "front" && WebcamFacing != "back") WebcamFacing = "back";
            if (string.IsNullOrEmpty(WebcamSize)) WebcamSize = "1920x1080";
            if (WebcamFps != 24 && WebcamFps != 30 && WebcamFps != 60) WebcamFps = 30;
            if (string.IsNullOrWhiteSpace(AudioMusicRoot)) AudioMusicRoot = "AUTO";
            if (string.IsNullOrWhiteSpace(AudioPcPlayer)) AudioPcPlayer = "BuiltIn";
            if (AudioPhonePlayerPkg == null) AudioPhonePlayerPkg = "";
            if (AudioRoute != "PC" && AudioRoute != "Phone" && AudioRoute != "Both") AudioRoute = "PC";
            if (CallAnswerMode != "Phone" && CallAnswerMode != "PC") CallAnswerMode = "Phone";
            if (AudioVolume < 0.0 || AudioVolume > 1.0) AudioVolume = 0.78;
            if (AudioCacheMaxMB < 0) AudioCacheMaxMB = 500;
            if (History == null) History = new List<string>();
            if (PinnedApps == null) PinnedApps = new List<string>();
            if (AudioPlaylists == null) AudioPlaylists = new List<SavedPlaylist>();
            if (AudioRecentTracks == null) AudioRecentTracks = new List<string>();
            while (AudioRecentTracks.Count > 10) AudioRecentTracks.RemoveAt(AudioRecentTracks.Count - 1);
            if (AudioPlaylists.Count == 0) AudioPlaylists.Add(new SavedPlaylist { Name = "Favorites" });
            if (DeviceProfiles == null) DeviceProfiles = new Dictionary<string, DeviceProfileEntry>(StringComparer.OrdinalIgnoreCase);
            if (WinPositions == null) WinPositions = new Dictionary<string, SavedWindowPos>(StringComparer.OrdinalIgnoreCase);
            EnsureDefaultDexLayout();
        }

        public static double SnapToDexGrid(double val, double cell, double offset)
        {
            if (cell <= 1.0) return val;
            double idx = Math.Round((val - offset) / cell);
            if (idx < 0) idx = 0;
            return offset + (idx * cell);
        }

        public void ApplyHarmoniousLuminaLayout(bool preservePinnedUserApps)
        {
            if (DexDesktopItems == null) DexDesktopItems = new List<DexDesktopItem>();
            List<DexDesktopItem> keptApps = new List<DexDesktopItem>();
            if (preservePinnedUserApps)
            {
                for (int i = 0; i < DexDesktopItems.Count; i++)
                {
                    if (DexDesktopItems[i] != null && DexDesktopItems[i].Kind == "App") keptApps.Add(DexDesktopItems[i]);
                }
            }
            DexDesktopItems.Clear();

            // Sleek 2-Column x 4-Row Vertical Rail on the Left Flank (leaves lower-center Glass Logo/Rose/Feather 100% open!)
            DexDesktopItems.Add(new DexDesktopItem { Id = "sys_mirror",   Kind = "System", Title = "Mirror",   PackageName = "SYNCFRAME:Mirror",   IconKey = "Mirror",   AccentHex = "#FF2563EB", X = 32,  Y = 28 });
            DexDesktopItems.Add(new DexDesktopItem { Id = "sys_audio",    Kind = "System", Title = "Audio",    PackageName = "SYNCFRAME:Audio",    IconKey = "Audio",    AccentHex = "#FF7C3AED", X = 126, Y = 28 });
            DexDesktopItems.Add(new DexDesktopItem { Id = "sys_files",    Kind = "System", Title = "Files",    PackageName = "SYNCFRAME:Files",    IconKey = "Folder",   AccentHex = "#FF0EA5E9", X = 32,  Y = 132 });
            DexDesktopItems.Add(new DexDesktopItem { Id = "sys_webcam",   Kind = "System", Title = "Webcam",   PackageName = "SYNCFRAME:Webcam",   IconKey = "Camera",   AccentHex = "#FF10B981", X = 126, Y = 132 });
            DexDesktopItems.Add(new DexDesktopItem { Id = "sys_calls",    Kind = "System", Title = "Phone",    PackageName = "SYNCFRAME:Calls",    IconKey = "Phone",    AccentHex = "#FF0284C7", X = 32,  Y = 236 });
            DexDesktopItems.Add(new DexDesktopItem { Id = "sys_contacts", Kind = "System", Title = "Contacts", PackageName = "SYNCFRAME:Contacts", IconKey = "Contacts", AccentHex = "#FF3B82F6", X = 126, Y = 236 });
            DexDesktopItems.Add(new DexDesktopItem { Id = "sys_sms",      Kind = "System", Title = "Messages", PackageName = "SYNCFRAME:Sms",      IconKey = "Sms",      AccentHex = "#FF06B6D4", X = 32,  Y = 340 });
            DexDesktopItems.Add(new DexDesktopItem { Id = "sys_settings", Kind = "System", Title = "Settings", PackageName = "SYNCFRAME:Settings", IconKey = "Settings", AccentHex = "#FF64748B", X = 126, Y = 340 });

            for (int i = 0; i < keptApps.Count; i++)
            {
                DexDesktopItem a = keptApps[i];
                int slot = 8 + i;
                int col = (slot < 12) ? (slot % 2) : (2 + ((slot - 12) / 6));
                int row = (slot < 12) ? (slot / 2) : ((slot - 12) % 6);
                a.X = 32 + (col * 94);
                a.Y = 28 + (row * 104);
                DexDesktopItems.Add(a);
            }

            if (DexWidgets == null) DexWidgets = new List<DexWidgetConfig>();
            DexWidgets.Clear();
            EnsureDefaultDexLayout();
        }

        public void EnsureDefaultDexLayout()
        {
            if (DexDesktopItems == null) DexDesktopItems = new List<DexDesktopItem>();
            if (DexDesktopItems.Count == 0)
            {
                DexDesktopItems.Add(new DexDesktopItem { Id = "sys_mirror",   Kind = "System", Title = "Mirror",   PackageName = "SYNCFRAME:Mirror",   IconKey = "Mirror",   AccentHex = "#FF2563EB", X = 32,  Y = 28 });
                DexDesktopItems.Add(new DexDesktopItem { Id = "sys_audio",    Kind = "System", Title = "Audio",    PackageName = "SYNCFRAME:Audio",    IconKey = "Audio",    AccentHex = "#FF7C3AED", X = 126, Y = 28 });
                DexDesktopItems.Add(new DexDesktopItem { Id = "sys_files",    Kind = "System", Title = "Files",    PackageName = "SYNCFRAME:Files",    IconKey = "Folder",   AccentHex = "#FF0EA5E9", X = 32,  Y = 132 });
                DexDesktopItems.Add(new DexDesktopItem { Id = "sys_webcam",   Kind = "System", Title = "Webcam",   PackageName = "SYNCFRAME:Webcam",   IconKey = "Camera",   AccentHex = "#FF10B981", X = 126, Y = 132 });
                DexDesktopItems.Add(new DexDesktopItem { Id = "sys_calls",    Kind = "System", Title = "Phone",    PackageName = "SYNCFRAME:Calls",    IconKey = "Phone",    AccentHex = "#FF0284C7", X = 32,  Y = 236 });
                DexDesktopItems.Add(new DexDesktopItem { Id = "sys_contacts", Kind = "System", Title = "Contacts", PackageName = "SYNCFRAME:Contacts", IconKey = "Contacts", AccentHex = "#FF3B82F6", X = 126, Y = 236 });
                DexDesktopItems.Add(new DexDesktopItem { Id = "sys_sms",      Kind = "System", Title = "Messages", PackageName = "SYNCFRAME:Sms",      IconKey = "Sms",      AccentHex = "#FF06B6D4", X = 32,  Y = 340 });
                DexDesktopItems.Add(new DexDesktopItem { Id = "sys_settings", Kind = "System", Title = "Settings", PackageName = "SYNCFRAME:Settings", IconKey = "Settings", AccentHex = "#FF64748B", X = 126, Y = 340 });
            }

            if (DexWidgets == null) DexWidgets = new List<DexWidgetConfig>();
            if (DexTodoItems == null) DexTodoItems = new List<DexTodoItem>();
            // Harmonious Lumina Gallery Layout (frames the lower-center Glass Wallpaper cleanly!):
            // - Top-Center:  Unified Lumina Search Pill (Google + AI Switcher)
            // - Top-Right:   Analog Clock (Circle)
            // - Mid-Right:   Battery & Temp Ring (aligned directly under Clock)
            // - Lower-Right: Wide Music & Lyrics Card (syncs live with cover caustics!)
            EnsureWidget("SearchGoogle",     true,  DexCenterAnchorX,   26);
            EnsureWidget("AnalogClock",      true,  -204,   26);
            EnsureWidget("BatteryRing",      true,  -192,  214);
            EnsureWidget("MusicCard",        true,  -342, -210);
            EnsureWidget("SearchAI",         false, DexCenterAnchorX,   82);
            EnsureWidget("DigitalStatus",    false, -268,  214);
            EnsureWidget("Calendar",         false, -278,  214);
            EnsureWidget("QuickToggles",     false,   32, -168);
            EnsureWidget("DeviceStorage",    false,   32, -268);
            EnsureWidget("QuickNotes",       false, -280, -340);
            EnsureWidget("TodoList",         false, -280, -360);
            EnsureWidget("ClipboardHistory", false,   32, -286);
            EnsureWidget("MusicSquare",      false, -206, -266);
            EnsureWidget("PhotoFrame",       false,  234,   28);
            EnsureWidget("FocusTimer",       false,  234,  230);
            EnsureWidget("WorldClock",       false, -276,  384);
            EnsureWidget("PcMonitor",        false,   32, -372);
            EnsureWidget("QuickCalc",        false,  234, -340);
            EnsureWidget("QuickLauncher",    false,  234, -148);
            EnsureWidget("DailyQuote",       false,  234,  380);
            EnsureWidget("SmartStack",       false,  234,  28);
        }

        private void EnsureWidget(string id, bool defaultVisible, double defaultX, double defaultY)
        {
            for (int i = 0; i < DexWidgets.Count; i++)
            {
                if (string.Equals(DexWidgets[i].Id, id, StringComparison.OrdinalIgnoreCase)) return;
            }
            DexWidgets.Add(new DexWidgetConfig { Id = id, Visible = defaultVisible, X = defaultX, Y = defaultY });
        }

        public DexWidgetConfig GetWidgetConfig(string id)
        {
            EnsureDefaultDexLayout();
            for (int i = 0; i < DexWidgets.Count; i++)
            {
                if (string.Equals(DexWidgets[i].Id, id, StringComparison.OrdinalIgnoreCase)) return DexWidgets[i];
            }
            return null;
        }

        public DexDesktopItem PinAppToDexDesktop(string packageName, string title, string accentHex = null)
        {
            EnsureDefaultDexLayout();
            if (string.IsNullOrWhiteSpace(packageName)) return null;
            for (int i = 0; i < DexDesktopItems.Count; i++)
            {
                if (string.Equals(DexDesktopItems[i].PackageName, packageName, StringComparison.OrdinalIgnoreCase))
                    return DexDesktopItems[i];
            }
            double sx = 32, sy = 444;
            for (int slot = 0; slot < 48; slot++)
            {
                // Fill clean 2-column left rail first (rows 0..5), then expand rightward — keeps center glass art unobstructed!
                int col = (slot < 12) ? (slot % 2) : (2 + ((slot - 12) / 6));
                int row = (slot < 12) ? (slot / 2) : ((slot - 12) % 6);
                double cx = 32 + (col * 94);
                double cy = 28 + (row * 104);
                bool occupied = false;
                for (int j = 0; j < DexDesktopItems.Count; j++)
                {
                    if (Math.Abs(DexDesktopItems[j].X - cx) < 42 && Math.Abs(DexDesktopItems[j].Y - cy) < 48)
                    {
                        occupied = true;
                        break;
                    }
                }
                if (!occupied) { sx = cx; sy = cy; break; }
            }
            DexDesktopItem item = new DexDesktopItem
            {
                Id = "app_" + packageName.ToLowerInvariant().Replace('.', '_'),
                Kind = "App",
                Title = string.IsNullOrWhiteSpace(title) ? packageName : title.Trim(),
                PackageName = packageName.Trim(),
                IconKey = "Apps",
                AccentHex = string.IsNullOrWhiteSpace(accentHex) ? PickAppAccentHex(packageName) : accentHex,
                X = sx,
                Y = sy
            };
            DexDesktopItems.Add(item);
            return item;
        }

        public bool RemoveDexDesktopItem(string id)
        {
            if (DexDesktopItems == null || string.IsNullOrWhiteSpace(id)) return false;
            int removed = DexDesktopItems.RemoveAll(delegate(DexDesktopItem it) { return string.Equals(it.Id, id, StringComparison.OrdinalIgnoreCase); });
            return removed > 0;
        }

        public string ResolveAppWindowMode(string packageName)
        {
            if (string.IsNullOrWhiteSpace(packageName)) return "Desktop";
            if (DexAppWindowModes != null)
            {
                string saved;
                if (DexAppWindowModes.TryGetValue(packageName, out saved) && (saved == "Portrait" || saved == "Desktop"))
                    return saved;
            }
            string low = packageName.ToLowerInvariant();
            // Common portrait-locked mobile apps (prevent broken oversized text wrapping like "Lib-ert" in landscape!)
            if (low.Contains("soundcore") || low.Contains("anker") || low.Contains("instagram") ||
                low.Contains("snapchat") || low.Contains("tiktok") || low.Contains("authenticator") ||
                low.Contains("baam") || low.Contains("blubank") || low.Contains("bank") || low.Contains("wallet"))
            {
                return "Portrait";
            }
            return "Desktop";
        }

        public static string PickAppAccentHex(string pkg)
        {
            string p = (pkg ?? "").ToLowerInvariant();
            if (p.Contains("youtube")) return "#FFDC2626";
            if (p.Contains("instagram")) return "#FFE1306C";
            if (p.Contains("telegram")) return "#FF0088CC";
            if (p.Contains("whatsapp")) return "#FF16A34A";
            if (p.Contains("spotify")) return "#FF1DB954";
            if (p.Contains("deezer")) return "#FFA855F7";
            if (p.Contains("chrome") || p.Contains("browser")) return "#FF2563EB";
            if (p.Contains("gallery") || p.Contains("photos")) return "#FFF59E0B";
            if (p.Contains("settings")) return "#FF64748B";
            if (p.Contains("calc")) return "#FF334155";
            if (p.Contains("music") || p.Contains("audio")) return "#FF7C3AED";
            string[] palette = new string[] { "#FF2563EB", "#FF7C3AED", "#FF0891B2", "#FF059669", "#FFD97706", "#FFE11D48", "#FF4F46E5" };
            int h = Math.Abs(p.GetHashCode());
            return palette[h % palette.Length];
        }

        public void RememberRecentTrack(string remotePath)
        {
            if (string.IsNullOrWhiteSpace(remotePath)) return;
            if (AudioRecentTracks == null) AudioRecentTracks = new List<string>();
            string clean = remotePath.Trim();
            AudioRecentTracks.RemoveAll(delegate(string s) { return string.Equals(s, clean, StringComparison.OrdinalIgnoreCase); });
            AudioRecentTracks.Insert(0, clean);
            while (AudioRecentTracks.Count > 10) AudioRecentTracks.RemoveAt(AudioRecentTracks.Count - 1);
        }

        public void RememberHost(string host)
        {
            if (string.IsNullOrWhiteSpace(host)) return;
            string clean = host.Trim();
            History.RemoveAll(delegate(string s) { return string.Equals(s, clean, StringComparison.OrdinalIgnoreCase); });
            History.Insert(0, clean);
            while (History.Count > 4) History.RemoveAt(History.Count - 1);
        }
    }

    public static class ConfigStore
    {
        private static readonly object SyncLock = new object();
        [ThreadStatic] private static JavaScriptSerializer _tlsSer;
        private static JavaScriptSerializer GetSer() { if (_tlsSer == null) _tlsSer = new JavaScriptSerializer { MaxJsonLength = 4 * 1024 * 1024 }; return _tlsSer; }

        public static AppConfig Load(string filePath)
        {
            AppConfig cfg = new AppConfig();
            try
            {
                if (File.Exists(filePath))
                {
                    string json = File.ReadAllText(filePath, Encoding.UTF8);
                    JavaScriptSerializer ser = GetSer();
                    AppConfig loaded = ser.Deserialize<AppConfig>(json);
                    if (loaded != null) cfg = loaded;
                }
            }
            catch
            {
                cfg = new AppConfig();
            }
            cfg.Normalize();
            return cfg;
        }

        public static bool SaveAtomic(string filePath, AppConfig cfg)
        {
            if (cfg == null || string.IsNullOrEmpty(filePath)) return false;
            lock (SyncLock)
            {
                try
                {
                    cfg.Normalize();
                    string dir = Path.GetDirectoryName(filePath);
                    if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);

                    JavaScriptSerializer ser = GetSer();
                    ser.MaxJsonLength = 4 * 1024 * 1024;
                    string json = ser.Serialize(cfg);
                    string tmp = filePath + ".tmp";
                    File.WriteAllText(tmp, json, new UTF8Encoding(false));
                    if (File.Exists(filePath))
                    {
                        try { File.Replace(tmp, filePath, null); }
                        catch { File.Copy(tmp, filePath, true); File.Delete(tmp); }
                    }
                    else
                    {
                        File.Move(tmp, filePath);
                    }
                    if (cfg.AutoBackupToAppData)
                    {
                        UserDataPaths.BackupConfigToAppData(filePath);
                    }
                    return true;
                }
                catch
                {
                    return false;
                }
            }
        }
    }
}
