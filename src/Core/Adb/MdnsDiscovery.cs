using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using SyncFrame.Core.Models;

namespace SyncFrame.Core.Adb
{
    /// <summary>
    /// Lightweight multicast mDNS listener (224.0.0.251:5353) for Android Wireless Debugging:
    ///   - _adb-tls-pairing._tcp.local
    ///   - _adb-tls-connect._tcp.local
    /// </summary>
    public sealed class MdnsDiscovery : IDisposable
    {
        public const string ServicePairing = "_adb-tls-pairing._tcp.local";
        public const string ServiceConnect = "_adb-tls-connect._tcp.local";

        private static readonly IPAddress MdnsGroup = IPAddress.Parse("224.0.0.251");
        private const int MdnsPort = 5353;

        private UdpClient _udp;
        private Thread _thread;
        private volatile bool _running;
        private Action<MdnsEndpoint> _onDiscovered;

        public void Start(string serviceType, Action<MdnsEndpoint> onDiscovered)
        {
            Stop();
            _onDiscovered = onDiscovered;
            _running = true;
            try
            {
                _udp = new UdpClient();
                _udp.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
                _udp.Client.Bind(new IPEndPoint(IPAddress.Any, MdnsPort));
                _udp.JoinMulticastGroup(MdnsGroup);
                _udp.Client.ReceiveTimeout = 600;

                _thread = new Thread(delegate() { ListenLoop(serviceType); });
                _thread.IsBackground = true;
                _thread.Start();
            }
            catch
            {
                _running = false;
            }
        }

        private void ListenLoop(string serviceType)
        {
            IPEndPoint mcastEnd = new IPEndPoint(MdnsGroup, MdnsPort);
            byte[] query = BuildPtrQuery(serviceType);
            DateTime lastQuery = DateTime.MinValue;

            while (_running && _udp != null)
            {
                try
                {
                    if ((DateTime.Now - lastQuery).TotalSeconds >= 2.5)
                    {
                        _udp.Send(query, query.Length, mcastEnd);
                        lastQuery = DateTime.Now;
                    }
                    IPEndPoint remote = new IPEndPoint(IPAddress.Any, 0);
                    byte[] pkt = _udp.Receive(ref remote);
                    if (pkt != null && pkt.Length > 12)
                    {
                        List<MdnsEndpoint> found = ParseResponsePacket(pkt, remote.Address.ToString());
                        for (int i = 0; i < found.Count; i++)
                        {
                            if (_onDiscovered != null) _onDiscovered(found[i]);
                        }
                    }
                }
                catch (SocketException) { }
                catch (ObjectDisposedException) { break; }
                catch { }
            }
        }

        public static byte[] BuildPtrQuery(string serviceName)
        {
            List<byte> buf = new List<byte>();
            // DNS Header (12 bytes): ID=0, Flags=0, QDCOUNT=1, AN/NS/AR=0
            buf.AddRange(new byte[] { 0, 0, 0, 0, 0, 1, 0, 0, 0, 0, 0, 0 });
            string[] labels = serviceName.TrimEnd('.').Split('.');
            for (int i = 0; i < labels.Length; i++)
            {
                byte[] lb = Encoding.UTF8.GetBytes(labels[i]);
                buf.Add((byte)lb.Length);
                buf.AddRange(lb);
            }
            buf.Add(0);
            buf.AddRange(new byte[] { 0, 12, 0, 1 }); // QTYPE=PTR(12), QCLASS=IN(1)
            return buf.ToArray();
        }

        public static List<MdnsEndpoint> ParseResponsePacket(byte[] pkt, string senderIp)
        {
            List<MdnsEndpoint> results = new List<MdnsEndpoint>();
            if (pkt == null || pkt.Length < 12) return results;

            int qdCount = (pkt[4] << 8) | pkt[5];
            int anCount = (pkt[6] << 8) | pkt[7];
            int nsCount = (pkt[8] << 8) | pkt[9];
            int arCount = (pkt[10] << 8) | pkt[11];

            int off = 12;
            for (int q = 0; q < qdCount && off < pkt.Length; q++)
            {
                ReadDnsName(pkt, ref off);
                off += 4;
            }

            Dictionary<string, string> hostIps = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            List<MdnsEndpoint> srvs = new List<MdnsEndpoint>();

            int totalRr = anCount + nsCount + arCount;
            for (int i = 0; i < totalRr && off + 10 <= pkt.Length; i++)
            {
                string rrName = ReadDnsName(pkt, ref off);
                if (off + 10 > pkt.Length) break;
                int type = (pkt[off] << 8) | pkt[off + 1];
                int rdLen = (pkt[off + 8] << 8) | pkt[off + 9];
                off += 10;
                if (off + rdLen > pkt.Length) break;

                if (type == 1 && rdLen == 4) // A record
                {
                    string ip = string.Format("{0}.{1}.{2}.{3}", pkt[off], pkt[off + 1], pkt[off + 2], pkt[off + 3]);
                    hostIps[rrName] = ip;
                }
                else if (type == 33 && rdLen >= 7) // SRV record
                {
                    int port = (pkt[off + 4] << 8) | pkt[off + 5];
                    int targetOff = off + 6;
                    string targetHost = ReadDnsName(pkt, ref targetOff);
                    if (rrName.IndexOf("_adb-tls-", StringComparison.OrdinalIgnoreCase) >= 0 && port > 0)
                    {
                        string svc = rrName.IndexOf(ServicePairing, StringComparison.OrdinalIgnoreCase) >= 0 ? ServicePairing : ServiceConnect;
                        srvs.Add(new MdnsEndpoint
                        {
                            ServiceType = svc,
                            InstanceName = rrName,
                            HostName = targetHost,
                            Port = port,
                            IpAddress = senderIp,
                            LastSeen = DateTime.Now
                        });
                    }
                }
                off += rdLen;
            }

            for (int i = 0; i < srvs.Count; i++)
            {
                string ip;
                if (!string.IsNullOrEmpty(srvs[i].HostName) && hostIps.TryGetValue(srvs[i].HostName, out ip))
                {
                    srvs[i].IpAddress = ip;
                }
                results.Add(srvs[i]);
            }
            return results;
        }

        private static string ReadDnsName(byte[] pkt, ref int off)
        {
            StringBuilder sb = new StringBuilder();
            int jumpedFrom = -1;
            int guard = 0;
            while (off < pkt.Length && guard++ < 64)
            {
                byte len = pkt[off];
                if (len == 0) { off++; break; }
                if ((len & 0xC0) == 0xC0)
                {
                    if (off + 1 >= pkt.Length) break;
                    int ptr = ((len & 0x3F) << 8) | pkt[off + 1];
                    if (jumpedFrom < 0) jumpedFrom = off + 2;
                    off = ptr;
                    continue;
                }
                off++;
                if (off + len > pkt.Length) break;
                if (sb.Length > 0) sb.Append('.');
                sb.Append(Encoding.UTF8.GetString(pkt, off, len));
                off += len;
            }
            if (jumpedFrom >= 0) off = jumpedFrom;
            return sb.ToString();
        }

        public void Stop()
        {
            _running = false;
            if (_udp != null)
            {
                try { _udp.Close(); } catch { }
                _udp = null;
            }
            _thread = null;
        }

        public void Dispose()
        {
            Stop();
        }
    }
}
