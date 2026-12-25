using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net.Sockets;
using System.Text;
using SyncFrame.Core.Models;

namespace SyncFrame.Core.Adb
{
    /// <summary>
    /// Direct ADB Smart Socket TCP client (127.0.0.1:5037).
    /// Executes shell, devices, and state queries in < 5ms with zero adb.exe process overhead.
    /// </summary>
    public class AdbProtocolClient
    {
        public string Host { get; private set; }
        public int Port { get; private set; }

        public AdbProtocolClient(string host = "127.0.0.1", int port = 5037)
        {
            Host = host;
            Port = port;
        }

        public static byte[] FrameCommand(string cmd)
        {
            byte[] body = Encoding.UTF8.GetBytes(cmd);
            string prefix = body.Length.ToString("X4");
            byte[] head = Encoding.ASCII.GetBytes(prefix);
            byte[] framed = new byte[head.Length + body.Length];
            Buffer.BlockCopy(head, 0, framed, 0, head.Length);
            Buffer.BlockCopy(body, 0, framed, head.Length, body.Length);
            return framed;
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

        private static bool ReadStatus(Stream s, out string errorMsg)
        {
            errorMsg = "";
            byte[] status = new byte[4];
            if (!ReadExact(s, status, 4))
            {
                errorMsg = "Unexpected EOF reading ADB status";
                return false;
            }
            string st = Encoding.ASCII.GetString(status);
            if (st == "OKAY") return true;
            if (st == "FAIL")
            {
                byte[] lenBuf = new byte[4];
                if (ReadExact(s, lenBuf, 4))
                {
                    int len;
                    if (int.TryParse(Encoding.ASCII.GetString(lenBuf), System.Globalization.NumberStyles.HexNumber, null, out len) && len > 0 && len < 65536)
                    {
                        byte[] errBytes = new byte[len];
                        if (ReadExact(s, errBytes, len)) errorMsg = Encoding.UTF8.GetString(errBytes);
                    }
                }
                return false;
            }
            errorMsg = "Invalid ADB status: " + st;
            return false;
        }

        private static string ReadLengthPrefixedString(Stream s)
        {
            byte[] lenBuf = new byte[4];
            if (!ReadExact(s, lenBuf, 4)) return "";
            int len;
            if (!int.TryParse(Encoding.ASCII.GetString(lenBuf), System.Globalization.NumberStyles.HexNumber, null, out len) || len <= 0) return "";
            byte[] data = new byte[len];
            if (!ReadExact(s, data, len)) return "";
            return Encoding.UTF8.GetString(data);
        }

        private TcpClient OpenConnectedSocket(int timeoutMs)
        {
            TcpClient tcp = new TcpClient();
            IAsyncResult ar = tcp.BeginConnect(Host, Port, null, null);
            if (!ar.AsyncWaitHandle.WaitOne(Math.Min(timeoutMs, 1200), false))
            {
                try { tcp.Close(); } catch { }
                return null;
            }
            tcp.EndConnect(ar);
            tcp.NoDelay = true;
            tcp.SendTimeout = timeoutMs;
            tcp.ReceiveTimeout = timeoutMs;
            return tcp;
        }

        public bool IsServerAlive()
        {
            try
            {
                using (TcpClient tcp = OpenConnectedSocket(350))
                {
                    if (tcp == null) return false;
                    NetworkStream ns = tcp.GetStream();
                    byte[] req = FrameCommand("host:version");
                    ns.Write(req, 0, req.Length);
                    string err;
                    return ReadStatus(ns, out err);
                }
            }
            catch { return false; }
        }

        public AdbResult HostQuery(string hostCommand, int timeoutMs = 2000)
        {
            Stopwatch sw = Stopwatch.StartNew();
            AdbResult res = new AdbResult { UsedDirectTcp = true };
            try
            {
                using (TcpClient tcp = OpenConnectedSocket(timeoutMs))
                {
                    if (tcp == null) { res.Error = "ADB server not reachable on TCP 5037"; return res; }
                    NetworkStream ns = tcp.GetStream();
                    byte[] req = FrameCommand(hostCommand);
                    ns.Write(req, 0, req.Length);
                    string err;
                    if (!ReadStatus(ns, out err))
                    {
                        res.Error = err;
                        return res;
                    }
                    res.Output = ReadLengthPrefixedString(ns);
                    res.Success = true;
                    res.ExitCode = 0;
                }
            }
            catch (IOException ex)
            {
                res.TimedOut = true;
                res.Error = ex.Message;
            }
            catch (Exception ex)
            {
                res.Error = ex.Message;
            }
            finally
            {
                sw.Stop();
                res.DurationMs = sw.ElapsedMilliseconds;
            }
            return res;
        }

        public AdbResult Shell(string serial, string shellCmd, int timeoutMs = 3500)
        {
            Stopwatch sw = Stopwatch.StartNew();
            AdbResult res = new AdbResult { UsedDirectTcp = true };
            try
            {
                using (TcpClient tcp = OpenConnectedSocket(timeoutMs))
                {
                    if (tcp == null) { res.Error = "ADB server not reachable on TCP 5037"; return res; }
                    NetworkStream ns = tcp.GetStream();

                    string transport = string.IsNullOrEmpty(serial) ? "host:transport-any" : ("host:transport:" + serial);
                    byte[] tReq = FrameCommand(transport);
                    ns.Write(tReq, 0, tReq.Length);
                    string err;
                    if (!ReadStatus(ns, out err))
                    {
                        res.Error = err;
                        return res;
                    }

                    byte[] sReq = FrameCommand("shell:" + shellCmd);
                    ns.Write(sReq, 0, sReq.Length);
                    if (!ReadStatus(ns, out err))
                    {
                        res.Error = err;
                        return res;
                    }

                    using (MemoryStream ms = new MemoryStream())
                    {
                        byte[] chunk = new byte[8192];
                        int n;
                        while ((n = ns.Read(chunk, 0, chunk.Length)) > 0)
                        {
                            ms.Write(chunk, 0, n);
                        }
                        res.Output = Encoding.UTF8.GetString(ms.ToArray());
                    }
                    res.Success = true;
                    res.ExitCode = 0;
                }
            }
            catch (IOException ex)
            {
                res.TimedOut = true;
                res.Error = ex.Message;
            }
            catch (Exception ex)
            {
                res.Error = ex.Message;
            }
            finally
            {
                sw.Stop();
                res.DurationMs = sw.ElapsedMilliseconds;
            }
            return res;
        }

        public byte[] ExecOutBytes(string serial, string cmd, int timeoutMs = 5000)
        {
            try
            {
                using (TcpClient tcp = OpenConnectedSocket(timeoutMs))
                {
                    if (tcp == null) return null;
                    NetworkStream ns = tcp.GetStream();
                    string transport = string.IsNullOrEmpty(serial) ? "host:transport-any" : ("host:transport:" + serial);
                    byte[] tReq = FrameCommand(transport);
                    ns.Write(tReq, 0, tReq.Length);
                    string err;
                    if (!ReadStatus(ns, out err)) return null;

                    byte[] eReq = FrameCommand("exec:" + cmd);
                    ns.Write(eReq, 0, eReq.Length);
                    if (!ReadStatus(ns, out err)) return null;

                    using (MemoryStream ms = new MemoryStream())
                    {
                        byte[] chunk = new byte[16384];
                        int n;
                        while ((n = ns.Read(chunk, 0, chunk.Length)) > 0) ms.Write(chunk, 0, n);
                        return ms.ToArray();
                    }
                }
            }
            catch { return null; }
        }

        public static List<DiscoveredDevice> ParseDevicesLong(string raw)
        {
            List<DiscoveredDevice> list = new List<DiscoveredDevice>();
            if (string.IsNullOrWhiteSpace(raw)) return list;
            string[] lines = raw.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < lines.Length; i++)
            {
                string ln = lines[i].Trim();
                if (ln.Length == 0 || ln.StartsWith("List of", StringComparison.OrdinalIgnoreCase)) continue;
                string[] toks = ln.Split(new char[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                if (toks.Length < 2 || toks[1] != "device") continue;

                string serial = toks[0];
                string model = "";
                for (int k = 2; k < toks.Length; k++)
                {
                    if (toks[k].StartsWith("model:", StringComparison.OrdinalIgnoreCase))
                    {
                        model = toks[k].Substring(6).Replace('_', ' ');
                        break;
                    }
                }
                bool isTcp = serial.Contains(":");
                list.Add(new DiscoveredDevice
                {
                    Serial = serial,
                    Address = serial,
                    Model = model,
                    Source = isTcp ? "Wi-Fi" : "USB"
                });
            }
            return list;
        }
    }
}
