namespace SyncFrame.Core;

public sealed record ScrcpyCapabilities(
    string Version = "5.2",
    bool HasUhid = true,
    bool HasNewDisplay = true,
    bool HasNoWindow = true,
    bool HasH265 = true,
    bool HasCameraSource = true,
    bool HasVdName = true,
    bool HasVdDesktopMode = true,
    bool HasNoVdDestroy = true,
    bool HasNoVdSysDec = true,
    bool HasKeepActive = true,
    bool HasFlexDisplay = true,
    bool HasDisplayImePolicy = true,
    bool HasGamepadUhid = true,
    bool HasPushTarget = true)
{
    public static ScrcpyCapabilities ParseFromHelp(string version, string helpText)
    {
        string h = helpText ?? "";
        return new ScrcpyCapabilities(
            Version: string.IsNullOrWhiteSpace(version) ? "5.2" : version.Trim(),
            HasUhid: h.Contains("--keyboard=", StringComparison.Ordinal),
            HasNewDisplay: h.Contains("--new-display", StringComparison.Ordinal),
            HasNoWindow: h.Contains("--no-window", StringComparison.Ordinal),
            HasH265: h.Contains("h265", StringComparison.Ordinal),
            HasCameraSource: h.Contains("--video-source", StringComparison.Ordinal),
            HasVdName: h.Contains("--vd-name", StringComparison.Ordinal),
            HasVdDesktopMode: h.Contains("--vd-desktop-mode", StringComparison.Ordinal),
            HasNoVdDestroy: h.Contains("--no-vd-destroy-content", StringComparison.Ordinal),
            HasNoVdSysDec: h.Contains("--no-vd-system-decorations", StringComparison.Ordinal),
            HasKeepActive: h.Contains("--keep-active", StringComparison.Ordinal),
            HasFlexDisplay: h.Contains("--flex-display", StringComparison.Ordinal),
            HasDisplayImePolicy: h.Contains("--display-ime-policy", StringComparison.Ordinal),
            HasGamepadUhid: h.Contains("--gamepad=", StringComparison.Ordinal),
            HasPushTarget: h.Contains("--push-target", StringComparison.Ordinal));
    }
}

public sealed record ScrcpyLaunchPlan(string Mode, string PrimaryArgs, string FallbackArgs, bool HideWindow, bool BoostAudioPriority);

public static class ScrcpyPlanBuilder
{
    public const string CompanionSharedDropDir = "/sdcard/Android/data/com.syncframe.link/files/shared/";

    public static ScrcpyLaunchPlan BuildDesktopPlan(string target, SyncSettingsState cfg, ScrcpyCapabilities sc, string profile = "1920x1080/160")
    {
        string conn = target.Contains(':') ? $"--tcpip={target}" : $"-s {target}";
        string awake = sc.HasKeepActive ? "--keep-active" : "--stay-awake";
        string vdName = sc.HasVdName ? " --vd-name=SyncFrame" : "";
        string vdDesk = (cfg.DeskVdDesktopMode && sc.HasVdDesktopMode) ? " --vd-desktop-mode" : "";
        string flex = sc.HasFlexDisplay ? " --flex-display" : "";
        string ime = sc.HasDisplayImePolicy ? " --display-ime-policy=local" : "";
        string codec = (cfg.UseH265 && sc.HasH265) ? "--video-codec=h265" : "--video-codec=h264";
        string kb = string.Equals(cfg.KeyboardMode, "SDK", StringComparison.OrdinalIgnoreCase)
            ? "--keyboard=sdk --prefer-text"
            : (sc.HasUhid ? "--keyboard=uhid" : "--keyboard=sdk --prefer-text");
        string gp = (cfg.GamingGamepadUhid && sc.HasGamepadUhid) ? " --gamepad=uhid" : "";
        string audio = cfg.AudioRoute == "Phone" ? " --no-audio" : (cfg.AudioRoute == "Both" ? " --audio-dup" : "");

        string primary = $"{conn} --new-display={profile}{vdName}{vdDesk}{flex}{ime} {codec} {awake}{gp}{audio} {kb}";
        string fallback = $"{conn} --new-display={profile} --video-codec=h264 {awake}{audio}";
        return new ScrcpyLaunchPlan("Desktop", primary, fallback, HideWindow: false, BoostAudioPriority: false);
    }

    public static ScrcpyLaunchPlan BuildAppWindowPlan(string target, string packageName, string appLabel, SyncSettingsState cfg, ScrcpyCapabilities sc, bool portrait = false)
    {
        string conn = target.Contains(':') ? $"--tcpip={target}" : $"-s {target}";
        string awake = sc.HasKeepActive ? "--keep-active" : "--stay-awake";
        string safeLabel = string.IsNullOrWhiteSpace(appLabel) ? packageName : appLabel.Replace("\"", "");
        string dim = portrait ? "544x904/240" : $"1280x760/{Math.Clamp(cfg.DexAppDpi, 100, 280)}";
        string flex = sc.HasFlexDisplay ? " --flex-display" : "";
        string iso = (sc.HasNoVdSysDec ? " --no-vd-system-decorations" : "") + (sc.HasDisplayImePolicy ? " --display-ime-policy=local" : "");
        string kb = string.Equals(cfg.KeyboardMode, "SDK", StringComparison.OrdinalIgnoreCase) ? " --keyboard=sdk --prefer-text" : " --keyboard=uhid";
        string gp = (cfg.GamingGamepadUhid && sc.HasGamepadUhid) ? " --gamepad=uhid" : "";
        string push = sc.HasPushTarget ? $" --push-target={CompanionSharedDropDir}" : "";
        string codec = (cfg.UseH265 && sc.HasH265) ? "--video-codec=h265" : "--video-codec=h264";

        string primary = $"{conn} --new-display={dim}{flex}{iso} --start-app={packageName} {codec} {awake}{kb}{gp}{push} --no-audio --window-title=\"{safeLabel} (SyncFrame)\"";
        string fallback = $"{conn} --new-display={dim}{iso} --start-app={packageName} --video-codec=h264 {awake} --no-audio --window-title=\"{safeLabel} (SyncFrame)\"";
        return new ScrcpyLaunchPlan("AppWindow", primary, fallback, HideWindow: false, BoostAudioPriority: false);
    }

    public static ScrcpyLaunchPlan BuildAudioStreamPlan(string target, SyncSettingsState cfg, string modeName = "DesktopAudio")
    {
        string conn = target.Contains(':') ? $"--tcpip={target}" : $"-s {target}";
        bool isWifi = target.Contains(':');
        string bufPrimary = isWifi ? "--audio-buffer=200 --audio-output-buffer=30" : "--audio-buffer=100 --audio-output-buffer=15";
        string bufFallback = isWifi ? "--audio-buffer=240 --audio-output-buffer=35" : "--audio-buffer=120 --audio-output-buffer=20";
        if (cfg.AudioRoute == "Both")
        {
            return new ScrcpyLaunchPlan(
                modeName,
                $"{conn} --no-video --no-window --no-control --audio-source=playback --audio-dup {bufPrimary}",
                $"{conn} --no-video --no-window --no-control --audio-source=playback --audio-dup --audio-codec=raw {bufFallback}",
                HideWindow: true,
                BoostAudioPriority: true);
        }
        return new ScrcpyLaunchPlan(
            modeName,
            $"{conn} --no-video --no-window --no-control --audio-source=output {bufPrimary}",
            $"{conn} --no-video --no-window --no-control --audio-source=output --audio-codec=raw {bufFallback}",
            HideWindow: true,
            BoostAudioPriority: true);
    }
}
