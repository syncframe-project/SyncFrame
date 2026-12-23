using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using SyncFrame.Core.Adb;
using SyncFrame.Core.Models;
using SyncFrame.Services;

namespace SyncFrame.Audio
{
    public class AudioLibraryService
    {
        private readonly AdbRunner _adb;
        private readonly AdbFileSyncService _sync;
        private readonly string _cacheDir;

        public string CacheDir { get { return _cacheDir; } }
        private readonly Dictionary<string, string> _lrcByTitleKey = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        public double GetCacheSizeMB()
        {
            try
            {
                if (!Directory.Exists(_cacheDir)) return 0.0;
                long total = 0;
                foreach (string f in Directory.GetFiles(_cacheDir, "*", SearchOption.AllDirectories))
                {
                    if (f.EndsWith("library_index.json", StringComparison.OrdinalIgnoreCase)) continue;
                    try { total += new FileInfo(f).Length; } catch { }
                }
                return Math.Round(total / 1048576.0, 1);
            }
            catch { return 0.0; }
        }

        /// <summary>
        /// Enforces the user-configured AudioCacheMaxMB limit via LRU eviction (oldest files deleted first, never touching active track or library index).
        /// </summary>
        public int EnforceCacheLimit(int maxMb, string keepLocalPath = "")
        {
            if (maxMb <= 0 || !Directory.Exists(_cacheDir)) return 0;
            int evicted = 0;
            try
            {
                long maxBytes = (long)maxMb * 1048576L;
                List<FileInfo> files = new List<FileInfo>();
                long total = 0;
                foreach (string f in Directory.GetFiles(_cacheDir, "*", SearchOption.TopDirectoryOnly))
                {
                    if (f.EndsWith("library_index.json", StringComparison.OrdinalIgnoreCase)) continue;
                    if (!string.IsNullOrEmpty(keepLocalPath) && string.Equals(f, keepLocalPath, StringComparison.OrdinalIgnoreCase)) continue;
                    try
                    {
                        FileInfo fi = new FileInfo(f);
                        total += fi.Length;
                        files.Add(fi);
                    }
                    catch { }
                }
                if (total <= maxBytes) return 0;
                files.Sort(delegate(FileInfo a, FileInfo b) { return a.LastWriteTimeUtc.CompareTo(b.LastWriteTimeUtc); });
                for (int i = 0; i < files.Count && total > maxBytes; i++)
                {
                    try
                    {
                        long len = files[i].Length;
                        files[i].Delete();
                        total -= len;
                        evicted++;
                    }
                    catch { }
                }
            }
            catch { }
            return evicted;
        }

        private class CachedLibraryIndex
        {
            public string ScopeRoot { get; set; }
            public string SavedAt { get; set; }
            public List<AudioTrack> Tracks { get; set; }
        }

        public List<AudioTrack> LoadLibraryIndex(string scopeRoot)
        {
            try
            {
                string idxPath = Path.Combine(_cacheDir, "library_index.json");
                if (!File.Exists(idxPath)) return null;
                string json = File.ReadAllText(idxPath, Encoding.UTF8);
                JavaScriptSerializer ser = new JavaScriptSerializer { MaxJsonLength = 16 * 1024 * 1024 };
                CachedLibraryIndex idx = ser.Deserialize<CachedLibraryIndex>(json);
                if (idx == null || idx.Tracks == null || idx.Tracks.Count == 0) return null;
                string want = string.IsNullOrWhiteSpace(scopeRoot) ? "AUTO" : scopeRoot.Trim();
                if (!string.Equals(idx.ScopeRoot ?? "AUTO", want, StringComparison.OrdinalIgnoreCase)) return null;
                return idx.Tracks;
            }
            catch { return null; }
        }

        public void SaveLibraryIndex(string scopeRoot, List<AudioTrack> tracks)
        {
            if (tracks == null) return;
            try
            {
                if (!Directory.Exists(_cacheDir)) Directory.CreateDirectory(_cacheDir);
                CachedLibraryIndex idx = new CachedLibraryIndex
                {
                    ScopeRoot = string.IsNullOrWhiteSpace(scopeRoot) ? "AUTO" : scopeRoot.Trim(),
                    SavedAt = DateTime.Now.ToString("o"),
                    Tracks = tracks
                };
                JavaScriptSerializer ser = new JavaScriptSerializer { MaxJsonLength = 16 * 1024 * 1024 };
                string tmp = Path.Combine(_cacheDir, "library_index.json.tmp");
                string dst = Path.Combine(_cacheDir, "library_index.json");
                File.WriteAllText(tmp, ser.Serialize(idx), new UTF8Encoding(false));
                if (File.Exists(dst)) { try { File.Replace(tmp, dst, null); } catch { File.Copy(tmp, dst, true); File.Delete(tmp); } }
                else File.Move(tmp, dst);
            }
            catch { }
        }

        public int ClearCache()
        {
            int deleted = 0;
            try
            {
                if (!Directory.Exists(_cacheDir)) return 0;
                foreach (string f in Directory.GetFiles(_cacheDir, "*", SearchOption.AllDirectories))
                {
                    if (f.EndsWith("library_index.json", StringComparison.OrdinalIgnoreCase)) continue;
                    try { File.Delete(f); deleted++; } catch { }
                }
            }
            catch { }
            return deleted;
        }

        /// <summary>
        /// Fast metadata/cover/lyrics probe for Phone-Stream tracks without downloading the whole 40MB FLAC:
        /// pulls up to 768KB of the remote file header via Direct ADB exec-out `dd`!
        /// </summary>
        public AudioTagMetadata ReadRemoteTrackHeaderTags(string target, AudioTrack track)
        {
            if (track == null || string.IsNullOrEmpty(track.FullRemotePath)) return new AudioTagMetadata();
            if (File.Exists(track.LocalCachePath) && new FileInfo(track.LocalCachePath).Length > 1024)
            {
                return AudioTagReader.ReadFromFile(track.LocalCachePath, track.DurationMs);
            }
            try
            {
                string esc = track.FullRemotePath.Replace("'", "'\\''");
                byte[] head = _adb.ExecOutBytes(target, "dd if='" + esc + "' bs=65536 count=24 2>/dev/null", 4200);
                if (head != null && head.Length > 64)
                {
                    AudioTagMetadata m1 = AudioTagReader.ReadFromBytes(head, track.SizeBytes, track.DurationMs);
                    // If FLAC cover is >1.5MB, adaptively pull up to 4MB so huge embedded album covers & Vorbis comments succeed!
                    if (m1.CoverBytes == null && head.Length >= 1500000 && track.Format == "FLAC")
                    {
                        byte[] headBig = _adb.ExecOutBytes(target, "dd if='" + esc + "' bs=65536 count=64 2>/dev/null", 5500);
                        if (headBig != null && headBig.Length > head.Length)
                        {
                            return AudioTagReader.ReadFromBytes(headBig, track.SizeBytes, track.DurationMs);
                        }
                    }
                    return m1;
                }
                return new AudioTagMetadata();

            }
            catch { }
            return new AudioTagMetadata();
        }

        public AudioLibraryService(AdbRunner adb, AdbFileSyncService sync, string appDir)
        {
            _adb = adb;
            _sync = sync;
            _cacheDir = Path.Combine(appDir, "audio_cache");
            try { if (!Directory.Exists(_cacheDir)) Directory.CreateDirectory(_cacheDir); } catch { }
        }

        /// <summary>
        /// Smart Auto-Discovery:
        /// - If remoteRoot is "AUTO" or empty: queries Android MediaStore (`content://media/external/audio/media`)
        ///   so ALL music folders anywhere on /sdcard (Music, Downloads, custom audiophile folders, etc.) appear immediately!
        /// - Also discovers all sidecar `.lrc` lyrics and `cover.jpg/folder.jpg/front.jpg` artwork in the same folders.
        /// - If user typed a specific path (e.g. `/sdcard/Music`), scans that exact folder recursively.
        /// </summary>
        public List<AudioTrack> ScanPhoneRoot(string target, string remoteRoot)
        {
            string root = (remoteRoot ?? "").Trim();
            bool isAuto = string.IsNullOrWhiteSpace(root) || string.Equals(root, "AUTO", StringComparison.OrdinalIgnoreCase);

            List<AudioTrack> tracks = new List<AudioTrack>();
            if (isAuto)
            {
                // 1. Primary: Android MediaStore (discovers all user music across entire phone storage in <1s!)
                AdbResult ms = _adb.Shell(target, "content query --uri content://media/external/audio/media --projection _data:title:artist:album:duration:_size 2>/dev/null", 6500);
                tracks = ParseMediaStoreOutput(ms.Output, _cacheDir);

                // 2. Pair sidecar .lrc & cover.jpg/folder.jpg across /sdcard
                if (tracks.Count > 0)
                {
                    AdbResult side = _adb.Shell(target, "find /sdcard -maxdepth 6 -type f \\( -iname '*.lrc' -o -iname 'cover.jpg' -o -iname 'cover.png' -o -iname 'folder.jpg' -o -iname 'folder.png' -o -iname 'front.jpg' -o -iname 'album.jpg' \\) 2>/dev/null | head -n 1500", 5000);
                    AttachSidecars(tracks, side.Output, _lrcByTitleKey);
                    return tracks;
                }
            }

            // Explicit path OR MediaStore fallback: scan via `find`
            string scanPath = isAuto ? "/sdcard" : root.TrimEnd('/');
            if (!AdbFileSyncService.IsSafePhonePath(scanPath)) scanPath = "/sdcard";
            string esc = scanPath.Replace("'", "'\\''");
            string cmd = "find '" + esc + "' -maxdepth 6 -type f \\( -iname '*.flac' -o -iname '*.mp3' -o -iname '*.m4a' -o -iname '*.wav' -o -iname '*.ogg' -o -iname '*.opus' -o -iname '*.lrc' -o -iname 'cover.jpg' -o -iname 'cover.png' -o -iname 'folder.jpg' -o -iname 'front.jpg' \\) 2>/dev/null | head -n 1800";
            AdbResult r = _adb.Shell(target, cmd, 7000);
            return ParseScanOutput(r.Output, _cacheDir);
        }

        public static List<AudioTrack> ParseMediaStoreOutput(string raw, string cacheDir)
        {
            List<AudioTrack> tracks = new List<AudioTrack>();
            if (string.IsNullOrWhiteSpace(raw)) return tracks;

            Regex rx = new Regex(@"_data=(.+?),\s*title=(.*?),\s*artist=(.*?),\s*album=(.*?),\s*duration=([^,]+),\s*_size=(\d+)");
            string[] lines = raw.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < lines.Length; i++)
            {
                string ln = lines[i];
                if (ln.IndexOf("_data=", StringComparison.Ordinal) < 0) continue;
                Match m = rx.Match(ln);
                if (!m.Success) continue;

                string full = m.Groups[1].Value.Trim();
                if (!full.StartsWith("/")) continue;
                // Skip Android system ringtones/alarms/notifications/WhatsApp voice notes
                string low = full.ToLowerInvariant();
                if (low.Contains("/ringtones/") || low.Contains("/notifications/") || low.Contains("/alarms/") || low.Contains("/android/data/") || low.Contains("/whatsapp voice notes/")) continue;

                string ext = Path.GetExtension(full).ToLowerInvariant();
                if (ext != ".flac" && ext != ".mp3" && ext != ".m4a" && ext != ".wav" && ext != ".ogg" && ext != ".opus") continue;
                if (!seen.Add(full)) continue;

                int slash = full.LastIndexOf('/');
                string fname = slash >= 0 ? full.Substring(slash + 1) : full;
                string folderPath = slash > 0 ? full.Substring(0, slash) : "/sdcard";
                int fslash = folderPath.LastIndexOf('/');
                string folderName = fslash >= 0 ? folderPath.Substring(fslash + 1) : folderPath;

                string title = m.Groups[2].Value.Trim();
                string artist = m.Groups[3].Value.Trim();
                string album = m.Groups[4].Value.Trim();
                long dur = 0, sz = 0;
                long.TryParse(m.Groups[5].Value.Trim(), out dur);
                long.TryParse(m.Groups[6].Value.Trim(), out sz);
                if (dur > 0 && dur < 15000) continue; // skip short UI sound effects (<15s)

                if (string.IsNullOrWhiteSpace(title) || title == "NULL") title = Path.GetFileNameWithoutExtension(fname);
                if (string.IsNullOrWhiteSpace(artist) || artist == "<unknown>" || artist == "NULL") artist = folderName;
                if (album == "NULL") album = "";

                tracks.Add(new AudioTrack
                {
                    FileName = fname,
                    FullRemotePath = full,
                    LocalCachePath = BuildCachePath(cacheDir, full, ext),
                    FolderPath = folderPath,
                    FolderName = folderName,
                    Title = title,
                    Artist = artist,
                    Album = album,
                    Format = ext.TrimStart('.').ToUpperInvariant(),
                    DurationMs = dur,
                    SizeBytes = sz
                });
            }

            tracks.Sort(delegate(AudioTrack a, AudioTrack b)
            {
                int fc = string.Compare(a.FolderName, b.FolderName, StringComparison.OrdinalIgnoreCase);
                return fc != 0 ? fc : string.Compare(a.FileName, b.FileName, StringComparison.OrdinalIgnoreCase);
            });
            return tracks;
        }

        private static string NormalizeStemPath(string p)
        {
            if (string.IsNullOrEmpty(p)) return "";
            string norm = p.Replace("/storage/emulated/0/", "/sdcard/");
            string ext = Path.GetExtension(norm);
            return ext.Length > 0 ? norm.Substring(0, norm.Length - ext.Length) : norm;
        }

        private static string NormalizeFolderPath(string p)
        {
            if (string.IsNullOrEmpty(p)) return "";
            return p.Replace("/storage/emulated/0/", "/sdcard/").TrimEnd('/');
        }

        public static void AttachSidecars(List<AudioTrack> tracks, string rawSidecarPaths, Dictionary<string, string> titleLrcMap = null)
        {
            if (tracks == null || tracks.Count == 0 || string.IsNullOrWhiteSpace(rawSidecarPaths)) return;
            Dictionary<string, string> lrcByStem = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, string> covByDir = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            string[] lines = rawSidecarPaths.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < lines.Length; i++)
            {
                string p = lines[i].Trim();
                if (!p.StartsWith("/")) continue;
                string ext = Path.GetExtension(p).ToLowerInvariant();
                if (ext == ".lrc")
                {
                    lrcByStem[NormalizeStemPath(p)] = p;
                    if (titleLrcMap != null)
                    {
                        string tKey = Path.GetFileNameWithoutExtension(p).Trim().ToLowerInvariant();
                        if (!string.IsNullOrEmpty(tKey)) titleLrcMap[tKey] = p;
                    }
                }
                else if (ext == ".jpg" || ext == ".png" || ext == ".jpeg")
                {
                    int sl = p.LastIndexOf('/');
                    if (sl > 0)
                    {
                        string dir = NormalizeFolderPath(p.Substring(0, sl));
                        if (!covByDir.ContainsKey(dir)) covByDir[dir] = p;
                    }
                }
            }

            for (int i = 0; i < tracks.Count; i++)
            {
                AudioTrack tr = tracks[i];
                string lrc;
                if (lrcByStem.TryGetValue(NormalizeStemPath(tr.FullRemotePath), out lrc)) tr.RemoteLrcPath = lrc;
                string cov;
                if (covByDir.TryGetValue(NormalizeFolderPath(tr.FolderPath), out cov)) tr.SidecarCoverPath = cov;
            }
        }

        public static List<AudioTrack> ParseScanOutput(string raw, string cacheDir)
        {
            List<AudioTrack> tracks = new List<AudioTrack>();
            if (string.IsNullOrWhiteSpace(raw)) return tracks;

            Dictionary<string, string> lrcMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, string> covMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            List<string> audioPaths = new List<string>();
            string[] lines = raw.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);

            for (int i = 0; i < lines.Length; i++)
            {
                string p = lines[i].Trim();
                if (!p.StartsWith("/")) continue;
                string low = p.ToLowerInvariant();
                if (low.Contains("/android/data/") || low.Contains("/ringtones/") || low.Contains("/notifications/")) continue;

                string ext = Path.GetExtension(p).ToLowerInvariant();
                if (ext == ".lrc")
                {
                    lrcMap[NormalizeStemPath(p)] = p;
                }
                else if (ext == ".jpg" || ext == ".png")
                {
                    int sl = p.LastIndexOf('/');
                    if (sl > 0)
                    {
                        string dir = NormalizeFolderPath(p.Substring(0, sl));
                        if (!covMap.ContainsKey(dir)) covMap[dir] = p;
                    }
                }
                else if (ext == ".flac" || ext == ".mp3" || ext == ".m4a" || ext == ".wav" || ext == ".ogg" || ext == ".opus")
                {
                    audioPaths.Add(p);
                }
            }

            for (int i = 0; i < audioPaths.Count; i++)
            {
                string full = audioPaths[i];
                int slash = full.LastIndexOf('/');
                string fname = slash >= 0 ? full.Substring(slash + 1) : full;
                string folderPath = slash > 0 ? full.Substring(0, slash) : "/sdcard";
                int fslash = folderPath.LastIndexOf('/');
                string folderName = fslash >= 0 ? folderPath.Substring(fslash + 1) : folderPath;

                string ext = Path.GetExtension(fname);
                string titleRaw = fname.Substring(0, fname.Length - ext.Length);
                string title = titleRaw;
                string artist = folderName;

                int dash = titleRaw.IndexOf(" - ", StringComparison.Ordinal);
                if (dash > 0 && dash + 3 < titleRaw.Length)
                {
                    artist = titleRaw.Substring(0, dash).Trim();
                    title = titleRaw.Substring(dash + 3).Trim();
                }

                string lrc, cov;
                lrcMap.TryGetValue(NormalizeStemPath(full), out lrc);
                covMap.TryGetValue(NormalizeFolderPath(folderPath), out cov);

                tracks.Add(new AudioTrack
                {
                    FileName = fname,
                    FullRemotePath = full,
                    LocalCachePath = BuildCachePath(cacheDir, full, ext),
                    FolderPath = folderPath,
                    FolderName = folderName,
                    Title = title,
                    Artist = artist,
                    Format = ext.TrimStart('.').ToUpperInvariant(),
                    RemoteLrcPath = lrc ?? "",
                    SidecarCoverPath = cov ?? ""
                });
            }

            tracks.Sort(delegate(AudioTrack a, AudioTrack b)
            {
                int fc = string.Compare(a.FolderName, b.FolderName, StringComparison.OrdinalIgnoreCase);
                return fc != 0 ? fc : string.Compare(a.FileName, b.FileName, StringComparison.OrdinalIgnoreCase);
            });
            return tracks;
        }

        public static List<AudioFolder> GroupFolders(List<AudioTrack> tracks)
        {
            Dictionary<string, AudioFolder> map = new Dictionary<string, AudioFolder>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < tracks.Count; i++)
            {
                AudioTrack tr = tracks[i];
                AudioFolder f;
                if (!map.TryGetValue(tr.FolderPath, out f))
                {
                    f = new AudioFolder { FolderPath = tr.FolderPath, DisplayName = tr.FolderName, TrackCount = 0 };
                    map[tr.FolderPath] = f;
                }
                f.TrackCount++;
            }
            List<AudioFolder> res = new List<AudioFolder>(map.Values);
            res.Sort(delegate(AudioFolder a, AudioFolder b) { return string.Compare(a.DisplayName, b.DisplayName, StringComparison.OrdinalIgnoreCase); });
            return res;
        }

        private static string BuildCachePath(string cacheDir, string remotePath, string ext)
        {
            string h6 = "";
            using (MD5 md5 = MD5.Create())
            {
                byte[] h = md5.ComputeHash(Encoding.UTF8.GetBytes(remotePath ?? ""));
                StringBuilder sb = new StringBuilder(12);
                for (int i = 0; i < 4; i++) sb.Append(h[i].ToString("x2"));
                h6 = sb.ToString();
            }
            string rawName = "";
            if (!string.IsNullOrEmpty(remotePath))
            {
                int sl = remotePath.LastIndexOf('/');
                rawName = sl >= 0 ? remotePath.Substring(sl + 1) : remotePath;
                if (!string.IsNullOrEmpty(ext) && rawName.EndsWith(ext, StringComparison.OrdinalIgnoreCase))
                    rawName = rawName.Substring(0, rawName.Length - ext.Length);
            }
            char[] inv = Path.GetInvalidFileNameChars();
            StringBuilder sbClean = new StringBuilder(rawName.Length);
            for (int ci = 0; ci < rawName.Length; ci++)
            {
                char ch = rawName[ci];
                bool bad = (ch < 32);
                if (!bad) { for (int ki = 0; ki < inv.Length; ki++) { if (inv[ki] == ch) { bad = true; break; } } }
                sbClean.Append(bad ? '_' : ch);
            }
            string clean = sbClean.ToString().Trim(' ', '.');
            if (clean.Length > 64) clean = clean.Substring(0, 64).Trim();
            if (string.IsNullOrEmpty(clean)) clean = "track";
            return Path.Combine(cacheDir, clean + " [" + h6 + "]" + ext.ToLowerInvariant());
        }

        public bool EnsureTrackCached(string target, AudioTrack track, Action<int> onProgress, out string errorMsg, int maxCacheMb = 0)
        {
            errorMsg = "";
            if (track == null) { errorMsg = "No track"; return false; }
            if (File.Exists(track.LocalCachePath) && new FileInfo(track.LocalCachePath).Length > 1024)
            {
                try { File.SetLastWriteTimeUtc(track.LocalCachePath, DateTime.UtcNow); } catch { }
                return true;
            }
            bool ok = _sync.DownloadFile(target, track.FullRemotePath, track.LocalCachePath, track.SizeBytes, null, delegate(int pct, double mbps)
            {
                if (onProgress != null) onProgress(pct);
            }, out errorMsg);
            if (ok && maxCacheMb > 0) EnforceCacheLimit(maxCacheMb, track.LocalCachePath);
            return ok;
        }

        public byte[] LoadSidecarCoverBytes(string target, AudioTrack track)
        {
            if (track == null || string.IsNullOrEmpty(track.SidecarCoverPath)) return null;
            string localCov = BuildCachePath(_cacheDir, track.SidecarCoverPath, Path.GetExtension(track.SidecarCoverPath));
            try
            {
                if (!File.Exists(localCov))
                {
                    string err;
                    _sync.DownloadFile(target, track.SidecarCoverPath, localCov, 0, null, null, out err);
                }
                if (File.Exists(localCov)) return File.ReadAllBytes(localCov);
            }
            catch { }
            return null;
        }

        public string LoadLrcText(string target, AudioTrack track)
        {
            if (track == null) return "";
            string remoteLrc = track.RemoteLrcPath;
            if (string.IsNullOrEmpty(remoteLrc) && !string.IsNullOrEmpty(track.Title))
            {
                string byTitle;
                if (_lrcByTitleKey.TryGetValue(track.Title.Trim().ToLowerInvariant(), out byTitle)) remoteLrc = byTitle;
                else if (_lrcByTitleKey.TryGetValue(Path.GetFileNameWithoutExtension(track.FileName).Trim().ToLowerInvariant(), out byTitle)) remoteLrc = byTitle;
            }
            if (string.IsNullOrEmpty(remoteLrc) && !string.IsNullOrEmpty(track.FullRemotePath))
            {
                // On-demand sidecar .lrc probe (checks both .lrc and .LRC)
                string ext = Path.GetExtension(track.FullRemotePath);
                string stem = ext.Length > 0 ? track.FullRemotePath.Substring(0, track.FullRemotePath.Length - ext.Length) : track.FullRemotePath;
                remoteLrc = stem + ".lrc";
            }
            if (string.IsNullOrEmpty(remoteLrc)) return "";

            string localLrc = Path.ChangeExtension(track.LocalCachePath, ".lrc");
            try
            {
                if (!File.Exists(localLrc))
                {
                    string err;
                    if (!_sync.DownloadFile(target, remoteLrc, localLrc, 0, null, null, out err))
                    {
                        // Retry with /sdcard/ prefix or uppercase .LRC if /storage/emulated/0/ failed
                        string alt = remoteLrc.Replace("/storage/emulated/0/", "/sdcard/");
                        if (alt == remoteLrc || !_sync.DownloadFile(target, alt, localLrc, 0, null, null, out err))
                        {
                            string up = Path.ChangeExtension(alt, ".LRC");
                            if (!_sync.DownloadFile(target, up, localLrc, 0, null, null, out err)) return "";
                        }
                    }
                }
                if (File.Exists(localLrc)) return LrcParser.DecodeLrcBytes(File.ReadAllBytes(localLrc));
            }
            catch { }
            return "";
        }

        public PhoneNowPlaying ReadPhoneNowPlaying(string target)
        {
            if (string.IsNullOrWhiteSpace(target)) return new PhoneNowPlaying();
            string cmd = "cat /proc/uptime 2>/dev/null; echo ___SF_UP___; dumpsys media_session 2>/dev/null | grep -E 'package=|/[^ ]+ \\(userId=|ownerPid=|active=|state=PlaybackState|metadata:|description=|artUri=|iconUri=|mediaId=|https?://|content://' | head -n 260";
            AdbResult r = _adb.Shell(target, cmd, 2500);
            return ParseMediaSession(r.Output);
        }

        public static PhoneNowPlaying ParseMediaSession(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return new PhoneNowPlaying();

            // Extract real Android elapsedRealtime (/proc/uptime in ms) so live PlaybackState position is extrapolated accurately!
            long uptimeMs = 0;
            string body = raw;
            int upSep = raw.IndexOf("___SF_UP___", StringComparison.Ordinal);
            if (upSep >= 0)
            {
                string upStr = raw.Substring(0, upSep).Trim();
                Match mUp = Regex.Match(upStr, @"^(\d+(?:\.\d+)?)");
                double upSec;
                if (mUp.Success && double.TryParse(mUp.Groups[1].Value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out upSec))
                {
                    uptimeMs = (long)Math.Round(upSec * 1000.0);
                }
                body = raw.Substring(upSep + 11);
            }

            List<PhoneNowPlaying> sessions = new List<PhoneNowPlaying>();
            List<int> states = new List<int>();
            PhoneNowPlaying cur = new PhoneNowPlaying();
            int curState = 0;

            string[] lines = body.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < lines.Length; i++)
            {
                string ln = lines[i];
                Match mpkg = Regex.Match(ln, @"package=([A-Za-z0-9_.]+)");
                if (!mpkg.Success) mpkg = Regex.Match(ln, @"^\s*([a-z][A-Za-z0-9_]*(?:\.[A-Za-z0-9_]+)+)/[^\s]+\s*\(userId=");
                if (mpkg.Success)
                {
                    if (!string.IsNullOrEmpty(cur.Title) || curState > 0)
                    {
                        sessions.Add(cur);
                        states.Add(curState);
                    }
                    cur = new PhoneNowPlaying { PackageName = mpkg.Groups[1].Value.Trim() };
                    cur.ServiceLabel = OnlineMediaMetaService.MapPackageToServiceLabel(cur.PackageName);
                    curState = 0;
                    continue;
                }

                Match ms = Regex.Match(ln, @"state=PlaybackState\s*\{state=(?:[A-Z_]+\((\d+)\)|(\d+))");
                if (ms.Success)
                {
                    int st = 0;
                    int.TryParse(!string.IsNullOrEmpty(ms.Groups[1].Value) ? ms.Groups[1].Value : ms.Groups[2].Value, out st);
                    curState = st;
                    cur.IsPlaying = (st == 3 || st == 6);
                    long rawPos = 0, updMs = 0;
                    double speed = 1.0;
                    Match mp = Regex.Match(ln, @"position=(-?\d+)");
                    if (mp.Success) long.TryParse(mp.Groups[1].Value, out rawPos);
                    Match mupd = Regex.Match(ln, @"updated=(\d+)");
                    if (mupd.Success) long.TryParse(mupd.Groups[1].Value, out updMs);
                    Match mspd = Regex.Match(ln, @"speed=(\d+(?:\.\d+)?)");
                    if (mspd.Success) double.TryParse(mspd.Groups[1].Value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out speed);
                    if (speed <= 0.05 || speed > 4.0) speed = 1.0;

                    long effPos = Math.Max(0, rawPos);
                    if (st == 3 && uptimeMs > 0 && updMs > 0 && uptimeMs >= updMs)
                    {
                        long delta = uptimeMs - updMs;
                        if (delta < 14400000L) effPos += (long)Math.Round(delta * speed);
                    }
                    cur.PositionMs = effPos;
                }

                Match md = Regex.Match(ln, @"metadata:.*?(?:length|duration)=(\d+)");
                long dur;
                if (md.Success && long.TryParse(md.Groups[1].Value, out dur)) cur.DurationMs = dur;

                Match mdesc = Regex.Match(ln, @"description=([^\r\n]+)");
                if (mdesc.Success)
                {
                    string d = mdesc.Groups[1].Value.Trim();
                    if (d.Length > 1 && !d.StartsWith("null", StringComparison.OrdinalIgnoreCase))
                    {
                        string[] parts = d.Split(new string[] { ", " }, StringSplitOptions.None);
                        if (parts.Length >= 1 && parts[0].Trim() != "null") cur.Title = parts[0].Trim();
                        if (parts.Length >= 2 && parts[1].Trim() != "null") cur.Artist = parts[1].Trim();
                        if (parts.Length >= 3 && parts[2].Trim() != "null") cur.Album = parts[2].Trim();
                    }
                }

                Match murl = Regex.Match(ln, @"((?:https?|content)://[^\s\)\}"",'<>]+)");
                if (murl.Success && string.IsNullOrEmpty(cur.ArtUrl))
                {
                    string u = murl.Groups[1].Value.TrimEnd(',', '.', ';');
                    if (u.StartsWith("content://", StringComparison.OrdinalIgnoreCase) ||
                        u.Contains("ytimg") || u.Contains("googleusercontent") || u.Contains("dzcdn") || u.Contains("scdn") ||
                        u.Contains("mzstatic") || u.Contains("sndcdn") || u.Contains("jpg") || u.Contains("png") ||
                        u.Contains("webp") || u.Contains("image") || u.Contains("cover") || u.Contains("art"))
                    {
                        cur.ArtUrl = u;
                    }
                }

                Match mid = Regex.Match(ln, @"mediaId=([A-Za-z0-9_-]{8,32})");
                if (mid.Success && string.IsNullOrEmpty(cur.MediaId))
                {
                    cur.MediaId = mid.Groups[1].Value.Trim();
                }
            }

            if (!string.IsNullOrEmpty(cur.Title) || curState > 0)
            {
                sessions.Add(cur);
                states.Add(curState);
            }

            // Pick best session: PLAYING(3)/BUFFERING(6) with Title > PAUSED(2) with Title > any with Title
            int bestIdx = -1;
            int bestScore = -1;
            for (int i = 0; i < sessions.Count; i++)
            {
                PhoneNowPlaying s = sessions[i];
                int st = states[i];
                int score = 0;
                if (st == 3) score += 100;
                else if (st == 6) score += 80;
                else if (st == 2) score += 40;
                if (!string.IsNullOrWhiteSpace(s.Title)) score += 25;
                if (!string.IsNullOrWhiteSpace(s.ArtUrl)) score += 5;
                if (score > bestScore && (st == 3 || st == 6 || st == 2 || !string.IsNullOrWhiteSpace(s.Title)))
                {
                    bestScore = score;
                    bestIdx = i;
                }
            }

            if (bestIdx >= 0)
            {
                PhoneNowPlaying win = sessions[bestIdx];
                win.Active = true;
                return win;
            }
            return new PhoneNowPlaying();
        }

        private static string NormalizeMatchKey(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return "";
            string n = s.Trim().ToLowerInvariant()
                .Replace('ي', 'ی') // Arabic Yeh -> Persian Yeh
                .Replace('ك', 'ک') // Arabic Kaf -> Persian Kaf
                .Replace('ة', 'ه')
                .Replace('_', ' ');
            n = Regex.Replace(n, @"^\d{1,3}\s*[-.\)]\s*", "");
            n = Regex.Replace(n, @"\s+", " ").Trim();
            return n;
        }

        public static bool IsValidImagePayload(byte[] b)
        {
            if (b == null || b.Length < 256) return false;
            return (b[0] == 0xFF && b[1] == 0xD8) ||
                   (b[0] == 0x89 && b[1] == 0x50 && b[2] == 0x4E && b[3] == 0x47) ||
                   (b[0] == 0x52 && b[1] == 0x49 && b[2] == 0x46 && b[3] == 0x46);
        }

        /// <summary>
        /// Reads raw image bytes directly from an Android `content://` URI via Direct ADB TCP (`content read`).
        /// Works offline & bypasses PC VPN/firewall for Spotify, YouTube Music, Deezer, Poweramp, Flick, PurePlayer & MediaStore!
        /// </summary>
        public byte[] ReadContentUriImageBytes(string target, string contentUri)
        {
            if (string.IsNullOrWhiteSpace(target) || string.IsNullOrWhiteSpace(contentUri)) return null;
            if (!contentUri.StartsWith("content://", StringComparison.OrdinalIgnoreCase)) return null;
            string clean = contentUri.Replace("'", "").Replace(";", "").Replace("|", "").Replace("`", "").Trim();
            try
            {
                byte[] b = _adb.ExecOutBytes(target, "content read --uri '" + clean + "' 2>/dev/null", 3000);
                if (IsValidImagePayload(b)) return b;
            }
            catch { }
            return null;
        }

        /// <summary>
        /// Inspects active Android media notifications (`dumpsys notification --noredact`) for `content://` or `https://` largeIcon/picture art URIs.
        /// </summary>
        public string ExtractNotificationArtUri(string target, string packageName)
        {
            if (string.IsNullOrWhiteSpace(target)) return "";
            string filterPkg = string.IsNullOrWhiteSpace(packageName) ? "" : Regex.Replace(packageName, @"[^A-Za-z0-9_.]", "");
            string cmd = string.IsNullOrEmpty(filterPkg)
                ? "dumpsys notification --noredact 2>/dev/null | grep -E 'android\\.largeIcon=|android\\.picture=|uri=content://|uri=https://' | head -n 40"
                : "dumpsys notification --noredact 2>/dev/null | grep -A 28 'pkg=" + filterPkg + "' | grep -E 'android\\.largeIcon=|android\\.picture=|uri=content://|uri=https://|https://' | head -n 25";
            AdbResult r = _adb.Shell(target, cmd, 2200);
            if (!r.Success || string.IsNullOrWhiteSpace(r.Output)) return "";
            Match m = Regex.Match(r.Output, @"((?:content|https?)://[^\s\)\}"",'<>]+)");
            return m.Success ? m.Groups[1].Value.TrimEnd(',', '.', ';') : "";
        }

        /// <summary>
        /// Targeted phone-wide MediaStore lookup by Title (works even when Audio Studio Folder Scope is restricted!).
        /// Returns matched AudioTrack AND extracts Android MediaStore `album_id` & `_id` for instant `<40ms` album art streaming.
        /// </summary>
        public AudioTrack FindTrackOnPhoneMediaStore(string target, string title, out string albumId, out string mediaRowId)
        {
            albumId = "";
            mediaRowId = "";
            if (string.IsNullOrWhiteSpace(target) || string.IsNullOrWhiteSpace(title)) return null;
            string safeKey = title.Trim().Replace("'", "").Replace("\"", "").Replace(";", "").Replace("%", "");
            if (safeKey.Length < 2) return null;
            if (safeKey.Length > 36) safeKey = safeKey.Substring(0, 36);

            string cmd = "content query --uri content://media/external/audio/media --projection _id:album_id:_data:title:artist:album:duration:_size --where \"title LIKE '%" + safeKey + "%'\" 2>/dev/null | head -n 5";
            AdbResult r = _adb.Shell(target, cmd, 2600);
            if (!r.Success || string.IsNullOrWhiteSpace(r.Output)) return null;

            Match mid = Regex.Match(r.Output, @"_id=(\d+)");
            if (mid.Success) mediaRowId = mid.Groups[1].Value;
            Match malb = Regex.Match(r.Output, @"album_id=(\d+)");
            if (malb.Success) albumId = malb.Groups[1].Value;

            List<AudioTrack> parsed = ParseMediaStoreOutput(r.Output, _cacheDir);
            return parsed.Count > 0 ? parsed[0] : null;
        }

        /// <summary>
        /// Loads ALL available lyrics for a track (sidecar `.lrc`, Persian sidecar `.fa.lrc`/`-fa.lrc`, AND embedded tags)
        /// and merges them cleanly so bilingual Persian translations are NEVER lost!
        /// </summary>
        public string LoadCombinedLyricsText(string target, AudioTrack track, string embeddedLyrics)
        {
            StringBuilder sb = new StringBuilder();
            string mainLrc = LoadLrcText(target, track);
            if (!string.IsNullOrWhiteSpace(mainLrc)) sb.AppendLine(mainLrc.Trim());

            // If main .lrc has no Persian, also probe `.fa.lrc` / `_fa.lrc` sidecar next to the track!
            if (track != null && !string.IsNullOrEmpty(track.FullRemotePath) && !LrcParser.ContainsPersian(mainLrc))
            {
                string ext = Path.GetExtension(track.FullRemotePath);
                string stem = ext.Length > 0 ? track.FullRemotePath.Substring(0, track.FullRemotePath.Length - ext.Length) : track.FullRemotePath;
                string[] faCands = new string[] { stem + ".fa.lrc", stem + "_fa.lrc", stem + "-fa.lrc" };
                for (int i = 0; i < faCands.Length; i++)
                {
                    string localFa = Path.ChangeExtension(track.LocalCachePath, ".fa.lrc");
                    string err;
                    if (_sync.DownloadFile(target, faCands[i], localFa, 0, null, null, out err) && File.Exists(localFa))
                    {
                        string faTxt = LrcParser.DecodeLrcBytes(File.ReadAllBytes(localFa));
                        if (!string.IsNullOrWhiteSpace(faTxt)) { sb.AppendLine(faTxt.Trim()); break; }
                    }
                }
            }

            if (!string.IsNullOrWhiteSpace(embeddedLyrics))
            {
                string cur = sb.ToString();
                if (string.IsNullOrWhiteSpace(cur) || (LrcParser.ContainsPersian(embeddedLyrics) && !LrcParser.ContainsPersian(cur)))
                {
                    sb.AppendLine(embeddedLyrics.Trim());
                }
            }
            return sb.ToString().Trim();
        }

        public class StreamResolvedMedia
        {
            public AudioTrack MatchedTrack { get; set; }
            public byte[] CoverBytes { get; set; }
            public string DominantAccentHex { get; set; }
            public string SpecsBadge { get; set; }
            public List<LrcLine> Lyrics { get; set; }
        }

        /// <summary>
        /// 6-Channel Guaranteed Cover Art & Bilingual Lyrics Resolver for Phone Live Audio Stream (Local + Online Apps):
        /// 1) MediaSession / Notification `content://` URI direct read
        /// 2) Local library match OR Phone-wide MediaStore direct lookup
        /// 3) Android MediaStore AlbumArt (`content://media/external/audio/albumart/<album_id>`)
        /// 4) Adaptive FLAC/MP3/M4A Header Probe (up to 4MB) + folder `cover.jpg`
        /// 5) Combined sidecar `.lrc` + `.fa.lrc` + embedded FLAC/MP3/M4A lyrics
        /// 6) Online 4-Tier Cascade (Direct `https://` -> YouTube -> iTunes -> Deezer + LRCLIB)
        /// </summary>
        public StreamResolvedMedia ResolveStreamCoverAndLyrics(string target, PhoneNowPlaying np, List<AudioTrack> knownTracks)
        {
            StreamResolvedMedia res = new StreamResolvedMedia();
            if (np == null || string.IsNullOrWhiteSpace(np.Title)) return res;

            string svcTag = string.IsNullOrEmpty(np.ServiceLabel) ? "PHONE LIVE" : (np.ServiceLabel + " • LIVE");
            res.SpecsBadge = svcTag;

            AudioTrack matched = MatchTrackByTitleArtist(knownTracks, np.Title, np.Artist);
            string albumId = "", mediaRowId = "";
            if (matched == null)
            {
                matched = FindTrackOnPhoneMediaStore(target, np.Title, out albumId, out mediaRowId);
            }
            res.MatchedTrack = matched;

            // Channel 1: Direct `content://` URI from MediaSession OR active Phone Notification!
            string artUri = np.ArtUrl ?? "";
            if (string.IsNullOrEmpty(artUri))
            {
                artUri = ExtractNotificationArtUri(target, np.PackageName);
            }
            if (!string.IsNullOrEmpty(artUri) && artUri.StartsWith("content://", StringComparison.OrdinalIgnoreCase))
            {
                byte[] cb = ReadContentUriImageBytes(target, artUri);
                if (IsValidImagePayload(cb))
                {
                    res.CoverBytes = cb;
                    res.DominantAccentHex = AudioTagReader.ExtractDominantAccentHex(cb);
                }
            }

            // Channel 2 & 3: Local Track Header Probe (Bitrate/Cover/Embedded Lyrics) + Android MediaStore AlbumArt!
            string embeddedLyr = "";
            if (matched != null)
            {
                AudioTagMetadata hdrMeta = ReadRemoteTrackHeaderTags(target, matched);
                res.SpecsBadge = hdrMeta.BuildSpecsDisplay(matched.Format) + " • " + svcTag;
                embeddedLyr = hdrMeta.EmbeddedLyrics ?? "";

                if (res.CoverBytes == null && IsValidImagePayload(hdrMeta.CoverBytes))
                {
                    res.CoverBytes = hdrMeta.CoverBytes;
                    res.DominantAccentHex = hdrMeta.DominantAccentHex;
                }
                if (res.CoverBytes == null && !string.IsNullOrEmpty(albumId))
                {
                    byte[] ab = ReadContentUriImageBytes(target, "content://media/external/audio/albumart/" + albumId);
                    if (IsValidImagePayload(ab)) { res.CoverBytes = ab; res.DominantAccentHex = AudioTagReader.ExtractDominantAccentHex(ab); }
                }
                if (res.CoverBytes == null && !string.IsNullOrEmpty(mediaRowId))
                {
                    byte[] mb = ReadContentUriImageBytes(target, "content://media/external/audio/media/" + mediaRowId + "/albumart");
                    if (IsValidImagePayload(mb)) { res.CoverBytes = mb; res.DominantAccentHex = AudioTagReader.ExtractDominantAccentHex(mb); }
                }
                if (res.CoverBytes == null)
                {
                    byte[] sideCov = LoadSidecarCoverBytes(target, matched);
                    if (IsValidImagePayload(sideCov)) { res.CoverBytes = sideCov; res.DominantAccentHex = AudioTagReader.ExtractDominantAccentHex(sideCov); }
                }

                string rawLrc = LoadCombinedLyricsText(target, matched, embeddedLyr);
                if (!string.IsNullOrWhiteSpace(rawLrc)) res.Lyrics = LrcParser.Parse(rawLrc);
            }

            // Channel 6: Online 4-Tier Cover & Synced Lyrics Cascade (YouTube, Deezer, Spotify, iTunes, LRCLIB!)
            bool needCov = (res.CoverBytes == null || res.CoverBytes.Length < 256);
            bool needLrc = (res.Lyrics == null || res.Lyrics.Count == 0);
            if (needCov || needLrc)
            {
                string httpArt = (!string.IsNullOrEmpty(artUri) && artUri.StartsWith("http", StringComparison.OrdinalIgnoreCase)) ? artUri : "";
                OnlineMediaResult online = OnlineMediaMetaService.FetchOnlineCoverAndLyrics(np.Title, np.Artist, httpArt, np.MediaId, _cacheDir, needCov, needLrc);
                if (needCov && IsValidImagePayload(online.CoverBytes))
                {
                    res.CoverBytes = online.CoverBytes;
                    res.DominantAccentHex = online.DominantAccentHex;
                }
                if (needLrc && !string.IsNullOrWhiteSpace(online.LyricsRaw))
                {
                    res.Lyrics = LrcParser.Parse(online.LyricsRaw);
                }
            }
            return res;
        }

        public static AudioTrack MatchTrackByTitleArtist(List<AudioTrack> tracks, string title, string artist)
        {
            if (tracks == null || tracks.Count == 0 || string.IsNullOrWhiteSpace(title)) return null;
            string tLow = NormalizeMatchKey(title);
            string aLow = NormalizeMatchKey(artist);
            AudioTrack partial = null;
            for (int i = 0; i < tracks.Count; i++)
            {
                AudioTrack tr = tracks[i];
                string trT = NormalizeMatchKey(tr.Title);
                string trF = NormalizeMatchKey(Path.GetFileNameWithoutExtension(tr.FileName));
                if (trT == tLow || trF == tLow || (tLow.Length >= 3 && (trT.Contains(tLow) || trF.Contains(tLow))))
                {
                    string trA = NormalizeMatchKey(tr.Artist);
                    if (string.IsNullOrEmpty(aLow) || trA.Contains(aLow) || aLow.Contains(trA)) return tr;
                    if (partial == null) partial = tr;
                }
            }
            return partial;
        }
    }
}
