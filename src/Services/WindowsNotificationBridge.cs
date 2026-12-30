using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Forms;
using SyncFrame.Core.Models;

namespace SyncFrame.Services
{
    /// <summary>
    /// Bridges incoming Android phone notifications (SMS, WhatsApp, Telegram, OTP) into the native Windows 10/11
    /// Notification Center on the UI thread, properly seeding empty initial states so the very first SMS is never dropped.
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
            if (items == null) return 0;
            List<KeyValuePair<string, string>> toShow = new List<KeyValuePair<string, string>>();
            NotifyIcon trayRef;

            lock (_lock)
            {
                // CRITICAL FIX: Always mark seeded on the very first batch EVEN IF empty (items.Count == 0),
                // otherwise the first incoming SMS after connecting is silently swallowed!
                if (!_seeded)
                {
                    _seeded = true;
                    for (int i = 0; i < items.Count; i++)
                    {
                        if (items[i] != null && !string.IsNullOrEmpty(items[i].Signature))
                            _seen.Add(items[i].Signature);
                    }
                    return 0;
                }

                if (items.Count == 0) return 0;
                trayRef = _tray;

                for (int i = 0; i < items.Count; i++)
                {
                    PhoneNotificationItem n = items[i];
                    if (n == null || string.IsNullOrEmpty(n.Signature)) continue;
                    if (NotificationService.IsIgnoredSelfPackage(n.PackageName, n.Title)) continue;
                    if (!_seen.Add(n.Signature)) continue;
                    if (_seen.Count > 250) _seen.Clear();

                    if (PrivacyShieldMuted || _cfg == null || !_cfg.WinNotifBridge || trayRef == null) continue;
                    if (toShow.Count >= 3) break;

                    _lastNotifPkg = n.PackageName ?? "";
                    _lastNotifApp = n.AppName ?? "";
                    toShow.Add(new KeyValuePair<string, string>(FormatToastTitle(n), FormatToastBody(n)));
                }
            }

            if (toShow.Count > 0 && trayRef != null)
            {
                Action showOnUi = delegate
                {
                    try
                    {
                        if (!trayRef.Visible) trayRef.Visible = true;
                        for (int i = 0; i < toShow.Count; i++)
                        {
                            trayRef.BalloonTipIcon = ToolTipIcon.Info;
                            trayRef.BalloonTipTitle = toShow[i].Key;
                            trayRef.BalloonTipText = toShow[i].Value;
                            trayRef.ShowBalloonTip(5000);
                        }
                    }
                    catch { }
                };

                try
                {
                    System.Windows.Application app = System.Windows.Application.Current;
                    if (app != null && app.Dispatcher != null && !app.Dispatcher.HasShutdownStarted)
                        app.Dispatcher.BeginInvoke(showOnUi);
                    else
                        showOnUi();
                }
                catch { }
            }
            return toShow.Count;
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
