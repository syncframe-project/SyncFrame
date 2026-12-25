using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace SyncFrame.Audio
{
    public class OnlineMediaResult
    {
        public byte[] CoverBytes { get; set; }
        public string DominantAccentHex { get; set; }
        public string CoverSource { get; set; }
        public string LyricsRaw { get; set; }
        public string LyricsSource { get; set; }
    }

    public static class OnlineMediaMetaService
    {
        private static readonly Regex RxNoise = new Regex(
            @"(?i)(\s*[\(\[](?:official\s*(?:music\s*)?video|official\s*audio|lyric\s*video|lyrics|hd|4k|hq|mv|audio|visualizer|remastered(?:\s*\d{4})?|full\s*song|live|topic|explicit|feat\.?[^\)\]]*)[\)\]]|\s*[-|]\s*(?:official\s*(?:music\s*)?video|youtube|vevo|topic).*$)",
            RegexOptions.Compiled);

        private static readonly Regex RxYtId = new Regex(@"^[A-Za-z0-9_-]{11}$", RegexOptions.Compiled);
        private static int _consecutiveNetFails = 0;
        private static DateTime _netCooldownUntil = DateTime.MinValue;

        public static bool IsInOfflineCooldown { get { return DateTime.UtcNow < _netCooldownUntil; } }
        public static void ResetNetworkCooldown() { _consecutiveNetFails = 0; _netCooldownUntil = DateTime.MinValue; }
        public static bool HasCachedCover(string title, string artist, string directArtUrl, string cacheDir)
        {
            if (string.IsNullOrWhiteSpace(cacheDir)) return false;
            string cleanTitle = CleanTrackQuery(title);
            string cleanArtist = CleanTrackQuery(artist);
            string keyHash = Md5Hex((cleanTitle + "|" + cleanArtist + "|" + (directArtUrl ?? "")).ToLowerInvariant());
            string covPath = Path.Combine(Path.Combine(cacheDir, "online_meta"), keyHash + ".jpg");
            return File.Exists(covPath) && new FileInfo(covPath).Length > 512;
        }

        static OnlineMediaMetaService()
        {
            try { ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12 | SecurityProtocolType.Tls11 | SecurityProtocolType.Tls; } catch { }
        }

        public static string CleanTrackQuery(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return "";
            string s = RxNoise.Replace(raw, " ");
            s = s.Replace(" - Topic", "").Replace("VEVO", "");
            s = Regex.Replace(s, @"\s+", " ").Trim(' ', '-', '|', '•', '_');
            return s;
        }

        public static string MapPackageToServiceLabel(string pkg)
        {
            if (string.IsNullOrWhiteSpace(pkg)) return "PHONE";
            string p = pkg.ToLowerInvariant();
            if (p.Contains("youtube.music") || p.Contains("ytmusic") || p.Contains("vanced.music")) return "YT MUSIC";
            if (p.Contains("youtube") || p.Contains("morphe") || p.Contains("revanced") || p.Contains("newpipe") || p.Contains("smarttube")) return "YOUTUBE";
            if (p.Contains("deezer")) return "DEEZER";
            if (p.Contains("spotify")) return "SPOTIFY";
            if (p.Contains("soundcloud")) return "SOUNDCLOUD";
            if (p.Contains("tidal")) return "TIDAL";
            if (p.Contains("apple.android.music")) return "APPLE MUSIC";
            if (p.Contains("flick")) return "FLICK";
            if (p.Contains("pureplayer")) return "PUREPLAYER";
            if (p.Contains("poweramp")) return "POWERAMP";
            if (p.Contains("musicolet")) return "MUSICOLET";
            if (p.Contains("salt")) return "SALT PLAYER";
            if (p.Contains("chrome") || p.Contains("firefox") || p.Contains("edge") || p.Contains("brave")) return "WEB STREAM";
            int dot = pkg.LastIndexOf('.');
            string tail = (dot >= 0 && dot < pkg.Length - 1) ? pkg.Substring(dot + 1) : pkg;
            return tail.ToUpperInvariant();
        }

        public static OnlineMediaResult FetchOnlineCoverAndLyrics(string title, string artist, string directArtUrl, string mediaId, string cacheDir, bool needCover, bool needLyrics)
        {
            OnlineMediaResult res = new OnlineMediaResult();
            string cleanTitle = CleanTrackQuery(title);
            string cleanArtist = CleanTrackQuery(artist);
            if (string.IsNullOrWhiteSpace(cleanTitle) && string.IsNullOrWhiteSpace(directArtUrl)) return res;

            // Split "Artist - Title" if YouTube put both into the Title field and Artist is channel name
            if (cleanTitle.Contains(" - "))
            {
                int dash = cleanTitle.IndexOf(" - ", StringComparison.Ordinal);
                if (dash > 1 && dash + 3 < cleanTitle.Length)
                {
                    string left = cleanTitle.Substring(0, dash).Trim();
                    string right = cleanTitle.Substring(dash + 3).Trim();
                    if (string.IsNullOrWhiteSpace(cleanArtist) || cleanArtist.IndexOf("VEVO", StringComparison.OrdinalIgnoreCase) >= 0 || cleanArtist.IndexOf("Official", StringComparison.OrdinalIgnoreCase) >= 0 || cleanArtist.Length > 28)
                    {
                        cleanArtist = left;
                        cleanTitle = right;
                    }
                }
            }

            string metaDir = Path.Combine(cacheDir, "online_meta");
            try { if (!Directory.Exists(metaDir)) Directory.CreateDirectory(metaDir); } catch { }
            string keyHash = Md5Hex((cleanTitle + "|" + cleanArtist + "|" + (directArtUrl ?? "")).ToLowerInvariant());
            string covCacheFile = Path.Combine(metaDir, keyHash + ".jpg");
            string lrcCacheFile = Path.Combine(metaDir, keyHash + ".lrc");

            // ---------- COVER ART 4-TIER CASCADE ----------
            if (needCover)
            {
                if (File.Exists(covCacheFile) && new FileInfo(covCacheFile).Length > 512)
                {
                    try
                    {
                        res.CoverBytes = File.ReadAllBytes(covCacheFile);
                        res.CoverSource = "CACHE";
                    }
                    catch { }
                }

                // Skip remote calls cleanly during brief offline circuit-breaker cooldown (local cache still served above!)
                bool netAllowed = !IsInOfflineCooldown;
                // Tier 1: Direct MediaSession Artwork URL (YouTube/YTMusic/Deezer/Spotify native high-res URL)
                if (netAllowed && res.CoverBytes == null && !string.IsNullOrWhiteSpace(directArtUrl) &&
                    (directArtUrl.StartsWith("https://", StringComparison.OrdinalIgnoreCase) || directArtUrl.StartsWith("http://", StringComparison.OrdinalIgnoreCase)))
                {
                    byte[] b = DownloadBytes(directArtUrl, 3200);
                    if (IsValidImageBytes(b)) { res.CoverBytes = b; res.CoverSource = "DIRECT"; }
                }

                // Tier 2: YouTube Video ID Thumbnail (if mediaId is an 11-char YouTube ID)
                if (netAllowed && !IsInOfflineCooldown && res.CoverBytes == null && !string.IsNullOrWhiteSpace(mediaId) && RxYtId.IsMatch(mediaId.Trim()))
                {
                    string yid = mediaId.Trim();
                    byte[] b = DownloadBytes("https://i.ytimg.com/vi/" + yid + "/sddefault.jpg", 2800);
                    if (!IsValidImageBytes(b)) b = DownloadBytes("https://i.ytimg.com/vi/" + yid + "/hqdefault.jpg", 2800);
                    if (IsValidImageBytes(b)) { res.CoverBytes = b; res.CoverSource = "YOUTUBE"; }
                }

                // Tier 3: iTunes / Apple Music Public Search API (globally reliable, 600x600 studio covers, zero key!)
                if (netAllowed && !IsInOfflineCooldown && res.CoverBytes == null && !string.IsNullOrWhiteSpace(cleanTitle))
                {
                    string itUrl = SearchItunesCoverUrl(cleanTitle, cleanArtist);
                    if (!string.IsNullOrEmpty(itUrl))
                    {
                        byte[] b = DownloadBytes(itUrl, 2800);
                        if (IsValidImageBytes(b)) { res.CoverBytes = b; res.CoverSource = "ITUNES"; }
                    }
                }

                // Tier 4: Deezer Public Search API (1000x1000 cover_xl, zero key!)
                if (netAllowed && !IsInOfflineCooldown && res.CoverBytes == null && !string.IsNullOrWhiteSpace(cleanTitle))
                {
                    string dzUrl = SearchDeezerCoverUrl(cleanTitle, cleanArtist);
                    if (!string.IsNullOrEmpty(dzUrl))
                    {
                        byte[] b = DownloadBytes(dzUrl, 2800);
                        if (IsValidImageBytes(b)) { res.CoverBytes = b; res.CoverSource = "DEEZER"; }
                    }
                }

                if (res.CoverBytes != null && res.CoverBytes.Length > 256)
                {
                    res.DominantAccentHex = AudioTagReader.ExtractDominantAccentHex(res.CoverBytes);
                    if (res.CoverSource != "CACHE")
                    {
                        try { File.WriteAllBytes(covCacheFile, res.CoverBytes); } catch { }
                    }
                }
            }

            // ---------- ONLINE SYNCED LYRICS (LRCLIB.NET — FREE, Zero Key!) ----------
            if (needLyrics && !string.IsNullOrWhiteSpace(cleanTitle))
            {
                if (File.Exists(lrcCacheFile) && new FileInfo(lrcCacheFile).Length > 24)
                {
                    try
                    {
                        res.LyricsRaw = File.ReadAllText(lrcCacheFile, Encoding.UTF8);
                        res.LyricsSource = "CACHE";
                    }
                    catch { }
                }
                else if (!IsInOfflineCooldown)
                {
                    string lrc = SearchLrcLib(cleanTitle, cleanArtist);
                    if (!string.IsNullOrWhiteSpace(lrc))
                    {
                        res.LyricsRaw = lrc;
                        res.LyricsSource = "LRCLIB";
                        try { File.WriteAllText(lrcCacheFile, lrc, new UTF8Encoding(false)); } catch { }
                    }
                }
            }

            return res;
        }

        public static string ParseDeezerCoverUrlFromJson(string json)
        {
            if (string.IsNullOrWhiteSpace(json)) return null;
            try
            {
                JavaScriptSerializer ser = new JavaScriptSerializer();
                Dictionary<string, object> root = ser.DeserializeObject(json) as Dictionary<string, object>;
                if (root == null || !root.ContainsKey("data")) return null;
                object[] data = root["data"] as object[];
                if (data == null || data.Length == 0) return null;
                Dictionary<string, object> first = data[0] as Dictionary<string, object>;
                if (first == null) return null;

                Dictionary<string, object> alb = first.ContainsKey("album") ? (first["album"] as Dictionary<string, object>) : null;
                if (alb != null)
                {
                    string[] keys = new string[] { "cover_xl", "cover_big", "cover_medium", "cover" };
                    for (int i = 0; i < keys.Length; i++)
                    {
                        if (alb.ContainsKey(keys[i]) && alb[keys[i]] is string && !string.IsNullOrEmpty((string)alb[keys[i]]))
                            return (string)alb[keys[i]];
                    }
                }
                Dictionary<string, object> art = first.ContainsKey("artist") ? (first["artist"] as Dictionary<string, object>) : null;
                if (art != null && art.ContainsKey("picture_big") && art["picture_big"] is string)
                    return (string)art["picture_big"];
            }
            catch { }
            return null;
        }

        public static string ParseItunesCoverUrlFromJson(string json)
        {
            if (string.IsNullOrWhiteSpace(json)) return null;
            try
            {
                JavaScriptSerializer ser = new JavaScriptSerializer();
                Dictionary<string, object> root = ser.DeserializeObject(json) as Dictionary<string, object>;
                if (root == null || !root.ContainsKey("results")) return null;
                object[] results = root["results"] as object[];
                if (results == null || results.Length == 0) return null;
                Dictionary<string, object> first = results[0] as Dictionary<string, object>;
                if (first == null) return null;
                string url = first.ContainsKey("artworkUrl100") ? (first["artworkUrl100"] as string) : null;
                if (!string.IsNullOrEmpty(url))
                {
                    return url.Replace("100x100bb", "600x600bb").Replace("100x100", "600x600");
                }
            }
            catch { }
            return null;
        }

        public static string ParseLrcLibFromJson(string json)
        {
            if (string.IsNullOrWhiteSpace(json)) return null;
            try
            {
                JavaScriptSerializer ser = new JavaScriptSerializer();
                object parsed = ser.DeserializeObject(json);
                Dictionary<string, object> item = parsed as Dictionary<string, object>;
                if (item == null)
                {
                    object[] arr = parsed as object[];
                    if (arr != null && arr.Length > 0)
                    {
                        for (int i = 0; i < arr.Length; i++)
                        {
                            Dictionary<string, object> cand = arr[i] as Dictionary<string, object>;
                            if (cand != null && cand.ContainsKey("syncedLyrics") && cand["syncedLyrics"] is string && !string.IsNullOrWhiteSpace((string)cand["syncedLyrics"]))
                            {
                                return (string)cand["syncedLyrics"];
                            }
                        }
                        item = arr[0] as Dictionary<string, object>;
                    }
                }
                if (item != null)
                {
                    if (item.ContainsKey("syncedLyrics") && item["syncedLyrics"] is string && !string.IsNullOrWhiteSpace((string)item["syncedLyrics"]))
                        return (string)item["syncedLyrics"];
                    if (item.ContainsKey("plainLyrics") && item["plainLyrics"] is string && !string.IsNullOrWhiteSpace((string)item["plainLyrics"]))
                        return (string)item["plainLyrics"];
                }
            }
            catch { }
            return null;
        }

        private static string SearchDeezerCoverUrl(string title, string artist)
        {
            string q = string.IsNullOrWhiteSpace(artist) ? title : (artist + " " + title);
            string json = DownloadString("https://api.deezer.com/search?q=" + Uri.EscapeDataString(q) + "&limit=3", 3000);
            string url = ParseDeezerCoverUrlFromJson(json);
            if (string.IsNullOrEmpty(url) && !string.IsNullOrWhiteSpace(artist))
            {
                json = DownloadString("https://api.deezer.com/search?q=" + Uri.EscapeDataString(title) + "&limit=3", 2800);
                url = ParseDeezerCoverUrlFromJson(json);
            }
            return url;
        }

        private static string SearchItunesCoverUrl(string title, string artist)
        {
            string q = string.IsNullOrWhiteSpace(artist) ? title : (artist + " " + title);
            string json = DownloadString("https://itunes.apple.com/search?term=" + Uri.EscapeDataString(q) + "&entity=song&limit=3", 3000);
            string url = ParseItunesCoverUrlFromJson(json);
            if (string.IsNullOrEmpty(url) && !string.IsNullOrWhiteSpace(artist))
            {
                json = DownloadString("https://itunes.apple.com/search?term=" + Uri.EscapeDataString(title) + "&entity=song&limit=3", 2800);
                url = ParseItunesCoverUrlFromJson(json);
            }
            return url;
        }

        private static string SearchLrcLib(string title, string artist)
        {
            string q = string.IsNullOrWhiteSpace(artist) ? title : (artist + " " + title);
            string json = DownloadString("https://lrclib.net/api/search?q=" + Uri.EscapeDataString(q), 3200);
            string lrc = ParseLrcLibFromJson(json);
            if (string.IsNullOrWhiteSpace(lrc) && !string.IsNullOrWhiteSpace(artist))
            {
                json = DownloadString("https://lrclib.net/api/search?q=" + Uri.EscapeDataString(title), 2800);
                lrc = ParseLrcLibFromJson(json);
            }
            return lrc;
        }

        private static void RecordNetSuccess()
        {
            _consecutiveNetFails = 0;
            _netCooldownUntil = DateTime.MinValue;
        }

        private static void RecordNetFailure()
        {
            int c = System.Threading.Interlocked.Increment(ref _consecutiveNetFails);
            if (c >= 4) _netCooldownUntil = DateTime.UtcNow.AddSeconds(25);
        }

        private static string DownloadString(string url, int timeoutMs)
        {
            if (IsInOfflineCooldown) return "";
            int effMs = Math.Min(timeoutMs, 2200);
            try
            {
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
                req.Method = "GET";
                req.Timeout = effMs;
                req.ReadWriteTimeout = effMs;
                req.UserAgent = "SyncFrame-AudioStudio/1.0.0";
                try { req.Proxy = WebRequest.GetSystemWebProxy(); } catch { }
                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                using (Stream rs = resp.GetResponseStream())
                using (StreamReader sr = new StreamReader(rs, Encoding.UTF8))
                {
                    RecordNetSuccess();
                    return sr.ReadToEnd();
                }
            }
            catch
            {
                RecordNetFailure();
                return "";
            }
        }

        private static byte[] DownloadBytes(string url, int timeoutMs)
        {
            if (IsInOfflineCooldown) return null;
            int effMs = Math.Min(timeoutMs, 2400);
            try
            {
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
                req.Method = "GET";
                req.Timeout = effMs;
                req.ReadWriteTimeout = effMs;
                req.UserAgent = "SyncFrame-AudioStudio/1.0.0";
                try { req.Proxy = WebRequest.GetSystemWebProxy(); } catch { }
                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                using (Stream rs = resp.GetResponseStream())
                using (MemoryStream ms = new MemoryStream())
                {
                    byte[] buf = new byte[16384];
                    int n;
                    int total = 0;
                    while ((n = rs.Read(buf, 0, buf.Length)) > 0)
                    {
                        ms.Write(buf, 0, n);
                        total += n;
                        if (total > 6 * 1024 * 1024) break;
                    }
                    RecordNetSuccess();
                    return ms.ToArray();
                }
            }
            catch
            {
                RecordNetFailure();
                return null;
            }
        }

        private static bool IsValidImageBytes(byte[] b)
        {
            if (b == null || b.Length < 256) return false;
            // JPEG (FF D8), PNG (89 50 4E 47), WEBP (52 49 46 46)
            return (b[0] == 0xFF && b[1] == 0xD8) ||
                   (b[0] == 0x89 && b[1] == 0x50 && b[2] == 0x4E && b[3] == 0x47) ||
                   (b[0] == 0x52 && b[1] == 0x49 && b[2] == 0x46 && b[3] == 0x46);
        }

        private static string Md5Hex(string s)
        {
            using (MD5 md5 = MD5.Create())
            {
                byte[] h = md5.ComputeHash(Encoding.UTF8.GetBytes(s ?? ""));
                StringBuilder sb = new StringBuilder(32);
                for (int i = 0; i < h.Length; i++) sb.Append(h[i].ToString("x2"));
                return sb.ToString();
            }
        }
    }
}
