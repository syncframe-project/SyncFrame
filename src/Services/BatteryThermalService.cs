using System;
using System.Globalization;
using System.Text.RegularExpressions;
using SyncFrame.Core.Adb;
using SyncFrame.Core.Models;

namespace SyncFrame.Services
{
    public enum ThermalSeverity
    {
        Normal = 0,
        Light = 1,
        Moderate = 2,
        Severe = 3,
        Critical = 4
    }

    public class BatteryThermalSnapshot
    {
        public int BatteryLevel { get; set; }
        public bool IsCharging { get; set; }
        public string ChargeSource { get; set; }
        public double TemperatureC { get; set; }
        public int VoltageMv { get; set; }
        public ThermalSeverity Thermal { get; set; }
        public bool ShouldThrottle { get; set; }
        public bool IsWarm { get; set; }

        public BatteryThermalSnapshot()
        {
            BatteryLevel = 100;
            ChargeSource = "Battery";
            TemperatureC = 0.0;
            Thermal = ThermalSeverity.Normal;
        }

        public string ShortChipText
        {
            get
            {
                string ch = IsCharging ? "⚡" : "";
                string tmp = TemperatureC > 5.0 ? string.Format(CultureInfo.InvariantCulture, " • {0:F0}°C", TemperatureC) : "";
                return ch + BatteryLevel + "%" + tmp;
            }
        }
    }

    public class BatteryThermalService
    {
        private readonly AdbRunner _adb;

        public BatteryThermalService(AdbRunner adb)
        {
            _adb = adb;
        }

        public BatteryThermalSnapshot Poll(string target)
        {
            if (string.IsNullOrWhiteSpace(target)) return new BatteryThermalSnapshot();
            string cmd = "dumpsys battery 2>/dev/null; echo '___TH___'; dumpsys thermalservice 2>/dev/null | grep -i 'Thermal Status:' | head -n 1";
            AdbResult r = _adb.Shell(target, cmd, 2200);
            return Parse(r.Output);
        }

        public static BatteryThermalSnapshot Parse(string raw)
        {
            BatteryThermalSnapshot snap = new BatteryThermalSnapshot();
            if (string.IsNullOrWhiteSpace(raw)) return snap;

            string batPart = raw;
            string thPart = "";
            int sep = raw.IndexOf("___TH___", StringComparison.Ordinal);
            if (sep >= 0)
            {
                batPart = raw.Substring(0, sep);
                thPart = raw.Substring(sep + 8);
            }

            string[] lines = batPart.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < lines.Length; i++)
            {
                string ln = lines[i].Trim();
                int col = ln.IndexOf(':');
                if (col <= 0) continue;
                string k = ln.Substring(0, col).Trim();
                string v = ln.Substring(col + 1).Trim();

                if (k == "level") { int lv; if (int.TryParse(v, out lv)) snap.BatteryLevel = Math.Max(0, Math.Min(100, lv)); }
                else if (k == "status") { int st; if (int.TryParse(v, out st)) snap.IsCharging = (st == 2 || st == 5); }
                else if (k == "temperature") { int t10; if (int.TryParse(v, out t10)) snap.TemperatureC = t10 / 10.0; }
                else if (k == "voltage") { int mv; if (int.TryParse(v, out mv)) snap.VoltageMv = mv; }
                else if (v == "true" && (k == "AC powered" || k == "USB powered" || k == "Wireless powered"))
                {
                    snap.ChargeSource = k.Split(' ')[0];
                }
            }

            Match mt = Regex.Match(thPart, @"Thermal Status:\s*(\d+)", RegexOptions.IgnoreCase);
            if (mt.Success)
            {
                int ts;
                if (int.TryParse(mt.Groups[1].Value, out ts))
                {
                    if (ts <= 0) snap.Thermal = ThermalSeverity.Normal;
                    else if (ts == 1) snap.Thermal = ThermalSeverity.Light;
                    else if (ts == 2) snap.Thermal = ThermalSeverity.Moderate;
                    else if (ts == 3) snap.Thermal = ThermalSeverity.Severe;
                    else snap.Thermal = ThermalSeverity.Critical;
                }
            }

            snap.IsWarm = (snap.TemperatureC >= 40.0 || snap.Thermal >= ThermalSeverity.Moderate);
            snap.ShouldThrottle = (snap.TemperatureC >= 43.0 || snap.Thermal >= ThermalSeverity.Severe);
            return snap;
        }
    }
}
