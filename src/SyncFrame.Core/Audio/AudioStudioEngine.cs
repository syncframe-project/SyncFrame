using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace SyncFrame.Core;

public sealed record LyricWordSpan(double TimeSec, string Word);
public sealed record LyricLine(double TimeSec, string PrimaryText, string SecondaryText, IReadOnlyList<LyricWordSpan>? WordSpans = null);

public sealed record ParametricEqPreset(
    string Id,
    string Name,
    string TargetProfile,
    double[] BandGainsDb) // 10 bands: 31, 62, 125, 250, 500, 1k, 2k, 4k, 8k, 16k Hz
{
    public static readonly int[] FrequenciesHz = [31, 62, 125, 250, 500, 1000, 2000, 4000, 8000, 16000];
}

public sealed record AudioStudioSettings(
    bool WasapiExclusiveBitPerfect = false,
    string ActiveEqPresetId = "flat",
    double[]? CustomBandGainsDb = null,
    bool OfflineLyricsCacheEnabled = true);

/// <summary>
/// Audiophile 2.0 Core Engine (.NET 10):
/// - 10-Band Parametric Equalizer with curated Headphone / IEM / Vocal / Bass presets (clamped safely to [-12..+12 dB]).
/// - Enhanced LRC word-by-word karaoke timing parser + simultaneous English/Persian bilingual line alignment (Persian on TOP).
/// - Zero-latency disk-backed Offline Bilingual Lyrics Cache!
/// </summary>
public static partial class AudioStudioEngine
{
    public static readonly IReadOnlyList<ParametricEqPreset> BuiltInEqPresets =
    [
        new("flat", "Reference Flat", "Bit-Perfect Neutral", [0, 0, 0, 0, 0, 0, 0, 0, 0, 0]),
        new("iem_harman", "Harman IEM Studio", "In-Ear Monitors (e.g. Wan'er 2 / Balanced IEM)", [2.0, 2.5, 1.0, -0.5, 0.0, 0.5, 1.5, 2.0, 1.0, 0.5]),
        new("vocal_persian", "Vocal & Acoustic", "Persian Vocal / Acoustic Clarity", [-1.0, 0.0, 0.5, 1.0, 2.0, 2.5, 2.0, 1.0, 0.5, 0.0]),
        new("deep_bass", "Sub-Bass Punch", "Pop / Electronic Warmth", [4.5, 4.0, 2.5, 0.5, -0.5, 0.0, 0.5, 1.5, 2.0, 1.5]),
        new("late_night", "Late Night Smooth", "Low-Volume Fatigue-Free Listening", [2.0, 1.5, 0.5, 0.0, 0.5, 0.0, -1.0, -2.0, -2.5, -3.0]),
    ];

    [GeneratedRegex(@"\[(\d{1,3}):(\d{2})(?:[.:](\d{1,3}))?\]")]
    private static partial Regex RxTimestamp();

    [GeneratedRegex(@"<(\d{1,3}):(\d{2})(?:[.:](\d{1,3}))?>([^<\r\n]+)")]
    private static partial Regex RxEnhancedWordSpan();

    [GeneratedRegex(@"<\d{1,3}:\d{2}(?:[.:]\d{1,3})?>")]
    private static partial Regex RxEnhancedWordTag();

    public static ParametricEqPreset GetPreset(string? id)
        => BuiltInEqPresets.FirstOrDefault(p => string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase)) ?? BuiltInEqPresets[0];

    public static double[] NormalizeBandGains(double[]? bands)
    {
        double[] outBands = new double[10];
        if (bands is null) return outBands;
        for (int i = 0; i < Math.Min(10, bands.Length); i++)
            outBands[i] = Math.Clamp(Math.Round(bands[i], 1), -12.0, 12.0);
        return outBands;
    }

    public static bool ContainsPersian(string? s)
    {
        if (string.IsNullOrEmpty(s)) return false;
        foreach (char c in s)
            if (c is >= '\u0600' and <= '\u06FF' or >= '\uFB50' and <= '\uFDFF' or >= '\uFE70' and <= '\uFEFF')
                return true;
        return false;
    }

    public static List<LyricLine> ParseBilingualAndEnhancedLrc(string? rawLrc)
    {
        var result = new List<LyricLine>();
        if (string.IsNullOrWhiteSpace(rawLrc)) return result;

        string cleaned = rawLrc.Replace("\uFEFF", "").Replace("\u200E", "").Replace("\u200F", "");
        var entries = new List<(double Time, string Text, List<LyricWordSpan>? Words, int Order)>();
        int ord = 0;

        foreach (string rawLine in cleaned.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            string line = rawLine.Trim();
            var matches = RxTimestamp().Matches(line);
            if (matches.Count == 0) continue;

            string body = RxTimestamp().Replace(line, "").Trim();
            List<LyricWordSpan>? words = null;
            var wm = RxEnhancedWordSpan().Matches(body);
            if (wm.Count > 0)
            {
                words = new List<LyricWordSpan>(wm.Count);
                foreach (Match w in wm)
                {
                    double wt = ParseTimeParts(w.Groups[1].Value, w.Groups[2].Value, w.Groups[3].Success ? w.Groups[3].Value : null);
                    string wtxt = w.Groups[4].Value.Trim();
                    if (!string.IsNullOrEmpty(wtxt)) words.Add(new LyricWordSpan(wt, wtxt));
                }
            }

            string text = RxEnhancedWordTag().Replace(body, "").Trim();
            if (string.IsNullOrWhiteSpace(text)) continue;

            foreach (Match m in matches)
            {
                double tSec = ParseTimeParts(m.Groups[1].Value, m.Groups[2].Value, m.Groups[3].Success ? m.Groups[3].Value : null);
                entries.Add((tSec, text, words, ord++));
            }
        }

        if (entries.Count == 0) return result;
        entries.Sort((a, b) => Math.Abs(a.Time - b.Time) > 1e-6 ? a.Time.CompareTo(b.Time) : a.Order.CompareTo(b.Order));

        bool[] used = new bool[entries.Count];
        for (int i = 0; i < entries.Count; i++)
        {
            if (used[i]) continue;
            var a = entries[i];
            int pairIdx = -1;
            for (int j = i + 1; j < entries.Count; j++)
            {
                if (used[j]) continue;
                if (entries[j].Time - a.Time > 1.2) break;
                if (ContainsPersian(a.Text) != ContainsPersian(entries[j].Text))
                {
                    pairIdx = j;
                    break;
                }
            }

            if (pairIdx >= 0)
            {
                used[pairIdx] = true;
                var b = entries[pairIdx];
                bool aFa = ContainsPersian(a.Text);
                result.Add(new LyricLine(a.Time, aFa ? a.Text : b.Text, aFa ? b.Text : a.Text, a.Words ?? b.Words));
            }
            else if (a.Text.Contains('|'))
            {
                string[] sp = a.Text.Split('|', 2, StringSplitOptions.TrimEntries);
                bool p0Fa = ContainsPersian(sp[0]);
                result.Add(new LyricLine(a.Time, p0Fa ? sp[0] : sp[1], p0Fa ? sp[1] : sp[0], a.Words));
            }
            else
            {
                result.Add(new LyricLine(a.Time, a.Text, "", a.Words));
            }
        }
        return result;
    }

    public static string BuildLyricsCacheKey(string artist, string title)
    {
        string norm = $"{(artist ?? "").Trim().ToLowerInvariant()}|{(title ?? "").Trim().ToLowerInvariant()}";
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(norm)))[..16].ToLowerInvariant();
    }

    public static void SaveOfflineLyricsCache(string cacheDir, string artist, string title, string rawLrc)
    {
        if (string.IsNullOrWhiteSpace(cacheDir) || string.IsNullOrWhiteSpace(rawLrc)) return;
        Directory.CreateDirectory(cacheDir);
        string fp = Path.Combine(cacheDir, BuildLyricsCacheKey(artist, title) + ".lrc");
        File.WriteAllText(fp, rawLrc, Encoding.UTF8);
    }

    public static string? LoadOfflineLyricsCache(string cacheDir, string artist, string title)
    {
        if (string.IsNullOrWhiteSpace(cacheDir)) return null;
        string fp = Path.Combine(cacheDir, BuildLyricsCacheKey(artist, title) + ".lrc");
        return File.Exists(fp) ? File.ReadAllText(fp, Encoding.UTF8) : null;
    }

    private static double ParseTimeParts(string minS, string secS, string? fracS)
    {
        int min = int.Parse(minS, CultureInfo.InvariantCulture);
        int sec = int.Parse(secS, CultureInfo.InvariantCulture);
        double frac = 0.0;
        if (!string.IsNullOrEmpty(fracS))
        {
            frac = fracS.Length == 3 ? int.Parse(fracS, CultureInfo.InvariantCulture) / 1000.0
                 : fracS.Length == 2 ? int.Parse(fracS, CultureInfo.InvariantCulture) / 100.0
                 : int.Parse(fracS, CultureInfo.InvariantCulture) / 10.0;
        }
        return min * 60.0 + sec + frac;
    }
}
