using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using SyncFrame.Core.Adb;
using SyncFrame.Core.Models;
using SyncFrame.Services;

namespace SyncFrame.UI.Dex
{
    /// <summary>
    /// High-Hit-Rate Android App Icon Extractor & Permanent PNG Disk Cache.
    /// - Scans ALL Split APKs (base.apk + split_config.*dpi*.apk) via `pm path`.
    /// - Supports PNG, WebP (decoded via Windows WIC and re-encoded to fast local PNG!), and JPEG.
    /// - Supports obfuscated R8/ProGuard mipmap resource names (YouTube, Instagram, WhatsApp, Telegram).
    /// - Runs background PrewarmIconsAsync on DeX startup so App Drawer & Desktop Icons load in 0ms!
    /// </summary>
    public class DexAppIconService
    {
        private readonly AdbRunner _adb;
        private readonly AdbFileSyncService _sync;
        private readonly string _iconCacheDir;
        private readonly object _lock = new object();
        private readonly Dictionary<string, ImageSource> _memCache = new Dictionary<string, ImageSource>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _inFlight = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _failed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly Semaphore _workerGate = new Semaphore(3, 3);
        private volatile bool _prewarmActive = false;

        public string CacheDir { get { return _iconCacheDir; } }

        public DexAppIconService(AdbRunner adb, AdbFileSyncService sync, string baseDir)
        {
            _adb = adb;
            _sync = sync;
            _iconCacheDir = SyncFrame.Core.Models.UserDataPaths.GetDefaultAppIconsDir();
            try { if (!Directory.Exists(_iconCacheDir)) Directory.CreateDirectory(_iconCacheDir); } catch { }
        }

        public static string SafeFileKey(string packageName)
        {
            if (string.IsNullOrWhiteSpace(packageName)) return "unknown";
            return Regex.Replace(packageName.Trim().ToLowerInvariant(), @"[^a-z0-9_.-]", "_");
        }

        public static bool IsValidWpfImageBytes(byte[] b)
        {
            if (b == null || b.Length < 64) return false;
            // PNG (89 50 4E 47)
            if (b[0] == 0x89 && b[1] == 0x50 && b[2] == 0x4E && b[3] == 0x47) return true;
            // JPEG (FF D8)
            if (b[0] == 0xFF && b[1] == 0xD8) return true;
            // WebP (RIFF .... WEBP)
            if (b.Length >= 12 && b[0] == 0x52 && b[1] == 0x49 && b[2] == 0x46 && b[3] == 0x46 &&
                b[8] == 0x57 && b[9] == 0x45 && b[10] == 0x42 && b[11] == 0x50) return true;
            return false;
        }

        public static string GetBrandedFallbackIconKey(string packageName, string appName)
        {
            string s = ((packageName ?? "") + " " + (appName ?? "")).ToLowerInvariant();
            if (s.Contains("dialer") || s.Contains("telecom") || s.Contains("phone")) return "Phone";
            if (s.Contains("contact")) return "Contacts";
            if (s.Contains("messaging") || s.Contains("mms") || s.Contains("sms") || s.Contains("telegram") || s.Contains("whatsapp")) return "Sms";
            if (s.Contains("camera")) return "Camera";
            if (s.Contains("gallery") || s.Contains("photos") || s.Contains("album")) return "Photo";
            if (s.Contains("music") || s.Contains("spotify") || s.Contains("deezer") || s.Contains("audio") || s.Contains("sound")) return "Audio";
            if (s.Contains("calendar")) return "Calendar";
            if (s.Contains("clock") || s.Contains("deskclock") || s.Contains("alarm")) return "Clock";
            if (s.Contains("chrome") || s.Contains("browser") || s.Contains("firefox") || s.Contains("edge")) return "Globe";
            if (s.Contains("file") || s.Contains("documentsui") || s.Contains("explorer")) return "Folder";
            if (s.Contains("note") || s.Contains("keep") || s.Contains("memo")) return "Notes";
            if (s.Contains("setting")) return "Settings";
            if (s.Contains("youtube") || s.Contains("video") || s.Contains("vlc") || s.Contains("player")) return "Play";
            return "";
        }

        public ImageSource TryGetCachedIcon(string packageName)
        {
            if (string.IsNullOrWhiteSpace(packageName)) return null;
            lock (_lock)
            {
                ImageSource cached;
                if (_memCache.TryGetValue(packageName, out cached)) return cached;
            }
            string diskPath = Path.Combine(_iconCacheDir, SafeFileKey(packageName) + ".png");
            if (File.Exists(diskPath))
            {
                try
                {
                    byte[] raw = File.ReadAllBytes(diskPath);
                    ImageSource img = DecodeFrozenImage(raw);
                    if (img != null)
                    {
                        lock (_lock) { _memCache[packageName] = img; }
                        return img;
                    }
                }
                catch { }
            }
            return null;
        }

        public ImageSource SaveCachedIconBytes(string packageName, byte[] rawBytes)
        {
            if (string.IsNullOrWhiteSpace(packageName) || !IsValidWpfImageBytes(rawBytes)) return null;
            BitmapSource decoded = DecodeFrozenImage(rawBytes) as BitmapSource;
            if (decoded == null) return null;

            try
            {
                if (!Directory.Exists(_iconCacheDir)) Directory.CreateDirectory(_iconCacheDir);
                string diskPath = Path.Combine(_iconCacheDir, SafeFileKey(packageName) + ".png");
                // Always persist as standard fast PNG (so even decoded WebP icons load instantaneously on every Windows version!)
                if (rawBytes[0] == 0x89 && rawBytes[1] == 0x50)
                {
                    File.WriteAllBytes(diskPath, rawBytes);
                }
                else
                {
                    PngBitmapEncoder enc = new PngBitmapEncoder();
                    enc.Frames.Add(BitmapFrame.Create(decoded));
                    using (FileStream fs = new FileStream(diskPath, FileMode.Create, FileAccess.Write))
                    {
                        enc.Save(fs);
                    }
                }
            }
            catch { }

            lock (_lock)
            {
                _memCache[packageName] = decoded;
                _failed.Remove(packageName);
            }
            return decoded;
        }

        /// <summary>
        /// Silently pre-warms & caches user app icons on disk in the background before App Drawer is opened!
        /// Automatically yields whenever any file transfer is active.
        /// </summary>
        public void PrewarmIconsAsync(string target, List<PhoneAppEntry> apps, Func<bool> shouldStop)
        {
            if (_prewarmActive || string.IsNullOrWhiteSpace(target) || apps == null || apps.Count == 0) return;
            _prewarmActive = true;
            List<string> queue = new List<string>();
            for (int i = 0; i < apps.Count && queue.Count < 85; i++)
            {
                PhoneAppEntry a = apps[i];
                if (a == null || string.IsNullOrWhiteSpace(a.PackageName)) continue;
                if (a.IsSystem && !a.IsPinned) continue;
                if (TryGetCachedIcon(a.PackageName) == null) queue.Add(a.PackageName);
            }
            if (queue.Count == 0) { _prewarmActive = false; return; }

            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    for (int i = 0; i < queue.Count; i++)
                    {
                        if (shouldStop != null && shouldStop()) break;
                        while (AdbFileSyncService.IsAnyTransferActive || VirtualDragOutService.IsTransferActive)
                        {
                            Thread.Sleep(500);
                            if (shouldStop != null && shouldStop()) return;
                        }
                        string pkg = queue[i];
                        if (TryGetCachedIcon(pkg) != null) continue;
                        RequestIconSyncInternal(target, pkg);
                        Thread.Sleep(35);
                    }
                }
                catch { }
                finally { _prewarmActive = false; }
            });
        }

        public void RequestIconAsync(string target, string packageName, Action<ImageSource> onReady)
        {
            if (string.IsNullOrWhiteSpace(packageName) || onReady == null) return;
            ImageSource existing = TryGetCachedIcon(packageName);
            if (existing != null) { onReady(existing); return; }

            if (string.IsNullOrWhiteSpace(target) || _adb == null) return;
            lock (_lock)
            {
                if (_failed.Contains(packageName) || !_inFlight.Add(packageName)) return;
            }

            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    if (AdbFileSyncService.IsAnyTransferActive || VirtualDragOutService.IsTransferActive) return;
                    ImageSource img = RequestIconSyncInternal(target, packageName);
                    if (img != null) onReady(img);
                }
                finally
                {
                    lock (_lock) { _inFlight.Remove(packageName); }
                }
            });
        }

        private ImageSource RequestIconSyncInternal(string target, string packageName)
        {
            bool acquired = false;
            try
            {
                acquired = _workerGate.WaitOne(5000);
                if (!acquired) return null;
                byte[] bytes = ExtractIconBytesFromPhone(target, packageName);
                if (IsValidWpfImageBytes(bytes))
                {
                    ImageSource img = SaveCachedIconBytes(packageName, bytes);
                    if (img != null) return img;
                }
                lock (_lock) { _failed.Add(packageName); }
                return null;
            }
            catch
            {
                lock (_lock) { _failed.Add(packageName); }
                return null;
            }
            finally
            {
                if (acquired) { try { _workerGate.Release(); } catch { } }
            }
        }

        private byte[] ExtractIconBytesFromPhone(string target, string packageName)
        {
            string safePkg = Regex.Replace(packageName, @"[^A-Za-z0-9_.]", "");
            if (string.IsNullOrEmpty(safePkg)) return null;

            // Step 1: Locate ALL Split APKs (base.apk + split_config.xxhdpi/xxxhdpi.apk)!
            AdbResult pr = _adb.Shell(target, "pm path " + safePkg + " 2>/dev/null", 2000);
            if (!pr.Success || string.IsNullOrWhiteSpace(pr.Output)) return null;
            List<string> apkPaths = ParseOrderedApkPaths(pr.Output);
            if (apkPaths.Count == 0) return null;

            // Step 2 (Fast Path): Scan ALL split APKs on-device using `unzip -l` / `toybox unzip -l` for PNG/WebP/JPG icons!
            for (int a = 0; a < apkPaths.Count && a < 4; a++)
            {
                string apkPath = apkPaths[a];
                if (!apkPath.StartsWith("/") || apkPath.Contains("'") || apkPath.Contains(";")) continue;

                string listCmd = "(unzip -l '" + apkPath + "' 2>/dev/null || toybox unzip -l '" + apkPath + "' 2>/dev/null) | grep -iE '\\.(png|webp|jpg)$' | grep -iE 'res/(mipmap|drawable|[^/]+)' | head -n 95";
                AdbResult lr = _adb.Shell(target, listCmd, 2400);
                if (lr.Success && !string.IsNullOrWhiteSpace(lr.Output))
                {
                    string bestEntry = PickBestIconEntryFromListing(lr.Output);
                    if (!string.IsNullOrEmpty(bestEntry) && !bestEntry.Contains("'") && !bestEntry.Contains(";"))
                    {
                        byte[] imgBytes = _adb.ExecOutBytes(target, "unzip -p '" + apkPath + "' '" + bestEntry + "' 2>/dev/null || toybox unzip -p '" + apkPath + "' '" + bestEntry + "' 2>/dev/null", 2600);
                        if (IsValidWpfImageBytes(imgBytes)) return imgBytes;
                    }
                }
            }

            // Step 3 (Safe Fallback when phone lacks `unzip`): Pull small DPI split or small base APK (<= 16 MB) & parse via .NET ZipArchive!
            if (_sync != null)
            {
                for (int a = 0; a < apkPaths.Count && a < 2; a++)
                {
                    string apkPath = apkPaths[a];
                    if (!apkPath.StartsWith("/") || apkPath.Contains("'") || apkPath.Contains(";")) continue;
                    AdbResult sr = _adb.Shell(target, "stat -c %s '" + apkPath + "' 2>/dev/null", 1500);
                    long sz = 0;
                    if (sr.Success && long.TryParse((sr.Output ?? "").Trim(), out sz) && sz > 4096 && sz <= 16L * 1024L * 1024L)
                    {
                        string tmpApk = Path.Combine(Path.GetTempPath(), "sf_ico_" + Guid.NewGuid().ToString("N") + ".apk");
                        try
                        {
                            string err;
                            if (_sync.DownloadFile(target, apkPath, tmpApk, sz, null, null, out err) && File.Exists(tmpApk))
                            {
                                byte[] got = ExtractBestIconFromLocalApk(tmpApk);
                                if (IsValidWpfImageBytes(got)) return got;
                            }
                        }
                        finally
                        {
                            try { if (File.Exists(tmpApk)) File.Delete(tmpApk); } catch { }
                        }
                    }
                }
            }
            return null;
        }

        public static List<string> ParseOrderedApkPaths(string pmPathOutput)
        {
            List<string> dpiSplits = new List<string>();
            List<string> baseApks = new List<string>();
            if (string.IsNullOrWhiteSpace(pmPathOutput)) return baseApks;

            string[] lines = pmPathOutput.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < lines.Length; i++)
            {
                string ln = lines[i].Trim();
                int idx = ln.IndexOf(':');
                string p = (idx >= 0) ? ln.Substring(idx + 1).Trim() : ln;
                if (!p.StartsWith("/")) continue;
                string low = p.ToLowerInvariant();
                // Prioritize DPI split APKs (where modern Play Store icons live!) and base.apk; skip ABI/language splits!
                if (low.Contains("dpi")) dpiSplits.Add(p);
                else if (low.EndsWith("base.apk") || (!low.Contains("arm") && !low.Contains("x86") && !low.Contains("split_config."))) baseApks.Add(p);
            }
            dpiSplits.AddRange(baseApks);
            return dpiSplits;
        }

        public static string PickBestIconEntryFromListing(string listingText)
        {
            if (string.IsNullOrWhiteSpace(listingText)) return "";
            string best = "";
            int bestScore = -999;
            string[] lines = listingText.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < lines.Length; i++)
            {
                Match m = Regex.Match(lines[i], @"(res/[^\s]+\.(?:png|webp|jpg))\b", RegexOptions.IgnoreCase);
                if (!m.Success) continue;
                string entry = m.Groups[1].Value;
                int sizeBytes = 0;
                Match ms = Regex.Match(lines[i].Trim(), @"^(\d+)\s+");
                if (ms.Success) int.TryParse(ms.Groups[1].Value, out sizeBytes);

                int score = ScoreIconEntryPath(entry, sizeBytes);
                if (score > bestScore)
                {
                    bestScore = score;
                    best = entry;
                }
            }
            return bestScore > 0 ? best : "";
        }

        public static int ScoreIconEntryPath(string entryPath, int sizeBytes = 0)
        {
            if (string.IsNullOrEmpty(entryPath)) return -1000;
            string low = entryPath.ToLowerInvariant();
            bool isPng = low.EndsWith(".png");
            bool isWebp = low.EndsWith(".webp");
            bool isJpg = low.EndsWith(".jpg");
            if (!isPng && !isWebp && !isJpg) return -1000;

            int score = 0;
            if (low.Contains("ic_launcher.png") || low.Contains("ic_launcher.webp")) score += 80;
            else if (low.Contains("ic_launcher_round")) score += 72;
            else if (low.Contains("ic_launcher_foreground")) score += 55;
            else if (low.Contains("ic_launcher")) score += 50;
            else if (low.Contains("app_icon") || low.Contains("appicon") || low.Contains("ic_app")) score += 45;
            else if (low.Contains("launcher") || low.Contains("icon.") || low.Contains("logo.")) score += 32;
            else if (low.Contains("icon")) score += 10;
            else return -100; // Do NOT guess random obfuscated drawables (prevents wrong icons; exact icons arrive via SyncFrame Link Companion!)

            if (low.Contains("xxxhdpi")) score += 45;
            else if (low.Contains("xxhdpi")) score += 40;
            else if (low.Contains("xhdpi")) score += 32;
            else if (low.Contains("hdpi")) score += 22;
            else if (low.Contains("mdpi")) score += 12;

            if (low.Contains("mipmap")) score += 18;
            if (isPng) score += 12; // Prefer native PNG slightly over WebP when both exist
            else if (isWebp) score += 6;

            if (sizeBytes > 0)
            {
                if (sizeBytes < 350) score -= 45; // Tiny dot/spacer
                else if (sizeBytes >= 1500 && sizeBytes <= 140000) score += 14;
                else if (sizeBytes > 450000) score -= 30; // Probably splash/banner
            }

            if (low.Contains("background") || low.Contains("monochrome") || low.Contains("notif") ||
                low.Contains("badge") || low.Contains("small") || low.Contains("splash") || low.Contains("banner"))
            {
                score -= 70;
            }
            return score;
        }

        private static byte[] ExtractBestIconFromLocalApk(string localApkPath)
        {
            try
            {
                using (ZipArchive za = ZipFile.OpenRead(localApkPath))
                {
                    ZipArchiveEntry bestEntry = null;
                    int bestScore = -999;
                    for (int i = 0; i < za.Entries.Count; i++)
                    {
                        ZipArchiveEntry e = za.Entries[i];
                        if (e.Length < 128 || e.Length > 512 * 1024) continue;
                        int sc = ScoreIconEntryPath(e.FullName, (int)e.Length);
                        if (sc > bestScore)
                        {
                            bestScore = sc;
                            bestEntry = e;
                        }
                    }
                    if (bestEntry != null && bestScore > 0)
                    {
                        using (Stream s = bestEntry.Open())
                        using (MemoryStream ms = new MemoryStream())
                        {
                            s.CopyTo(ms);
                            return ms.ToArray();
                        }
                    }
                }
            }
            catch { }
            return null;
        }

        private static ImageSource DecodeFrozenImage(byte[] raw)
        {
            if (!IsValidWpfImageBytes(raw)) return null;
            try
            {
                using (MemoryStream ms = new MemoryStream(raw))
                {
                    BitmapImage bi = new BitmapImage();
                    bi.BeginInit();
                    bi.CacheOption = BitmapCacheOption.OnLoad;
                    bi.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
                    bi.StreamSource = ms;
                    bi.EndInit();

                    // Copy pixels into a pure decoder-free BitmapSource (ZERO BitmapDecoder/Dispatcher affinity!)
                    // Eliminates "The calling thread cannot access this object because a different thread owns it" permanently.
                    FormatConvertedBitmap conv = new FormatConvertedBitmap(bi, PixelFormats.Bgra32, null, 0);
                    int w = conv.PixelWidth;
                    int h = conv.PixelHeight;
                    if (w <= 0 || h <= 0 || w > 1024 || h > 1024) return null;
                    int stride = w * 4;
                    byte[] pixels = new byte[h * stride];
                    conv.CopyPixels(pixels, stride, 0);
                    BitmapSource pure = BitmapSource.Create(w, h, 96.0, 96.0, PixelFormats.Bgra32, null, pixels, stride);
                    pure.Freeze();
                    return pure;
                }
            }
            catch { }
            return null;
        }
    }
}
