using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using SyncFrame.Core.Adb;
using SyncFrame.Core.Models;

namespace SyncFrame.Services
{
    public class PhoneFileEntry
    {
        public string Name { get; set; }
        public string FullPath { get; set; }
        public bool IsDirectory { get; set; }
        public long SizeBytes { get; set; }
        public DateTime Modified { get; set; }

        public string SizeText
        {
            get
            {
                if (IsDirectory) return "<DIR>";
                if (SizeBytes >= 1073741824L) return string.Format("{0:F2} GB", SizeBytes / 1073741824.0);
                if (SizeBytes >= 1048576L) return string.Format("{0:F1} MB", SizeBytes / 1048576.0);
                if (SizeBytes >= 1024L) return string.Format("{0:F0} KB", SizeBytes / 1024.0);
                return SizeBytes + " B";
            }
        }
    }

    public class AdbFileSyncService
    {
        private readonly AdbRunner _adb;
        private static int _activeTransfers = 0;
        public static bool IsAnyTransferActive { get { return _activeTransfers > 0; } }

        public string AdbPath { get { return _adb != null ? _adb.AdbPath : ""; } }

        public AdbFileSyncService(AdbRunner adb)
        {
            _adb = adb;
        }

        public static bool IsSafePhonePath(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return false;
            if (!path.StartsWith("/")) return false;
            if (path.Contains("..") || path.Contains(";") || path.Contains("|") || path.Contains("`") || path.Contains("$(")) return false;
            return true;
        }

        public static bool IsSafeDeletePath(string path)
        {
            if (!IsSafePhonePath(path)) return false;
            string p = path.TrimEnd('/').ToLowerInvariant();
            if (p == "" || p == "/sdcard" || p == "/storage" || p == "/storage/emulated" || p == "/storage/emulated/0") return false;
            if (p == "/sdcard/android" || p == "/sdcard/android/data" || p == "/sdcard/dcim" || p == "/sdcard/music") return false;
            if (!p.StartsWith("/sdcard/") && !p.StartsWith("/storage/emulated/0/")) return false;
            return true;
        }

        private static TcpClient OpenSyncTransport(string serial, int timeoutMs)
        {
            TcpClient tcp = new TcpClient();
            IAsyncResult ar = tcp.BeginConnect("127.0.0.1", 5037, null, null);
            if (!ar.AsyncWaitHandle.WaitOne(1500, false)) { try { tcp.Close(); } catch { } return null; }
            tcp.EndConnect(ar);
            tcp.NoDelay = true;
            tcp.SendBufferSize = 262144;
            tcp.ReceiveBufferSize = 262144;
            tcp.SendTimeout = timeoutMs;
            tcp.ReceiveTimeout = timeoutMs;
            NetworkStream ns = tcp.GetStream();

            byte[] tReq = AdbProtocolClient.FrameCommand(string.IsNullOrEmpty(serial) ? "host:transport-any" : ("host:transport:" + serial));
            ns.Write(tReq, 0, tReq.Length);
            if (!ReadOkay(ns)) { tcp.Close(); return null; }

            byte[] sReq = AdbProtocolClient.FrameCommand("sync:");
            ns.Write(sReq, 0, sReq.Length);
            if (!ReadOkay(ns)) { tcp.Close(); return null; }

            return tcp;
        }

        private static bool ReadExact(Stream s, byte[] buf, int count)
        {
            int off = 0;
            while (off < count)
            {
                int n = s.Read(buf, off, count - off);
                if (n <= 0) return false;
                off += n;
            }
            return true;
        }

        private static bool ReadOkay(Stream s)
        {
            byte[] b = new byte[4];
            return ReadExact(s, b, 4) && Encoding.ASCII.GetString(b) == "OKAY";
        }

        private static void WriteSyncReq(Stream s, string id4, string path)
        {
            byte[] pb = Encoding.UTF8.GetBytes(path);
            byte[] hdr = new byte[8 + pb.Length];
            Buffer.BlockCopy(Encoding.ASCII.GetBytes(id4), 0, hdr, 0, 4);
            BitConverter.GetBytes(pb.Length).CopyTo(hdr, 4);
            Buffer.BlockCopy(pb, 0, hdr, 8, pb.Length);
            s.Write(hdr, 0, hdr.Length);
        }

        public List<PhoneFileEntry> ListDirectory(string target, string remoteDir)
        {
            List<PhoneFileEntry> list = new List<PhoneFileEntry>();
            if (!IsSafePhonePath(remoteDir)) return list;
            string cleanDir = remoteDir.TrimEnd('/');
            if (string.IsNullOrEmpty(cleanDir)) cleanDir = "/sdcard";

            try
            {
                using (TcpClient tcp = OpenSyncTransport(target, 6000))
                {
                    if (tcp != null)
                    {
                        NetworkStream ns = tcp.GetStream();
                        WriteSyncReq(ns, "LIST", cleanDir);
                        byte[] hdr = new byte[20];
                        while (ReadExact(ns, hdr, 20))
                        {
                            string tag = Encoding.ASCII.GetString(hdr, 0, 4);
                            if (tag == "DONE") break;
                            if (tag != "DENT") break;
                            uint mode = BitConverter.ToUInt32(hdr, 4);
                            uint size = BitConverter.ToUInt32(hdr, 8);
                            uint mtime = BitConverter.ToUInt32(hdr, 12);
                            int nameLen = BitConverter.ToInt32(hdr, 16);
                            if (nameLen <= 0 || nameLen > 4096) break;
                            byte[] nb = new byte[nameLen];
                            if (!ReadExact(ns, nb, nameLen)) break;
                            string name = Encoding.UTF8.GetString(nb);
                            if (name == "." || name == "..") continue;

                            bool isDir = ((mode & 0xF000) == 0x4000);
                            DateTime dt = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(mtime).ToLocalTime();
                            list.Add(new PhoneFileEntry
                            {
                                Name = name,
                                FullPath = cleanDir + "/" + name,
                                IsDirectory = isDir,
                                SizeBytes = size,
                                Modified = dt
                            });
                        }
                    }
                }
            }
            catch { }

            list.Sort(delegate(PhoneFileEntry a, PhoneFileEntry b)
            {
                if (a.IsDirectory != b.IsDirectory) return a.IsDirectory ? -1 : 1;
                return string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
            });
            return list;
        }

        public bool DownloadFile(string target, string remotePath, string localPath, long expectedBytes, Func<bool> isCancelled, Action<int, double> onProgress, out string errorMsg)
        {
            errorMsg = "";
            if (!IsSafePhonePath(remotePath)) { errorMsg = "Unsafe remote path"; return false; }
            System.Threading.Interlocked.Increment(ref _activeTransfers);
            try
            {
                string dir = Path.GetDirectoryName(localPath);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);

                using (TcpClient tcp = OpenSyncTransport(target, 20000))
                {
                    if (tcp == null) { errorMsg = "Direct ADB sync transport unavailable"; return false; }
                    NetworkStream ns = tcp.GetStream();
                    WriteSyncReq(ns, "RECV", remotePath);

                    Stopwatch sw = Stopwatch.StartNew();
                    long lastProgMs = -100;
                    int lastProgPct = -1;
                    long received = 0;
                    byte[] hdr = new byte[8];
                    byte[] buf = new byte[65536];
                    bool cancelledMid = false;

                    using (FileStream fs = new FileStream(localPath, FileMode.Create, FileAccess.Write, FileShare.None, 65536))
                    {
                        while (ReadExact(ns, hdr, 8))
                        {
                            if (isCancelled != null && isCancelled())
                            {
                                cancelledMid = true;
                                errorMsg = "Cancelled";
                                break;
                            }
                            string tag = Encoding.ASCII.GetString(hdr, 0, 4);
                            int len = BitConverter.ToInt32(hdr, 4);
                            if (tag == "DONE") break;
                            if (tag == "FAIL")
                            {
                                byte[] eb = new byte[Math.Min(Math.Max(0, len), 2048)];
                                if (eb.Length > 0) ReadExact(ns, eb, eb.Length);
                                errorMsg = Encoding.UTF8.GetString(eb);
                                return false;
                            }
                            if (tag != "DATA") { errorMsg = "Unexpected sync tag: " + tag; return false; }

                            int rem = len;
                            while (rem > 0)
                            {
                                int take = Math.Min(rem, buf.Length);
                                if (!ReadExact(ns, buf, take)) { errorMsg = "Stream interrupted"; return false; }
                                fs.Write(buf, 0, take);
                                rem -= take;
                                received += take;
                            }
                            if (onProgress != null && expectedBytes > 0)
                            {
                                int pct = Math.Min(100, (int)((received * 100) / expectedBytes));
                                long nowMs = sw.ElapsedMilliseconds;
                                if (pct != lastProgPct && (nowMs - lastProgMs >= 80 || pct >= 100))
                                {
                                    lastProgMs = nowMs;
                                    lastProgPct = pct;
                                    double mbps = sw.Elapsed.TotalSeconds > 0.05 ? (received / 1048576.0) / sw.Elapsed.TotalSeconds : 0.0;
                                    onProgress(pct, mbps);
                                }
                            }
                        }
                    }
                    if (cancelledMid)
                    {
                        try { if (File.Exists(localPath)) File.Delete(localPath); } catch { }
                        return false;
                    }
                }
                if (onProgress != null) onProgress(100, 0.0);
                return true;
            }
            catch (Exception ex)
            {
                errorMsg = ex.Message;
                return false;
            }
            finally
            {
                int left = System.Threading.Interlocked.Decrement(ref _activeTransfers);
                if (left < 0) System.Threading.Interlocked.Exchange(ref _activeTransfers, 0);
            }
        }

        public bool UploadFile(string target, string localPath, string remoteDir, Func<bool> isCancelled, Action<int, double> onProgress, out string errorMsg)
        {
            errorMsg = "";
            if (!File.Exists(localPath)) { errorMsg = "Local file not found"; return false; }
            if (!IsSafePhonePath(remoteDir)) { errorMsg = "Unsafe remote folder"; return false; }

            string remotePath = remoteDir.TrimEnd('/') + "/" + Path.GetFileName(localPath);
            System.Threading.Interlocked.Increment(ref _activeTransfers);
            try
            {
                long total = new FileInfo(localPath).Length;
                using (TcpClient tcp = OpenSyncTransport(target, 20000))
                {
                    if (tcp == null) { errorMsg = "Direct ADB sync transport unavailable"; return false; }
                    NetworkStream ns = tcp.GetStream();
                    // SEND spec: "<remotePath>,0644" (octal 0644 = 420)
                    WriteSyncReq(ns, "SEND", remotePath + ",33188");

                    Stopwatch sw = Stopwatch.StartNew();
                    long lastProgMs = -100;
                    int lastProgPct = -1;
                    long sent = 0;
                    byte[] buf = new byte[65536];
                    byte[] dataHdr = new byte[8];
                    Buffer.BlockCopy(Encoding.ASCII.GetBytes("DATA"), 0, dataHdr, 0, 4);

                    using (FileStream fs = new FileStream(localPath, FileMode.Open, FileAccess.Read, FileShare.Read, 65536))
                    {
                        int n;
                        while ((n = fs.Read(buf, 0, buf.Length)) > 0)
                        {
                            if (isCancelled != null && isCancelled()) { errorMsg = "Cancelled"; return false; }
                            BitConverter.GetBytes(n).CopyTo(dataHdr, 4);
                            ns.Write(dataHdr, 0, 8);
                            ns.Write(buf, 0, n);
                            sent += n;
                            if (onProgress != null && total > 0)
                            {
                                int pct = Math.Min(100, (int)((sent * 100) / total));
                                long nowMs = sw.ElapsedMilliseconds;
                                if (pct != lastProgPct && (nowMs - lastProgMs >= 80 || pct >= 100))
                                {
                                    lastProgMs = nowMs;
                                    lastProgPct = pct;
                                    double mbps = sw.Elapsed.TotalSeconds > 0.05 ? (sent / 1048576.0) / sw.Elapsed.TotalSeconds : 0.0;
                                    onProgress(pct, mbps);
                                }
                            }
                        }
                    }

                    byte[] doneHdr = new byte[8];
                    Buffer.BlockCopy(Encoding.ASCII.GetBytes("DONE"), 0, doneHdr, 0, 4);
                    int epoch = (int)(DateTime.UtcNow - new DateTime(1970, 1, 1)).TotalSeconds;
                    BitConverter.GetBytes(epoch).CopyTo(doneHdr, 4);
                    ns.Write(doneHdr, 0, 8);

                    byte[] resp = new byte[8];
                    if (!ReadExact(ns, resp, 8) || Encoding.ASCII.GetString(resp, 0, 4) != "OKAY")
                    {
                        errorMsg = "Device rejected uploaded file";
                        return false;
                    }
                }
                if (onProgress != null) onProgress(100, 0.0);
                return true;
            }
            catch (Exception ex)
            {
                errorMsg = ex.Message;
                return false;
            }
            finally
            {
                int left = System.Threading.Interlocked.Decrement(ref _activeTransfers);
                if (left < 0) System.Threading.Interlocked.Exchange(ref _activeTransfers, 0);
            }
        }

        public bool EnsureRemoteDirectory(string target, string fullRemoteDir)
        {
            if (!IsSafePhonePath(fullRemoteDir)) return false;
            string clean = fullRemoteDir.TrimEnd('/');
            if (string.IsNullOrEmpty(clean)) return false;
            string esc = clean.Replace("'", "'\\''");
            return _adb.Shell(target, "mkdir -p '" + esc + "'", 2500).Success;
        }

        public bool CreateFolder(string target, string remoteDir, string folderName)
        {
            if (string.IsNullOrWhiteSpace(folderName) || folderName.Contains("..")) return false;
            string cleanSub = folderName.Trim().Replace('\\', '/').Trim('/');
            if (string.IsNullOrEmpty(cleanSub)) return false;
            string full = remoteDir.TrimEnd('/') + "/" + cleanSub;
            return EnsureRemoteDirectory(target, full);
        }

        public bool InstallApk(string target, string localApkPath, out string outputMsg)
        {
            outputMsg = "";
            if (string.IsNullOrEmpty(localApkPath) || !File.Exists(localApkPath)) { outputMsg = "APK not found"; return false; }
            string args = string.IsNullOrEmpty(target)
                ? ("install -r \"" + localApkPath + "\"")
                : ("-s " + target + " install -r \"" + localApkPath + "\"");
            AdbResult r = _adb.RunProcess(args, 45000, true);
            string combined = ((r.Output ?? "") + " " + (r.Error ?? "")).Trim();
            outputMsg = combined;
            if (r.Success && combined.IndexOf("Success", StringComparison.OrdinalIgnoreCase) >= 0) return true;
            if (CompanionBridgeService.IsUserRestrictedInstallError(combined))
            {
                string upErr;
                if (UploadFile(target, localApkPath, "/sdcard/Download", null, null, out upErr))
                {
                    outputMsg = "Copied to /sdcard/Download/" + Path.GetFileName(localApkPath) + " (tap on phone to install)";
                }
            }
            return false;
        }

        public bool DeletePath(string target, string remotePath)
        {
            if (!IsSafeDeletePath(remotePath)) return false;
            string esc = remotePath.Replace("'", "'\\''");
            return _adb.Shell(target, "rm -rf '" + esc + "'", 4000).Success;
        }
    }
}
