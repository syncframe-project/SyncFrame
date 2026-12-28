using System.Text.RegularExpressions;

namespace SyncFrame.Core;

public sealed record AndroidAppEntry(string PackageName, string Label, bool IsSystem);

public static class MirrorAndWebcamPlans
{
    public static ScrcpyLaunchPlan BuildMirrorPlan(string target, SyncSettingsState cfg, ScrcpyCapabilities sc)
    {
        string conn = target.Contains(':') ? $"--tcpip={target}" : $"-s {target}";
        string scrOff = cfg.ScreenOff ? " --turn-screen-off" : "";
        string awake = sc.HasKeepActive ? " --keep-active" : " --stay-awake";
        string codec = (cfg.UseH265 && sc.HasH265) ? " --video-codec=h265" : " --video-codec=h264";
        string kb = string.Equals(cfg.KeyboardMode, "SDK", StringComparison.OrdinalIgnoreCase)
            ? " --keyboard=sdk --prefer-text"
            : (sc.HasUhid ? " --keyboard=uhid" : " --keyboard=sdk --prefer-text");
        string gp = (cfg.GamingGamepadUhid && sc.HasGamepadUhid) ? " --gamepad=uhid" : "";
        string audio = cfg.AudioRoute == "Phone" ? " --no-audio" : (cfg.AudioRoute == "Both" ? " --audio-dup" : "");
        string push = sc.HasPushTarget ? $" --push-target={ScrcpyPlanBuilder.CompanionSharedDropDir}" : "";

        string primary = $"{conn}{codec}{scrOff}{awake}{kb}{gp}{audio}{push} --window-title=\"SyncFrame Mirror\"";
        string fallback = $"{conn} --video-codec=h264{scrOff}{awake}{audio} --window-title=\"SyncFrame Mirror\"";
        return new ScrcpyLaunchPlan("Mirror", primary, fallback, HideWindow: false, BoostAudioPriority: false);
    }

    public static ScrcpyLaunchPlan BuildWebcamPlan(string target, string facing = "front", string size = "1920x1080", int fps = 30, bool recordMkv = false, string? outFile = null)
    {
        string conn = target.Contains(':') ? $"--tcpip={target}" : $"-s {target}";
        string safeFacing = string.Equals(facing, "back", StringComparison.OrdinalIgnoreCase) ? "back" : "front";
        string rec = (recordMkv && !string.IsNullOrWhiteSpace(outFile)) ? $" --record=\"{outFile}\"" : "";
        string primary = $"{conn} --video-source=camera --camera-facing={safeFacing} --camera-size={size} --camera-fps={Math.Clamp(fps, 15, 60)} --no-audio{rec} --window-title=\"SyncFrame Pro Webcam\"";
        string fallback = $"{conn} --video-source=camera --camera-facing={safeFacing} --no-audio --window-title=\"SyncFrame Pro Webcam\"";
        return new ScrcpyLaunchPlan("Webcam", primary, fallback, HideWindow: false, BoostAudioPriority: false);
    }

    public static List<AndroidAppEntry> ParseScrcpyListApps(string? rawOutput)
    {
        var list = new List<AndroidAppEntry>();
        if (string.IsNullOrWhiteSpace(rawOutput)) return list;
        foreach (string line in rawOutput.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            var m = Regex.Match(line.Trim(), @"^([*-])\s+(.+?)\s+([a-zA-Z0-9_]+(?:\.[a-zA-Z0-9_]+)+)$");
            if (m.Success)
            {
                bool isSys = m.Groups[1].Value == "*";
                string label = m.Groups[2].Value.Trim();
                string pkg = m.Groups[3].Value.Trim();
                list.Add(new AndroidAppEntry(pkg, FriendlyLabel(pkg, label), isSys));
            }
        }
        return list.OrderBy(a => a.Label, StringComparer.OrdinalIgnoreCase).ToList();
    }

    public static int ParseDisplayIdForPackage(string? dumpsysRaw, string targetPkg)
    {
        if (string.IsNullOrWhiteSpace(dumpsysRaw) || string.IsNullOrWhiteSpace(targetPkg)) return -1;
        int curDisp = -1;
        foreach (string ln in dumpsysRaw.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            var md = Regex.Match(ln, @"Display\s+#(\d+)");
            if (md.Success) { int.TryParse(md.Groups[1].Value, out curDisp); continue; }
            if (curDisp > 0 && ln.Contains(targetPkg, StringComparison.OrdinalIgnoreCase))
                return curDisp;
        }
        return -1;
    }

    private static string FriendlyLabel(string pkg, string rawLabel) => pkg.ToLowerInvariant() switch
    {
        "com.maxmpz.audioplayer" => "Poweramp",
        "com.facebook.katana" => "Facebook",
        "org.telegram.messenger" => "Telegram",
        "com.exteragram.messenger" => "exteraGram",
        _ => rawLabel
    };
}
