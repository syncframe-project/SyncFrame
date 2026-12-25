using System;
using System.IO;
using SyncFrame.Core.Logging;

namespace SyncFrame.Core.Models
{
    /// <summary>
    /// Resolves persistent user data directory (%LocalAppData%\SyncFrame) so updating or replacing
    /// the SyncFrame installation folder NEVER erases settings, saved phone IPs, or DeX widget layouts.
    /// Drop a `portable.flag` file beside SyncFrame.exe (or inside app\) to force 100% portable mode.
    /// </summary>
    public static class UserDataPaths
    {
        public const string PortableFlagName = "portable.flag";
        public const string ConfigFileName = "syncframe_config.json";
        public const string MigratedBackupName = "syncframe_config.migrated.bak";

        public static bool IsPortableMode(string installRootDir, string legacyAppDir)
        {
            try
            {
                if (!string.IsNullOrWhiteSpace(installRootDir) && File.Exists(Path.Combine(installRootDir, PortableFlagName)))
                    return true;
                if (!string.IsNullOrWhiteSpace(legacyAppDir) && File.Exists(Path.Combine(legacyAppDir, PortableFlagName)))
                    return true;
            }
            catch { }
            return false;
        }

        public static string ResolveDataDirectory(string installRootDir, string legacyAppDir, string overrideLocalAppData = null)
        {
            string fallback = !string.IsNullOrWhiteSpace(legacyAppDir) ? legacyAppDir : (installRootDir ?? ".");
            if (IsPortableMode(installRootDir, legacyAppDir))
                return fallback;

            try
            {
                string localBase = !string.IsNullOrWhiteSpace(overrideLocalAppData)
                    ? overrideLocalAppData
                    : Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                if (string.IsNullOrWhiteSpace(localBase)) return fallback;

                string target = Path.Combine(localBase, "SyncFrame");
                if (!Directory.Exists(target)) Directory.CreateDirectory(target);
                return target;
            }
            catch
            {
                return fallback;
            }
        }

        /// <summary>
        /// Safely migrates an existing legacy app\syncframe_config.json into %LocalAppData%\SyncFrame\
        /// on first run, writing atomically and preserving a backup copy so zero user data is ever lost.
        /// </summary>
        public static bool MigrateLegacyConfigIfNeeded(string legacyAppDir, string targetDataDir)
        {
            if (string.IsNullOrWhiteSpace(legacyAppDir) || string.IsNullOrWhiteSpace(targetDataDir)) return false;
            try
            {
                string normLegacy = Path.GetFullPath(legacyAppDir).TrimEnd('\\', '/');
                string normTarget = Path.GetFullPath(targetDataDir).TrimEnd('\\', '/');
                if (string.Equals(normLegacy, normTarget, StringComparison.OrdinalIgnoreCase)) return false;

                string srcCfg = Path.Combine(normLegacy, ConfigFileName);
                string dstCfg = Path.Combine(normTarget, ConfigFileName);
                if (!File.Exists(srcCfg) || File.Exists(dstCfg)) return false;

                if (!Directory.Exists(normTarget)) Directory.CreateDirectory(normTarget);
                string tmp = dstCfg + ".migrating.tmp";
                File.Copy(srcCfg, tmp, true);
                if (File.Exists(dstCfg)) File.Delete(dstCfg);
                File.Move(tmp, dstCfg);

                try
                {
                    string bak = Path.Combine(normLegacy, MigratedBackupName);
                    if (!File.Exists(bak)) File.Copy(srcCfg, bak, false);
                }
                catch { }

                AppLogger.Info("Migration", "Migrated legacy config to persistent user profile: " + dstCfg);
                return true;
            }
            catch (Exception ex)
            {
                AppLogger.Warn("Migration", "Config migration skipped: " + ex.Message);
                return false;
            }
        }
    }
}
