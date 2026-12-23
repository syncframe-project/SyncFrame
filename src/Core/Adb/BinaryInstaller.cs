using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Text.RegularExpressions;
using SyncFrame.Core.Logging;

namespace SyncFrame.Core.Adb
{
    public static class BinaryInstaller
    {
        private const string LatestReleaseApi = "https://api.github.com/repos/Genymobile/scrcpy/releases/latest";

        public static bool DownloadAndInstallOfficialScrcpy(string targetBinDir, Action<int, string> onProgress, out string errorMsg)
        {
            errorMsg = "";
            string tempZip = Path.Combine(Path.GetTempPath(), "syncframe_scrcpy_" + Guid.NewGuid().ToString("N") + ".zip");
            string stageDir = Path.Combine(Path.GetTempPath(), "syncframe_stage_" + Guid.NewGuid().ToString("N"));
            try
            {
                ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
                if (onProgress != null) onProgress(5, "Querying official Genymobile/scrcpy latest release...");

                string json;
                using (WebClient wc = new WebClient())
                {
                    wc.Headers.Add("User-Agent", "SyncFrame-Installer/0.0.1");
                    json = wc.DownloadString(LatestReleaseApi);
                }

                Match m = Regex.Match(json, @"""browser_download_url""\s*:\s*""(https://github\.com/Genymobile/scrcpy/releases/download/[^""]+scrcpy-win64-[^""]+\.zip)""");
                if (!m.Success)
                {
                    errorMsg = "Could not locate official scrcpy-win64 zip asset in latest release.";
                    return false;
                }
                string url = m.Groups[1].Value;
                if (onProgress != null) onProgress(12, "Downloading official scrcpy + adb package...");

                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
                req.UserAgent = "SyncFrame-Installer/0.0.1";
                req.AllowAutoRedirect = true;
                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                using (Stream rs = resp.GetResponseStream())
                using (FileStream fs = File.Create(tempZip))
                {
                    long total = resp.ContentLength;
                    byte[] buf = new byte[32768];
                    long done = 0;
                    int n;
                    while ((n = rs.Read(buf, 0, buf.Length)) > 0)
                    {
                        fs.Write(buf, 0, n);
                        done += n;
                        if (total > 0 && onProgress != null)
                        {
                            int pct = 12 + (int)((done * 68) / total);
                            onProgress(Math.Min(80, pct), string.Format("Downloading... {0:F1} / {1:F1} MB", done / 1048576.0, total / 1048576.0));
                        }
                    }
                }

                if (onProgress != null) onProgress(84, "Extracting & verifying binaries...");
                ZipFile.ExtractToDirectory(tempZip, stageDir);

                string extractedRoot = stageDir;
                string[] subDirs = Directory.GetDirectories(stageDir);
                if (subDirs.Length == 1 && File.Exists(Path.Combine(subDirs[0], "adb.exe")))
                {
                    extractedRoot = subDirs[0];
                }

                string stagedAdb = Path.Combine(extractedRoot, "adb.exe");
                string stagedSc = Path.Combine(extractedRoot, "scrcpy.exe");
                if (!File.Exists(stagedAdb) || !File.Exists(stagedSc))
                {
                    errorMsg = "Downloaded archive did not contain adb.exe and scrcpy.exe.";
                    return false;
                }

                // Verify adb.exe executes cleanly before swapping into app\bin\
                ProcessStartInfo psi = AdbRunner.NewHiddenPsi(stagedAdb, "version", true, true);
                using (Process p = Process.Start(psi))
                {
                    if (p == null || !p.WaitForExit(4000) || p.ExitCode != 0)
                    {
                        errorMsg = "Verification of downloaded adb.exe failed.";
                        return false;
                    }
                }

                if (onProgress != null) onProgress(94, "Installing into app\\bin\\ (zero system changes)...");
                if (!Directory.Exists(targetBinDir)) Directory.CreateDirectory(targetBinDir);
                foreach (string srcFile in Directory.GetFiles(extractedRoot))
                {
                    string dstFile = Path.Combine(targetBinDir, Path.GetFileName(srcFile));
                    File.Copy(srcFile, dstFile, true);
                }

                if (onProgress != null) onProgress(100, "Official adb & scrcpy installed cleanly!");
                AppLogger.Info("Installer", "Installed official scrcpy + adb into " + targetBinDir);
                return true;
            }
            catch (Exception ex)
            {
                errorMsg = ex.Message;
                AppLogger.Exception("Installer", ex);
                return false;
            }
            finally
            {
                try { if (File.Exists(tempZip)) File.Delete(tempZip); } catch { }
                try { if (Directory.Exists(stageDir)) Directory.Delete(stageDir, true); } catch { }
            }
        }
    }
}
