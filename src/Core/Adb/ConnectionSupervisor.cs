using System;
using System.Collections.Generic;
using System.Threading;
using SyncFrame.Core.Logging;
using SyncFrame.Core.Models;

namespace SyncFrame.Core.Adb
{
    public class ConnectionHealthStatus
    {
        public string ActiveTarget { get; set; }
        public bool IsConnected { get; set; }
        public bool IsUsb { get; set; }
        public int ReconnectAttempts { get; set; }
        public string Note { get; set; }

        public ConnectionHealthStatus()
        {
            ActiveTarget = "";
            Note = "";
        }
    }

    /// <summary>
    /// Phase 1 Resilient Connection Supervisor (UI-agnostic):
    /// - Monitors ADB link health without crashing active DeX sessions on transient Wi-Fi blips.
    /// - Uses exponential backoff + mDNS discovery to rebind automatically if the phone's Wi-Fi IP changes.
    /// - Detects attached USB transport for seamless zero-latency USB &lt;-&gt; Wi-Fi handoff.
    /// </summary>
    public sealed class ConnectionSupervisor : IDisposable
    {
        private readonly AdbRunner _adb;
        private readonly object _lock = new object();
        private volatile bool _running = false;
        private string _target;
        private int _consecutiveFailures = 0;

        public string ActiveTarget { get { lock (_lock) { return _target ?? ""; } } }
        public bool IsHealthy { get { return _consecutiveFailures == 0; } }

        public event Action<ConnectionHealthStatus> HealthChanged;

        public ConnectionSupervisor(AdbRunner adb, string initialTarget)
        {
            _adb = adb;
            _target = initialTarget ?? "";
        }

        public static int ComputeBackoffMs(int attempt)
        {
            if (attempt <= 1) return 1000;
            if (attempt == 2) return 2000;
            if (attempt == 3) return 4000;
            return 8000;
        }

        public static string PickPreferredTarget(List<DiscoveredDevice> devices, string currentTarget)
        {
            if (devices == null || devices.Count == 0) return currentTarget ?? "";
            // Prefer USB serial when physically plugged in for ultra-low latency!
            for (int i = 0; i < devices.Count; i++)
            {
                DiscoveredDevice d = devices[i];
                if (d != null && !string.IsNullOrWhiteSpace(d.Address) && !d.Address.Contains(":"))
                    return d.Address;
            }
            if (!string.IsNullOrWhiteSpace(currentTarget))
            {
                for (int i = 0; i < devices.Count; i++)
                {
                    if (devices[i] != null && string.Equals(devices[i].Address, currentTarget, StringComparison.OrdinalIgnoreCase))
                        return currentTarget;
                }
            }
            return devices[0].Address ?? (currentTarget ?? "");
        }

        public void Start()
        {
            if (_running || _adb == null) return;
            _running = true;
            ThreadPool.QueueUserWorkItem(delegate { MonitorLoop(); });
        }

        public bool CheckAndHealOnce(out string resolvedTarget)
        {
            string cur = ActiveTarget;
            resolvedTarget = cur;
            if (_adb == null || string.IsNullOrWhiteSpace(cur)) return false;

            if (_adb.EnsureConnected(cur, false))
            {
                _consecutiveFailures = 0;
                return true;
            }

            _consecutiveFailures++;
            // Try discovering USB or updated Wi-Fi IP via `adb devices -l`
            List<DiscoveredDevice> devs = _adb.ListDevices();
            string next = PickPreferredTarget(devs, cur);
            if (!string.IsNullOrEmpty(next) && _adb.EnsureConnected(next, true))
            {
                lock (_lock) { _target = next; }
                resolvedTarget = next;
                _consecutiveFailures = 0;
                AppLogger.Info("Supervisor", "Rebound ADB transport cleanly -> " + next);
                RaiseStatus(true, !next.Contains(":"), "Reconnected (" + next + ")");
                return true;
            }

            RaiseStatus(false, !cur.Contains(":"), "Link interrupted (attempt " + _consecutiveFailures + ")");
            return false;
        }

        private void MonitorLoop()
        {
            while (_running)
            {
                int sleepMs = (_consecutiveFailures == 0) ? 7000 : ComputeBackoffMs(_consecutiveFailures);
                for (int waited = 0; waited < sleepMs && _running; waited += 250) Thread.Sleep(250);
                if (!_running) break;
                string tgt;
                try { CheckAndHealOnce(out tgt); } catch { }
            }
        }

        private void RaiseStatus(bool connected, bool isUsb, string note)
        {
            Action<ConnectionHealthStatus> h = HealthChanged;
            if (h == null) return;
            try
            {
                h(new ConnectionHealthStatus
                {
                    ActiveTarget = ActiveTarget,
                    IsConnected = connected,
                    IsUsb = isUsb,
                    ReconnectAttempts = _consecutiveFailures,
                    Note = note ?? ""
                });
            }
            catch { }
        }

        public void Dispose()
        {
            _running = false;
        }
    }
}
