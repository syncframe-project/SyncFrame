using System;
using System.Text;
using System.Text.RegularExpressions;

namespace SyncFrame.Services
{
    /// <summary>
    /// Precision OTP / 2FA verification code detector for Persian & English notifications.
    /// Normalizes Persian/Arabic digits and filters out currency, card digits, years, postal/tracking/coupon codes & URLs.
    /// </summary>
    public static class OtpDetector
    {
        private static readonly Regex RxUrl = new Regex(@"(?:https?://|www\.)\S+", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex RxAnnounce = new Regex(
            @"(?i)(?:\b(?:otp|2fa|pin|code|passcode|verification|verify|one[- ]time|auth(?:entication)?|security|login|confirm(?:ation)?)\b|کد|رمز|پویا|تایید|تأیید|ورود|احراز|محرمانه|یکبارمصرف|یک‌بارمصرف|اعتبارسنجی)",
            RegexOptions.Compiled);
        private static readonly Regex RxNotOtp = new Regex(
            @"(?i)(?:\b(?:coupon|promo|discount|voucher|tracking|order|postal|zip|price|amount|balance|ref(?:erence)?)\b|تخفیف|کوپن|رهگیری|پیگیری|سفارش|پستی|مبلغ|موجودی|واریز|برداشت|مانده|کارت)",
            RegexOptions.Compiled);
        private static readonly Regex RxNumber = new Regex(@"(?<![\w.,:/+*-])(?:G-)?(\d{3}[ -]\d{3}|\d{4}[ -]\d{4}|\d{4,8})(?![\w/+*]|[.,:-]\d)", RegexOptions.Compiled);
        private static readonly Regex RxMoneyAfter = new Regex(@"^\s*(?:ریال|تومان|تومن|irr|irt|usd|eur|gbp|tl|try|[$€£₺])", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex RxMoneyBefore = new Regex(@"(?:[$€£₺]|مبلغ\s*[:#]?\s*)$", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex RxCardBefore = new Regex(@"(?:\*+|•+|x{3,}|شماره\s*کارت|ending\s+in)\s*[:#-]?\s*$", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex RxYear = new Regex(@"^(?:13\d\d|14\d\d|19\d\d|20\d\d)$", RegexOptions.Compiled);

        public static string NormalizeDigits(string input)
        {
            if (string.IsNullOrEmpty(input)) return "";
            StringBuilder sb = new StringBuilder(input.Length);
            for (int i = 0; i < input.Length; i++)
            {
                char ch = input[i];
                if (ch >= '\u06F0' && ch <= '\u06F9') sb.Append((char)('0' + (ch - '\u06F0')));
                else if (ch >= '\u0660' && ch <= '\u0669') sb.Append((char)('0' + (ch - '\u0660')));
                else sb.Append(ch);
            }
            return sb.ToString();
        }

        public static string ExtractFirstUrl(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return "";
            Match m = RxUrl.Match(text);
            if (!m.Success) return "";
            string url = m.Value.TrimEnd('.', ',', ';', ':', '!', '?', ')', ']', '،', '؛');
            if (url.StartsWith("www.", StringComparison.OrdinalIgnoreCase)) url = "https://" + url;
            return url;
        }

        public static string FindOtp(string title, string body)
        {
            string combined = ((title ?? "") + "\n" + (body ?? "")).Trim();
            if (combined.Length < 4) return null;
            if (combined.Length > 1000) combined = combined.Substring(0, 1000);

            combined = NormalizeDigits(combined);
            combined = RxUrl.Replace(combined, " ");

            MatchCollection kwMatches = RxAnnounce.Matches(combined);
            if (kwMatches.Count == 0) return null;

            MatchCollection numMatches = RxNumber.Matches(combined);
            if (numMatches.Count == 0) return null;

            string bestCode = null;
            int bestDist = int.MaxValue;

            for (int i = 0; i < numMatches.Count; i++)
            {
                Match nm = numMatches[i];
                string digitsOnly = nm.Groups[1].Value.Replace(" ", "").Replace("-", "");
                if (digitsOnly.Length < 4 || digitsOnly.Length > 8) continue;

                // Reject years unless explicitly prefixed with G-
                if (!nm.Value.StartsWith("G-") && digitsOnly.Length == 4 && RxYear.IsMatch(digitsOnly)) continue;

                int start = nm.Index;
                int end = nm.Index + nm.Length;
                string before = combined.Substring(Math.Max(0, start - 32), Math.Min(32, start));
                string after = combined.Substring(end, Math.Min(24, combined.Length - end));

                if (RxMoneyAfter.IsMatch(after) || RxMoneyBefore.IsMatch(before) || RxCardBefore.IsMatch(before)) continue;

                // Check proximity to an announcement word (within 65 chars) and ensure no disqualifying context right before it
                string localWindow = combined.Substring(Math.Max(0, start - 40), Math.Min(combined.Length - Math.Max(0, start - 40), 80));
                if (RxNotOtp.IsMatch(before)) continue;

                int minDist = int.MaxValue;
                for (int k = 0; k < kwMatches.Count; k++)
                {
                    Match kw = kwMatches[k];
                    int dist = (kw.Index + kw.Length <= start) ? (start - (kw.Index + kw.Length)) : (kw.Index >= end ? (kw.Index - end) : 0);
                    if (dist < minDist) minDist = dist;
                }

                if (minDist <= 65 && minDist < bestDist)
                {
                    // Prefer 5-6 digit codes over distant 4-digit numbers
                    bestDist = minDist;
                    bestCode = digitsOnly;
                }
            }
            return bestCode;
        }
    }
}
