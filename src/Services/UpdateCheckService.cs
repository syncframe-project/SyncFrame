using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace SyncFrame.Services
{
    public class UpdateCheckResult
    {
        public bool Checked { get; set; }
        public bool UpdateAvailable { get; set; }
        public string LatestVersion { get; set; }
        public string ReleaseUrl { get; set; }
        public string ReleaseTitle { get; set; }
        public string ReleaseNotes { get; set; }
        public string DownloadUrl { get; set; }
        public string DownloadAssetName { get; set; }
        public long DownloadSizeBytes { get; set; }
        public string ChecksumUrl { get; set; }

        public bool CanSelfUpdate
        {
            get { return UpdateAvailable && !string.IsNullOrWhiteSpace(DownloadUrl); }
        }

        public UpdateCheckResult()
        {
            LatestVersion = "";
            ReleaseUrl = UpdateCheckService.ReleasesUrl;
            ReleaseTitle = "";
            ReleaseNotes = "";
            DownloadUrl = "";
            DownloadAssetName = "";
            DownloadSizeBytes = 0;
            ChecksumUrl = "";
        }
    }

    /// <summary>
    /// Non-blocking GitHub Latest Release Update Checker for https://github.com/syncframe-project/SyncFrame.
    /// Parses direct release ZIP assets &amp; SHA256SUMS.txt for 1-click in-app self-updates, uses TLS 1.2 on .NET 4.8,
    /// caches result per session, and silently degrades offline (zero popups/errors).
    /// </summary>
    public static class UpdateCheckService
    {
        public const string RepoUrl = "https://github.com/syncframe-project/SyncFrame";
        public const string ReleasesUrl = "https://github.com/syncframe-project/SyncFrame/releases";
        public const string LatestReleaseApi = "https://api.github.com/repos/syncframe-project/SyncFrame/releases/latest";

        private static UpdateCheckResult _cachedResult;

        public static void ClearCache()
        {
            _cachedResult = null;
        }

        public static bool IsNewerVersion(string currentVer, string latestVer)
        {
            Version c, l;
            if (!TryParseSemVer(currentVer, out c) || !TryParseSemVer(latestVer, out l)) return false;
            return l > c;
        }

        public static bool TryParseSemVer(string raw, out Version ver)
        {
            ver = new Version(0, 0, 0);
            if (string.IsNullOrWhiteSpace(raw)) return false;
            string s = raw.Trim();
            if (s.StartsWith("v", StringComparison.OrdinalIgnoreCase)) s = s.Substring(1);
            int dash = s.IndexOf('-');
            if (dash > 0) s = s.Substring(0, dash);
            string[] parts = s.Split('.');
            if (parts.Length < 2) return false;
            int maj = 0, min = 0, pat = 0;
            if (!int.TryParse(parts[0], out maj)) return false;
            if (!int.TryParse(parts[1], out min)) return false;
            if (parts.Length >= 3) int.TryParse(parts[2], out pat);
            ver = new Version(Math.Max(0, maj), Math.Max(0, min), Math.Max(0, pat));
            return true;
        }

        public static UpdateCheckResult ParseReleaseJson(string currentVersion, string json)
        {
            UpdateCheckResult res = new UpdateCheckResult { ReleaseUrl = ReleasesUrl };
            if (string.IsNullOrWhiteSpace(json)) return res;
            try
            {
                JavaScriptSerializer ser = new JavaScriptSerializer();
                Dictionary<string, object> obj = ser.DeserializeObject(json) as Dictionary<string, object>;
                if (obj == null) return res;
                string tag = obj.ContainsKey("tag_name") ? Convert.ToString(obj["tag_name"]) : "";
                string html = obj.ContainsKey("html_url") ? Convert.ToString(obj["html_url"]) : ReleasesUrl;
                string title = obj.ContainsKey("name") ? Convert.ToString(obj["name"]) : tag;
                string body = obj.ContainsKey("body") ? Convert.ToString(obj["body"]) : "";
                if (string.IsNullOrWhiteSpace(tag)) return res;
                res.Checked = true;
                res.LatestVersion = tag.Trim();
                res.ReleaseUrl = string.IsNullOrWhiteSpace(html) ? ReleasesUrl : html.Trim();
                res.ReleaseTitle = title ?? tag;
                res.ReleaseNotes = SanitizeNotes(body);
                res.UpdateAvailable = IsNewerVersion(currentVersion, res.LatestVersion);

                // Parse GitHub release assets for 1-click portable ZIP + SHA256SUMS.txt
                object assetsObj;
                if (obj.TryGetValue("assets", out assetsObj) && assetsObj is IEnumerable)
                {
                    int bestScore = -1;
                    foreach (object item in (IEnumerable)assetsObj)
                    {
                        Dictionary<string, object> a = item as Dictionary<string, object>;
                        if (a == null) continue;
                        string aName = a.ContainsKey("name") ? (Convert.ToString(a["name"]) ?? "").Trim() : "";
                        string aUrl = a.ContainsKey("browser_download_url") ? (Convert.ToString(a["browser_download_url"]) ?? "").Trim() : "";
                        long aSize = 0;
                        if (a.ContainsKey("size") && a["size"] != null)
                        {
                            try { aSize = Convert.ToInt64(a["size"]); } catch { }
                        }
                        if (string.IsNullOrEmpty(aName) || string.IsNullOrEmpty(aUrl)) continue;

                        if (aName.IndexOf("SHA256", StringComparison.OrdinalIgnoreCase) >= 0 && aName.EndsWith(".txt", StringComparison.OrdinalIgnoreCase))
                        {
                            res.ChecksumUrl = aUrl;
                            continue;
                        }

                        if (aName.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                        {
                            int score = 10;
                            if (aName.IndexOf("SyncFrame", StringComparison.OrdinalIgnoreCase) >= 0) score += 20;
                            if (aName.IndexOf("Portable", StringComparison.OrdinalIgnoreCase) >= 0) score += 30;
                            if (aName.IndexOf("Source", StringComparison.OrdinalIgnoreCase) >= 0) score -= 25;
                            if (aName.IndexOf("Companion", StringComparison.OrdinalIgnoreCase) >= 0) score -= 25;
                            if (score > bestScore)
                            {
                                bestScore = score;
                                res.DownloadUrl = aUrl;
                                res.DownloadAssetName = aName;
                                res.DownloadSizeBytes = aSize;
                            }
                        }
                    }
                }
                return res;
            }
            catch { return res; }
        }

        private static string SanitizeNotes(string body)
        {
            if (string.IsNullOrWhiteSpace(body)) return "";
            string s = body.Replace("\r\n", "\n").Trim();
            if (s.Length > 420) s = s.Substring(0, 420).TrimEnd() + "...";
            return s;
        }

        public static void CheckLatestAsync(string currentVersion, Action<UpdateCheckResult> onResult)
        {
            if (onResult == null) return;
            if (_cachedResult != null && _cachedResult.Checked)
            {
                try { onResult(_cachedResult); } catch { }
                return;
            }
            ThreadPool.QueueUserWorkItem(delegate
            {
                UpdateCheckResult res = new UpdateCheckResult();
                try
                {
                    ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12 | SecurityProtocolType.Tls11 | SecurityProtocolType.Tls;
                    HttpWebRequest req = (HttpWebRequest)WebRequest.Create(LatestReleaseApi);
                    req.Method = "GET";
                    req.Timeout = 3500;
                    req.ReadWriteTimeout = 3500;
                    req.UserAgent = "SyncFrame/" + (currentVersion ?? "v0.2.1");
                    req.Accept = "application/vnd.github+json";
                    try { req.Proxy = WebRequest.GetSystemWebProxy(); } catch { }

                    using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                    using (Stream rs = resp.GetResponseStream())
                    using (StreamReader sr = new StreamReader(rs, Encoding.UTF8))
                    {
                        string json = sr.ReadToEnd();
                        res = ParseReleaseJson(currentVersion, json);
                        if (res.Checked) _cachedResult = res;
                    }
                }
                catch { }
                try { onResult(res); } catch { }
            });
        }
    }
}
