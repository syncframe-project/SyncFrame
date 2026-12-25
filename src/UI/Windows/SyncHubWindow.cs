using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using SyncFrame.Core.Adb;
using SyncFrame.Core.Events;
using SyncFrame.Core.Models;
using SyncFrame.Core.Native;
using SyncFrame.Core.Scrcpy;
using SyncFrame.Services;
using SyncFrame.UI.Theme;

namespace SyncFrame.UI.Windows
{
    public class SyncHubWindow : Window
    {
        private readonly string _appVersion;
        private readonly string _baseDir;
        private readonly AppConfig _cfg;
        private readonly string _target;
        private readonly DeviceCapabilities _dev;
        private readonly ScrcpyCapabilities _scCaps;
        private readonly SessionFsm _fsm;
        private readonly AdbRunner _adb;
        private readonly ScrcpySessionManager _sc;
        private readonly BatteryThermalService _batSvc;
        private readonly NotificationService _notifSvc;
        private readonly AdbFileSyncService _fileSvc;
        private readonly ClipboardSyncService _clipSvc;
        private ThemeTokens _t;
        private Action<ChromaticPaletteEventArgs> _chromaticHandler;
        private Action<string, string> _clipEvtHandler;

        private readonly TextBlock _txtBatInfo;
        private readonly TextBlock _txtStatus;
        private readonly StackPanel _notifPanel;
        private readonly DispatcherTimer _pollTimer;
        private volatile bool _pollInFlight = false;
        private volatile bool _isClosed = false;

        public string NextAction { get; private set; }

        public SyncHubWindow(
            string appVersion,
            string baseDir,
            AppConfig cfg,
            string target,
            DeviceCapabilities dev,
            ScrcpyCapabilities scCaps,
            SessionFsm fsm,
            AdbRunner adb,
            ScrcpySessionManager sc)
        {
            _appVersion = appVersion;
            _baseDir = baseDir;
            _cfg = cfg;
            _target = target;
            _dev = dev;
            _scCaps = scCaps;
            _fsm = fsm;
            _adb = adb;
            _sc = sc;
            _batSvc = new BatteryThermalService(adb);
            _notifSvc = new NotificationService(adb);
            _fileSvc = new AdbFileSyncService(adb);
            _clipSvc = new ClipboardSyncService(adb);
            _t = ThemeTokens.FromConfig(cfg);
            NextAction = "Exit";
            bool fa = (cfg.Lang == "FA");

            Title = "SyncFrame — Sync";
            Width = 446;
            Height = 560;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            AllowDrop = true;
            Topmost = false;
            ShowInTaskbar = true;
            FontFamily = new FontFamily("Segoe UI, Tahoma");

            Grid root = new Grid { FlowDirection = AppStrings.Dir(cfg.Lang) };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            // Header (clean 4-button layout: ModeMenu, Bug, Back, Close)
            Grid hdr = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            StackPanel left = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            Border hdrIcon = new Border { Width = 30, Height = 30, CornerRadius = new CornerRadius(10), Background = ThemeTokens.BrushOf(_t.PrimaryCont), Margin = new Thickness(0, 0, 8, 0), Child = VectorIcons.Create("Sync", 15, _t.OnPrimaryCont) };
            left.Children.Add(hdrIcon);
            left.Children.Add(new TextBlock { Text = AppStrings.Get(cfg.Lang, "SyncHubTitle"), Foreground = ThemeTokens.BrushOf(_t.OnSurface), FontSize = 13.5, FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center });
            hdr.Children.Add(left);

            StackPanel right = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
            Button bBug = UiFactory.CreateIconButton("Debug", 13, _t.WarnAmber, _t.SurfaceHigh, 26, AppStrings.Get(cfg.Lang, "BugTitle"));
            bBug.Margin = new Thickness(0, 0, 4, 0);
            bBug.Click += delegate { new BugReporterWindow(_appVersion, _baseDir, "Sync", _cfg, _dev, _scCaps, _fsm, _adb, _sc).ShowDialog(); };
            Button bBack = UiFactory.CreateIconButton("Refresh", 12, _t.OnSurface, _t.SurfaceHigh, 26, fa ? "بازگشت به لانچر" : "Back to Launcher");
            bBack.Margin = new Thickness(0, 0, 4, 0);
            bBack.Click += delegate { NextAction = "Reconnect"; Close(); };
            Button bMin = UiFactory.CreateIconButton("Minimize", 12, _t.OnSurface, _t.SurfaceHigh, 26, fa ? "کوچک کردن در تسک‌بار" : "Minimize to Taskbar");
            bMin.Margin = new Thickness(0, 0, 4, 0);
            bMin.Click += delegate { WindowState = WindowState.Minimized; };
            Button bCl = UiFactory.CreateIconButton("Close", 11, _t.OnErrCont, _t.ErrCont, 26);
            bCl.Click += delegate { NextAction = "Exit"; Close(); };
            right.Children.Add(bBug); right.Children.Add(bBack); right.Children.Add(bMin); right.Children.Add(bCl);
            hdr.Children.Add(right);
            Grid.SetRow(hdr, 0);
            root.Children.Add(hdr);

            // Battery Health & Thermal Guard Card
            _txtBatInfo = new TextBlock { Text = fa ? "در حال خواندن وضعیت باتری و دما..." : "Reading battery health & thermal sensors...", Foreground = ThemeTokens.BrushOf(_t.OkGreen), FontSize = 10.6, FontWeight = FontWeights.SemiBold };
            Border batCard = new Border { Background = ThemeTokens.BrushOf(_t.SurfaceCont), BorderBrush = ThemeTokens.BrushOf(_t.WinBorder2), BorderThickness = new Thickness(0.85), CornerRadius = new CornerRadius(14), Padding = new Thickness(12, 9, 12, 9), Margin = new Thickness(0, 0, 0, 10), Child = _txtBatInfo };
            Grid.SetRow(batCard, 1);
            root.Children.Add(batCard);

            // Hero File Explorer Button
            Button bFiles = UiFactory.CreatePillButton(fa ? "📁  باز کردن فایل‌منیجر Async دوطرفه (Direct TCP)" : "📁  Open Async Two-Way File Explorer (Direct TCP)", _t.Primary, _t.OnPrimary, 38, 13, 10.8);
            GlobalChromaticSyncService.RegisterAccentElement(bFiles, "PrimaryBg");
            bFiles.Margin = new Thickness(0, 0, 0, 9);
            bFiles.Click += delegate { new FileExplorerWindow(_cfg, _target, _fileSvc).ShowDialog(); };
            Grid.SetRow(bFiles, 2);
            root.Children.Add(bFiles);

            // Quick Actions 2x2
            Grid qa = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            qa.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            qa.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(7) });
            qa.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            qa.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            qa.RowDefinitions.Add(new RowDefinition { Height = new GridLength(7) });
            qa.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            Button bPullClip = UiFactory.CreatePillButton(fa ? "📋 دریافت کلیپ‌بورد گوشی" : "📋 Pull Phone Clipboard", _t.SurfaceHigh, _t.OnSurface, 33, 11, 9.6);
            bPullClip.Click += delegate { PullPhoneClipboardManual(); };
            Grid.SetRow(bPullClip, 0); Grid.SetColumn(bPullClip, 0); qa.Children.Add(bPullClip);

            Button bSendClip = UiFactory.CreatePillButton(fa ? "📤 ارسال کلیپ‌بورد به گوشی" : "📤 Push PC Clipboard", _t.SurfaceHigh, _t.OnSurface, 33, 11, 9.6);
            bSendClip.Click += delegate { SendClipboard(); };
            Grid.SetRow(bSendClip, 0); Grid.SetColumn(bSendClip, 2); qa.Children.Add(bSendClip);

            Button bShot = UiFactory.CreatePillButton(fa ? "📷 اسکرین‌شات گوشی" : "📷 Phone Screenshot", _t.PrimaryCont, _t.OnPrimaryCont, 33, 11, 9.6);
            GlobalChromaticSyncService.RegisterAccentElement(bShot, "PrimaryContBg");
            bShot.Click += delegate { PullScreenshot(); };
            Grid.SetRow(bShot, 2); Grid.SetColumn(bShot, 0); qa.Children.Add(bShot);

            Button bToDex = UiFactory.CreatePillButton(fa ? "🖥 رفتن به دسکتاپ" : "🖥 Open DeX", _t.PrimaryCont, _t.OnPrimaryCont, 33, 11, 9.6);
            GlobalChromaticSyncService.RegisterAccentElement(bToDex, "PrimaryContBg");
            bToDex.Click += delegate { NextAction = "Desktop"; Close(); };
            Grid.SetRow(bToDex, 2); Grid.SetColumn(bToDex, 2); qa.Children.Add(bToDex);
            Grid.SetRow(qa, 3);
            root.Children.Add(qa);

            // Live Notifications & Smart OTP Feed
            _notifPanel = new StackPanel();
            ScrollViewer sv = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = _notifPanel };
            Border nfBox = new Border { Background = ThemeTokens.BrushOf(_t.SurfaceLow), CornerRadius = new CornerRadius(14), Padding = new Thickness(8), Margin = new Thickness(0, 0, 0, 8), Child = sv };
            Grid.SetRow(nfBox, 4);
            root.Children.Add(nfBox);

            _txtStatus = new TextBlock { Text = "", Foreground = ThemeTokens.BrushOf(_t.Primary), FontSize = 9.8, HorizontalAlignment = HorizontalAlignment.Center };
            GlobalChromaticSyncService.RegisterAccentElement(_txtStatus, "AccentText");
            GlobalChromaticSyncService.RegisterAccentElement(hdrIcon, "PrimaryContBg");
            Grid.SetRow(_txtStatus, 5);
            root.Children.Add(_txtStatus);

            PreviewDragEnter += delegate(object s, DragEventArgs e)
            {
                e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
                e.Handled = true;
            };
            PreviewDragOver += delegate(object s, DragEventArgs e)
            {
                e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
                e.Handled = true;
            };
            PreviewDrop += delegate(object s, DragEventArgs e)
            {
                if (e.Data.GetDataPresent(DataFormats.FileDrop))
                {
                    e.Handled = true;
                    string[] files = e.Data.GetData(DataFormats.FileDrop) as string[];
                    if (files != null && files.Length > 0) new TransferProgressWindow(_cfg, _target, _fileSvc, files, "/sdcard/Download").Show();
                }
            };
            Content = UiFactory.CreateGlassShell(_t, new Thickness(16, 14, 16, 14), root);
            GlassWindowHelper.AttachGlass(this, cfg, _t.CardRadius);

            // Eco Low-Battery Sync Mode: 10s idle poll (paused completely during file transfers for 100% Wi-Fi speed!)
            // Clipboard sync itself is 100% event-driven (0% polling, <10ms instant via ScrcpyClipboardTunnel + WM_CLIPBOARDUPDATE)!
            _pollTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(10.0) };
            _pollTimer.Tick += delegate { RefreshLiveState(); };
            _clipEvtHandler = delegate(string dir, string txt)
            {
                if (_isClosed) return;
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (_isClosed) return;
                    bool isFa = (_cfg.Lang == "FA");
                    string prev = (txt != null && txt.Length > 34) ? (txt.Substring(0, 34) + "...") : (txt ?? "");
                    _txtStatus.Text = (dir == "PcToPhone")
                        ? ((isFa ? "✓ کلیپ‌بورد سیستم → گوشی: " : "✓ PC → Phone clipboard: ") + prev)
                        : ((isFa ? "✓ کلیپ‌بورد گوشی → سیستم: " : "✓ Phone → PC clipboard: ") + prev);
                }));
            };
            Loaded += delegate
            {
                _chromaticHandler = delegate(ChromaticPaletteEventArgs args)
                {
                    if (_isClosed || args == null || !_cfg.GlobalMusicColorSync) return;
                    _t = ThemeTokens.FromConfig(_cfg, args.PrimaryHex);
                };
                GlobalChromaticSyncService.PaletteChanged += _chromaticHandler;
                if (GlobalClipboardSyncManager.Current != null) GlobalClipboardSyncManager.Current.OnClipboardEvent += _clipEvtHandler;
                RefreshLiveState();
                _pollTimer.Start();
            };
            Closed += delegate
            {
                _isClosed = true;
                if (_chromaticHandler != null) GlobalChromaticSyncService.PaletteChanged -= _chromaticHandler;
                _pollTimer.Stop();
                if (GlobalClipboardSyncManager.Current != null) GlobalClipboardSyncManager.Current.OnClipboardEvent -= _clipEvtHandler;
            };
        }

        private void RefreshLiveState()
        {
            if (_pollInFlight || _isClosed || AdbFileSyncService.IsAnyTransferActive || VirtualDragOutService.IsTransferActive) return;
            _pollInFlight = true;
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                BatteryThermalSnapshot bat = _batSvc.Poll(_target);
                List<PhoneNotificationItem> notifs = _notifSvc.PollActive(_target);
                WindowsNotificationBridge.PublishBatch(notifs);
// Global automatic Phone <-> PC Clipboard Sync runs continuously across all modes via Program.cs GlobalClipboardSyncManager!

                Dispatcher.BeginInvoke(new Action(delegate
                {
                    bool fa = (_cfg.Lang == "FA");
                    string thTag = bat.ShouldThrottle ? (fa ? " • ⚠ داغ (اکو)" : " • ⚠ HOT") : (bat.IsWarm ? (fa ? " • گرم" : " • Warm") : (fa ? " • خنک" : " • Cool"));
                    _txtBatInfo.Text = string.Format("{0}  ({1})  |  {2} mV{3}", bat.ShortChipText, bat.ChargeSource, bat.VoltageMv, thTag);
                    _txtBatInfo.Foreground = ThemeTokens.BrushOf(bat.ShouldThrottle ? _t.OnErrCont : (bat.IsWarm ? _t.WarnAmber : _t.OkGreen));

                    _notifPanel.Children.Clear();
                    if (notifs.Count == 0)
                    {
                        _notifPanel.Children.Add(new TextBlock { Text = fa ? "اعلان فعالی روی گوشی نیست — کدهای تایید (OTP) اینجا با دکمه کپی فوری ظاهر می‌شوند." : "No active notifications — incoming OTP / 2FA codes will appear here with 1-click Copy.", Foreground = ThemeTokens.BrushOf(_t.OnSurfaceVar), FontSize = 9.8, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(6) });
                        return;
                    }

                    for (int i = 0; i < notifs.Count; i++)
                    {
                        PhoneNotificationItem n = notifs[i];
                        StackPanel cardSp = new StackPanel();
                        DockPanel top = new DockPanel();
                        if (!string.IsNullOrEmpty(n.OtpCode))
                        {
                            string otp = n.OtpCode;
                            Button bOtp = UiFactory.CreatePillButton((fa ? "کپی کد " : "Copy OTP ") + otp, _t.OkGreen, "#FF0B0E16", 22, 8, 8.8);
                            bOtp.Padding = new Thickness(8, 0, 8, 0);
                            bOtp.Click += delegate { try { Clipboard.SetText(otp); _txtStatus.Text = "✓ Copied OTP: " + otp; } catch { } };
                            DockPanel.SetDock(bOtp, Dock.Right);
                            top.Children.Add(bOtp);
                        }
                        top.Children.Add(new TextBlock { Text = n.AppName + (string.IsNullOrEmpty(n.Title) ? "" : (" • " + n.Title)), Foreground = ThemeTokens.BrushOf(_t.OnSurface), FontSize = 10.6, FontWeight = FontWeights.Bold, TextTrimming = TextTrimming.CharacterEllipsis });
                        cardSp.Children.Add(top);
                        if (!string.IsNullOrEmpty(n.Text))
                        {
                            cardSp.Children.Add(new TextBlock { Text = n.Text, Foreground = ThemeTokens.BrushOf(_t.OnSurfaceVar), FontSize = 9.4, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) });
                        }
                        _notifPanel.Children.Add(new Border { Background = ThemeTokens.BrushOf(_t.SurfaceCont), CornerRadius = new CornerRadius(11), Padding = new Thickness(9, 7, 9, 7), Margin = new Thickness(0, 2, 0, 3), Child = cardSp });
                    }
                }));
                }
                finally { _pollInFlight = false; }
            });
        }

        private void PullScreenshot()
        {
            _txtStatus.Text = "Capturing...";
            ThreadPool.QueueUserWorkItem(delegate
            {
                byte[] png = _adb.CaptureScreenshotBytes(_target);
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (png != null && png.Length > 512)
                    {
                        try
                        {
                            using (MemoryStream ms = new MemoryStream(png))
                            {
                                BitmapImage bmp = new BitmapImage();
                                bmp.BeginInit(); bmp.CacheOption = BitmapCacheOption.OnLoad; bmp.StreamSource = ms; bmp.EndInit(); bmp.Freeze();
                                Clipboard.SetImage(bmp);
                            }
                            _txtStatus.Text = "✓ Screenshot copied to Windows Clipboard!";
                        }
                        catch { }
                    }
                    else _txtStatus.Text = "Failed to capture screenshot.";
                }));
            });
        }

        private void PullPhoneClipboardManual()
        {
            bool fa = (_cfg.Lang == "FA");
            _txtStatus.Text = fa ? "در حال خواندن کلیپ‌بورد گوشی..." : "Pulling phone clipboard...";
            ThreadPool.QueueUserWorkItem(delegate
            {
                GlobalClipboardSyncManager mgr = GlobalClipboardSyncManager.Current;
                string txt = (mgr != null) ? mgr.PullTextFromPhone(900) : _clipSvc.ReadPhoneClipboard(_target);
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (!string.IsNullOrEmpty(txt))
                    {
                        try
                        {
                            Clipboard.SetText(txt);
                            string preview = txt.Length > 42 ? (txt.Substring(0, 42) + "...") : txt;
                            _txtStatus.Text = (fa ? "✓ دریافت شد: " : "✓ Pulled from phone: ") + preview;
                        }
                        catch { }
                    }
                    else
                    {
                        _txtStatus.Text = fa ? "متنی در کلیپ‌بورد گوشی پیدا نشد." : "No text found in phone clipboard.";
                    }
                }));
            });
        }

        private void SendClipboard()
        {
            bool fa = (_cfg.Lang == "FA");
            try
            {
                if (!Clipboard.ContainsText()) { _txtStatus.Text = fa ? "کلیپ‌بورد ویندوز متنی ندارد." : "Windows clipboard has no text."; return; }
                string txt = Clipboard.GetText();
                ThreadPool.QueueUserWorkItem(delegate
                {
                    GlobalClipboardSyncManager mgr = GlobalClipboardSyncManager.Current;
                    bool ok = (mgr != null) ? mgr.PushTextToPhone(txt) : _clipSvc.WritePhoneClipboard(_target, txt);
                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        _txtStatus.Text = ok
                            ? (fa ? "✓ متن کلیپ‌بورد به گوشی ارسال شد." : "✓ Pushed PC clipboard to phone.")
                            : (fa ? "خطا در ارسال کلیپ‌بورد به گوشی." : "Could not push clipboard to phone.");
                    }));
                });
            }
            catch { }
        }
    }
}
