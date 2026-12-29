using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.IO;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace SyncFrame.Audio
{
    public static class LrcParser
    {
        private static readonly Regex RxStamp = new Regex(@"\[(\d{1,2}):(\d{2})(?:[.:](\d{1,3}))?\]", RegexOptions.Compiled);
        private static readonly Regex RxWordTag = new Regex(@"<(\d{1,2}):(\d{2})(?:[.:](\d{1,3}))?>", RegexOptions.Compiled);
        private static readonly Regex RxMetaTag = new Regex(@"^\[(?:ti|ar|al|by|offset|re|ve|length|id):", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex RxLeadingStamps = new Regex(@"^(?:\s*\[\d{1,2}:\d{2}(?:[.:]\d{1,3})?\])+", RegexOptions.Compiled);

        private struct IndexedLine
        {
            public int Order;
            public LrcLine Line;
        }

        private struct PairCandidate
        {
            public int OrigIdx;
            public int FaIdx;
            public double Dt;
        }

        public static bool ContainsPersian(string s)
        {
            if (string.IsNullOrEmpty(s)) return false;
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if ((c >= '\u0600' && c <= '\u06FF') ||
                    (c >= '\u0750' && c <= '\u077F') ||
                    (c >= '\uFB50' && c <= '\uFDFF') ||
                    (c >= '\uFE70' && c <= '\uFEFF'))
                {
                    return true;
                }
            }
            return false;
        }

        public static string DecodeLrcBytes(byte[] rawBytes)
        {
            if (rawBytes == null || rawBytes.Length == 0) return "";
            if (rawBytes.Length >= 3 && rawBytes[0] == 0xEF && rawBytes[1] == 0xBB && rawBytes[2] == 0xBF)
                return Encoding.UTF8.GetString(rawBytes, 3, rawBytes.Length - 3);
            if (rawBytes.Length >= 2 && rawBytes[0] == 0xFF && rawBytes[1] == 0xFE)
                return Encoding.Unicode.GetString(rawBytes, 2, rawBytes.Length - 2);
            if (rawBytes.Length >= 2 && rawBytes[0] == 0xFE && rawBytes[1] == 0xFF)
                return Encoding.BigEndianUnicode.GetString(rawBytes, 2, rawBytes.Length - 2);
            try
            {
                UTF8Encoding strictUtf8 = new UTF8Encoding(false, true);
                return strictUtf8.GetString(rawBytes);
            }
            catch
            {
                try { return Encoding.GetEncoding(1256).GetString(rawBytes); }
                catch { return Encoding.UTF8.GetString(rawBytes); }
            }
        }

        private static double ParseStampMatch(Match m)
        {
            int min = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
            int sec = int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture);
            double frac = 0.0;
            if (m.Groups[3].Success)
            {
                string fs = m.Groups[3].Value;
                double fv = double.Parse(fs, CultureInfo.InvariantCulture);
                frac = (fs.Length == 3) ? (fv / 1000.0) : ((fs.Length == 2) ? (fv / 100.0) : (fv / 10.0));
            }
            return (min * 60.0) + sec + frac;
        }

        private static int CountWords(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return 0;
            return s.Split(new char[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries).Length;
        }

        private static bool EndsSentence(string s)
        {
            if (string.IsNullOrEmpty(s)) return false;
            char c = s[s.Length - 1];
            return c == '.' || c == '?' || c == '!' || c == ',' || c == ';' || c == '\u061F' || c == '\u060C' || c == '\u061B';
        }

        private static void OrderPersianFirst(LrcLine ln)
        {
            if (ln == null || string.IsNullOrEmpty(ln.SecondaryText)) return;
            bool p1Fa = ContainsPersian(ln.PrimaryText);
            bool p2Fa = ContainsPersian(ln.SecondaryText);
            if (!p1Fa && p2Fa)
            {
                string tmp = ln.PrimaryText;
                ln.PrimaryText = ln.SecondaryText;
                ln.SecondaryText = tmp;
            }
        }

        private static void SplitInlineBilingual(string text, out string p1, out string p2)
        {
            p1 = text;
            p2 = "";
            string[] seps = new string[] { " | ", " // ", " / ", " — ", " – " };
            for (int s = 0; s < seps.Length; s++)
            {
                int idx = text.IndexOf(seps[s], StringComparison.Ordinal);
                if (idx > 0 && idx + seps[s].Length < text.Length)
                {
                    string a = text.Substring(0, idx).Trim();
                    string b = text.Substring(idx + seps[s].Length).Trim();
                    if (s < 2 || (ContainsPersian(a) != ContainsPersian(b)))
                    {
                        p1 = a;
                        p2 = b;
                        return;
                    }
                }
            }
        }

        public static List<LrcLine> Parse(string rawLrc)
        {
            List<IndexedLine> flat = new List<IndexedLine>();
            if (string.IsNullOrWhiteSpace(rawLrc)) return new List<LrcLine>();

            string sanitized = rawLrc.Replace("\uFEFF", "").Replace("\u200B", "").Replace("\u200E", "").Replace("\u200F", "");
            int seq = 0;
            int lastAddedCount = 0;
            string[] lines = sanitized.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < lines.Length; i++)
            {
                string ln = lines[i].Trim();
                if (ln.Length == 0 || RxMetaTag.IsMatch(ln)) continue;

                MatchCollection ms = RxStamp.Matches(ln);
                if (ms.Count == 0)
                {
                    // Un-timestamped translation line directly below a timestamped (possibly multi-timestamp chorus!) line:
                    // Attach to ALL entries produced by the immediately preceding timestamped line!
                    if (flat.Count > 0 && lastAddedCount > 0 && !ln.StartsWith("["))
                    {
                        string cleanCont = RxWordTag.Replace(ln, " ").Trim();
                        if (!string.IsNullOrWhiteSpace(cleanCont))
                        {
                            int startIdx = Math.Max(0, flat.Count - lastAddedCount);
                            for (int back = startIdx; back < flat.Count; back++)
                            {
                                LrcLine target = flat[back].Line;
                                if (string.IsNullOrEmpty(target.SecondaryText) &&
                                    ContainsPersian(cleanCont) != ContainsPersian(target.PrimaryText))
                                {
                                    target.SecondaryText = cleanCont;
                                    OrderPersianFirst(target);
                                }
                            }
                        }
                    }
                    lastAddedCount = 0;
                    continue;
                }

                // Distinguish leading chorus-repeat timestamps (`[00:10][01:10]Text`) vs inline word-timestamps (`[00:10]Last [00:10.4]night`)!
                Match leadM = RxLeadingStamps.Match(ln);
                MatchCollection leadStamps = leadM.Success ? RxStamp.Matches(leadM.Value) : null;
                string afterLead = leadM.Success ? ln.Substring(leadM.Length) : ln;

                if (leadStamps != null && leadStamps.Count > 0 && RxStamp.IsMatch(afterLead))
                {
                    string cleanedAll = RxStamp.Replace(ln, " ");
                    cleanedAll = RxWordTag.Replace(cleanedAll, " ");
                    cleanedAll = Regex.Replace(cleanedAll, @"\s+", " ").Trim();
                    if (!string.IsNullOrWhiteSpace(cleanedAll))
                    {
                        MatchCollection allMs = RxStamp.Matches(ln);
                        if (allMs.Count == 2)
                        {
                            string s1 = RxWordTag.Replace(ln.Substring(allMs[0].Index + allMs[0].Length, allMs[1].Index - (allMs[0].Index + allMs[0].Length)), " ").Trim();
                            string s2 = RxWordTag.Replace(ln.Substring(allMs[1].Index + allMs[1].Length), " ").Trim();
                            if (!string.IsNullOrWhiteSpace(s1) && !string.IsNullOrWhiteSpace(s2) && (ContainsPersian(s1) != ContainsPersian(s2)))
                            {
                                LrcLine pair = new LrcLine { TimeSec = ParseStampMatch(allMs[0]), PrimaryText = s1, SecondaryText = s2 };
                                OrderPersianFirst(pair);
                                flat.Add(new IndexedLine { Order = seq++, Line = pair });
                                lastAddedCount = 1;
                                continue;
                            }
                        }
                        string p1w, p2w;
                        SplitInlineBilingual(cleanedAll, out p1w, out p2w);
                        LrcLine wEntry = new LrcLine { TimeSec = ParseStampMatch(leadStamps[0]), PrimaryText = p1w, SecondaryText = p2w };
                        OrderPersianFirst(wEntry);
                        flat.Add(new IndexedLine { Order = seq++, Line = wEntry });
                        lastAddedCount = 1;
                        continue;
                    }
                }

                string text = RxStamp.Replace(ln, "");
                text = RxWordTag.Replace(text, " ");
                text = Regex.Replace(text, @"\s+", " ").Trim();
                if (string.IsNullOrWhiteSpace(text)) { lastAddedCount = 0; continue; }

                string p1, p2;
                SplitInlineBilingual(text, out p1, out p2);

                MatchCollection stampsToUse = (leadStamps != null && leadStamps.Count > 0) ? leadStamps : ms;
                lastAddedCount = 0;
                for (int k = 0; k < stampsToUse.Count; k++)
                {
                    LrcLine entry = new LrcLine { TimeSec = ParseStampMatch(stampsToUse[k]), PrimaryText = p1, SecondaryText = p2 };
                    OrderPersianFirst(entry);
                    flat.Add(new IndexedLine { Order = seq++, Line = entry });
                    lastAddedCount++;
                }
            }

            // Fallback: plain unsynchronized lyrics (pair alternating Original + Persian lines!)
            if (flat.Count == 0)
            {
                List<LrcLine> plain = new List<LrcLine>();
                for (int idxP = 0; idxP < lines.Length && plain.Count < 400; idxP++)
                {
                    string ln = RxWordTag.Replace(lines[idxP].Trim(), " ").Trim();
                    if (ln.Length == 0 || (ln.StartsWith("[") && ln.EndsWith("]"))) continue;
                    if (plain.Count > 0 && string.IsNullOrEmpty(plain[plain.Count - 1].SecondaryText) &&
                        ContainsPersian(ln) != ContainsPersian(plain[plain.Count - 1].PrimaryText))
                    {
                        plain[plain.Count - 1].SecondaryText = ln;
                        OrderPersianFirst(plain[plain.Count - 1]);
                    }
                    else
                    {
                        string p1, p2;
                        SplitInlineBilingual(ln, out p1, out p2);
                        LrcLine pl = new LrcLine { TimeSec = -1.0, PrimaryText = p1, SecondaryText = p2 };
                        OrderPersianFirst(pl);
                        plain.Add(pl);
                    }
                }
                return plain;
            }

            flat.Sort(delegate(IndexedLine a, IndexedLine b)
            {
                int cmp = a.Line.TimeSec.CompareTo(b.Line.TimeSec);
                return cmp != 0 ? cmp : a.Order.CompareTo(b.Order);
            });

            List<LrcLine> alreadyPaired = new List<LrcLine>();
            List<IndexedLine> origStream = new List<IndexedLine>();
            List<IndexedLine> faStream = new List<IndexedLine>();

            for (int i = 0; i < flat.Count; i++)
            {
                LrcLine l = flat[i].Line;
                if (!string.IsNullOrEmpty(l.SecondaryText))
                {
                    OrderPersianFirst(l);
                    alreadyPaired.Add(l);
                }
                else if (ContainsPersian(l.PrimaryText))
                {
                    faStream.Add(flat[i]);
                }
                else
                {
                    origStream.Add(flat[i]);
                }
            }

            // CRITICAL FIX: NEVER run word-by-word sentence merging on Persian translation stream (`faStream`)!
            // Short Persian lines (e.g. "بیا"، "آره"، "وای") falsely triggered word merging and dropped translations!
            List<LrcLine> origLines = DetectWordByWord(origStream) ? GroupWordsIntoSentences(ExtractLines(origStream)) : ExtractLines(origStream);
            List<LrcLine> faLines = ExtractLines(faStream);

            // GLOBAL MUTUAL-NEAREST TWO-STREAM BILINGUAL ALIGNMENT:
            // Sort all candidate (orig, fa) pairs within ±2.6s by smallest |dt| first so exact/closest pairs match
            // globally and an earlier line NEVER steals the next line's translation!
            List<LrcLine> result = new List<LrcLine>(alreadyPaired);
            if (origLines.Count > 0 && faLines.Count > 0)
            {
                List<PairCandidate> cands = new List<PairCandidate>();
                for (int i = 0; i < origLines.Count; i++)
                {
                    for (int j = 0; j < faLines.Count; j++)
                    {
                        double dt = Math.Abs(faLines[j].TimeSec - origLines[i].TimeSec);
                        if (dt <= 2.60)
                        {
                            cands.Add(new PairCandidate { OrigIdx = i, FaIdx = j, Dt = dt });
                        }
                    }
                }
                cands.Sort(delegate(PairCandidate a, PairCandidate b)
                {
                    int c = a.Dt.CompareTo(b.Dt);
                    if (c != 0) return c;
                    int c2 = a.OrigIdx.CompareTo(b.OrigIdx);
                    return c2 != 0 ? c2 : a.FaIdx.CompareTo(b.FaIdx);
                });

                bool[] origUsed = new bool[origLines.Count];
                bool[] faUsed = new bool[faLines.Count];
                for (int k = 0; k < cands.Count; k++)
                {
                    PairCandidate pc = cands[k];
                    if (origUsed[pc.OrigIdx] || faUsed[pc.FaIdx]) continue;
                    origUsed[pc.OrigIdx] = true;
                    faUsed[pc.FaIdx] = true;
                    LrcLine orig = origLines[pc.OrigIdx];
                    LrcLine fa = faLines[pc.FaIdx];
                    result.Add(new LrcLine
                    {
                        TimeSec = Math.Min(orig.TimeSec, fa.TimeSec),
                        PrimaryText = fa.PrimaryText,    // Persian ALWAYS on TOP!
                        SecondaryText = orig.PrimaryText // Original ALWAYS on BOTTOM!
                    });
                }

                for (int i = 0; i < origLines.Count; i++) { if (!origUsed[i]) result.Add(origLines[i]); }
                for (int j = 0; j < faLines.Count; j++) { if (!faUsed[j]) result.Add(faLines[j]); }
            }
            else
            {
                List<LrcLine> single = origLines.Count > 0 ? origLines : faLines;
                for (int i = 0; i < single.Count; i++)
                {
                    if (result.Count > 0 && string.IsNullOrEmpty(result[result.Count - 1].SecondaryText) &&
                        Math.Abs(single[i].TimeSec - result[result.Count - 1].TimeSec) <= 0.15)
                    {
                        result[result.Count - 1].SecondaryText = single[i].PrimaryText;
                        OrderPersianFirst(result[result.Count - 1]);
                    }
                    else
                    {
                        result.Add(single[i]);
                    }
                }
            }

            result.Sort(delegate(LrcLine a, LrcLine b) { return a.TimeSec.CompareTo(b.TimeSec); });
            return result;
        }

        private static List<LrcLine> ExtractLines(List<IndexedLine> src)
        {
            List<LrcLine> res = new List<LrcLine>(src.Count);
            for (int i = 0; i < src.Count; i++) res.Add(src[i].Line);
            return res;
        }

        private static bool DetectWordByWord(List<IndexedLine> flat)
        {
            if (flat == null || flat.Count < 8) return false;
            int oneWordCount = 0;
            int shortGapCount = 0;
            int totalWords = 0;
            for (int i = 0; i < flat.Count; i++)
            {
                int wc = CountWords(flat[i].Line.PrimaryText);
                totalWords += wc;
                if (wc <= 2 && string.IsNullOrEmpty(flat[i].Line.SecondaryText)) oneWordCount++;
                if (i > 0 && (flat[i].Line.TimeSec - flat[i - 1].Line.TimeSec) <= 0.90) shortGapCount++;
            }
            double avgWords = (double)totalWords / flat.Count;
            return avgWords <= 1.75 &&
                   ((double)oneWordCount / flat.Count) >= 0.70 &&
                   ((double)shortGapCount / (flat.Count - 1)) >= 0.60;
        }

        private static List<LrcLine> GroupWordsIntoSentences(List<LrcLine> words)
        {
            List<LrcLine> sentences = new List<LrcLine>();
            if (words.Count == 0) return sentences;

            StringBuilder curText = new StringBuilder();
            double startSec = words[0].TimeSec;
            double lastSec = words[0].TimeSec;
            int wordCount = 0;

            for (int i = 0; i < words.Count; i++)
            {
                LrcLine w = words[i];
                double gap = w.TimeSec - lastSec;
                bool shouldFlush = (wordCount > 0) && (
                    gap > 1.25 ||
                    EndsSentence(curText.ToString()) ||
                    wordCount >= 10 ||
                    (wordCount >= 6 && gap > 0.65)
                );

                if (shouldFlush)
                {
                    sentences.Add(new LrcLine { TimeSec = startSec, PrimaryText = curText.ToString().Trim(), SecondaryText = "" });
                    curText.Length = 0;
                    startSec = w.TimeSec;
                    wordCount = 0;
                }

                if (curText.Length > 0) curText.Append(' ');
                curText.Append(w.PrimaryText.Trim());
                wordCount += Math.Max(1, CountWords(w.PrimaryText));
                lastSec = w.TimeSec;
            }

            if (curText.Length > 0)
            {
                sentences.Add(new LrcLine { TimeSec = startSec, PrimaryText = curText.ToString().Trim(), SecondaryText = "" });
            }
            return sentences;
        }

        public static List<LrcWordSpan> ParseEnhancedWordSpans(string rawLineAfterMainStamp)
        {
            if (string.IsNullOrWhiteSpace(rawLineAfterMainStamp) || rawLineAfterMainStamp.IndexOf('<') < 0) return null;
            MatchCollection wm = RxWordTag.Matches(rawLineAfterMainStamp);
            if (wm.Count == 0) return null;
            List<LrcWordSpan> spans = new List<LrcWordSpan>();
            for (int i = 0; i < wm.Count; i++)
            {
                Match m = wm[i];
                int min, sec;
                if (!int.TryParse(m.Groups[1].Value, out min) || !int.TryParse(m.Groups[2].Value, out sec)) continue;
                double frac = 0.0;
                if (m.Groups[3].Success && m.Groups[3].Length > 0)
                {
                    int fv;
                    if (int.TryParse(m.Groups[3].Value, out fv))
                        frac = m.Groups[3].Length == 1 ? fv / 10.0 : (m.Groups[3].Length == 2 ? fv / 100.0 : fv / 1000.0);
                }
                int start = m.Index + m.Length;
                int end = (i + 1 < wm.Count) ? wm[i + 1].Index : rawLineAfterMainStamp.Length;
                string word = rawLineAfterMainStamp.Substring(start, Math.Max(0, end - start)).Trim();
                if (!string.IsNullOrEmpty(word))
                    spans.Add(new LrcWordSpan { TimeSec = min * 60.0 + sec + frac, Text = word });
            }
            return spans.Count > 0 ? spans : null;
        }

        private static string ComputeLyricsCacheKey(string artist, string title)
        {
            string raw = ((artist ?? "").Trim().ToLowerInvariant() + "|" + (title ?? "").Trim().ToLowerInvariant());
            using (SHA256 sha = SHA256.Create())
            {
                byte[] h = sha.ComputeHash(Encoding.UTF8.GetBytes(raw));
                StringBuilder sb = new StringBuilder(24);
                for (int i = 0; i < 12; i++) sb.Append(h[i].ToString("x2"));
                return sb.ToString();
            }
        }

        public static void SaveOfflineLyricsCache(string cacheDir, string artist, string title, string rawLrc)
        {
            if (string.IsNullOrWhiteSpace(cacheDir) || string.IsNullOrWhiteSpace(rawLrc) || string.IsNullOrWhiteSpace(title)) return;
            try
            {
                if (!Directory.Exists(cacheDir)) Directory.CreateDirectory(cacheDir);
                string fp = Path.Combine(cacheDir, ComputeLyricsCacheKey(artist, title) + ".lrc");
                File.WriteAllText(fp, rawLrc, new UTF8Encoding(false));
            }
            catch { }
        }

        public static string LoadOfflineLyricsCache(string cacheDir, string artist, string title)
        {
            if (string.IsNullOrWhiteSpace(cacheDir) || string.IsNullOrWhiteSpace(title)) return "";
            try
            {
                string fp = Path.Combine(cacheDir, ComputeLyricsCacheKey(artist, title) + ".lrc");
                if (File.Exists(fp)) return File.ReadAllText(fp, Encoding.UTF8);
            }
            catch { }
            return "";
        }

        public static int FindActiveIndex(List<LrcLine> lines, double positionSec)
        {
            if (lines == null || lines.Count == 0) return -1;
            if (lines[0].TimeSec < 0) return -1;
            int idx = -1;
            for (int i = 0; i < lines.Count; i++)
            {
                if (lines[i].TimeSec <= positionSec + 0.18) idx = i;
                else break;
            }
            return idx;
        }
    }
}
