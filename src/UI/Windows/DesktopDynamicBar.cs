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
using SyncFrame.Core.Device;
using SyncFrame.Core.Events;
using SyncFrame.Core.Models;
using SyncFrame.Core.Native;
using SyncFrame.Core.Scrcpy;
using SyncFrame.Services;
using SyncFrame.UI.Theme;

namespace SyncFrame.UI.Windows
{
    /// <summary>
    /// Flagship DeX 2.0 Floating Dynamic Bar:
    /// - Left: App Drawer (DeX + Multi-App Windows), Live Handoff (PC <-> Phone), Async Files, Fast Typer
    /// - Center Dynamic Pill: Live Device / DPI / Battery / Thermal chip — morphs into live Notification & 1-Click OTP pill!
    /// - Right: Native Desktop Notification Center (never opens phone status bar!), Native Desktop Quick Settings, Shot, Rec, Pin, Fullscreen, Bug, Close
    /// </summary>
    public class DesktopDynamicBar : Window
    {
        private readonly string _appVersion;
        private readonly string _baseDir;
        private readonly string _cfgPath;
        private readonly AppConfig _cfg;
        private readonly string _target;
        private readonly DeviceCapabilities _dev;
        private readonly ScrcpyCapabilities _scCaps;
        private readonly SessionFsm _fsm;
        private readonly AdbRunner _adb;
        private readonly DisplayPowerService _power;
        private readonly ScrcpySessionManager _sc;
        private readonly AppRegistryService _appReg;
        private readonly AppHandoffService _handoff;
        private readonly BatteryThermalService _batSvc;
        private readonly NotificationService _notifSvc;
        private readonly PhoneQuickControlService _qsSvc;
        private readonly AdbFileSyncService _fileSvc;
        private readonly SyncFrame.Audio.AudioLibraryService _audSvc;
        private readonly SyncFrame.UI.Dex.DexAppIconService _iconSvc;
        private readonly ThemeTokens _t;
        private readonly Border _mediaCovBox;
        private readonly StackPanel _mediaMiniPanel;
        private readonly Button _btnMiniPlay;
        private readonly Button _btnMiniLyr;
        private SyncFrame.Audio.PhoneNowPlaying _lastMedia = new SyncFrame.Audio.PhoneNowPlaying();
        private string _lastMediaTitle = "";
        private int _mediaMetaSeq = 0;
        private double _mediaPosSec = 0.0;
        private List<SyncFrame.Audio.LrcLine> _mediaLyrics = new List<SyncFrame.Audio.LrcLine>();
        private Window _dexLyricWin;
        private TextBlock _dexLyrTop;
        private TextBlock _dexLyrBot;
        private bool _dexLyricsOpen = false;
        private DateTime _lastMediaStep = DateTime.UtcNow;
        private DateTime _barRevealUntil = DateTime.UtcNow.AddSeconds(3.0);
        private bool _barHiddenByAutoHide = false;

        private readonly TextBlock _txtPillTitle;
        private readonly TextBlock _txtBatChip;
        private readonly Button _btnPillOtp;
        private readonly Button _btnBell;
        private readonly TextBlock _txtBellBadge;
        private readonly Button _btnRec;
        private readonly Button _btnPin;

        private readonly DispatcherTimer _dockTimer;
        private readonly DispatcherTimer _pollTimer;

        private IntPtr _scHwnd = IntPtr.Zero;
        private int _iconAppliedForHwnd = 0;
        private int _vdId = -1;
        private bool _pinned = false;
        private bool _ecoThermalActive = false;
        private volatile bool _pollInFlight = false;
        private volatile bool _isClosed = false;
        private volatile bool _switchingProfile = false;
        private int _watchTicks = 0;
        private DateTime _morphUntil = DateTime.MinValue;
        private string _activeOtp = "";
        private string _lastTopNotifSig = "";
        private BatteryThermalSnapshot _lastBat = new BatteryThermalSnapshot();
        private List<PhoneNotificationItem> _lastNotifs = new List<PhoneNotificationItem>();
        private QuickControlState _lastQs = new QuickControlState();

        private Window _activePopup;
        private string _activePopupTag = "";
        private string _lastClosedPopupTag = "";
        private DateTime _lastClosedPopupAt = DateTime.MinValue;

        public string NextAction { get; private set; }

        public DesktopDynamicBar(
            string appVersion,
            string baseDir,
            string cfgPath,
            AppConfig cfg,
            string target,
            DeviceCapabilities dev,
            ScrcpyCapabilities scCaps,
            SessionFsm fsm,
            AdbRunner adb,
            DisplayPowerService power,
            ScrcpySessionManager sc)
        {
            _appVersion = appVersion;
            _baseDir = baseDir;
            _cfgPath = cfgPath;
            _cfg = cfg;
            _target = target;
            _dev = dev;
            _scCaps = scCaps;
            _fsm = fsm;
            _adb = adb;
            _power = power;
            _sc = sc;
            _appReg = new AppRegistryService(adb);
            _handoff = new AppHandoffService(adb);
            _batSvc = new BatteryThermalService(adb);
            _notifSvc = new NotificationService(adb);
            _qsSvc = new PhoneQuickControlService(adb);
            _fileSvc = new AdbFileSyncService(adb);
            _audSvc = new SyncFrame.Audio.AudioLibraryService(adb, _fileSvc, baseDir);
            _iconSvc = new SyncFrame.UI.Dex.DexAppIconService(adb, _fileSvc, baseDir);
            _t = ThemeTokens.FromConfig(cfg);
            NextAction = "Exit";

            bool fa = (cfg.Lang == "FA");
            Title = "SyncFrame DeX Dynamic Bar";
            SizeToContent = SizeToContent.WidthAndHeight;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            AllowDrop = true;
            Topmost = true;
            ShowInTaskbar = false;
            FontFamily = new FontFamily("Segoe UI, Tahoma");

            Grid barGrid = new Grid { Height = 36 };
            barGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            barGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
            barGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            barGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
            barGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            // LEFT CLUSTER: Apps, Handoff, Files, Typer
            StackPanel left = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            Button bApps = UiFactory.CreatePillButton(fa ? "⊞ برنامه‌ها" : "⊞ Apps", _t.Primary, _t.OnPrimary, 28, 13, 9.8);
            bApps.Margin = new Thickness(0, 0, 4, 0);
            bApps.ToolTip = fa ? "منوی اپلیکیشن‌های گوشی (باز کردن در DeX یا پنجره مستقل)" : "Phone App Drawer (Open in DeX or Independent Multi-App Window)";
            bApps.Click += delegate { OpenAppDrawer(); };
            left.Children.Add(bApps);

            Button bHandoff = UiFactory.CreateIconButton("Handoff", 14, _t.Primary, _t.SurfaceHigh, 28, fa ? "انتقال زنده اپ بین گوشی و ویندوز (App Handoff)" : "Live App Handoff (Send to Phone / Pull from Phone)");
            bHandoff.Margin = new Thickness(0, 0, 4, 0);
            bHandoff.Click += delegate { OpenHandoffMenu(bHandoff); };
            left.Children.Add(bHandoff);

            Button bFiles = UiFactory.CreateIconButton("Folder", 14, _t.Primary, _t.SurfaceHigh, 28, fa ? "فایل‌منیجر Async دوطرفه" : "Async Two-Way File Explorer");
            bFiles.Margin = new Thickness(0, 0, 4, 0);
            bFiles.Click += delegate { new FileExplorerWindow(_cfg, _target, _fileSvc).Show(); };
            left.Children.Add(bFiles);

            Button bRecents = UiFactory.CreateIconButton("Recents", 13, _t.Primary, _t.SurfaceHigh, 28, fa ? "برنامه‌های اخیر (Recent Apps — فوکوس، انتقال، بستن)" : "Native Recent Apps Switcher (Focus, Handoff, Close)");
            bRecents.Click += delegate { OpenRecentAppsPopup(bRecents); };
            left.Children.Add(bRecents);

            Grid.SetColumn(left, 0);
            barGrid.Children.Add(left);

            // CENTER DYNAMIC PILL: Morphs between Live Music (Cover + Controls + Lyrics), Notification/OTP & Battery/Thermal!
            StackPanel pillRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _mediaCovBox = new Border
            {
                Width = 22,
                Height = 22,
                CornerRadius = new CornerRadius(6),
                Margin = new Thickness(0, 0, 6, 0),
                Background = ThemeTokens.BrushOf(_t.PrimaryCont),
                VerticalAlignment = VerticalAlignment.Center,
                Visibility = Visibility.Collapsed
            };
            pillRow.Children.Add(_mediaCovBox);
            _txtPillTitle = new TextBlock
            {
                Text = GetDefaultPillText(),
                Foreground = ThemeTokens.BrushOf(_t.OnSurface),
                FontSize = 10.2,
                FontWeight = FontWeights.SemiBold,
                MaxWidth = 220,
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center
            };
            pillRow.Children.Add(_txtPillTitle);

            _btnPillOtp = UiFactory.CreatePillButton("", _t.OkGreen, "#FF0B0E16", 22, 9, 8.8);
            _btnPillOtp.Padding = new Thickness(7, 0, 7, 0);
            _btnPillOtp.Margin = new Thickness(7, 0, 0, 0);
            _btnPillOtp.Visibility = Visibility.Collapsed;
            _btnPillOtp.Click += delegate
            {
                if (!string.IsNullOrEmpty(_activeOtp))
                {
                    try { Clipboard.SetText(_activeOtp); } catch { }
                    ShowDynamicToast("✓ Copied OTP: " + _activeOtp, 2.5);
                }
            };
            pillRow.Children.Add(_btnPillOtp);

            // Inline Smart Dynamic Island Media Controls (automatically appear when phone music is playing!)
            _mediaMiniPanel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0), Visibility = Visibility.Collapsed };
            Button bMPrev = UiFactory.CreateIconButton("Prev", 10, _t.OnSurface, "Transparent", 20, fa ? "آهنگ قبلی" : "Previous Track");
            bMPrev.Click += delegate(object s, RoutedEventArgs e) { e.Handled = true; _adb.RunShellAsync(_target, "input keyevent 88"); };
            _btnMiniPlay = UiFactory.CreateIconButton("Pause", 10, _t.OnPrimary, _t.Primary, 21, fa ? "پخش / مکث" : "Play / Pause");
            _btnMiniPlay.Margin = new Thickness(2, 0, 2, 0);
            _btnMiniPlay.Click += delegate(object s, RoutedEventArgs e)
            {
                e.Handled = true;
                _adb.RunShellAsync(_target, "input keyevent 85");
                _lastMedia.IsPlaying = !_lastMedia.IsPlaying;
                _btnMiniPlay.Content = VectorIcons.Create(_lastMedia.IsPlaying ? "Pause" : "Play", 10, _t.OnPrimary);
            };
            Button bMNext = UiFactory.CreateIconButton("Next", 10, _t.OnSurface, "Transparent", 20, fa ? "آهنگ بعدی" : "Next Track");
            bMNext.Click += delegate(object s, RoutedEventArgs e) { e.Handled = true; _adb.RunShellAsync(_target, "input keyevent 87"); };
            _btnMiniLyr = UiFactory.CreatePillButton("💬", "Transparent", _t.OnSurfaceVar, 20, 8, 9.2);
            _btnMiniLyr.Width = 22; _btnMiniLyr.Padding = new Thickness(0); _btnMiniLyr.Margin = new Thickness(2, 0, 0, 0);
            _btnMiniLyr.ToolTip = fa ? "نمایش کپسول لایریکس شناور زیر داینامیک بار" : "Toggle Floating Lyrics Capsule below Dynamic Bar";
            _btnMiniLyr.Click += delegate(object s, RoutedEventArgs e) { e.Handled = true; ToggleDexLyricsCapsule(); };
            _mediaMiniPanel.Children.Add(bMPrev);
            _mediaMiniPanel.Children.Add(_btnMiniPlay);
            _mediaMiniPanel.Children.Add(bMNext);
            _mediaMiniPanel.Children.Add(_btnMiniLyr);
            pillRow.Children.Add(_mediaMiniPanel);

            _txtBatChip = new TextBlock
            {
                Text = "100%",
                Foreground = ThemeTokens.BrushOf(_t.OkGreen),
                FontSize = 9.4,
                FontWeight = FontWeights.Bold,
                Margin = new Thickness(8, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            pillRow.Children.Add(_txtBatChip);

            Border centerPill = new Border
            {
                Background = ThemeTokens.BrushOf(_t.SurfaceLow),
                BorderBrush = ThemeTokens.BrushOf(_t.WinBorder2),
                BorderThickness = new Thickness(0.8),
                CornerRadius = new CornerRadius(14),
                Padding = new Thickness(11, 3, 11, 3),
                VerticalAlignment = VerticalAlignment.Center,
                Cursor = System.Windows.Input.Cursors.Hand,
                Child = pillRow
            };
            centerPill.MouseLeftButtonUp += delegate { OpenQuickSettingsPopup(centerPill); };
            Grid.SetColumn(centerPill, 2);
            barGrid.Children.Add(centerPill);

            // RIGHT CLUSTER: Native Desktop Notifications, Native Desktop Quick Settings, Shot, Rec, Pin, Full, Bug, Back, Close
            StackPanel right = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

            // Notification button with live counter badge
            Grid bellHost = new Grid { Margin = new Thickness(0, 0, 3, 0) };
            _btnBell = UiFactory.CreateIconButton("Bell", 13, _t.Primary, _t.SurfaceHigh, 28, fa ? "مرکز اعلان‌های دسکتاپ + کدهای OTP" : "Desktop Notification Center + Smart OTP");
            _btnBell.Click += delegate { OpenNotificationPopup(_btnBell); };
            bellHost.Children.Add(_btnBell);
            _txtBellBadge = new TextBlock { Text = "", Foreground = Brushes.White, FontSize = 7.6, FontWeight = FontWeights.Bold, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, -1, 1, 0), IsHitTestVisible = false };
            bellHost.Children.Add(_txtBellBadge);
            right.Children.Add(bellHost);

            Button bQs = UiFactory.CreateIconButton("Sliders", 13, _t.OnSurface, _t.SurfaceHigh, 28, fa ? "تنظیمات سریع دسکتاپ (Wi-Fi، صدا، نور، DPI، محافظ دما)" : "Desktop Quick Settings (Wi-Fi, Volume, Brightness, DPI, Thermal)");
            bQs.Margin = new Thickness(0, 0, 3, 0);
            bQs.Click += delegate { OpenQuickSettingsPopup(bQs); };
            right.Children.Add(bQs);

            Button bShot = UiFactory.CreateIconButton("Shot", 13, _t.Primary, "Transparent", 28, fa ? "اسکرین‌شات صفحه DeX به کلیپ‌بورد" : "Screenshot DeX Display to Clipboard");
            bShot.Click += delegate { CaptureDeXScreenshot(); };
            right.Children.Add(bShot);

            _btnRec = UiFactory.CreateIconButton("Record", 13, _t.OnSurface, "Transparent", 28, fa ? "شروع/توقف ضبط MKV" : "Start / Stop MKV Recording");
            _btnRec.Click += delegate { ToggleRecording(); };
            right.Children.Add(_btnRec);

            _btnPin = UiFactory.CreateIconButton("Pin", 13, _t.OnSurfaceVar, "Transparent", 28, fa ? "سنجاق روی صفحه" : "Pin on Top");
            _btnPin.Click += delegate { TogglePin(); };
            right.Children.Add(_btnPin);

            Button bFull = UiFactory.CreateIconButton("Expand", 13, _t.OnSurface, "Transparent", 28, fa ? "تمام‌صفحه (Alt+F)" : "Fullscreen (Alt+F)");
            bFull.Click += delegate { if (_scHwnd != IntPtr.Zero) Win32Native.SendAltKey(_scHwnd, 0x46); };
            right.Children.Add(bFull);

            Button bBug = UiFactory.CreateIconButton("Debug", 13, _t.WarnAmber, "Transparent", 28, fa ? "گزارش سریع باگ + لاگ امن" : "Quick Bug Report + Safe Logs");
            bBug.Click += delegate { new BugReporterWindow(_appVersion, _baseDir, "Desktop", _cfg, _dev, _scCaps, _fsm, _adb, _sc).ShowDialog(); };
            right.Children.Add(bBug);

            Button bHome = UiFactory.CreateIconButton("Refresh", 12, _t.OnSurface, "Transparent", 28, fa ? "بازگشت به لانچر" : "Back to Launcher");
            bHome.Click += delegate { NextAction = "Reconnect"; CloseAll(); };
            right.Children.Add(bHome);

            Button bClose = UiFactory.CreateIconButton("Close", 11, _t.OnErrCont, _t.ErrCont, 28, fa ? "خروج" : "Exit");
            bClose.Margin = new Thickness(3, 0, 0, 0);
            bClose.Click += delegate { NextAction = "Exit"; CloseAll(); };
            right.Children.Add(bClose);

            Grid.SetColumn(right, 4);
            barGrid.Children.Add(right);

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
                    if (files != null && files.Length > 0)
                    {
                        ShowDynamicToast((_cfg.Lang == "FA" ? "⬆ در حال ارسال " : "⬆ Transferring ") + files.Length + " item(s)...", 3.0);
                        new TransferProgressWindow(_cfg, _target, _fileSvc, files, "/sdcard/Download").Show();
                    }
                }
            };
            Content = UiFactory.CreateGlassShell(_t, new Thickness(10, 5, 10, 5), barGrid, 22.0, false);
            GlassWindowHelper.AttachGlass(this, cfg, 22.0);

            _dockTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(35) };
            _dockTimer.Tick += OnDockTick;

            _pollTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3.5) };
            _pollTimer.Tick += delegate { PollLiveServices(); };

            Loaded += delegate
            {
                InvalidateMeasure();
                UpdateLayout();
                GlassWindowHelper.RefreshClip(this, 22.0);
                _barRevealUntil = DateTime.UtcNow.AddSeconds(3.0);
                // Clicking any notification in Windows Notification Center opens that app in a new independent DeX window!
                WindowsNotificationBridge.SetClickHandler(OnWindowsNotificationClicked);
                _dockTimer.Start();
                _pollTimer.Start();

                // Deferred VD ID detection + safe physical display blanking (AFTER Virtual Display is fully interactive!)
                ThreadPool.QueueUserWorkItem(delegate
                {
                    Thread.Sleep(1150);
                    _vdId = _handoff.DetectVirtualDisplayId(_target);
                    QuickControlState qs = _qsSvc.ReadState(_target);
                    _lastQs = qs;
                    if (qs.IsLocked)
                    {
                        // Wake keyguard lightly so tapping apps in DeX works immediately
                        _adb.Shell(_target, "input keyevent 224", 1500);
                        Dispatcher.BeginInvoke(new Action(delegate { ShowDynamicToast(_cfg.Lang == "FA" ? "گوشی قفل است — قفل را باز کن تا اپ‌ها در DeX باز شوند" : "Phone is locked — unlock once for full DeX app launches", 4.5); }));
                    }
                    else if (_cfg.ScreenOff)
                    {
                        _power.SetPanelPower(_target, false, _dev);
                    }
                    PollLiveServices();
                });
            };

            Closed += delegate
            {
                _isClosed = true;
                WindowsNotificationBridge.SetClickHandler(null);
                _dockTimer.Stop();
                _pollTimer.Stop();
                CloseActivePopup();
                CloseDexLyricsCapsule();
                _handoff.CloseAllChildWindows();
            };
        }

        private void RefreshIdleOrMediaPill()
        {
            _btnPillOtp.Visibility = Visibility.Collapsed;
            if (_lastMedia != null && _lastMedia.Active && _lastMedia.IsPlaying && !string.IsNullOrWhiteSpace(_lastMedia.Title))
            {
                string artist = string.IsNullOrWhiteSpace(_lastMedia.Artist) ? "" : (" — " + _lastMedia.Artist);
                _txtPillTitle.Text = _lastMedia.Title + artist;
                _btnMiniPlay.Content = VectorIcons.Create("Pause", 10, _t.OnPrimary);
                _mediaCovBox.Visibility = Visibility.Visible;
                _mediaMiniPanel.Visibility = Visibility.Visible;
                if (_dexLyricsOpen && _dexLyricWin != null && Visibility == Visibility.Visible) _dexLyricWin.Visibility = Visibility.Visible;
            }
            else
            {
                _mediaCovBox.Visibility = Visibility.Collapsed;
                _mediaMiniPanel.Visibility = Visibility.Collapsed;
                if (_dexLyricWin != null && _dexLyricWin.IsVisible) _dexLyricWin.Visibility = Visibility.Hidden;
                _txtPillTitle.Text = GetDefaultPillText();
            }
            GlassWindowHelper.RefreshClip(this, 22.0);
        }

        private string GetDefaultPillText()
        {
            string model = (_dev != null && _dev.Detected) ? _dev.Model : "SyncFrame";
            string dpi = _cfg.DeskProfile == "2560x1440/160" ? "2K" : (_cfg.DeskProfile == "1920x1080/120" ? "1080p•120" : "1080p•160");
            int extra = _handoff.ChildWindowCount;
            string extraTxt = extra > 0 ? (" • +" + extra + " win") : "";
            return model + "  •  " + dpi + extraTxt;
        }

        private void ShowDynamicToast(string msg, double seconds, string otp = "")
        {
            _txtPillTitle.Text = msg;
            _activeOtp = otp ?? "";
            _mediaMiniPanel.Visibility = Visibility.Collapsed;
            _mediaCovBox.Visibility = Visibility.Collapsed;
            if (!string.IsNullOrEmpty(_activeOtp))
            {
                _btnPillOtp.Content = (_cfg.Lang == "FA" ? "کپی " : "Copy ") + _activeOtp;
                _btnPillOtp.Visibility = Visibility.Visible;
            }
            else
            {
                _btnPillOtp.Visibility = Visibility.Collapsed;
            }
            _morphUntil = DateTime.Now.AddSeconds(seconds);
            GlassWindowHelper.RefreshClip(this, 22.0);
        }

        private void PollLiveServices()
        {
            if (_pollInFlight || _isClosed || _switchingProfile) return;
            _pollInFlight = true;
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                if (_vdId <= 0) _vdId = _handoff.DetectVirtualDisplayId(_target);
                BatteryThermalSnapshot bat = _batSvc.Poll(_target);
                List<PhoneNotificationItem> notifs = _notifSvc.PollActive(_target);
                WindowsNotificationBridge.PublishBatch(notifs);
                SyncFrame.Audio.PhoneNowPlaying media = _audSvc.ReadPhoneNowPlaying(_target);
                QuickControlState qs = _qsSvc.ReadState(_target);

                Dispatcher.BeginInvoke(new Action(delegate
                {
                    _lastBat = bat;
                    _lastNotifs = notifs;
                    _lastMedia = media ?? new SyncFrame.Audio.PhoneNowPlaying();
                    _lastQs = qs;
                    if (_lastMedia.Active && _lastMedia.IsPlaying && !string.IsNullOrWhiteSpace(_lastMedia.Title))
                    {
                        _mediaPosSec = _lastMedia.PositionMs / 1000.0;
                        _lastMediaStep = DateTime.UtcNow;
                        if (!string.Equals(_lastMediaTitle, _lastMedia.Title, StringComparison.OrdinalIgnoreCase))
                        {
                            _lastMediaTitle = _lastMedia.Title;
                            _mediaLyrics = new List<SyncFrame.Audio.LrcLine>();
                            _mediaCovBox.Background = ThemeTokens.BrushOf(_t.PrimaryCont);
                            FetchDexMediaArtAndLyrics(_lastMedia);
                        }
                    }
                    else
                    {
                        if (_dexLyricWin != null && _dexLyricWin.IsVisible) _dexLyricWin.Visibility = Visibility.Hidden;
                    }

                    _txtBatChip.Text = bat.ShortChipText;
                    _txtBatChip.Foreground = ThemeTokens.BrushOf(bat.ShouldThrottle ? _t.OnErrCont : (bat.IsWarm ? _t.WarnAmber : _t.OkGreen));
                    _txtBellBadge.Text = notifs.Count > 0 ? notifs.Count.ToString() : "";

                    if (_cfg.ThermalGuard && bat.ShouldThrottle && !_ecoThermalActive)
                    {
                        _ecoThermalActive = true;
                        ShowDynamicToast(_cfg.Lang == "FA" ? ("⚠ دمای گوشی بالاست (" + bat.TemperatureC.ToString("F0") + "°C) — حالت اکو در Quick Settings فعال است") : ("⚠ Phone hot (" + bat.TemperatureC.ToString("F0") + "°C) — switch to Eco in Quick Settings"), 5.0);
                    }

                    // Dynamic Pill Morph on brand-new Notification or OTP code!
                    if (notifs.Count > 0 && notifs[0].Signature != _lastTopNotifSig)
                    {
                        bool firstLoad = string.IsNullOrEmpty(_lastTopNotifSig);
                        _lastTopNotifSig = notifs[0].Signature;
                        if (!firstLoad || !string.IsNullOrEmpty(notifs[0].OtpCode))
                        {
                            PhoneNotificationItem top = notifs[0];
                            string preview = top.AppName + ": " + (!string.IsNullOrEmpty(top.Title) ? top.Title : top.Text);
                            ShowDynamicToast(preview, !string.IsNullOrEmpty(top.OtpCode) ? 14.0 : 5.0, top.OtpCode);
                        }
                    }
                    else if (DateTime.Now > _morphUntil)
                    {
                        RefreshIdleOrMediaPill();
                    }
                }));
                }
                finally { _pollInFlight = false; }
            });
        }

        private void OnDockTick(object sender, EventArgs e)
        {
            _watchTicks++;
            if ((_watchTicks % 10) == 0)
            {
                if (DateTime.Now > _morphUntil && (_btnPillOtp.Visibility == Visibility.Visible || (_lastMedia.Active && _lastMedia.IsPlaying && _mediaMiniPanel.Visibility != Visibility.Visible)))
                {
                    RefreshIdleOrMediaPill();
                }
                WatchdogOutcome wd = _sc.PollWatchdog(_target);
                if (wd == WatchdogOutcome.UserClosed || wd == WatchdogOutcome.Failed)
                {
                    NextAction = "Reconnect";
                    CloseAll();
                    return;
                }
                if (wd == WatchdogOutcome.Recovered) { _scHwnd = IntPtr.Zero; _vdId = -1; }
            }

            if (_scHwnd == IntPtr.Zero || !Win32Native.IsWindow(_scHwnd))
            {
                _scHwnd = _sc.MainWindowHandle;
                if (_scHwnd == IntPtr.Zero) return;
                _iconAppliedForHwnd = 0;
                Win32Native.ApplyWindowIcon(_scHwnd, UiFactory.AppIconPath);
                if (_pinned) Win32Native.SetTopmost(_scHwnd, true);
            }
            if (_iconAppliedForHwnd < 4 && (_watchTicks % 15) == 0)
            {
                Win32Native.ApplyWindowIcon(_scHwnd, UiFactory.AppIconPath);
                _iconAppliedForHwnd++;
            }

            if (Win32Native.IsIconic(_scHwnd) || !Win32Native.IsWindowVisible(_scHwnd))
            {
                if (Visibility == Visibility.Visible) Visibility = Visibility.Hidden;
                if (_dexLyricWin != null && _dexLyricWin.IsVisible) _dexLyricWin.Visibility = Visibility.Hidden;
                return;
            }

            Win32Native.RECT r;
            if (!Win32Native.GetWindowRect(_scHwnd, out r)) return;

            PresentationSource src = PresentationSource.FromVisual(this);
            double dx = (src != null && src.CompositionTarget != null) ? src.CompositionTarget.TransformFromDevice.M11 : 1.0;
            double dy = (src != null && src.CompositionTarget != null) ? src.CompositionTarget.TransformFromDevice.M22 : 1.0;

            double sl = r.Left * dx, st = r.Top * dy, sr = r.Right * dx, sb = r.Bottom * dy;
            double sw = Math.Max(300, sr - sl);
            Rect wa = SystemParameters.WorkArea;

            double barW = ActualWidth > 100 ? ActualWidth : 640.0;
            double barH = ActualHeight > 20 ? ActualHeight : 46.0;
            double targetX = sl + ((sw - barW) / 2.0);
            double targetY = (_cfg.DeskBarPos == "Bottom") ? (sb + 6) : (st - barH - 6);
            if (_cfg.DeskBarPos == "Top" && targetY < wa.Top + 2) targetY = st + 8;
            if (_cfg.DeskBarPos == "Bottom" && targetY + barH > wa.Bottom - 2) targetY = sb - barH - 8;

            targetX = Math.Max(wa.Left + 6, Math.Min(wa.Right - barW - 6, targetX));
            targetY = Math.Max(wa.Top + 4, Math.Min(wa.Bottom - barH - 4, targetY));

            if (Math.Abs(Left - targetX) > 1.5) Left = targetX;
            if (Math.Abs(Top - targetY) > 1.5) Top = targetY;

            // Smart Hover-Reveal Auto-Hide for Dynamic Bar ONLY (Lyrics Capsule stays ALWAYS visible!)
            bool shouldShowBar = true;
            if (_cfg.DeskBarAutoHide)
            {
                bool forceVisible = (_activePopup != null) || (DateTime.Now < _morphUntil);
                Win32Native.POINT cpt;
                bool mouseHot = false;
                if (Win32Native.GetCursorPos(out cpt))
                {
                    double mx = cpt.X * dx;
                    double my = cpt.Y * dy;
                    bool inEdgeStrip = (_cfg.DeskBarPos == "Bottom")
                        ? (mx >= sl - 14 && mx <= sr + 14 && my >= sb - 24 && my <= Math.Min(wa.Bottom, sb + 20))
                        : (mx >= sl - 14 && mx <= sr + 14 && my >= Math.Max(wa.Top, st - 20) && my <= st + 24);
                    bool overVisibleBar = (!_barHiddenByAutoHide) && (mx >= targetX - 20 && mx <= targetX + barW + 20 && my >= targetY - 16 && my <= targetY + barH + 22);
                    mouseHot = inEdgeStrip || overVisibleBar;
                }
                if (forceVisible || mouseHot)
                {
                    _barRevealUntil = DateTime.UtcNow.AddMilliseconds(950);
                    shouldShowBar = true;
                }
                else
                {
                    shouldShowBar = (DateTime.UtcNow < _barRevealUntil);
                }
            }

            _barHiddenByAutoHide = !shouldShowBar;
            if (shouldShowBar && Visibility != Visibility.Visible) Visibility = Visibility.Visible;
            else if (!shouldShowBar && Visibility == Visibility.Visible) Visibility = Visibility.Hidden;

            // Independent Always-Visible DeX Lyrics Capsule (NEVER auto-hides with the Dynamic Bar!)
            if (_dexLyricsOpen && _dexLyricWin != null && _lastMedia != null && _lastMedia.Active && _lastMedia.IsPlaying)
            {
                if ((_watchTicks % 6) == 0)
                {
                    DateTime nowU = DateTime.UtcNow;
                    double dt = (nowU - _lastMediaStep).TotalSeconds;
                    if (dt > 0 && dt < 2.0) _mediaPosSec += dt;
                    _lastMediaStep = nowU;
                    UpdateDexLyricText();
                }
                double lyrH = _dexLyricWin.ActualHeight > 16 ? _dexLyricWin.ActualHeight : 44.0;
                double lx = sl + ((sw - _dexLyricWin.Width) / 2.0);
                double ly;
                if (shouldShowBar)
                {
                    ly = (_cfg.DeskBarPos == "Bottom") ? (targetY - lyrH - 5) : (targetY + barH + 5);
                }
                else
                {
                    ly = (_cfg.DeskBarPos == "Bottom") ? (sb - lyrH - 10) : (st + 10);
                }
                lx = Math.Max(wa.Left + 6, Math.Min(wa.Right - _dexLyricWin.Width - 6, lx));
                ly = Math.Max(wa.Top + 4, Math.Min(wa.Bottom - lyrH - 6, ly));
                if (Math.Abs(_dexLyricWin.Left - lx) > 1.5) _dexLyricWin.Left = lx;
                if (Math.Abs(_dexLyricWin.Top - ly) > 1.5) _dexLyricWin.Top = ly;
                if (_dexLyricWin.Visibility != Visibility.Visible) _dexLyricWin.Visibility = Visibility.Visible;
            }
        }

        private void FetchDexMediaArtAndLyrics(SyncFrame.Audio.PhoneNowPlaying np)
        {
            int seq = Interlocked.Increment(ref _mediaMetaSeq);
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    List<SyncFrame.Audio.AudioTrack> cachedIdx = _audSvc.LoadLibraryIndex(_cfg.AudioMusicRoot);
                    SyncFrame.Audio.AudioLibraryService.StreamResolvedMedia r = _audSvc.ResolveStreamCoverAndLyrics(_target, np, cachedIdx);
                    if (seq != _mediaMetaSeq || _isClosed) return;
                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        if (seq != _mediaMetaSeq || _isClosed) return;
                        _mediaLyrics = r.Lyrics ?? new List<SyncFrame.Audio.LrcLine>();
                        if (r.CoverBytes != null && r.CoverBytes.Length > 256)
                        {
                            try
                            {
                                using (MemoryStream ms = new MemoryStream(r.CoverBytes))
                                {
                                    BitmapImage bi = new BitmapImage();
                                    bi.BeginInit(); bi.CacheOption = BitmapCacheOption.OnLoad; bi.DecodePixelWidth = 64; bi.StreamSource = ms; bi.EndInit(); bi.Freeze();
                                    _mediaCovBox.Background = new ImageBrush { ImageSource = bi, Stretch = Stretch.UniformToFill, AlignmentX = AlignmentX.Center, AlignmentY = AlignmentY.Center };
                                }
                            }
                            catch { }
                        }
                        UpdateDexLyricText();
                    }));
                }
                catch { }
            });
        }

        private void ToggleDexLyricsCapsule()
        {
            _dexLyricsOpen = !_dexLyricsOpen;
            _btnMiniLyr.Background = ThemeTokens.BrushOf(_dexLyricsOpen ? _t.PrimaryCont : "Transparent");
            _btnMiniLyr.Foreground = ThemeTokens.BrushOf(_dexLyricsOpen ? _t.OnPrimaryCont : _t.OnSurfaceVar);
            if (!_dexLyricsOpen)
            {
                CloseDexLyricsCapsule();
                return;
            }
            if (_dexLyricWin == null)
            {
                _dexLyricWin = new Window();
                _dexLyricWin.Title = "SyncFrame DeX Lyrics";
                _dexLyricWin.Width = 420;
                _dexLyricWin.SizeToContent = SizeToContent.Height;
                _dexLyricWin.WindowStyle = WindowStyle.None;
                _dexLyricWin.AllowsTransparency = true;
                _dexLyricWin.Background = Brushes.Transparent;
                _dexLyricWin.Topmost = true;
                _dexLyricWin.ShowInTaskbar = false;
                _dexLyricWin.FontFamily = new FontFamily("Segoe UI, Tahoma");

                StackPanel sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                _dexLyrTop = new TextBlock { Text = "♪ ...", Foreground = ThemeTokens.BrushOf(_t.Primary), FontSize = 10.6, FontWeight = FontWeights.Bold, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap };
                _dexLyrBot = new TextBlock { Text = "", Foreground = ThemeTokens.BrushOf(_t.OnSurfaceVar), FontSize = 9.2, Opacity = 0.86, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 1, 0, 0), Visibility = Visibility.Collapsed };
                sp.Children.Add(_dexLyrTop);
                sp.Children.Add(_dexLyrBot);
                _dexLyricWin.Content = UiFactory.CreateGlassShell(_t, new Thickness(14, 6, 14, 6), sp, 16.0, false);
                GlassWindowHelper.AttachGlass(_dexLyricWin, _cfg, 16.0);
                _dexLyricWin.Show();
            }
            UpdateDexLyricText();
        }

        private void UpdateDexLyricText()
        {
            if (_dexLyrTop == null) return;
            if (_mediaLyrics == null || _mediaLyrics.Count == 0)
            {
                _dexLyrTop.Text = (_cfg.Lang == "FA") ? "♪ لایریکس برای این آهنگ پیدا نشد" : "♪ No synced lyrics for this track";
                _dexLyrBot.Visibility = Visibility.Collapsed;
                return;
            }
            int idx = SyncFrame.Audio.LrcParser.FindActiveIndex(_mediaLyrics, _mediaPosSec);
            if (idx < 0) idx = 0;
            SyncFrame.Audio.LrcLine ln = _mediaLyrics[idx];
            _dexLyrTop.Text = ln.PrimaryText;
            if (!string.IsNullOrEmpty(ln.SecondaryText))
            {
                _dexLyrBot.Text = ln.SecondaryText;
                _dexLyrBot.Visibility = Visibility.Visible;
            }
            else
            {
                _dexLyrBot.Visibility = Visibility.Collapsed;
            }
            if (_dexLyricWin != null) GlassWindowHelper.RefreshClip(_dexLyricWin, 16.0);
        }

        private void OnWindowsNotificationClicked(string pkg, string appName)
        {
            if (_isClosed || string.IsNullOrWhiteSpace(pkg)) return;
            ThreadPool.QueueUserWorkItem(delegate
            {
                string lbl = string.IsNullOrWhiteSpace(appName) ? pkg : appName;
                bool ok = _handoff.SpawnIndependentAppWindow(_target, pkg, lbl, _cfg, _dev, _scCaps);
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (_isClosed) return;
                    ShowDynamicToast(ok ? ("❐ " + lbl) : ("Could not open " + lbl), 3.0);
                }));
            });
        }

        private void CloseDexLyricsCapsule()
        {
            if (_dexLyricWin != null)
            {
                Window w = _dexLyricWin;
                _dexLyricWin = null;
                _dexLyrTop = null;
                _dexLyrBot = null;
                try { w.Close(); } catch { }
            }
        }

        private void OpenAppDrawer()
        {
            CloseActivePopup();
            AppDrawerWindow drawer = new AppDrawerWindow(_cfg, _cfgPath, _target, _appReg, delegate(PhoneAppEntry app, bool independentWin)
            {
                if (independentWin)
                {
                    ThreadPool.QueueUserWorkItem(delegate
                    {
                        bool ok = _handoff.SpawnIndependentAppWindow(_target, app.PackageName, app.Name, _cfg, _dev, _scCaps);
                        Dispatcher.BeginInvoke(new Action(delegate
                        {
                            ShowDynamicToast(ok ? ("❐ Opened " + app.Name + " in independent window") : "Could not open independent window (limit 4)", 3.5);
                        }));
                    });
                }
                else
                {
                    ThreadPool.QueueUserWorkItem(delegate
                    {
                        if (_vdId <= 0) _vdId = _handoff.DetectVirtualDisplayId(_target);
                        _appReg.LaunchAppOnDisplay(_target, app.PackageName, _vdId);
                        Dispatcher.BeginInvoke(new Action(delegate { ShowDynamicToast("▶ Launched " + app.Name + " in DeX", 2.5); }));
                    });
                }
            });
            drawer.Show();
            drawer.Activate();
        }

        private void OpenHandoffMenu(FrameworkElement anchor)
        {
            bool fa = (_cfg.Lang == "FA");
            List<UiFactory.DropdownChoice> choices = new List<UiFactory.DropdownChoice>
            {
                new UiFactory.DropdownChoice { Value = "ToPhone", Label = fa ? "📱 ارسال اپ فعال DeX به گوشی" : "📱 Send Active DeX App -> Phone" },
                new UiFactory.DropdownChoice { Value = "ToPc",    Label = fa ? "💻 آوردن اپ فعال گوشی به DeX" : "💻 Pull Active Phone App -> DeX" }
            };
            UiFactory.ShowDropdownMenu(this, anchor, _cfg, choices, delegate(string dir)
            {
                ThreadPool.QueueUserWorkItem(delegate
                {
                    if (_vdId <= 0) _vdId = _handoff.DetectVirtualDisplayId(_target);
                    if (_vdId <= 0)
                    {
                        Dispatcher.BeginInvoke(new Action(delegate { ShowDynamicToast("Virtual Display ID not found yet", 3.0); }));
                        return;
                    }
                    int fromDisp = (dir == "ToPhone") ? _vdId : 0;
                    int toDisp = (dir == "ToPhone") ? 0 : _vdId;
                    RunningTaskInfo task = _handoff.FindTopTaskOnDisplay(_target, fromDisp);
                    if (task == null)
                    {
                        Dispatcher.BeginInvoke(new Action(delegate { ShowDynamicToast(fa ? "اپ فعالی برای انتقال پیدا نشد" : "No active app task found to hand off", 3.0); }));
                        return;
                    }
                    bool ok = _handoff.MoveTaskToDisplay(_target, task.TaskId, toDisp);
                    if (ok && dir == "ToPhone") _power.SetPanelPower(_target, true, _dev);
                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        ShowDynamicToast(ok ? ("⇄ Handed off " + task.PackageName) : "Handoff refused by ROM", 3.5);
                    }));
                });
            });
        }

        private bool ShouldToggleClosePopup(string tag)
        {
            if (_activePopup != null && string.Equals(_activePopupTag, tag, StringComparison.Ordinal))
            {
                CloseActivePopup();
                return true;
            }
            if (string.Equals(_lastClosedPopupTag, tag, StringComparison.Ordinal) &&
                (DateTime.UtcNow - _lastClosedPopupAt).TotalMilliseconds < 380.0)
            {
                _lastClosedPopupTag = "";
                return true;
            }
            return false;
        }

        private void OpenNotificationPopup(FrameworkElement anchor)
        {
            if (ShouldToggleClosePopup("Notif")) return;
            CloseActivePopup();
            _activePopupTag = "Notif";
            bool fa = (_cfg.Lang == "FA");
            Window pop = CreatePopupShell(360, 400);
            StackPanel root = new StackPanel { FlowDirection = AppStrings.Dir(_cfg.Lang) };

            Grid hdr = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            hdr.Children.Add(new TextBlock { Text = fa ? "اعلان‌های گوشی و کدهای OTP" : "Desktop Notifications & Smart OTP", Foreground = ThemeTokens.BrushOf(_t.OnSurface), FontSize = 12.6, FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center });
            Button bCl = UiFactory.CreateIconButton("Close", 10, _t.OnErrCont, _t.ErrCont, 24);
            bCl.HorizontalAlignment = HorizontalAlignment.Right;
            bCl.Click += delegate { pop.Close(); };
            hdr.Children.Add(bCl);
            root.Children.Add(hdr);

            StackPanel itemsSp = new StackPanel();
            if (_lastNotifs.Count == 0)
            {
                itemsSp.Children.Add(new TextBlock { Text = fa ? "اعلان فعالی نیست." : "No active phone notifications.", Foreground = ThemeTokens.BrushOf(_t.OnSurfaceVar), FontSize = 10.2, Margin = new Thickness(6) });
            }
            else
            {
                for (int i = 0; i < _lastNotifs.Count; i++)
                {
                    PhoneNotificationItem n = _lastNotifs[i];
                    StackPanel sp = new StackPanel();
                    DockPanel dp = new DockPanel();
                    StackPanel actRow = new StackPanel { Orientation = Orientation.Horizontal };
                    DockPanel.SetDock(actRow, Dock.Right);

                    if (!string.IsNullOrEmpty(n.OtpCode))
                    {
                        string otp = n.OtpCode;
                        Button bOtp = UiFactory.CreatePillButton((fa ? "کپی " : "Copy ") + otp, _t.OkGreen, "#FF0B0E16", 21, 7, 8.6);
                        bOtp.Padding = new Thickness(7, 0, 7, 0);
                        bOtp.Margin = new Thickness(0, 0, 4, 0);
                        bOtp.Click += delegate { try { Clipboard.SetText(otp); ShowDynamicToast("✓ Copied OTP: " + otp, 2.5); pop.Close(); } catch { } };
                        actRow.Children.Add(bOtp);
                    }
                    string pkg = n.PackageName;
                    string appName = n.AppName;
                    Button bOpen = UiFactory.CreatePillButton("▶", _t.PrimaryCont, _t.OnPrimaryCont, 21, 7, 8.8);
                    bOpen.Width = 24;
                    bOpen.Padding = new Thickness(0);
                    bOpen.ToolTip = fa ? "باز کردن این اپ در DeX" : "Open app in DeX";
                    bOpen.Click += delegate
                    {
                        pop.Close();
                        ThreadPool.QueueUserWorkItem(delegate { _appReg.LaunchAppOnDisplay(_target, pkg, _vdId); });
                        ShowDynamicToast("▶ Opening " + appName + " in DeX", 2.5);
                    };
                    actRow.Children.Add(bOpen);
                    dp.Children.Add(actRow);
                    dp.Children.Add(new TextBlock { Text = n.AppName + (string.IsNullOrEmpty(n.Title) ? "" : (" • " + n.Title)), Foreground = ThemeTokens.BrushOf(_t.OnSurface), FontSize = 10.4, FontWeight = FontWeights.Bold, TextTrimming = TextTrimming.CharacterEllipsis });
                    sp.Children.Add(dp);
                    if (!string.IsNullOrEmpty(n.Text)) sp.Children.Add(new TextBlock { Text = n.Text, Foreground = ThemeTokens.BrushOf(_t.OnSurfaceVar), FontSize = 9.2, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) });

                    itemsSp.Children.Add(new Border { Background = ThemeTokens.BrushOf(_t.SurfaceCont), CornerRadius = new CornerRadius(11), Padding = new Thickness(9, 6, 9, 6), Margin = new Thickness(0, 2, 0, 3), Child = sp });
                }
            }
            root.Children.Add(new ScrollViewer { MaxHeight = 320, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = itemsSp });

            pop.Content = UiFactory.CreateGlassShell(_t, new Thickness(13, 11, 13, 11), root, 18.0, false);
            GlassWindowHelper.AttachGlass(pop, _cfg, 18.0);
            PositionPopupNear(pop, anchor);
            _activePopup = pop;
            pop.Show();
            pop.Activate();
        }

        private void OpenQuickSettingsPopup(FrameworkElement anchor)
        {
            if (ShouldToggleClosePopup("QS")) return;
            CloseActivePopup();
            _activePopupTag = "QS";
            bool fa = (_cfg.Lang == "FA");
            double maxPopH = Math.Max(460, Math.Min(680, SystemParameters.WorkArea.Height - 52));
            Window pop = CreatePopupShell(362, maxPopH);
            StackPanel outer = new StackPanel { FlowDirection = AppStrings.Dir(_cfg.Lang) };
            StackPanel root = new StackPanel { FlowDirection = AppStrings.Dir(_cfg.Lang) };

            Grid hdr = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            hdr.Children.Add(new TextBlock { Text = fa ? "تنظیمات سریع دسکتاپ (DeX 2.0)" : "Desktop Quick Settings", Foreground = ThemeTokens.BrushOf(_t.OnSurface), FontSize = 12.6, FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center });
            Button bCl = UiFactory.CreateIconButton("Close", 10, _t.OnErrCont, _t.ErrCont, 24);
            bCl.HorizontalAlignment = HorizontalAlignment.Right;
            bCl.Click += delegate { pop.Close(); };
            hdr.Children.Add(bCl);
            outer.Children.Add(hdr);

            // Battery & Thermal banner
            string thStr = _lastBat.ShortChipText + "  •  " + _lastBat.ChargeSource + "  •  " + _lastBat.Thermal;
            root.Children.Add(new Border
            {
                Background = ThemeTokens.BrushOf(_t.SurfaceLow),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(10, 6, 10, 6),
                Margin = new Thickness(0, 0, 0, 9),
                Child = new TextBlock { Text = thStr, Foreground = ThemeTokens.BrushOf(_lastBat.ShouldThrottle ? _t.OnErrCont : _t.OkGreen), FontSize = 10.0, FontWeight = FontWeights.Bold, HorizontalAlignment = HorizontalAlignment.Center }
            });

            // 3 Quick Toggles (Wi-Fi, Bluetooth, DND)
            Grid tGrid = new Grid { Margin = new Thickness(0, 0, 0, 9) };
            tGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            tGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(5) });
            tGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            tGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(5) });
            tGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            Button bWifi = UiFactory.CreatePillButton("Wi-Fi", _lastQs.WifiOn ? _t.PrimaryCont : _t.SurfaceHigh, _lastQs.WifiOn ? _t.OnPrimaryCont : _t.OnSurface, 30, 10, 9.6);
            bWifi.Click += delegate { _lastQs.WifiOn = !_lastQs.WifiOn; _qsSvc.SetWifi(_target, _lastQs.WifiOn); bWifi.Background = ThemeTokens.BrushOf(_lastQs.WifiOn ? _t.PrimaryCont : _t.SurfaceHigh); };
            Button bBt = UiFactory.CreatePillButton("Bluetooth", _lastQs.BluetoothOn ? _t.PrimaryCont : _t.SurfaceHigh, _lastQs.BluetoothOn ? _t.OnPrimaryCont : _t.OnSurface, 30, 10, 9.6);
            bBt.Click += delegate { _lastQs.BluetoothOn = !_lastQs.BluetoothOn; _qsSvc.SetBluetooth(_target, _lastQs.BluetoothOn); bBt.Background = ThemeTokens.BrushOf(_lastQs.BluetoothOn ? _t.PrimaryCont : _t.SurfaceHigh); };
            Button bDnd = UiFactory.CreatePillButton("DND", _lastQs.DndOn ? _t.PrimaryCont : _t.SurfaceHigh, _lastQs.DndOn ? _t.OnPrimaryCont : _t.OnSurface, 30, 10, 9.6);
            bDnd.Click += delegate { _lastQs.DndOn = !_lastQs.DndOn; _qsSvc.SetDnd(_target, _lastQs.DndOn); bDnd.Background = ThemeTokens.BrushOf(_lastQs.DndOn ? _t.PrimaryCont : _t.SurfaceHigh); };
            Grid.SetColumn(bWifi, 0); Grid.SetColumn(bBt, 2); Grid.SetColumn(bDnd, 4);
            tGrid.Children.Add(bWifi); tGrid.Children.Add(bBt); tGrid.Children.Add(bDnd);
            root.Children.Add(tGrid);

            // Volume & Brightness Sliders
            root.Children.Add(new TextBlock { Text = fa ? "صدای مدیا گوشی:" : "Phone Media Volume:", Foreground = ThemeTokens.BrushOf(_t.OnSurfaceVar), FontSize = 9.4, Margin = new Thickness(2, 0, 2, 2) });
            Slider sVol = new Slider { Minimum = 0, Maximum = Math.Max(1, _lastQs.VolumeMax), Value = _lastQs.VolumeCur, IsSnapToTickEnabled = true, TickFrequency = 1, Margin = new Thickness(0, 0, 0, 8) };
            sVol.PreviewMouseLeftButtonUp += delegate { _lastQs.VolumeCur = (int)sVol.Value; _qsSvc.SetVolume(_target, _lastQs.VolumeCur); };
            root.Children.Add(sVol);

            root.Children.Add(new TextBlock { Text = fa ? "روشنایی صفحه گوشی:" : "Phone Brightness:", Foreground = ThemeTokens.BrushOf(_t.OnSurfaceVar), FontSize = 9.4, Margin = new Thickness(2, 0, 2, 2) });
            Slider sBr = new Slider { Minimum = 5, Maximum = 255, Value = _lastQs.Brightness, Margin = new Thickness(0, 0, 0, 10) };
            sBr.PreviewMouseLeftButtonUp += delegate { _lastQs.Brightness = (int)sBr.Value; _qsSvc.SetBrightness(_target, _lastQs.Brightness); };
            root.Children.Add(sBr);

            // DeX Aspect Ratio, Resolution & Orientation Switcher (16:9, 2K, 21:9 Ultrawide, 4:3 Tablet)
            root.Children.Add(new TextBlock { Text = fa ? "نسبت تصویر و رزولوشن دسکتاپ:" : "DeX Aspect Ratio & Resolution:", Foreground = ThemeTokens.BrushOf(_t.OnSurfaceVar), FontSize = 9.4, Margin = new Thickness(2, 0, 2, 4) });
            Grid dpiGrid = new Grid { Margin = new Thickness(0, 0, 0, 9) };
            dpiGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            dpiGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(4) });
            dpiGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            dpiGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            dpiGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(4) });
            dpiGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            string[,] profs = new string[,]
            {
                { "1920x1080/160", "16:9 • 1080p" },
                { "2560x1440/160", "16:9 • 2K" },
                { "2560x1080/160", "21:9 • Ultrawide" },
                { "1600x1200/160", "4:3 • Tablet" }
            };
            for (int i = 0; i < 4; i++)
            {
                string pVal = profs[i, 0];
                bool sel = (_cfg.DeskProfile == pVal);
                Button db = UiFactory.CreatePillButton(profs[i, 1], sel ? _t.Primary : _t.SurfaceHigh, sel ? _t.OnPrimary : _t.OnSurface, 26, 9, 8.6);
                db.Padding = new Thickness(4, 0, 4, 0);
                db.Click += delegate { pop.Close(); SwitchDesktopProfile(pVal, _ecoThermalActive); };
                Grid.SetRow(db, (i / 2) * 2);
                Grid.SetColumn(db, (i % 2) * 2);
                dpiGrid.Children.Add(db);
            }
            root.Children.Add(dpiGrid);

            // OpenDeX-inspired Audio Output Route: PC | Phone | Both
            root.Children.Add(new TextBlock { Text = fa ? "مسیر پخش صدا (Audio Route):" : "Audio Output Route:", Foreground = ThemeTokens.BrushOf(_t.OnSurfaceVar), FontSize = 9.4, Margin = new Thickness(2, 0, 2, 4) });
            Grid arGrid = new Grid { Margin = new Thickness(0, 0, 0, 9) };
            string[] arKeys = new string[] { "PC", "Phone", "Both" };
            string[] arLbls = new string[] { fa ? "💻 سیستم" : "💻 PC", fa ? "📱 گوشی" : "📱 Phone", fa ? "🔊 هر دو" : "🔊 Both" };
            for (int i = 0; i < 3; i++)
            {
                arGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                string ak = arKeys[i];
                bool sel = string.Equals(_cfg.AudioRoute, ak, StringComparison.OrdinalIgnoreCase);
                Button ab = UiFactory.CreatePillButton(arLbls[i], sel ? _t.Primary : _t.SurfaceHigh, sel ? _t.OnPrimary : _t.OnSurface, 26, 9, 8.7);
                ab.Margin = new Thickness(2, 0, 2, 0);
                ab.Padding = new Thickness(4, 0, 4, 0);
                ab.Click += delegate { _cfg.AudioRoute = ak; pop.Close(); SwitchDesktopProfile(_cfg.DeskProfile, _ecoThermalActive); };
                Grid.SetColumn(ab, i);
                arGrid.Children.Add(ab);
            }
            root.Children.Add(arGrid);

            // 3-Way Performance Profile Switcher: Eco (30fps) | Balanced (60fps) | Performance (High)
            root.Children.Add(new TextBlock { Text = fa ? "حالت عملکرد استریم:" : "Stream Performance Mode:", Foreground = ThemeTokens.BrushOf(_t.OnSurfaceVar), FontSize = 9.4, Margin = new Thickness(2, 0, 2, 4) });
            Grid perfGrid = new Grid { Margin = new Thickness(0, 0, 0, 9) };
            string[] perfKeys = new string[] { "Low", "Balanced", "High" };
            string[] perfLbls = new string[] { fa ? "❄ اکو" : "❄ Eco", fa ? "⚖ متعادل" : "⚖ Balanced", fa ? "⚡ قدرتمند" : "⚡ High" };
            string activePerf = _ecoThermalActive ? "Low" : (_cfg.Quality == "Auto" ? "Balanced" : _cfg.Quality);
            for (int i = 0; i < 3; i++)
            {
                perfGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                string pk = perfKeys[i];
                bool sel = string.Equals(activePerf, pk, StringComparison.OrdinalIgnoreCase);
                Button pb = UiFactory.CreatePillButton(perfLbls[i], sel ? _t.Primary : _t.SurfaceHigh, sel ? _t.OnPrimary : _t.OnSurface, 27, 9, 8.9);
                pb.Margin = new Thickness(2, 0, 2, 0);
                pb.Padding = new Thickness(4, 0, 4, 0);
                pb.Click += delegate
                {
                    pop.Close();
                    _ecoThermalActive = (pk == "Low");
                    _cfg.Quality = pk;
                    SwitchDesktopProfile(_cfg.DeskProfile, pk == "Low");
                };
                Grid.SetColumn(pb, i);
                perfGrid.Children.Add(pb);
            }
            root.Children.Add(perfGrid);

            // Phone Screen Off/On + Bar Position
            Grid actGrid = new Grid();
            actGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            actGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(5) });
            actGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            actGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(5) });
            actGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            Button bScrOff = UiFactory.CreatePillButton(fa ? "🌙 خاموش" : "🌙 Off", _t.SurfaceHigh, _t.OnSurface, 28, 10, 9.0);
            bScrOff.Click += delegate { ThreadPool.QueueUserWorkItem(delegate { _power.SetPanelPower(_target, false, _dev); }); pop.Close(); };
            Grid.SetColumn(bScrOff, 0); actGrid.Children.Add(bScrOff);

            Button bScrOn = UiFactory.CreatePillButton(fa ? "☀ روشن" : "☀ Wake", _t.SurfaceHigh, _t.OnSurface, 28, 10, 9.0);
            bScrOn.Click += delegate { ThreadPool.QueueUserWorkItem(delegate { _power.SetPanelPower(_target, true, _dev); }); pop.Close(); };
            Grid.SetColumn(bScrOn, 2); actGrid.Children.Add(bScrOn);

            Button bPos = UiFactory.CreatePillButton(fa ? (_cfg.DeskBarPos == "Top" ? "نوار: بالا ⇅" : "نوار: پایین ⇅") : ("Bar: " + _cfg.DeskBarPos), _t.SurfaceHigh, _t.OnSurface, 28, 10, 9.0);
            bPos.Click += delegate { _cfg.DeskBarPos = (_cfg.DeskBarPos == "Top") ? "Bottom" : "Top"; ConfigStore.SaveAtomic(_cfgPath, _cfg); pop.Close(); };
            Grid.SetColumn(bPos, 4); actGrid.Children.Add(bPos);
            root.Children.Add(actGrid);

            // Isolated VD Widget Guard + 1-Click Repair Phone Display Layout
            Grid safeGrid = new Grid { Margin = new Thickness(0, 6, 0, 0) };
            safeGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            safeGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(5) });
            safeGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            Button bIso = UiFactory.CreatePillButton(
                (_cfg.DeskFlexDisplay ? "✓ " : "") + (fa ? "↔ تغییر سایز آزاد" : "↔ Flex Aspect"),
                _cfg.DeskFlexDisplay ? _t.PrimaryCont : _t.SurfaceHigh,
                _cfg.DeskFlexDisplay ? _t.OnPrimaryCont : _t.OnSurface, 27, 9, 8.8);
            bIso.ToolTip = fa ? "تطبیق آزاد نسبت تصویر و تغییر ابعاد پنجره برنامه‌ها در DeX" : "Dynamic Flex Display aspect ratio & freeform app resizing";
            bIso.Click += delegate
            {
                _cfg.DeskFlexDisplay = !_cfg.DeskFlexDisplay;
                pop.Close();
                SwitchDesktopProfile(_cfg.DeskProfile, _ecoThermalActive);
            };
            Grid.SetColumn(bIso, 0); safeGrid.Children.Add(bIso);

            Button bAutoHide = UiFactory.CreatePillButton(
                (_cfg.DeskBarAutoHide ? "✓ " : "") + (fa ? "👁 مخفی شدن خودکار داینامیک بار" : "👁 Auto-Hide Dynamic Bar on Hover"),
                _cfg.DeskBarAutoHide ? _t.PrimaryCont : _t.SurfaceHigh,
                _cfg.DeskBarAutoHide ? _t.OnPrimaryCont : _t.OnSurface, 27, 9, 8.8);
            bAutoHide.Margin = new Thickness(0, 6, 0, 0);
            bAutoHide.Click += delegate
            {
                _cfg.DeskBarAutoHide = !_cfg.DeskBarAutoHide;
                ConfigStore.SaveAtomic(_cfgPath, _cfg);
                pop.Close();
            };
            root.Children.Add(bAutoHide);

            Button bFullDesk = UiFactory.CreatePillButton(fa ? "🖼 ورود به میزکار کامل DeX (والپیپر و ویجت)" : "🖼 Switch to Full DeX Desktop Workspace", _t.Primary, _t.OnPrimary, 28, 9, 9.0);
            bFullDesk.Margin = new Thickness(0, 6, 0, 0);
            bFullDesk.Click += delegate
            {
                _cfg.DeskModeStyle = "Workspace";
                ConfigStore.SaveAtomic(_cfgPath, _cfg);
                pop.Close();
                NextAction = "Desktop";
                Close();
            };
            root.Children.Add(bFullDesk);

            Button bRotDex = UiFactory.CreatePillButton(fa ? "↻ چرخش DeX" : "↻ Rotate DeX", _t.SurfaceHigh, _t.Primary, 27, 9, 8.8);
            bRotDex.Margin = new Thickness(0, 6, 0, 0);
            bRotDex.ToolTip = fa ? "تغییر افقی/عمودی رزولوشن دسکتاپ" : "Swap DeX Landscape / Portrait aspect ratio";
            bRotDex.Click += delegate
            {
                pop.Close();
                string p = _cfg.DeskProfile ?? "1920x1080/160";
                string nextP = p.StartsWith("1920x1080") ? "1080x1920/160" : (p.StartsWith("1080x1920") ? "1920x1080/160" : "1920x1080/160");
                SwitchDesktopProfile(nextP, _ecoThermalActive);
            };
            root.Children.Add(bRotDex);

            Button bFix = UiFactory.CreatePillButton(fa ? "🔧 اصلاح چیدمان گوشی" : "🔧 Fix Phone Layout", _t.SurfaceHigh, _t.OkGreen, 27, 9, 8.8);
            bFix.ToolTip = fa ? "بازگردانی فوری نسبت تصویر و ویجت‌های گوشی به حالت استاندارد" : "Instantly reset phone Display #0 size & density to native defaults";
            bFix.Click += delegate
            {
                pop.Close();
                ThreadPool.QueueUserWorkItem(delegate { _power.RepairPhoneDisplayLayout(_target); });
                ShowDynamicToast(fa ? "✓ چیدمان نمایشگر گوشی به حالت استاندارد بازگشت" : "✓ Phone Display #0 layout reset to native", 3.0);
            };
            Grid.SetColumn(bFix, 2); safeGrid.Children.Add(bFix);
            root.Children.Add(safeGrid);

            ScrollViewer qsScroll = new ScrollViewer
            {
                MaxHeight = maxPopH - 64,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Content = root
            };
            outer.Children.Add(qsScroll);
            pop.Content = UiFactory.CreateGlassShell(_t, new Thickness(13, 11, 13, 11), outer, 18.0, false);
            GlassWindowHelper.AttachGlass(pop, _cfg, 18.0);
            PositionPopupNear(pop, anchor);
            _activePopup = pop;
            pop.Show();
            pop.Activate();
        }

        private void SwitchDesktopProfile(string newProfile, bool ecoThermal)
        {
            if (_switchingProfile) return;
            _switchingProfile = true;
            _cfg.DeskProfile = newProfile;
            ConfigStore.SaveAtomic(_cfgPath, _cfg);
            _scHwnd = IntPtr.Zero;
            _vdId = -1;
            ShowDynamicToast(ecoThermal ? "❄ Switching to Thermal Eco DeX..." : ("Switching DeX to " + newProfile + "..."), 3.2);
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    _sc.TeardownVirtualDisplay(_target);
                    ScrcpyLaunchPlan plan = _sc.BuildDesktopPlan(_target, _cfg, _dev, _scCaps, ecoThermal);
                    _sc.Launch(plan, true);
                }
                finally { _switchingProfile = false; }
            });
        }

        private Window CreatePopupShell(double width, double maxHeight)
        {
            Window pop = new Window();
            pop.Width = width;
            pop.MaxHeight = maxHeight;
            pop.SizeToContent = SizeToContent.Height;
            pop.WindowStyle = WindowStyle.None;
            pop.AllowsTransparency = true;
            pop.Background = Brushes.Transparent;
            pop.Topmost = true;
            pop.ShowInTaskbar = false;
            pop.FontFamily = new FontFamily("Segoe UI, Tahoma");
            string capTag = _activePopupTag;
            pop.Deactivated += delegate
            {
                _lastClosedPopupTag = capTag;
                _lastClosedPopupAt = DateTime.UtcNow;
                try { pop.Close(); } catch { }
            };
            pop.Closed += delegate
            {
                if (_activePopup == pop) { _activePopup = null; _activePopupTag = ""; }
            };
            return pop;
        }

        private void PositionPopupNear(Window pop, FrameworkElement anchor)
        {
            try
            {
                Point p = anchor.PointToScreen(new Point(0, _cfg.DeskBarPos == "Bottom" ? -340 : anchor.ActualHeight + 8));
                PresentationSource src = PresentationSource.FromVisual(this);
                double dx = (src != null && src.CompositionTarget != null) ? src.CompositionTarget.TransformFromDevice.M11 : 1.0;
                double dy = (src != null && src.CompositionTarget != null) ? src.CompositionTarget.TransformFromDevice.M22 : 1.0;
                Rect wa = SystemParameters.WorkArea;
                double estH = Math.Min(pop.MaxHeight, 560);
                pop.Left = Math.Max(wa.Left + 8, Math.Min(wa.Right - pop.Width - 8, (p.X * dx) - (pop.Width / 2.0) + 20));
                pop.Top = Math.Max(wa.Top + 8, Math.Min(wa.Bottom - estH - 8, p.Y * dy));
            }
            catch { pop.WindowStartupLocation = WindowStartupLocation.CenterScreen; }
        }

        private void CloseActivePopup()
        {
            if (_activePopup != null) { try { _activePopup.Close(); } catch { } _activePopup = null; }
            _activePopupTag = "";
        }

        private void OpenRecentAppsPopup(FrameworkElement anchor)
        {
            if (ShouldToggleClosePopup("Recents")) return;
            CloseActivePopup();
            _activePopupTag = "Recents";
            bool fa = (_cfg.Lang == "FA");
            Window pop = CreatePopupShell(365, 420);
            StackPanel root = new StackPanel { FlowDirection = AppStrings.Dir(_cfg.Lang) };

            Grid hdr = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            hdr.Children.Add(new TextBlock { Text = fa ? "برنامه‌های اخیر (DeX و گوشی)" : "Recent & Running Apps (DeX & Phone)", Foreground = ThemeTokens.BrushOf(_t.OnSurface), FontSize = 12.6, FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center });
            Button bCl = UiFactory.CreateIconButton("Close", 10, _t.OnErrCont, _t.ErrCont, 24);
            bCl.HorizontalAlignment = HorizontalAlignment.Right;
            bCl.Click += delegate { pop.Close(); };
            hdr.Children.Add(bCl);
            root.Children.Add(hdr);

            StackPanel listSp = new StackPanel();
            listSp.Children.Add(new TextBlock { Text = fa ? "در حال خواندن برنامه‌های فعال..." : "Reading active tasks...", Foreground = ThemeTokens.BrushOf(_t.Primary), FontSize = 9.8, Margin = new Thickness(6) });
            ScrollViewer sv = new ScrollViewer { MaxHeight = 330, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = listSp };
            root.Children.Add(sv);

            pop.Content = UiFactory.CreateGlassShell(_t, new Thickness(13, 11, 13, 11), root, 18.0, false);
            GlassWindowHelper.AttachGlass(pop, _cfg, 18.0);
            PositionPopupNear(pop, anchor);
            _activePopup = pop;
            pop.Show();
            pop.Activate();

            ThreadPool.QueueUserWorkItem(delegate
            {
                if (_vdId <= 0) _vdId = _handoff.DetectVirtualDisplayId(_target);
                List<RunningTaskInfo> tasks = _handoff.ListRecentTasks(_target, _vdId);
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    listSp.Children.Clear();
                    if (tasks.Count == 0)
                    {
                        listSp.Children.Add(new TextBlock { Text = fa ? "برنامه فعالی پیدا نشد — از دکمه Apps یکی باز کن." : "No running user apps found — open one from Apps.", Foreground = ThemeTokens.BrushOf(_t.OnSurfaceVar), FontSize = 9.8, Margin = new Thickness(6) });
                        return;
                    }
                    for (int i = 0; i < tasks.Count; i++)
                    {
                        RunningTaskInfo tk = tasks[i];
                        bool onDex = (_vdId > 0 && tk.DisplayId == _vdId);
                        int dot = tk.PackageName.LastIndexOf('.');
                        string shortName = (dot >= 0 && dot < tk.PackageName.Length - 1) ? tk.PackageName.Substring(dot + 1) : tk.PackageName;
                        if (shortName.Length > 1) shortName = char.ToUpperInvariant(shortName[0]) + shortName.Substring(1);

                        Grid row = new Grid();
                        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                        StackPanel info = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(2, 0, 6, 0) };
                        StackPanel top = new StackPanel { Orientation = Orientation.Horizontal };
                        top.Children.Add(new TextBlock { Text = shortName, Foreground = ThemeTokens.BrushOf(_t.OnSurface), FontSize = 10.8, FontWeight = FontWeights.Bold });
                        top.Children.Add(new Border
                        {
                            Background = ThemeTokens.BrushOf(onDex ? _t.PrimaryCont : _t.SurfaceHigh),
                            CornerRadius = new CornerRadius(6),
                            Padding = new Thickness(5, 1, 5, 1),
                            Margin = new Thickness(6, 0, 0, 0),
                            Child = new TextBlock { Text = onDex ? "DeX" : (fa ? "گوشی" : "Phone"), Foreground = ThemeTokens.BrushOf(onDex ? _t.OnPrimaryCont : _t.OnSurfaceVar), FontSize = 7.8, FontWeight = FontWeights.Bold }
                        });
                        info.Children.Add(top);
                        info.Children.Add(new TextBlock { Text = tk.PackageName, Foreground = ThemeTokens.BrushOf(_t.OnSurfaceVar), FontSize = 8.2, Opacity = 0.72, TextTrimming = TextTrimming.CharacterEllipsis });
                        Grid.SetColumn(info, 0);
                        row.Children.Add(info);

                        StackPanel acts = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                        RunningTaskInfo capTk = tk;
                        string capName = shortName;

                        Button bFocus = UiFactory.CreatePillButton("▶", _t.Primary, _t.OnPrimary, 24, 8, 9.0);
                        bFocus.Width = 26; bFocus.Padding = new Thickness(0); bFocus.Margin = new Thickness(0, 0, 4, 0);
                        bFocus.ToolTip = fa ? "باز کردن / فوکوس در DeX" : "Focus / Open in DeX";
                        bFocus.Click += delegate
                        {
                            pop.Close();
                            ThreadPool.QueueUserWorkItem(delegate
                            {
                                if (capTk.DisplayId != _vdId && _vdId > 0) _handoff.MoveTaskToDisplay(_target, capTk.TaskId, _vdId);
                                _appReg.LaunchAppOnDisplay(_target, capTk.PackageName, _vdId);
                            });
                            ShowDynamicToast("▶ " + capName, 2.2);
                        };
                        acts.Children.Add(bFocus);

                        Button bMove = UiFactory.CreatePillButton("⇄", _t.SurfaceHigh, _t.OnSurface, 24, 8, 9.6);
                        bMove.Width = 26; bMove.Padding = new Thickness(0); bMove.Margin = new Thickness(0, 0, 4, 0);
                        bMove.ToolTip = onDex ? (fa ? "ارسال به گوشی" : "Move to Phone") : (fa ? "آوردن به DeX" : "Pull to DeX");
                        bMove.Click += delegate
                        {
                            pop.Close();
                            int dst = onDex ? 0 : _vdId;
                            ThreadPool.QueueUserWorkItem(delegate
                            {
                                _handoff.MoveTaskToDisplay(_target, capTk.TaskId, dst);
                                if (dst == 0) _power.SetPanelPower(_target, true, _dev);
                            });
                            ShowDynamicToast("⇄ " + capName, 2.5);
                        };
                        acts.Children.Add(bMove);

                        Button bStop = UiFactory.CreatePillButton("✕", _t.ErrCont, _t.OnErrCont, 24, 8, 9.0);
                        bStop.Width = 24; bStop.Padding = new Thickness(0);
                        bStop.ToolTip = fa ? "بستن کامل برنامه" : "Force-Stop App";
                        bStop.Click += delegate
                        {
                            pop.Close();
                            ThreadPool.QueueUserWorkItem(delegate { _handoff.ForceStopApp(_target, capTk.PackageName); });
                            ShowDynamicToast("✕ Closed " + capName, 2.2);
                        };
                        acts.Children.Add(bStop);

                        Grid.SetColumn(acts, 1);
                        row.Children.Add(acts);

                        listSp.Children.Add(new Border { Background = ThemeTokens.BrushOf(_t.SurfaceCont), CornerRadius = new CornerRadius(11), Padding = new Thickness(8, 6, 8, 6), Margin = new Thickness(0, 2, 0, 2), Child = row });
                    }
                }));
            });
        }

        private void CaptureDeXScreenshot()
        {
            ThreadPool.QueueUserWorkItem(delegate
            {
                byte[] png = _adb.CaptureScreenshotBytes(_target, _vdId);
                if (png != null && png.Length > 512)
                {
                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        try
                        {
                            using (MemoryStream ms = new MemoryStream(png))
                            {
                                BitmapImage bmp = new BitmapImage();
                                bmp.BeginInit(); bmp.CacheOption = BitmapCacheOption.OnLoad; bmp.StreamSource = ms; bmp.EndInit(); bmp.Freeze();
                                Clipboard.SetImage(bmp);
                            }
                            ShowDynamicToast("✓ DeX screenshot copied to clipboard!", 2.5);
                        }
                        catch { }
                    }));
                }
            });
        }

        private void ToggleRecording()
        {
            if (_sc.IsRecording)
            {
                string saved = _sc.StopRecording();
                _btnRec.Background = Brushes.Transparent;
                _btnRec.Content = VectorIcons.Create("Record", 13, _t.OnSurface);
                ShowDynamicToast("✓ Saved: " + Path.GetFileName(saved), 3.0);
            }
            else
            {
                string f;
                if (_sc.StartRecording(_target, out f))
                {
                    _btnRec.Background = ThemeTokens.BrushOf(_t.ErrCont);
                    _btnRec.Content = VectorIcons.Create("Record", 13, _t.OnErrCont);
                    ShowDynamicToast("⏺ Recording MKV...", 2.5);
                }
            }
        }

        private void TogglePin()
        {
            _pinned = !_pinned;
            Topmost = true;
            if (_scHwnd != IntPtr.Zero) Win32Native.SetTopmost(_scHwnd, _pinned);
            _btnPin.Background = ThemeTokens.BrushOf(_pinned ? _t.PrimaryCont : "Transparent");
            _btnPin.Content = VectorIcons.Create("Pin", 13, _pinned ? _t.OnPrimaryCont : _t.OnSurfaceVar);
        }

        private void CloseAll()
        {
            _handoff.CloseAllChildWindows();
            _sc.Stop(true);
            Close();
        }
    }
}
