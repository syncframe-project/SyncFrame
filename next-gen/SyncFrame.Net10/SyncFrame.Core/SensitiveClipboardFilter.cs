using System.Text.RegularExpressions;

namespace SyncFrame.Core;

public static partial class SensitiveClipboardFilter
{
    private static readonly HashSet<string> SensitiveProcesses = new(StringComparer.OrdinalIgnoreCase)
    {
        "keepass", "keepassxc", "bitwarden", "1password", "dashlane",
        "enpass", "roboform", "lastpass", "protonpass", "nordpass", "passbolt"
    };

    [GeneratedRegex(@"-----BEGIN\s+[A-Z0-9\s]*PRIVATE KEY-----")]
    private static partial Regex RxPrivateKey();

    [GeneratedRegex(@"\b(?:sk-[A-Za-z0-9_\-]{20,}|ghp_[A-Za-z0-9]{30,}|gho_[A-Za-z0-9]{30,}|github_pat_[A-Za-z0-9_]{30,}|AIza[0-9A-Za-z_\-]{30,}|AKIA[0-9A-Z]{16}|xox[baprs]-[0-9A-Za-z\-]{18,}|eyJ[A-Za-z0-9_\-]{15,}\.eyJ[A-Za-z0-9_\-]{15,}\.[A-Za-z0-9_\-]{15,})\b")]
    private static partial Regex RxApiToken();

    [GeneratedRegex(@"(?<!\d)(?:\d[ -]?){13,19}(?!\d)")]
    private static partial Regex RxCardCandidate();

    [GeneratedRegex(@"(?:code|otp|pin|verify|verification|passcode|رمز|کد|تایید|تأیید)[^\d]{0,24}(\d{4,8})\b", RegexOptions.IgnoreCase)]
    private static partial Regex RxOtp();

    public static bool IsSensitiveProcessName(string? procName)
    {
        if (string.IsNullOrWhiteSpace(procName)) return false;
        string clean = procName.Trim();
        if (clean.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            clean = clean[..^4];
        return SensitiveProcesses.Contains(clean);
    }

    public static bool PassesLuhn(string digits)
    {
        if (digits.Length is < 13 or > 19) return false;
        int sum = 0;
        bool dbl = false;
        for (int i = digits.Length - 1; i >= 0; i--)
        {
            char ch = digits[i];
            if (ch is < '0' or > '9') return false;
            int d = ch - '0';
            if (dbl) { d *= 2; if (d > 9) d -= 9; }
            sum += d;
            dbl = !dbl;
        }
        return (sum % 10) == 0;
    }

    public static double ComputeShannonEntropy(string s)
    {
        if (string.IsNullOrEmpty(s)) return 0.0;
        var freq = new Dictionary<char, int>();
        foreach (char c in s) freq[c] = freq.GetValueOrDefault(c) + 1;
        double ent = 0.0;
        double len = s.Length;
        foreach (int cnt in freq.Values)
        {
            double p = cnt / len;
            ent -= p * Math.Log2(p);
        }
        return ent;
    }

    public static bool IsSensitiveText(string? text, out string reason)
    {
        reason = "";
        if (string.IsNullOrWhiteSpace(text)) return false;
        string t = text.Trim();

        if (RxPrivateKey().IsMatch(t)) { reason = "PrivateKey"; return true; }
        if (RxApiToken().IsMatch(t)) { reason = "ApiToken"; return true; }

        foreach (Match m in RxCardCandidate().Matches(t))
        {
            string digits = new(m.Value.Where(char.IsAsciiDigit).ToArray());
            if (digits.Length is >= 13 and <= 19 && PassesLuhn(digits))
            {
                reason = "PaymentCard";
                return true;
            }
        }

        if (t.Length is >= 12 and <= 64 && !t.Any(char.IsWhiteSpace) &&
            !t.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
            !t.StartsWith("https://", StringComparison.OrdinalIgnoreCase) &&
            !t.Contains(":\\", StringComparison.Ordinal) &&
            !t.StartsWith("/sdcard", StringComparison.OrdinalIgnoreCase))
        {
            bool hasL = t.Any(c => c is >= 'a' and <= 'z');
            bool hasU = t.Any(c => c is >= 'A' and <= 'Z');
            bool hasD = t.Any(char.IsAsciiDigit);
            bool hasS = t.Any(c => !char.IsAsciiLetterOrDigit(c));
            int classes = (hasL ? 1 : 0) + (hasU ? 1 : 0) + (hasD ? 1 : 0) + (hasS ? 1 : 0);
            if (classes >= 3 && hasS && ComputeShannonEntropy(t) >= 3.75)
            {
                reason = "HighEntropySecret";
                return true;
            }
        }
        return false;
    }

    public static string? ExtractOtp(string? title, string? body)
    {
        string combined = NormalizePersianDigits($"{title} {body}");
        var m = RxOtp().Match(combined);
        return m.Success ? m.Groups[1].Value : null;
    }

    public static string NormalizePersianDigits(string s)
    {
        if (string.IsNullOrEmpty(s)) return "";
        char[] arr = s.ToCharArray();
        for (int i = 0; i < arr.Length; i++)
        {
            if (arr[i] is >= '\u06F0' and <= '\u06F9') arr[i] = (char)('0' + (arr[i] - '\u06F0'));
            else if (arr[i] is >= '\u0660' and <= '\u0669') arr[i] = (char)('0' + (arr[i] - '\u0660'));
        }
        return new string(arr);
    }
}
