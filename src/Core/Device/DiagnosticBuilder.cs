using System;
using System.Collections.Generic;
using System.Text;
using SyncFrame.Core.Adb;
using SyncFrame.Core.Events;
using SyncFrame.Core.Logging;
using SyncFrame.Core.Models;
using SyncFrame.Core.Scrcpy;

namespace SyncFrame.Core.Device
{
    public static class DiagnosticBuilder
    {
        public static string BuildLiveContext(string appVersion, string activeMode, DeviceCapabilities dev, SessionFsm fsm, AdbRunner adb, ScrcpySessionManager sc)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("ActiveMode: " + activeMode + " | App: SyncFrame " + appVersion + " (Native C# WPF)");
            if (dev != null && dev.Detected) sb.AppendLine(dev.ToSummaryString());
            if (fsm != null)
            {
                sb.AppendLine(string.Format("FSM: State={0} | Mode={1} | LastDisconnect={2} | Recoveries={3}",
                    fsm.State, fsm.Mode, fsm.LastDisconnectReason, fsm.RecoveryCount));
            }
            if (sc != null && !string.IsNullOrEmpty(sc.LastStderr))
            {
                sb.AppendLine("LastScrcpyStderr (code=" + sc.LastExitCode + "): " + sc.LastStderr);
            }
            if (adb != null)
            {
                sb.AppendLine(string.Format("ADB: Total={0} | DirectTCP={1} | Failed={2} | Timeouts={3} | LastErr={4}",
                    adb.TotalCalls, adb.DirectTcpCalls, adb.FailedCalls, adb.TimeoutCalls, adb.LastError));
            }
            return PrivacyMasker.Mask(sb.ToString().TrimEnd());
        }

        public static string BuildMarkdownBugReport(
            string appVersion,
            string activeMode,
            List<string> categories,
            string userDescription,
            AppConfig cfg,
            DeviceCapabilities dev,
            ScrcpyCapabilities scCaps,
            SessionFsm fsm,
            AdbRunner adb,
            ScrcpySessionManager sc)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("## SyncFrame Bug Report (" + appVersion + " — Native C# Core)");
            sb.AppendLine("- **Mode:** " + activeMode);
            sb.AppendLine("- **Categories:** " + string.Join(", ", categories.ToArray()));
            sb.AppendLine("- **Reported At:** " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            sb.AppendLine();
            sb.AppendLine("### What Happened");
            sb.AppendLine(string.IsNullOrWhiteSpace(userDescription) ? "(No description provided)" : userDescription.Trim());
            sb.AppendLine();
            sb.AppendLine("### Live Mode Context (Masked)");
            sb.AppendLine("```text");
            sb.AppendLine(BuildLiveContext(appVersion, activeMode, dev, fsm, adb, sc));
            sb.AppendLine("```");
            sb.AppendLine();
            sb.AppendLine("<details><summary>Full Safe Diagnostic Report & Logs</summary>");
            sb.AppendLine();
            sb.AppendLine("```text");
            sb.AppendLine("OS: " + Environment.OSVersion.VersionString + " | .NET: " + Environment.Version);
            if (scCaps != null) sb.AppendLine("scrcpy: " + scCaps.Version + " | UHID=" + scCaps.HasUhid + " | NewDisp=" + scCaps.HasNewDisplay + " | Cam=" + scCaps.HasCameraSource + " | H265=" + scCaps.HasH265);
            if (cfg != null) sb.AppendLine("Config: Theme=" + cfg.Theme + " | Lang=" + cfg.Lang + " | Quality=" + cfg.Quality + " | H265=" + cfg.UseH265 + " | MtkAutoFix=" + cfg.MtkAutoFix + " | ScreenOff=" + cfg.ScreenOff);
            if (fsm != null)
            {
                List<string> hist = fsm.GetHistorySnapshot();
                if (hist.Count > 0) sb.AppendLine("FSM History: " + string.Join(" | ", hist.ToArray()));
            }
            sb.AppendLine();
            sb.AppendLine("--- RECENT TRACE ---");
            foreach (string ln in AppLogger.GetRecentTrace(30)) sb.AppendLine(ln);
            string tail = AppLogger.GetLogFileTail(25);
            if (!string.IsNullOrEmpty(tail))
            {
                sb.AppendLine();
                sb.AppendLine("--- LOG FILE TAIL ---");
                sb.AppendLine(tail);
            }
            sb.AppendLine("```");
            sb.AppendLine("</details>");
            return PrivacyMasker.Mask(sb.ToString());
        }
    }
}
