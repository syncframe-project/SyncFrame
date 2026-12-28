using System.Globalization;

namespace SyncFrame.Core;

public static class JalaliCalendarHelper
{
    private static readonly string[] PersianMonths =
        ["فروردین", "اردیبهشت", "خرداد", "تیر", "مرداد", "شهریور", "مهر", "آبان", "آذر", "دی", "بهمن", "اسفند"];

    private static readonly string[] PersianDays =
        ["یکشنبه", "دوشنبه", "سه‌شنبه", "چهارشنبه", "پنج‌شنبه", "جمعه", "شنبه"];

    public static string FormatJalaliFull(DateTime dt)
    {
        var pc = new PersianCalendar();
        int y = pc.GetYear(dt);
        int m = pc.GetMonth(dt);
        int d = pc.GetDayOfMonth(dt);
        string dow = PersianDays[(int)dt.DayOfWeek];
        return $"{dow} {d} {PersianMonths[m - 1]} {y}";
    }

    public static string FormatJalaliShort(DateTime dt)
    {
        var pc = new PersianCalendar();
        return $"{pc.GetYear(dt)}/{pc.GetMonth(dt):D2}/{pc.GetDayOfMonth(dt):D2}";
    }

    public static string FormatGregorianFull(DateTime dt)
        => dt.ToString("ddd, MMM dd, yyyy", CultureInfo.InvariantCulture);

    public sealed record CalendarDayCell(string DayText, bool IsToday, bool IsWeekend, bool IsCurrentMonth);

    public static (string MonthTitle, List<CalendarDayCell> Cells) BuildMonthGrid(int monthOffset, bool jalali)
    {
        var cells = new List<CalendarDayCell>(42);
        var today = DateTime.Today;

        if (jalali)
        {
            var pc = new PersianCalendar();
            int y = pc.GetYear(today);
            int m = pc.GetMonth(today) + monthOffset;
            while (m > 12) { m -= 12; y++; }
            while (m < 1) { m += 12; y--; }

            DateTime firstDay = pc.ToDateTime(y, m, 1, 0, 0, 0, 0);
            int daysInMonth = pc.GetDaysInMonth(y, m);
            // Persian week starts Saturday (Sat=0, Sun=1, ..., Fri=6)
            int startCol = ((int)firstDay.DayOfWeek + 1) % 7;
            for (int i = 0; i < startCol; i++) cells.Add(new CalendarDayCell("", false, i == 6, false));
            for (int d = 1; d <= daysInMonth; d++)
            {
                DateTime dt = pc.ToDateTime(y, m, d, 0, 0, 0, 0);
                int col = (startCol + d - 1) % 7;
                cells.Add(new CalendarDayCell(d.ToString(), dt.Date == today, col == 6, true));
            }
            while (cells.Count < 42) cells.Add(new CalendarDayCell("", false, false, false));
            return ($"{PersianMonths[m - 1]} {y}", cells);
        }
        else
        {
            DateTime target = new DateTime(today.Year, today.Month, 1).AddMonths(monthOffset);
            int daysInMonth = DateTime.DaysInMonth(target.Year, target.Month);
            int startCol = (int)target.DayOfWeek; // Sun=0..Sat=6
            for (int i = 0; i < startCol; i++) cells.Add(new CalendarDayCell("", false, i == 0 || i == 6, false));
            for (int d = 1; d <= daysInMonth; d++)
            {
                DateTime dt = new DateTime(target.Year, target.Month, d);
                int col = (startCol + d - 1) % 7;
                cells.Add(new CalendarDayCell(d.ToString(), dt.Date == today, col == 0 || col == 6, true));
            }
            while (cells.Count < 42) cells.Add(new CalendarDayCell("", false, false, false));
            return (target.ToString("MMMM yyyy", CultureInfo.InvariantCulture), cells);
        }
    }
}

/// <summary>
/// Live Phone-Safe Display Power Service (.NET 10):
/// Captures pre-session settings snapshot, powers off phone panel without putting CPU to sleep,
/// strictly guards locked HyperOS/Android 17 screens, and restores ONLY drifted settings on disconnect.
/// </summary>
public sealed class DisplayPowerService
{
    private readonly AdbClient _adb;
    private PhoneOriginalSettingsSnapshot _original = new(false, "", "", "", "", "");
    private bool _panelBlanked;

    public bool IsPanelBlanked => _panelBlanked;
    public DisplayPowerService(AdbClient adb) => _adb = adb;

    public async Task CaptureSnapshotAsync(string target, CancellationToken ct = default)
    {
        var (ok, raw) = await _adb.ShellAsync(target,
            "echo AR=$(settings get system accelerometer_rotation 2>/dev/null); " +
            "echo UR=$(settings get system user_rotation 2>/dev/null); " +
            "echo TO=$(settings get system screen_off_timeout 2>/dev/null); " +
            "echo SO=$(settings get global stay_on_while_plugged_in 2>/dev/null); " +
            "echo BR=$(settings get system screen_brightness 2>/dev/null)", ct);
        if (ok)
        {
            _original = DisplayPowerController.ParseOriginalSettings(raw);
            AppLogger.Info("DisplayPower", $"Captured phone settings snapshot (captured={_original.Captured})");
        }
    }

    public async Task<bool> ToggleScreenBlankAsync(string target, CancellationToken ct = default)
    {
        // When user explicitly requests WAKE (panel currently blanked), always restore panel immediately!
        if (_panelBlanked)
        {
            await _adb.ShellAsync(target, "cmd display power-on 0 2>/dev/null; input keyevent 224 2>/dev/null || true", ct);
            _panelBlanked = false;
            AppLogger.Info("DisplayPower", "Main panel restored/woken on user request");
            return false;
        }

        // Check real display state so manual phone screen-off is detected accurately
        var (okP, dump) = await _adb.ShellAsync(target, "dumpsys power 2>/dev/null | grep -E 'mWakefulness|Display Power|isStatusBarKeyguard|mShowingLockscreen' | head -n 12", ct);
        var reading = DisplayPowerController.ParsePowerState(okP ? dump : "");
        if (reading.IsPanelOn == false)
        {
            await _adb.ShellAsync(target, "cmd display power-on 0 2>/dev/null; input keyevent 224 2>/dev/null || true", ct);
            _panelBlanked = false;
            AppLogger.Info("DisplayPower", "Detected off panel — woke phone screen on user Space press");
            return false;
        }

        if (reading.IsKeyguardLocked)
        {
            AppLogger.Info("DisplayPower", "Phone is PIN-locked — keeping lockscreen untouched");
            return false;
        }

        await _adb.ShellAsync(target, "cmd display power-off 0 2>/dev/null || input keyevent 223", ct);
        _panelBlanked = true;
        AppLogger.Info("DisplayPower", "Main panel powered off cleanly via cmd display power-off 0");
        return true;
    }

    public async Task RestoreDriftedOnDisconnectAsync(string target, CancellationToken ct = default)
    {
        if (_panelBlanked)
        {
            await _adb.ShellAsync(target, "cmd display power-on 0 2>/dev/null || true", ct);
            _panelBlanked = false;
        }
        if (!_original.Captured) return;
        var (ok, raw) = await _adb.ShellAsync(target,
            "echo AR=$(settings get system accelerometer_rotation 2>/dev/null); " +
            "echo UR=$(settings get system user_rotation 2>/dev/null); " +
            "echo TO=$(settings get system screen_off_timeout 2>/dev/null); " +
            "echo SO=$(settings get global stay_on_while_plugged_in 2>/dev/null); " +
            "echo BR=$(settings get system screen_brightness 2>/dev/null)", ct);
        if (!ok) return;
        var current = DisplayPowerController.ParseOriginalSettings(raw);
        string restoreCmd = DisplayPowerController.BuildRestoreDriftedCommand(_original, current);
        if (!string.IsNullOrEmpty(restoreCmd))
        {
            await _adb.ShellAsync(target, restoreCmd, ct);
            AppLogger.Info("DisplayPower", "Restored drifted phone settings cleanly on disconnect.");
        }
    }
}

/// <summary>
/// 2-Way Clipboard Coordinator with Sensitive Guard, Action Chips &amp; 60s Automatic OTP Auto-Clear!
/// </summary>
public sealed class ClipboardSyncCoordinator : IDisposable
{
    private CancellationTokenSource? _otpTimerCts;
    public event Action<string, IReadOnlyList<ClipboardActionChip>>? SafeTextReceived;
    public event Action<string>? OtpDetected;
    public event Action? OtpClipboardExpired;

    public bool ProcessIncomingText(string text, bool filterEnabled, int otpAutoClearSec, out string blockedReason)
    {
        blockedReason = "";
        if (string.IsNullOrWhiteSpace(text)) return false;
        if (filterEnabled && SensitiveClipboardFilter.IsSensitiveText(text, out blockedReason))
        {
            AppLogger.Info("Clipboard", $"Blocked sensitive clipboard item ({blockedReason})");
            return false;
        }

        string? otp = SensitiveClipboardFilter.ExtractOtp("", text);
        if (!string.IsNullOrEmpty(otp))
        {
            OtpDetected?.Invoke(otp);
            ScheduleOtpClear(otpAutoClearSec);
        }

        var chips = SensitiveClipboardFilter.SuggestActionChips(text);
        SafeTextReceived?.Invoke(text, chips);
        return true;
    }

    private void ScheduleOtpClear(int seconds)
    {
        _otpTimerCts?.Cancel();
        _otpTimerCts?.Dispose();
        if (seconds <= 0) return;
        var cts = new CancellationTokenSource();
        _otpTimerCts = cts;
        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(Math.Clamp(seconds, 5, 300)), cts.Token);
                if (!cts.IsCancellationRequested) OtpClipboardExpired?.Invoke();
            }
            catch { }
        });
    }

    public void Dispose()
    {
        _otpTimerCts?.Cancel();
        _otpTimerCts?.Dispose();
    }
}
