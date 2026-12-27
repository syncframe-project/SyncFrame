using System;
using System.Collections.Generic;
using System.Windows.Forms;
using SyncFrame.Core.Models;

namespace SyncFrame.Services
{
    /// <summary>
    /// Bridges incoming Android phone notifications into the native Windows 10/11 Notification Center
    /// showing SyncFrame's custom logo icon, app name, title, body & OTP badge.
    /// Supports 1-click launch of the notifying app in a new DeX window when clicked!
    /// </summary>
    public static class WindowsNotificationBridge
    {
        private static readonly object _lock = new object();
        private static readonly HashSet<string> _seen = new HashSet<string>(StringComparer.Ordinal);
        private static NotifyIcon _tray;
        private static AppConfig _cfg;
        private static bool _seeded = false;
        private static bool _clickWired = false;
        private static string _lastNotifPkg = "";
        private static string _lastNotifApp = "";
        private static Action<string, string> _onClicked;
        public static volatile bool PrivacyShieldMuted = false;

        public static void Initialize(NotifyIcon tray, AppConfig cfg)
        {
            lock (_lock)
            {
                if (_tray != null && _clickWired)
                {
                    try { _tray.BalloonTipClicked -= HandleBalloonClicked; } catch { }
                    _clickWired = false;
                }
                _tray = tray;
                _cfg = cfg;
                _seen.Clear();
                _seeded = false;
                _lastNotifPkg = "";
                _lastNotifApp = "";
                if (_tray != null)
                {
                    _tray.BalloonTipClicked += HandleBalloonClicked;
                    _clickWired = true;
                }
            }
        }

        public static void SetClickHandler(Action<string, string> onNotifClicked)
        {
            lock (_lock) { _onClicked = onNotifClicked; }
        }

        public static void ResetSession()
        {
            lock (_lock)
            {
                _seen.Clear();
                _seeded = false;
                _lastNotifPkg = "";
                _lastNotifApp = "";
            }
        }

        private static void HandleBalloonClicked(object sender, EventArgs e)
        {
            TriggerLastClick();
        }

        public static void TriggerLastClick()
        {
            string pkg, app;
            Action<string, string> cb;
            lock (_lock)
            {
                pkg = _lastNotifPkg;
                app = _lastNotifApp;
                cb = _onClicked;
            }
            if (cb != null && !string.IsNullOrWhiteSpace(pkg))
            {
                try { cb(pkg, app); } catch { }
            }
        }

        public static int PublishBatch(List<PhoneNotificationItem> items)
        {
            if (items == null || items.Count == 0) return 0;
            lock (_lock)
            {
                if (!_seeded)
                {
                    _seeded = true;
                    for (int i = 0; i < items.Count; i++)
                    {
                        if (!string.IsNullOrEmpty(items[i].Signature)) _seen.Add(items[i].Signature);
                    }
                    return 0;
                }

                int sent = 0;
                for (int i = 0; i < items.Count; i++)
                {
                    PhoneNotificationItem n = items[i];
                    if (n == null || string.IsNullOrEmpty(n.Signature)) continue;
                    if (NotificationService.IsIgnoredSelfPackage(n.PackageName, n.Title)) continue;
                    if (!_seen.Add(n.Signature)) continue;
                    if (_seen.Count > 250) _seen.Clear();

                    if (PrivacyShieldMuted || _cfg == null || !_cfg.WinNotifBridge || _tray == null) continue;
                    if (sent >= 3) break;

                    _lastNotifPkg = n.PackageName ?? "";
                    _lastNotifApp = n.AppName ?? "";
                    string title = FormatToastTitle(n);
                    string body = FormatToastBody(n);
                    try
                    {
                        _tray.BalloonTipIcon = ToolTipIcon.None;
                        _tray.BalloonTipTitle = title;
                        _tray.BalloonTipText = body;
                        _tray.ShowBalloonTip(5000);
                        sent++;
                    }
                    catch { }
                }
                return sent;
            }
        }

        public static string FormatToastTitle(PhoneNotificationItem n)
        {
            string app = string.IsNullOrWhiteSpace(n.AppName) ? "Phone" : n.AppName.Trim();
            string t = string.IsNullOrWhiteSpace(n.Title) ? "" : n.Title.Trim();
            string combined = string.IsNullOrEmpty(t) || string.Equals(app, t, StringComparison.OrdinalIgnoreCase)
                ? (app + " • SyncFrame")
                : (app + " — " + t);
            return combined.Length > 62 ? combined.Substring(0, 59) + "..." : combined;
        }

        public static string FormatToastBody(PhoneNotificationItem n)
        {
            string body = !string.IsNullOrWhiteSpace(n.Text) ? n.Text.Trim() : (!string.IsNullOrWhiteSpace(n.Title) ? n.Title.Trim() : "New notification");
            if (!string.IsNullOrEmpty(n.OtpCode))
            {
                body = "🔑 OTP: " + n.OtpCode + "  •  " + body;
            }
            return body.Length > 220 ? body.Substring(0, 217) + "..." : body;
        }
    }
}
