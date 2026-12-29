using System;
using System.IO;
using SyncFrame.Core.Logging;
using SyncFrame.Core.Models;

namespace SyncFrame.Services
{
    public static class CacheCleanerService
    {
        public static string GetSafeUpdatesDir() { return UserDataPaths.GetSafeUpdatesDir(); }

        public static double MeasureTotalCacheMB(string customAudioCacheDir = null)
        {
            long sum = 0;
            string dataRoot = UserDataPaths.GetActiveDataRoot();
            string audioDir = string.IsNullOrWhiteSpace(customAudioCacheDir) ? UserDataPaths.GetDefaultAudioCacheDir() : customAudioCacheDir;
            string localApp = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SyncFrame");

            string[] dirs = new string[]
            {
                Path.Combine(dataRoot, "updates"),
                Path.Combine(dataRoot, "thumbs"),
                audioDir,
                Path.Combine(localApp, "updates"),
                Path.Combine(localApp, "audio_cache"),
                Path.Combine(localApp, "thumbs"),
                Path.Combine(localApp, "EBWebView")
            };
            for (int i = 0; i < dirs.Length; i++) sum += MeasureDirBytes(dirs[i]);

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
            string dataRoot = UserDataPaths.GetActiveDataRoot();
            string audioDir = string.IsNullOrWhiteSpace(customAudioCacheDir) ? UserDataPaths.GetDefaultAudioCacheDir() : customAudioCacheDir;
            string localApp = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SyncFrame");

            string[] dirs = new string[]
            {
                Path.Combine(dataRoot, "updates"),
                Path.Combine(dataRoot, "thumbs"),
                audioDir,
                Path.Combine(localApp, "updates"),
                Path.Combine(localApp, "audio_cache"),
                Path.Combine(localApp, "thumbs"),
                Path.Combine(localApp, "EBWebView")
            };
            for (int i = 0; i < dirs.Length; i++)
            {
                if (string.IsNullOrWhiteSpace(dirs[i]) || !Directory.Exists(dirs[i])) continue;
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
            AppLogger.Info("CacheCleaner", string.Format("Cleaned {0} entries ({1:F1} MB reclaimed).", deletedEntries, reclaimed));
            return reclaimed;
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
