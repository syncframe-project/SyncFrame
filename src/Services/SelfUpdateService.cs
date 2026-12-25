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
                    stagingDir = Path.Combine(Path.GetTempPath(), "SyncFrameUpdate_" + safeVer + "_" + Guid.NewGuid().ToString("N").Substring(0, 6));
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
