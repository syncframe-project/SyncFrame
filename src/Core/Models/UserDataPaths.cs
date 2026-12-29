using System;
using System.IO;
using SyncFrame.Core.Logging;

namespace SyncFrame.Core.Models
{
    public static class UserDataPaths
    {
        public const string PortableFlagName = "portable.flag";
        public const string ConfigFileName = "syncframe_config.json";
        public const string MigratedBackupName = "syncframe_config.migrated.bak";
        public const string DataFolderName = "SyncFrameData";

        private static string _resolvedRoot = "";

        public static bool IsPortableMode(string installRootDir, string legacyAppDir)
        {
            return true;
        }

        public static string ResolveDataDirectory(string installRootDir, string legacyAppDir, string overrideLocalAppData = null)
        {
            if (!string.IsNullOrWhiteSpace(overrideLocalAppData))
            {
                string ov = Path.Combine(overrideLocalAppData, "SyncFrame");
                try { if (!Directory.Exists(ov)) Directory.CreateDirectory(ov); } catch { }
                return ov;
            }

            string baseDir = !string.IsNullOrWhiteSpace(installRootDir)
                ? installRootDir
                : (!string.IsNullOrWhiteSpace(legacyAppDir) ? Path.GetDirectoryName(legacyAppDir) : AppDomain.CurrentDomain.BaseDirectory);
            if (string.IsNullOrWhiteSpace(baseDir)) baseDir = ".";

            string target = Path.Combine(baseDir.TrimEnd('\\', '/'), DataFolderName);
            try
            {
                if (!Directory.Exists(target)) Directory.CreateDirectory(target);
                _resolvedRoot = target;
                return target;
            }
            catch
            {
                string fallback = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SyncFrame");
                try { if (!Directory.Exists(fallback)) Directory.CreateDirectory(fallback); } catch { }
                _resolvedRoot = fallback;
                return fallback;
            }
        }

        public static string GetActiveDataRoot()
        {
            if (!string.IsNullOrWhiteSpace(_resolvedRoot)) return _resolvedRoot;
            return ResolveDataDirectory(AppDomain.CurrentDomain.BaseDirectory, "");
        }

        public static string GetSubFolder(string subName)
        {
            string dir = Path.Combine(GetActiveDataRoot(), subName);
            try { if (!Directory.Exists(dir)) Directory.CreateDirectory(dir); } catch { }
            return dir;
        }

        public static string GetDefaultDownloadsDir() { return GetSubFolder("downloads"); }
        public static string GetDefaultScansDir() { return GetSubFolder("scans"); }
        public static string GetDefaultAudioCacheDir() { return GetSubFolder("audio_cache"); }
        public static string GetDefaultLyricsCacheDir() { return GetSubFolder("lyrics_cache"); }
        public static string GetDefaultThumbsDir() { return GetSubFolder("thumbs"); }
        public static string GetSafeUpdatesDir() { return GetSubFolder("updates"); }
        public static string GetDefaultAppIconsDir() { return GetSubFolder("app_icons"); }

        public static string GetAppDataBackupDir()
        {
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (string.IsNullOrWhiteSpace(local)) local = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            return Path.Combine(local, "SyncFrame");
        }

        public static string GetAppDataBackupConfigPath()
        {
            return Path.Combine(GetAppDataBackupDir(), "syncframe_config.backup.json");
        }

        public static bool BackupConfigToAppData(string sourceConfigPath)
        {
            if (string.IsNullOrWhiteSpace(sourceConfigPath) || !File.Exists(sourceConfigPath)) return false;
            try
            {
                string dir = GetAppDataBackupDir();
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                string dst = GetAppDataBackupConfigPath();
                if (string.Equals(Path.GetFullPath(sourceConfigPath), Path.GetFullPath(dst), StringComparison.OrdinalIgnoreCase)) return true;
                File.Copy(sourceConfigPath, dst, true);
                return true;
            }
            catch { return false; }
        }

        public static bool RestoreConfigFromAppData(string targetConfigPath, out string restoredSource)
        {
            restoredSource = "";
            if (string.IsNullOrWhiteSpace(targetConfigPath)) return false;
            try
            {
                string dir = GetAppDataBackupDir();
                string[] cands = new string[]
                {
                    GetAppDataBackupConfigPath(),
                    Path.Combine(dir, ConfigFileName)
                };
                for (int i = 0; i < cands.Length; i++)
                {
                    if (!File.Exists(cands[i])) continue;
                    string parent = Path.GetDirectoryName(targetConfigPath);
                    if (!string.IsNullOrEmpty(parent) && !Directory.Exists(parent)) Directory.CreateDirectory(parent);
                    File.Copy(cands[i], targetConfigPath, true);
                    restoredSource = cands[i];
                    return true;
                }
            }
            catch { }
            return false;
        }

        public static bool MigrateLegacyConfigIfNeeded(string legacyAppDir, string targetDataDir)
        {
            if (string.IsNullOrWhiteSpace(targetDataDir)) return false;
            try
            {
                string dstCfg = Path.Combine(Path.GetFullPath(targetDataDir).TrimEnd('\\', '/'), ConfigFileName);
                if (File.Exists(dstCfg)) return false;

                string[] candidates = new string[]
                {
                    !string.IsNullOrWhiteSpace(legacyAppDir) ? Path.Combine(legacyAppDir, ConfigFileName) : "",
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SyncFrame", ConfigFileName)
                };

                for (int i = 0; i < candidates.Length; i++)
                {
                    string srcCfg = candidates[i];
                    if (string.IsNullOrWhiteSpace(srcCfg) || !File.Exists(srcCfg)) continue;
                    if (string.Equals(Path.GetFullPath(srcCfg), Path.GetFullPath(dstCfg), StringComparison.OrdinalIgnoreCase)) continue;

                    if (!Directory.Exists(targetDataDir)) Directory.CreateDirectory(targetDataDir);
                    File.Copy(srcCfg, dstCfg, true);
                    AppLogger.Info("Migration", "Migrated config into dedicated SyncFrameData folder: " + dstCfg);
                    return true;
                }
            }
            catch (Exception ex)
            {
                AppLogger.Warn("Migration", "Config migration skipped: " + ex.Message);
            }
            return false;
        }
    }
}
