using System;
using System.Collections.Generic;
using System.IO;
using SyncFrame.Core.Logging;
using SyncFrame.Core.Models;

namespace SyncFrame.Services
{
    public static class CacheCleanerService
    {
        public static string GetSafeUpdatesDir() { return UserDataPaths.GetSafeUpdatesDir(); }

        private static List<string> CollectAllCacheDirs(string customAudioCacheDir)
        {
            string dataRoot = UserDataPaths.GetActiveDataRoot();
            string baseDir = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\', '/');
            string appDir = Path.Combine(baseDir, "app");
            string audioDir = string.IsNullOrWhiteSpace(customAudioCacheDir) ? UserDataPaths.GetDefaultAudioCacheDir() : customAudioCacheDir;
            string localApp = UserDataPaths.GetAppDataBackupDir();

            string[] raw = new string[]
            {
                Path.Combine(dataRoot, "updates"),
                Path.Combine(dataRoot, "thumbs"),
                Path.Combine(dataRoot, "app_icons"),
                Path.Combine(dataRoot, "lyrics_cache"),
                Path.Combine(dataRoot, "logs"),
                audioDir,
                Path.Combine(appDir, "audio_cache"),
                Path.Combine(appDir, "cache"),
                Path.Combine(appDir, "logs"),
                Path.Combine(localApp, "updates"),
                Path.Combine(localApp, "audio_cache"),
                Path.Combine(localApp, "thumbs"),
                Path.Combine(localApp, "cache"),
                Path.Combine(localApp, "EBWebView"),
                Path.Combine(localApp, "logs")
            };

            List<string> unique = new List<string>();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < raw.Length; i++)
            {
                if (string.IsNullOrWhiteSpace(raw[i])) continue;
                try
                {
                    string norm = Path.GetFullPath(raw[i]).TrimEnd('\\', '/');
                    if (seen.Add(norm)) unique.Add(norm);
                }
                catch { }
            }
            return unique;
        }

        public static string FormatSizeSmart(double mb)
        {
            if (mb <= 0.0005) return "0 KB";
            if (mb < 1.0) return string.Format("{0:F0} KB", mb * 1024.0);
            if (mb < 1024.0) return string.Format("{0:F2} MB", mb);
            return string.Format("{0:F2} GB", mb / 1024.0);
        }

        public static double MeasureTotalDataMB(string customAudioCacheDir = null)
        {
            long sum = MeasureDirBytes(UserDataPaths.GetActiveDataRoot());
            sum += MeasureDirBytes(UserDataPaths.GetAppDataBackupDir());
            if (!string.IsNullOrWhiteSpace(customAudioCacheDir))
            {
                try
                {
                    string normRoot = Path.GetFullPath(UserDataPaths.GetActiveDataRoot()).TrimEnd('\\', '/');
                    string normCust = Path.GetFullPath(customAudioCacheDir).TrimEnd('\\', '/');
                    if (!normCust.StartsWith(normRoot, StringComparison.OrdinalIgnoreCase))
                        sum += MeasureDirBytes(normCust);
                }
                catch { }
            }
            return sum / 1048576.0;
        }

        public static double MeasureTotalCacheMB(string customAudioCacheDir = null)
        {
            long sum = 0;
            List<string> dirs = CollectAllCacheDirs(customAudioCacheDir);
            for (int i = 0; i < dirs.Count; i++) sum += MeasureDirBytes(dirs[i]);
            try
            {
                string tmp = Path.GetTempPath();
                foreach (string d in Directory.GetDirectories(tmp, "SyncFrame*")) sum += MeasureDirBytes(d);
                foreach (string f in Directory.GetFiles(tmp, "syncframe_*")) { try { sum += new FileInfo(f).Length; } catch { } }
            }
            catch { }
            return sum / 1048576.0;
        }

        public static double CleanAllCaches(out int deletedEntries, string customAudioCacheDir = null)
        {
            deletedEntries = 0;
            double beforeMb = MeasureTotalCacheMB(customAudioCacheDir);
            List<string> dirs = CollectAllCacheDirs(customAudioCacheDir);
            for (int i = 0; i < dirs.Count; i++)
            {
                if (!Directory.Exists(dirs[i])) continue;
                try
                {
                    foreach (string f in Directory.GetFiles(dirs[i])) { try { File.Delete(f); deletedEntries++; } catch { } }
                    foreach (string sub in Directory.GetDirectories(dirs[i])) { try { Directory.Delete(sub, true); deletedEntries++; } catch { } }
                }
                catch { }
            }
            try
            {
                string tmp = Path.GetTempPath();
                foreach (string d in Directory.GetDirectories(tmp, "SyncFrame*")) { try { Directory.Delete(d, true); deletedEntries++; } catch { } }
                foreach (string f in Directory.GetFiles(tmp, "syncframe_*")) { try { File.Delete(f); deletedEntries++; } catch { } }
            }
            catch { }
            double afterMb = MeasureTotalCacheMB(customAudioCacheDir);
            double reclaimed = Math.Max(0.0, beforeMb - afterMb);
            AppLogger.Info("CacheCleaner", string.Format("Cleaned {0} entries ({1:F2} MB reclaimed).", deletedEntries, reclaimed));
            return reclaimed;
        }

        public static int WipeAllDataFactoryReset(string customAudioCacheDir = null)
        {
            int removed = 0;
            int cacheCnt;
            CleanAllCaches(out cacheCnt, customAudioCacheDir);
            removed += cacheCnt;

            string[] fullDirs = new string[] { UserDataPaths.GetActiveDataRoot(), UserDataPaths.GetAppDataBackupDir() };
            for (int i = 0; i < fullDirs.Length; i++)
            {
                string d = fullDirs[i];
                if (string.IsNullOrWhiteSpace(d) || !Directory.Exists(d)) continue;
                try
                {
                    foreach (string f in Directory.GetFiles(d)) { try { File.Delete(f); removed++; } catch { } }
                    foreach (string sub in Directory.GetDirectories(d)) { try { Directory.Delete(sub, true); removed++; } catch { } }
                }
                catch { }
            }
            try
            {
                string legacyCfg = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "app", UserDataPaths.ConfigFileName);
                if (File.Exists(legacyCfg)) { File.Delete(legacyCfg); removed++; }
            }
            catch { }
            return removed;
        }

        private static long MeasureDirBytes(string dir)
        {
            if (string.IsNullOrWhiteSpace(dir) || !Directory.Exists(dir)) return 0;
            long sum = 0;
            try
            {
                foreach (string f in Directory.GetFiles(dir, "*", SearchOption.AllDirectories))
                {
                    try { sum += new FileInfo(f).Length; } catch { }
                }
            }
            catch { }
            return sum;
        }
    }
}
