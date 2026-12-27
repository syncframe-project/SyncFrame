using System.Globalization;
using System.Text.RegularExpressions;

namespace SyncFrame.Core;

public sealed record LyricLine(double TimeSec, string PrimaryText, string SecondaryText);

public static partial class LrcBilingualParser
{
    [GeneratedRegex(@"\[(\d{1,3}):(\d{2})(?:[.:](\d{1,3}))?\]")]
    private static partial Regex RxTimestamp();

    [GeneratedRegex(@"<\d{1,3}:\d{2}(?:[.:]\d{1,3})?>")]
    private static partial Regex RxEnhancedWordTag();

    public static bool ContainsPersian(string? s)
    {
        if (string.IsNullOrEmpty(s)) return false;
        foreach (char c in s)
        {
            if (c is >= '\u0600' and <= '\u06FF' or >= '\uFB50' and <= '\uFDFF' or >= '\uFE70' and <= '\uFEFF')
                return true;
        }
        return false;
    }

    public static string CleanInvisibleMarks(string raw)
    {
        if (string.IsNullOrEmpty(raw)) return "";
        return raw.Replace("\uFEFF", "").Replace("\u200E", "").Replace("\u200F", "")
                  .Replace("\u202A", "").Replace("\u202B", "").Replace("\u202C", "");
    }

    public static List<LyricLine> Parse(string? rawLrc)
    {
        var result = new List<LyricLine>();
        if (string.IsNullOrWhiteSpace(rawLrc)) return result;

        string cleaned = CleanInvisibleMarks(rawLrc);
        var entries = new List<(double Time, string Text, int Order)>();
        int ord = 0;

        foreach (string rawLine in cleaned.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            string line = rawLine.Trim();
            if (line.Length == 0) continue;
            var matches = RxTimestamp().Matches(line);
            if (matches.Count == 0) continue;

            string text = RxTimestamp().Replace(line, "");
            text = RxEnhancedWordTag().Replace(text, "").Trim();
            if (string.IsNullOrWhiteSpace(text)) continue;

            foreach (Match m in matches)
            {
                int min = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
                int sec = int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture);
                double frac = 0.0;
                if (m.Groups[3].Success)
                {
                    string f = m.Groups[3].Value;
                    frac = f.Length == 3 ? int.Parse(f, CultureInfo.InvariantCulture) / 1000.0
                         : f.Length == 2 ? int.Parse(f, CultureInfo.InvariantCulture) / 100.0
                         : int.Parse(f, CultureInfo.InvariantCulture) / 10.0;
                }
                entries.Add((min * 60.0 + sec + frac, text, ord++));
            }
        }

        if (entries.Count == 0) return result;
        entries.Sort((a, b) => Math.Abs(a.Time - b.Time) > 1e-6 ? a.Time.CompareTo(b.Time) : a.Order.CompareTo(b.Order));

        // Merge simultaneous or near-simultaneous (<= 1.2s) Persian + Original bilingual pairs cleanly (Persian on TOP)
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
                result.Add(new LyricLine(a.Time, aFa ? a.Text : b.Text, aFa ? b.Text : a.Text));
            }
            else if (a.Text.Contains('|'))
            {
                string[] sp = a.Text.Split('|', 2, StringSplitOptions.TrimEntries);
                bool p0Fa = ContainsPersian(sp[0]);
                result.Add(new LyricLine(a.Time, p0Fa ? sp[0] : sp[1], p0Fa ? sp[1] : sp[0]));
            }
            else
            {
                result.Add(new LyricLine(a.Time, a.Text, ""));
            }
        }

        return result;
    }
}
