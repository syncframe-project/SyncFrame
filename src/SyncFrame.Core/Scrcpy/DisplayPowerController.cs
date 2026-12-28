using System.Text;
using System.Text.RegularExpressions;

namespace SyncFrame.Core;

public sealed record DisplayPowerReading(string Wakefulness, string DisplayState, bool IsKeyguardLocked)
{
    public bool? IsAwake => Wakefulness.ToLowerInvariant() switch
    {
        "awake" or "dreaming" => true,
        "asleep" or "dozing" => false,
        _ => null
    };

    public bool? IsPanelOn => DisplayState.ToUpperInvariant() switch
    {
        "ON" or "ON_SUSPEND" => true,
        "OFF" or "DOZE" or "DOZE_SUSPEND" => false,
        _ => null
    };
}

public sealed record PhoneOriginalSettingsSnapshot(
    bool Captured,
    string AutoRotate,
    string UserRotation,
    string ScreenTimeout,
    string StayOnPlugged,
    string Brightness);

/// <summary>
/// Zero-Footprint Phone-Safe Display Power Controller (.NET 10):
/// Captures pre-session Android settings, strictly NEVER wakes or flashes a PIN-locked phone (HyperOS / Android 16-17 fix),
/// skips keep-awake pulses during active audio playback, and restores ONLY drifted settings on disconnect.
/// </summary>
public static partial class DisplayPowerController
{
    [GeneratedRegex(@"mWakefulness\s*=\s*(\w+)", RegexOptions.IgnoreCase)]
    private static partial Regex RxWakefulness();

    [GeneratedRegex(@"Display Power:\s*state\s*=\s*(\w+)", RegexOptions.IgnoreCase)]
    private static partial Regex RxDisplayState();

    [GeneratedRegex(@"(?:isStatusBarKeyguard|mShowingLockscreen|isKeyguardLocked)\s*=\s*true", RegexOptions.IgnoreCase)]
    private static partial Regex RxKeyguardLocked();

    public static DisplayPowerReading ParsePowerState(string? dumpsysOutput)
    {
        if (string.IsNullOrWhiteSpace(dumpsysOutput))
            return new DisplayPowerReading("", "", false);
        var mw = RxWakefulness().Match(dumpsysOutput);
        var md = RxDisplayState().Match(dumpsysOutput);
        bool locked = RxKeyguardLocked().IsMatch(dumpsysOutput);
        return new DisplayPowerReading(
            mw.Success ? mw.Groups[1].Value.Trim() : "",
            md.Success ? md.Groups[1].Value.Trim() : "",
            locked);
    }

    public static bool ShouldSkipBackgroundHeartbeat(DisplayPowerReading reading, bool isMediaPlaying)
    {
        // NEVER touch an asleep or PIN-locked phone on background heartbeat!
        if (reading.IsKeyguardLocked || reading.IsAwake == false) return true;
        return isMediaPlaying;
    }

    public static PhoneOriginalSettingsSnapshot ParseOriginalSettings(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return new PhoneOriginalSettingsSnapshot(false, "", "", "", "", "");

        string Pick(string key)
        {
            var m = Regex.Match(raw, $@"(?m)^{key}=([0-9]+)");
            return m.Success ? m.Groups[1].Value : "";
        }

        string ar = Pick("AR");
        string ur = Pick("UR");
        string to = Pick("TO");
        string so = Pick("SO");
        string br = Pick("BR");
        bool any = !string.IsNullOrEmpty(ar) || !string.IsNullOrEmpty(to) || !string.IsNullOrEmpty(so);
        return new PhoneOriginalSettingsSnapshot(any, ar, ur, to, so, br);
    }

    public static string BuildRestoreDriftedCommand(PhoneOriginalSettingsSnapshot before, PhoneOriginalSettingsSnapshot after)
    {
        if (!before.Captured) return "";
        var sb = new StringBuilder();
        if (!string.IsNullOrEmpty(before.AutoRotate) && before.AutoRotate != after.AutoRotate)
            sb.Append($"settings put system accelerometer_rotation {before.AutoRotate} 2>/dev/null; ");
        if (!string.IsNullOrEmpty(before.UserRotation) && before.UserRotation != after.UserRotation)
            sb.Append($"settings put system user_rotation {before.UserRotation} 2>/dev/null; ");
        if (!string.IsNullOrEmpty(before.ScreenTimeout) && before.ScreenTimeout != after.ScreenTimeout)
            sb.Append($"settings put system screen_off_timeout {before.ScreenTimeout} 2>/dev/null; ");
        if (!string.IsNullOrEmpty(before.StayOnPlugged) && before.StayOnPlugged != after.StayOnPlugged)
            sb.Append($"settings put global stay_on_while_plugged_in {before.StayOnPlugged} 2>/dev/null; ");
        if (!string.IsNullOrEmpty(before.Brightness) && before.Brightness != after.Brightness)
            sb.Append($"settings put system screen_brightness {before.Brightness} 2>/dev/null; ");
        return sb.ToString().Trim();
    }
}
