using System;
using System.Diagnostics;
using System.Threading;
using SyncFrame.Core.Adb;
using SyncFrame.Core.Logging;

namespace SyncFrame.Services
{
    public class IncomingCallState
    {
        public string State { get; set; }       // "IDLE" | "RINGING" | "OFFHOOK"
        public string CallerName { get; set; }
        public string PhoneNumber { get; set; }
        public bool BluetoothHfpActive { get; set; }

        public IncomingCallState()
        {
            State = "IDLE";
            CallerName = "";
            PhoneNumber = "";
        }

        public string DisplayLabel
        {
            get
            {
                if (!string.IsNullOrWhiteSpace(CallerName)) return CallerName;
                if (!string.IsNullOrWhiteSpace(PhoneNumber)) return PhoneNumber;
                return "Incoming Call";
            }
        }
    }

    /// <summary>
    /// Unified Call Answer &amp; Audio Routing Controller ("Phone" vs "PC" via Windows Bluetooth HFP).
    /// - "Phone": answers call on phone earpiece/speaker (and pauses PC music stream).
    /// - "PC": answers call and routes voice to paired Windows Bluetooth HFP Hands-Free device (two-way mic + headset).
    /// </summary>
    public static class CallRoutingService
    {
        public static string NormalizeMode(string mode)
        {
            return string.Equals(mode, "PC", StringComparison.OrdinalIgnoreCase) ? "PC" : "Phone";
        }

        public static void AnswerCallAsync(string target, string routeMode, AdbRunner adb, CompanionBridgeService companion, Action<string> onFeedback = null)
        {
            string norm = NormalizeMode(routeMode);
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    bool sentViaCompanion = (companion != null && companion.IsConnected && companion.SendCallAction("answer", norm));
                    if (!sentViaCompanion && adb != null && !string.IsNullOrWhiteSpace(target))
                    {
                        // Standard Android Telecom / KEYCODE_CALL (5) + KEYCODE_HEADSETHOOK (79) fallback
                        adb.Shell(target, "input keyevent 5 2>/dev/null || input keyevent 79 2>/dev/null || true", 1800);
                    }
                    AppLogger.Info("CallRouting", "Answered call | route=" + norm + " | companion=" + sentViaCompanion);
                    if (onFeedback != null)
                        onFeedback(norm == "PC" ? "Answered on PC (Bluetooth HFP)" : "Answered on Phone");
                }
                catch { }
            });
        }

        public static void DeclineCallAsync(string target, AdbRunner adb, CompanionBridgeService companion)
        {
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    bool sent = (companion != null && companion.IsConnected && companion.SendCallAction("decline", "Phone"));
                    if (!sent && adb != null && !string.IsNullOrWhiteSpace(target))
                    {
                        adb.Shell(target, "input keyevent 6 2>/dev/null || true", 1800);
                    }
                    AppLogger.Info("CallRouting", "Declined/Ended call | companion=" + sent);
                }
                catch { }
            });
        }

        public static void SilenceRingerAsync(string target, AdbRunner adb, CompanionBridgeService companion)
        {
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    bool sent = (companion != null && companion.IsConnected && companion.SendCallAction("silence", "Phone"));
                    if (!sent && adb != null && !string.IsNullOrWhiteSpace(target))
                    {
                        adb.Shell(target, "input keyevent 164 2>/dev/null || true", 1500);
                    }
                }
                catch { }
            });
        }

        public static void OpenWindowsBluetoothSettings()
        {
            try
            {
                Process.Start(new ProcessStartInfo("ms-settings:bluetooth") { UseShellExecute = true });
            }
            catch { }
        }
    }
}
