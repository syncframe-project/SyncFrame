using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace SyncFrame.Core.Models
{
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

    public class AppConfig
    {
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
        public string AudioRoute { get; set; }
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
        public Dictionary<string, DeviceProfileEntry> DeviceProfiles { get; set; }
        public Dictionary<string, SavedWindowPos> WinPositions { get; set; }

        public AppConfig()
        {
            ConfigVersion = 7;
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
            AudioRoute = "PC";
            WebcamFacing = "back";
            WebcamSize = "1920x1080";
            WebcamFps = 30;
            WebcamBorderless = false;
            WebcamObsAuto = false;
            AudioMusicRoot = "AUTO";
            AudioPlayOnPc = true;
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
            DeviceProfiles = new Dictionary<string, DeviceProfileEntry>(StringComparer.OrdinalIgnoreCase);
            WinPositions = new Dictionary<string, SavedWindowPos>(StringComparer.OrdinalIgnoreCase);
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
            if (Lang != "FA" && Lang != "EN") Lang = "EN";
            if (Theme != "Glass" && Theme != "Material") Theme = "Glass";
            if (string.IsNullOrEmpty(SeedHex) || !SeedHex.StartsWith("#") || SeedHex.Length != 7) SeedHex = "#6750A4";
            if (Quality != "Auto" && Quality != "Low" && Quality != "Balanced" && Quality != "High") Quality = "Auto";
            if (DefaultPort < 1024 || DefaultPort > 65535) DefaultPort = 5555;
            if (MirrorDockEdge != "Left" && MirrorDockEdge != "Right" && MirrorDockEdge != "Top" && MirrorDockEdge != "Bottom") MirrorDockEdge = "Right";
            if (string.IsNullOrEmpty(DeskProfile)) DeskProfile = "1920x1080/160";
            if (DeskBarPos != "Top" && DeskBarPos != "Bottom") DeskBarPos = "Top";
            if (WebcamFacing != "front" && WebcamFacing != "back") WebcamFacing = "back";
            if (string.IsNullOrEmpty(WebcamSize)) WebcamSize = "1920x1080";
            if (WebcamFps != 24 && WebcamFps != 30 && WebcamFps != 60) WebcamFps = 30;
            if (string.IsNullOrWhiteSpace(AudioMusicRoot)) AudioMusicRoot = "AUTO";
            if (string.IsNullOrWhiteSpace(AudioPcPlayer)) AudioPcPlayer = "BuiltIn";
            if (AudioPhonePlayerPkg == null) AudioPhonePlayerPkg = "";
            if (AudioRoute != "PC" && AudioRoute != "Phone" && AudioRoute != "Both") AudioRoute = "PC";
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

        public static AppConfig Load(string filePath)
        {
            AppConfig cfg = new AppConfig();
            try
            {
                if (File.Exists(filePath))
                {
                    string json = File.ReadAllText(filePath, Encoding.UTF8);
                    JavaScriptSerializer ser = new JavaScriptSerializer();
                    ser.MaxJsonLength = 4 * 1024 * 1024;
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

                    JavaScriptSerializer ser = new JavaScriptSerializer();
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
