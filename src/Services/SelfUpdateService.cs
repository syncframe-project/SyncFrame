using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using SyncFrame.Core.Logging;

namespace SyncFrame.Services
{
    /// <summary>
    /// 1-Click In-Place Self-Updater for SyncFrame Windows.
    /// Downloads the release ZIP into %TEMP%, optionally verifies SHA-256 against SHA256SUMS.txt,
    /// extracts to a staging folder, validates SyncFrame.exe, and runs a safe swap script that
    /// updates ONLY core binaries/assets while preserving user settings, adb/scrcpy &amp; caches.
    /// </summary>
    public static class SelfUpdateService
    {
        public static string ComputeFileSha256Hex(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath)) return "";
            using (FileStream fs = File.OpenRead(filePath))
            using (SHA256 sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(fs);
                StringBuilder sb = new StringBuilder(hash.Length * 2);
                for (int i = 0; i < hash.Length; i++) sb.Append(hash[i].ToString("X2"));
                return sb.ToString();
            }
        }

        public static string ParseExpectedSha256(string shaSumsContent, string targetFileName)
        {
            if (string.IsNullOrWhiteSpace(shaSumsContent) || string.IsNullOrWhiteSpace(targetFileName)) return "";
            string[] lines = shaSumsContent.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < lines.Length; i++)
            {
                string ln = lines[i].Trim();
                if (ln.Length < 65) continue;
                string hashPart = ln.Substring(0, 64);
                bool isHex = true;
                for (int k = 0; k < 64; k++)
                {
                    char c = hashPart[k];
                    if (!((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F')))
                    {
                        isHex = false;
                        break;
                    }
                }
                if (!isHex) continue;
                string rest = ln.Substring(64).Trim();
                if (rest.IndexOf(targetFileName, StringComparison.OrdinalIgnoreCase) >= 0)
                    return hashPart.ToUpperInvariant();
            }
            return "";
        }

        public static string FindExtractedPayloadRoot(string extractDir)
        {
            if (string.IsNullOrWhiteSpace(extractDir) || !Directory.Exists(extractDir)) return "";
            if (File.Exists(Path.Combine(extractDir, "SyncFrame.exe"))) return extractDir;

            string[] subDirs = Directory.GetDirectories(extractDir);
            for (int i = 0; i < subDirs.Length; i++)
            {
                if (File.Exists(Path.Combine(subDirs[i], "SyncFrame.exe")))
                    return subDirs[i];
            }
            return "";
        }

        private static bool IsSourceTreeRoot(string dir)
        {
            if (string.IsNullOrWhiteSpace(dir) || !Directory.Exists(dir)) return false;
            return File.Exists(Path.Combine(dir, "dev", "Build.ps1")) &&
                   Directory.Exists(Path.Combine(dir, "src"));
        }

        /// <summary>
        /// Detects whether an extracted ZIP is a prebuilt "Portable" package (contains SyncFrame.exe)
        /// or a "Source" release package (contains src/ + dev/Build.ps1) — handles both flat &amp; nested ZIPs!
        /// </summary>
        public static string DetectExtractedPackageKind(string extractDir, out string payloadRoot)
        {
            payloadRoot = FindExtractedPayloadRoot(extractDir);
            if (!string.IsNullOrEmpty(payloadRoot)) return "Portable";

            if (IsSourceTreeRoot(extractDir))
            {
                payloadRoot = extractDir;
                return "Source";
            }
            if (!string.IsNullOrWhiteSpace(extractDir) && Directory.Exists(extractDir))
            {
                string[] subDirs = Directory.GetDirectories(extractDir);
                for (int i = 0; i < subDirs.Length; i++)
                {
                    if (IsSourceTreeRoot(subDirs[i]))
                    {
                        payloadRoot = subDirs[i];
                        return "Source";
                    }
                }
            }
            payloadRoot = "";
            return "";
        }

        /// <summary>
        /// Builds a safe Unicode swap-and-rebuild script for Source/Dev ZIP packages:
        /// - Mirrors ONLY code/assets folders (src, companion, dev, tests, next-gen, .github, appssets)
        ///   so deleted legacy files are cleaned automatically while 100% preserving .git, docs\screenshots,
        ///   appin (adb/scrcpy/APK) and user settings!
        /// - Automatically compiles the new SyncFrame.exe via dev\Build.ps1 and launches it cleanly.
        /// </summary>
        public static string BuildApplySourceZipScript(int currentPid, string payloadRoot, string installRoot, string exePath, string stagingDir)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("@echo off");
            sb.AppendLine("chcp 65001 >NUL");
            sb.AppendLine("title SyncFrame Local ZIP Updater");
            sb.AppendLine("setlocal enabledelayedexpansion");
            sb.AppendLine("set \"PID=" + currentPid + "\"");
            sb.AppendLine("set \"SRC=" + payloadRoot.TrimEnd('\\') + "\"");
            sb.AppendLine("set \"DST=" + installRoot.TrimEnd('\\') + "\"");
            sb.AppendLine("set \"EXE=" + exePath + "\"");
            sb.AppendLine("set \"STG=" + stagingDir.TrimEnd('\\') + "\"");
            sb.AppendLine("echo === SyncFrame Local ZIP Updater ===");
            sb.AppendLine("echo Waiting for SyncFrame to close...");
            sb.AppendLine("set /a TRIES=0");
            sb.AppendLine(":waitloop");
            sb.AppendLine("tasklist /FI \"PID eq %PID%\" 2>NUL | find /I \"%PID%\" >NUL");
            sb.AppendLine("if \"%ERRORLEVEL%\"==\"0\" (");
            sb.AppendLine("  set /a TRIES+=1");
            sb.AppendLine("  if !TRIES! GEQ 25 goto :syncsrc");
            sb.AppendLine("  ping -n 2 127.0.0.1 >NUL");
            sb.AppendLine("  goto :waitloop");
            sb.AppendLine(")");
            sb.AppendLine(":syncsrc");
            sb.AppendLine("echo Updating source files - preserving .git, screenshots, adb/scrcpy and settings...");
            sb.AppendLine("for %%D in (src companion dev tests next-gen .github packaging) do (");
            sb.AppendLine("  if exist \"%SRC%\\%%D\" robocopy \"%SRC%\\%%D\" \"%DST%\\%%D\" /MIR /NFL /NDL /NJH /NJS /NP >NUL");
            sb.AppendLine(")");
            sb.AppendLine("if exist \"%SRC%\\app\\assets\" robocopy \"%SRC%\\app\\assets\" \"%DST%\\app\\assets\" /MIR /NFL /NDL /NJH /NJS /NP >NUL");
            sb.AppendLine("if exist \"%SRC%\\app\\plugins\" robocopy \"%SRC%\\app\\plugins\" \"%DST%\\app\\plugins\" /MIR /NFL /NDL /NJH /NJS /NP >NUL");
            sb.AppendLine("if exist \"%SRC%\\docs\\RELEASE_SHOWCASE.md\" (");
            sb.AppendLine("  if not exist \"%DST%\\docs\" mkdir \"%DST%\\docs\"");
            sb.AppendLine("  copy /Y \"%SRC%\\docs\\RELEASE_SHOWCASE.md\" \"%DST%\\docs\\RELEASE_SHOWCASE.md\" >NUL");
            sb.AppendLine(")");
            sb.AppendLine("if exist \"%SRC%\\app\\bin\\SyncFrameLink.apk\" (");
            sb.AppendLine("  if not exist \"%DST%\\app\\bin\" mkdir \"%DST%\\app\\bin\"");
            sb.AppendLine("  copy /Y \"%SRC%\\app\\bin\\SyncFrameLink.apk\" \"%DST%\\app\\bin\\SyncFrameLink.apk\" >NUL");
            sb.AppendLine(")");
            sb.AppendLine("for %%F in (\"%SRC%\\*.bat\") do copy /Y \"%%~fF\" \"%DST%\\\" >NUL");
            sb.AppendLine("for %%F in (README.md CHANGELOG.md LICENSE NOTICE TRADEMARK.md .gitignore) do (");
            sb.AppendLine("  if exist \"%SRC%\\%%F\" copy /Y \"%SRC%\\%%F\" \"%DST%\\%%F\" >NUL");
            sb.AppendLine(")");
            sb.AppendLine("if exist \"%DST%\\dev\\Build.ps1\" (");
            sb.AppendLine("  echo Building updated SyncFrame.exe...");
            sb.AppendLine("  powershell.exe -NoProfile -ExecutionPolicy Bypass -File \"%DST%\\dev\\Build.ps1\"");
            sb.AppendLine("  if errorlevel 1 (");
            sb.AppendLine("    echo.");
            sb.AppendLine("    echo [ERROR] Build failed. Review the output above.");
            sb.AppendLine("    pause");
            sb.AppendLine("    goto :cleanup");
            sb.AppendLine("  )");
            sb.AppendLine(")");
            sb.AppendLine("if exist \"%EXE%\" start \"\" \"%EXE%\"");
            sb.AppendLine(":cleanup");
            sb.AppendLine("ping -n 2 127.0.0.1 >NUL");
            sb.AppendLine("rmdir /S /Q \"%STG%\" 2>NUL");
            sb.AppendLine("endlocal");
            sb.AppendLine("exit /b 0");
            return sb.ToString();
        }

        public static string BuildApplyUpdateScript(int currentPid, string payloadRoot, string installRoot, string exePath, string stagingDir)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("@echo off");
            sb.AppendLine("chcp 65001 >NUL");
            sb.AppendLine("setlocal enabledelayedexpansion");
            sb.AppendLine("set \"PID=" + currentPid + "\"");
            sb.AppendLine("set \"SRC=" + payloadRoot.TrimEnd('\\') + "\"");
            sb.AppendLine("set \"DST=" + installRoot.TrimEnd('\\') + "\"");
            sb.AppendLine("set \"EXE=" + exePath + "\"");
            sb.AppendLine("set \"STG=" + stagingDir.TrimEnd('\\') + "\"");
            sb.AppendLine("set /a TRIES=0");
            sb.AppendLine(":waitloop");
            sb.AppendLine("tasklist /FI \"PID eq %PID%\" 2>NUL | find /I \"%PID%\" >NUL");
            sb.AppendLine("if \"%ERRORLEVEL%\"==\"0\" (");
            sb.AppendLine("  set /a TRIES+=1");
            sb.AppendLine("  if !TRIES! GEQ 25 goto :copyfiles");
            sb.AppendLine("  ping -n 2 127.0.0.1 >NUL");
            sb.AppendLine("  goto :waitloop");
            sb.AppendLine(")");
            sb.AppendLine(":copyfiles");
            sb.AppendLine("set /a CTRY=0");
            sb.AppendLine(":copyexe");
            sb.AppendLine("if exist \"%SRC%\\SyncFrame.exe\" (");
            sb.AppendLine("  copy /Y \"%SRC%\\SyncFrame.exe\" \"%DST%\\SyncFrame.exe\" >NUL 2>&1");
            sb.AppendLine("  if errorlevel 1 (");
            sb.AppendLine("    set /a CTRY+=1");
            sb.AppendLine("    if !CTRY! LSS 6 (");
            sb.AppendLine("      ping -n 2 127.0.0.1 >NUL");
            sb.AppendLine("      goto :copyexe");
            sb.AppendLine("    )");
            sb.AppendLine("  )");
            sb.AppendLine(")");
            sb.AppendLine("if exist \"%SRC%\\app\\assets\" xcopy /E /I /Y /Q \"%SRC%\\app\\assets\" \"%DST%\\app\\assets\" >NUL");
            sb.AppendLine("if exist \"%SRC%\\app\\bin\\SyncFrameLink.apk\" (");
            sb.AppendLine("  if not exist \"%DST%\\app\\bin\" mkdir \"%DST%\\app\\bin\"");
            sb.AppendLine("  copy /Y \"%SRC%\\app\\bin\\SyncFrameLink.apk\" \"%DST%\\app\\bin\\SyncFrameLink.apk\" >NUL");
            sb.AppendLine(")");
            sb.AppendLine("if exist \"%SRC%\\README.md\" copy /Y \"%SRC%\\README.md\" \"%DST%\\README.md\" >NUL");
            sb.AppendLine("if exist \"%SRC%\\CHANGELOG.md\" copy /Y \"%SRC%\\CHANGELOG.md\" \"%DST%\\CHANGELOG.md\" >NUL");
            sb.AppendLine("if exist \"%EXE%\" start \"\" \"%EXE%\"");
            sb.AppendLine("ping -n 3 127.0.0.1 >NUL");
            sb.AppendLine("rmdir /S /Q \"%STG%\" 2>NUL");
            sb.AppendLine("endlocal");
            sb.AppendLine("exit /b 0");
            return sb.ToString();
        }

        public static void DownloadAndApplyAsync(
            UpdateCheckResult update,
            string installRoot,
            bool fa,
            Action<int, string> onProgress,
            Action<bool, string> onCompleted)
        {
            ThreadPool.QueueUserWorkItem(delegate
            {
                string stagingDir = "";
                try
                {
                    if (update == null || string.IsNullOrWhiteSpace(update.DownloadUrl))
                    {
                        SafeComplete(onCompleted, false, fa ? "لینک دانلود مستقیم برای این نسخه در گیت‌هاب یافت نشد." : "No direct ZIP download URL found on this release.");
                        return;
                    }

                    ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12 | SecurityProtocolType.Tls11 | SecurityProtocolType.Tls;

                    string safeVer = (update.LatestVersion ?? "latest").Replace("\\", "").Replace("/", "").Replace(":", "");
                    stagingDir = Path.Combine(CacheCleanerService.GetSafeUpdatesDir(), "upd_" + safeVer + "_" + Guid.NewGuid().ToString("N").Substring(0, 6));
                    string zipPath = Path.Combine(stagingDir, string.IsNullOrWhiteSpace(update.DownloadAssetName) ? "SyncFrame_Update.zip" : update.DownloadAssetName);
                    string extractDir = Path.Combine(stagingDir, "extracted");
                    Directory.CreateDirectory(stagingDir);

                    SafeProgress(onProgress, 4, fa ? "در حال اتصال به سرور گیت‌هاب..." : "Connecting to GitHub Releases...");

                    HttpWebRequest req = (HttpWebRequest)WebRequest.Create(update.DownloadUrl);
                    req.Method = "GET";
                    req.Timeout = 20000;
                    req.ReadWriteTimeout = 30000;
                    req.UserAgent = "SyncFrame-Updater/1.0";
                    try { req.Proxy = WebRequest.GetSystemWebProxy(); } catch { }

                    using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                    using (Stream rs = resp.GetResponseStream())
                    using (FileStream fs = File.Create(zipPath))
                    {
                        long total = resp.ContentLength > 0 ? resp.ContentLength : update.DownloadSizeBytes;
                        byte[] buf = new byte[32768];
                        long readTotal = 0;
                        int lastPct = 4;
                        int n;
                        while ((n = rs.Read(buf, 0, buf.Length)) > 0)
                        {
                            fs.Write(buf, 0, n);
                            readTotal += n;
                            if (total > 0)
                            {
                                int pct = 5 + (int)Math.Min(70, (readTotal * 70L) / total);
                                if (pct != lastPct)
                                {
                                    lastPct = pct;
                                    string mbRead = (readTotal / 1048576.0).ToString("0.0");
                                    string mbTot = (total / 1048576.0).ToString("0.0");
                                    SafeProgress(onProgress, pct, fa
                                        ? ("در حال دانلود نسخه " + update.LatestVersion + " (" + mbRead + " / " + mbTot + " MB)...")
                                        : ("Downloading " + update.LatestVersion + " (" + mbRead + " / " + mbTot + " MB)..."));
                                }
                            }
                        }
                    }

                    // Optional SHA-256 verification if SHA256SUMS.txt is published on the release
                    if (!string.IsNullOrWhiteSpace(update.ChecksumUrl))
                    {
                        SafeProgress(onProgress, 78, fa ? "در حال بررسی اصالت فایل (SHA-256)..." : "Verifying package integrity (SHA-256)...");
                        try
                        {
                            string sumsTxt = DownloadSmallText(update.ChecksumUrl);
                            string expected = ParseExpectedSha256(sumsTxt, Path.GetFileName(zipPath));
                            if (!string.IsNullOrEmpty(expected))
                            {
                                string actual = ComputeFileSha256Hex(zipPath);
                                if (!string.Equals(expected, actual, StringComparison.OrdinalIgnoreCase))
                                {
                                    AppLogger.Warn("Updater", "SHA-256 mismatch! Expected=" + expected + " Actual=" + actual);
                                    SafeComplete(onCompleted, false, fa ? "خطای امنیتی: هش SHA-256 فایل دانلودشده مطابقت ندارد!" : "Security error: SHA-256 checksum mismatch!");
                                    return;
                                }
                            }
                        }
                        catch (Exception exSum)
                        {
                            AppLogger.Warn("Updater", "Checksum download skipped: " + exSum.Message);
                        }
                    }

                    SafeProgress(onProgress, 85, fa ? "در حال استخراج فایل‌های نسخه جدید..." : "Extracting update package...");
                    Directory.CreateDirectory(extractDir);
                    ZipFile.ExtractToDirectory(zipPath, extractDir);

                    string payloadRoot = FindExtractedPayloadRoot(extractDir);
                    if (string.IsNullOrEmpty(payloadRoot))
                    {
                        SafeComplete(onCompleted, false, fa ? "فایل SyncFrame.exe داخل بسته آپدیت یافت نشد (این آرشیو فقط سورس‌کد است)." : "SyncFrame.exe was not found inside this release ZIP.");
                        return;
                    }

                    SafeProgress(onProgress, 95, fa ? "در حال اعمال آپدیت و حفظ تنظیمات شما..." : "Applying update while preserving your settings...");

                    string normInstall = Path.GetFullPath(installRoot ?? AppDomain.CurrentDomain.BaseDirectory).TrimEnd('\\');
                    string exePath = Path.Combine(normInstall, "SyncFrame.exe");
                    int pid = Process.GetCurrentProcess().Id;

                    string cmdPath = Path.Combine(stagingDir, "apply_update.cmd");
                    string script = BuildApplyUpdateScript(pid, payloadRoot, normInstall, exePath, stagingDir);
                    File.WriteAllText(cmdPath, script, new UTF8Encoding(false));

                    ProcessStartInfo psi = new ProcessStartInfo
                    {
                        FileName = "cmd.exe",
                        Arguments = "/c \"" + cmdPath + "\"",
                        UseShellExecute = false,
                        CreateNoWindow = true,
                        WindowStyle = ProcessWindowStyle.Hidden
                    };
                    Process.Start(psi);

                    SafeProgress(onProgress, 100, fa ? "در حال راه‌اندازی مجدد SyncFrame..." : "Restarting into updated SyncFrame...");
                    SafeComplete(onCompleted, true, fa ? "آپدیت آماده است! برنامه اکنون مجدداً اجرا می‌شود." : "Update staged! Restarting SyncFrame now...");
                }
                catch (Exception ex)
                {
                    AppLogger.Exception("Updater", ex);
                    try { if (!string.IsNullOrEmpty(stagingDir) && Directory.Exists(stagingDir)) Directory.Delete(stagingDir, true); } catch { }
                    SafeComplete(onCompleted, false, (fa ? "خطا در آپدیت خودکار: " : "Self-update failed: ") + ex.Message);
                }
            });
        }

        /// <summary>
        /// Applies a local SyncFrame .zip package directly onto the current installation (supports BOTH
        /// prebuilt Portable ZIPs AND Source/Dev ZIPs with automatic compilation &amp; relaunch!).
        /// </summary>
        public static void ApplyLocalZipAsync(
            string localZipPath,
            string installRoot,
            bool fa,
            Action<int, string> onProgress,
            Action<bool, string> onCompleted)
        {
            ThreadPool.QueueUserWorkItem(delegate
            {
                string stagingDir = "";
                try
                {
                    if (string.IsNullOrWhiteSpace(localZipPath) || !File.Exists(localZipPath))
                    {
                        SafeComplete(onCompleted, false, fa ? "فایل ZIP انتخاب‌شده یافت نشد." : "Selected ZIP file was not found.");
                        return;
                    }

                    stagingDir = Path.Combine(CacheCleanerService.GetSafeUpdatesDir(), "local_" + Guid.NewGuid().ToString("N").Substring(0, 6));
                    string extractDir = Path.Combine(stagingDir, "extracted");
                    Directory.CreateDirectory(extractDir);

                    SafeProgress(onProgress, 20, fa ? "در حال استخراج فایل ZIP..." : "Extracting local ZIP package...");
                    ZipFile.ExtractToDirectory(localZipPath, extractDir);

                    SafeProgress(onProgress, 65, fa ? "در حال تشخیص نوع بسته (Portable یا Source)..." : "Inspecting package contents...");
                    string payloadRoot;
                    string kind = DetectExtractedPackageKind(extractDir, out payloadRoot);
                    if (string.IsNullOrEmpty(kind) || string.IsNullOrEmpty(payloadRoot))
                    {
                        try { Directory.Delete(stagingDir, true); } catch { }
                        SafeComplete(onCompleted, false, fa
                            ? "این فایل ZIP بسته معتبر SyncFrame نیست (نه SyncFrame.exe و نه پوشه src/dev داخل آن پیدا شد)."
                            : "Invalid SyncFrame ZIP: neither SyncFrame.exe nor src/dev/Build.ps1 was found inside.");
                        return;
                    }

                    string normInstall = Path.GetFullPath(installRoot ?? AppDomain.CurrentDomain.BaseDirectory).TrimEnd('\\');
                    string exePath = Path.Combine(normInstall, "SyncFrame.exe");
                    int pid = Process.GetCurrentProcess().Id;

                    bool isSource = (kind == "Source");
                    SafeProgress(onProgress, 92, isSource
                        ? (fa ? "بسته سورس شناسایی شد — در حال باز کردن پنجره آپدیتر Lumina..." : "Source ZIP detected — launching Lumina Graphical Updater...")
                        : (fa ? "بسته پرتابل شناسایی شد — در حال باز کردن پنجره آپدیتر Lumina..." : "Portable ZIP detected — launching Lumina Graphical Updater..."));

                    string curExe = Process.GetCurrentProcess().MainModule.FileName;
                    string tempUpdaterExe = Path.Combine(stagingDir, "SyncFrame.exe");
                    if (!string.IsNullOrEmpty(curExe) && File.Exists(curExe))
                    {
                        File.Copy(curExe, tempUpdaterExe, true);
                        string updArgs = string.Format("--updater-ui {0} \"{1}\" \"{2}\" \"{3}\" \"{4}\" \"{5}\"",
                            pid, payloadRoot, normInstall, exePath, stagingDir, kind);
                        Process.Start(new ProcessStartInfo
                        {
                            FileName = tempUpdaterExe,
                            Arguments = updArgs,
                            UseShellExecute = false,
                            WorkingDirectory = stagingDir
                        });
                    }
                    else
                    {
                        string cmdPath = Path.Combine(stagingDir, "apply_local_update.cmd");
                        string script = isSource
                            ? BuildApplySourceZipScript(pid, payloadRoot, normInstall, exePath, stagingDir)
                            : BuildApplyUpdateScript(pid, payloadRoot, normInstall, exePath, stagingDir);
                        File.WriteAllText(cmdPath, script, new UTF8Encoding(false));
                        Process.Start(new ProcessStartInfo { FileName = "cmd.exe", Arguments = "/c \"" + cmdPath + "\"", UseShellExecute = false, CreateNoWindow = true });
                    }

                    SafeProgress(onProgress, 100, fa ? "در حال بستن نسخه فعلی و اعمال آپدیت..." : "Closing current instance & applying update...");
                    SafeComplete(onCompleted, true, fa ? "آپدیت از فایل ZIP شروع شد!" : "Local ZIP update launched!");
                }
                catch (Exception ex)
                {
                    AppLogger.Exception("Updater", ex);
                    try { if (!string.IsNullOrEmpty(stagingDir) && Directory.Exists(stagingDir)) Directory.Delete(stagingDir, true); } catch { }
                    SafeComplete(onCompleted, false, (fa ? "خطا در اعمال فایل ZIP: " : "Local ZIP update failed: ") + ex.Message);
                }
            });
        }

        private static string DownloadSmallText(string url)
        {
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
            req.Method = "GET";
            req.Timeout = 8000;
            req.ReadWriteTimeout = 8000;
            req.UserAgent = "SyncFrame-Updater/1.0";
            try { req.Proxy = WebRequest.GetSystemWebProxy(); } catch { }
            using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
            using (Stream rs = resp.GetResponseStream())
            using (StreamReader sr = new StreamReader(rs, Encoding.UTF8))
            {
                return sr.ReadToEnd();
            }
        }

        private static void SafeProgress(Action<int, string> cb, int pct, string msg)
        {
            if (cb != null) { try { cb(pct, msg); } catch { } }
        }

        private static void SafeComplete(Action<bool, string> cb, bool ok, string msg)
        {
            if (cb != null) { try { cb(ok, msg); } catch { } }
        }
    }
}
