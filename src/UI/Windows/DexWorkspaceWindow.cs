using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;
using SyncFrame.Audio;
using SyncFrame.Core.Adb;
using SyncFrame.Core.Device;
using SyncFrame.Core.Events;
using SyncFrame.Core.Models;
using SyncFrame.Core.Native;
using SyncFrame.Core.Scrcpy;
using SyncFrame.Services;
using SyncFrame.UI.Dex;
using SyncFrame.UI.Theme;

namespace SyncFrame.UI.Windows
{
    /// <summary>
    /// SyncFrame Lumina Frame DeX Desktop Workspace (v0.1.1 — Phase 4 Complete).
    /// - 3 Separate Floating Glass Capsules switchable between Top & Bottom!
    /// - In-Place Morphing Active App Circle -> Capsule beside the Omnipotent Dynamic Bar!
    /// - Resilient 3-tier Audio Bridge + Watchdog (audio plays reliably on PC!).
    /// - Desktop DPI selector (110/120/140/160 DPI) + --flex-display fullscreen sync!
    /// - Phase 4 Optional SyncFrame Link Companion Bridge (100% Exact Android App Icons + Real Phone AppWidgets!).
    /// </summary>
    public class DexWorkspaceWindow : Window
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
        private readonly BatteryThermalService _batSvc;
        private readonly NotificationService _notifSvc;
        private readonly PhoneQuickControlService _qsSvc;
        private readonly AppRegistryService _appReg;
        private readonly AppHandoffService _handoff;
        private readonly AdbFileSyncService _fileSvc;
        private readonly AudioLibraryService _audSvc;
        private readonly DexAppIconService _iconSvc;
        private readonly CompanionBridgeService _companion;
        private readonly bool _ownsCompanion;
        private Action<bool> _compConnHandler;
        private Action<string> _compDiscHandler;
        private Action<List<CompanionAppIconEntry>> _compIconHandler;
        private Action<List<CompanionPhoneWidgetInfo>> _compWidListHandler;
        private Action<CompanionWidgetFrame> _compWidFrameHandler;
        private Action<CompanionMediaState> _compMediaHandler;
        private Action<int, int> _compVolHandler;
        private Action<string> _compWidStatusHandler;
        private AudioStudioWindow _floatingAudioWin;
        private FileExplorerWindow _floatingFilesWin;
        private float _pcStreamVol = 0.88f;
        private ThemeTokens _t;

        private readonly Grid _rootGrid;
        private readonly Border _wallpaperLayer;
        private readonly LuminaGlassAtmosphere _glassAtmosphere;
        private readonly Border _wallpaperDimLayer;
        private Action<ChromaticPaletteEventArgs> _chromaticHandler;
        private readonly Canvas _desktopCanvas;

        // 3 Separate Floating Glass Capsules (Top or Bottom!)
        private readonly Grid _dockOverlay;
        private readonly Border _leftCapsule;
        private readonly FrameworkElement _centerGroup;
        private readonly Border _rightCapsule;

        // In-Window Morphing Sheet Host (zero flicker, deterministic toggle-to-close!)
        private readonly Border _morphSheet;
        private string _openSheetTag = "";
        private Point _openSheetOrigin = new Point(0.5, 1.0);
        private double _openSheetSlideY = 20.0;

        // Modular Lumina Components
        private readonly DexDynamicCenter _dynamicCenter;
        private readonly DexWidgetHost _widgetHost;

        // Live Real Phone Widget Image Hosts + Persistent Frame Cache (never wiped on RebuildDesktopCanvas!)
        private readonly Dictionary<int, Border> _phoneWidgetVisuals = new Dictionary<int, Border>();
        private readonly Dictionary<int, ImageSource> _phoneWidgetFramesCache = new Dictionary<int, ImageSource>();

        // Left & Right Capsule Controls
        private readonly Button _tbBtnAllApps;
        private readonly StackPanel _tbAllAppsSp;
        private readonly Button _tbBtnScreen;
        private readonly TextBlock _tbNotifBadgeTxt;
        private readonly Border _tbNotifBadge;
        private readonly TextBlock _tbBatTxt;
        private readonly TextBlock _tbClockTime;
        private readonly TextBlock _tbClockDate;

        // Floating Independent Lyrics Capsule (NEVER auto-hides!)
        private Window _lyricsWin;
        private TextBlock _lyrTop;
        private TextBlock _lyrBot;
        private bool _lyricsOpen = false;
        private Window _contextPopup;

        // Shared Snapshot State & Timers
        private readonly DispatcherTimer _uiTimer;
        private readonly DispatcherTimer _pollTimer;
        private Action<string, string> _clipEvtHandler;
        private List<PhoneAppEntry> _cachedPhoneApps = new List<PhoneAppEntry>();
        private BatteryThermalSnapshot _lastBat = new BatteryThermalSnapshot();
        private List<PhoneNotificationItem> _lastNotifs = new List<PhoneNotificationItem>();
        private QuickControlState _lastQs = new QuickControlState();
        private PhoneNowPlaying _lastMedia = new PhoneNowPlaying();
        private List<LrcLine> _mediaLyrics = new List<LrcLine>();
        private ImageSource _lastCoverImg;
        private string _lastMediaTitle = "";
        private string _lastNotifSig = "";
        private int _mediaMetaSeq = 0;
        private double _mediaPosSec = 0.0;
        private double _storageUsedGb = 0.0;
        private double _storageTotalGb = 0.0;
        private bool _phoneScreenOff = false;
        private DateTime _lastMediaStep = DateTime.UtcNow;
        private DateTime _dockRevealUntil = DateTime.UtcNow.AddSeconds(3.0);
        private volatile bool _pollInFlight = false;
        private volatile bool _audioStarting = false;
        private volatile bool _isClosed = false;
        private int _uiTicks = 0;
        private int _pollTicks = 0;

        public string NextAction { get; private set; }

        public DexWorkspaceWindow(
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
            _batSvc = new BatteryThermalService(adb);
            _notifSvc = new NotificationService(adb);
            _qsSvc = new PhoneQuickControlService(adb);
            _appReg = new AppRegistryService(adb);
            _handoff = new AppHandoffService(adb);
            _fileSvc = new AdbFileSyncService(adb);
            _audSvc = new AudioLibraryService(adb, _fileSvc, baseDir);
            _iconSvc = new DexAppIconService(adb, _fileSvc, baseDir);
            if (CompanionBridgeService.Current != null) { _companion = CompanionBridgeService.Current; _ownsCompanion = false; }
            else { _companion = new CompanionBridgeService(adb, target, baseDir, true); _ownsCompanion = true; }
            _t = ThemeTokens.FromConfig(cfg);
            NextAction = "Launcher";

            _cfg.EnsureDefaultDexLayout();
            bool fa = (cfg.Lang == "FA");
            string modelName = (dev != null && !string.IsNullOrEmpty(dev.Model)) ? dev.Model : "Android Phone";

            Title = "SyncFrame Lumina DeX — " + modelName;
            Rect wa = SystemParameters.WorkArea;
            WindowStartupLocation = WindowStartupLocation.Manual;
            Left = wa.Left;
            Top = wa.Top;
            Width = wa.Width;
            Height = wa.Height;
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.CanMinimize;
            Background = ThemeTokens.BrushOf("#FF090E1A");
            Topmost = false;
            ShowInTaskbar = true;
            FontFamily = new FontFamily("Segoe UI, Tahoma");
            UiFactory.ApplyWindowIcon(this);

            _widgetHost = new DexWidgetHost(_cfg, _t, _dev, new DexWidgetCallbacks
            {
                SaveConfig = delegate { ConfigStore.SaveAtomic(_cfgPath, _cfg); },
                RebuildDesktop = delegate { RebuildDesktopCanvas(false); },
                ToggleScreenOff = TogglePhoneScreenPower,
                ToggleWifi = delegate { _lastQs.WifiOn = !_lastQs.WifiOn; _qsSvc.SetWifi(_target, _lastQs.WifiOn); PushSnapshotToWidgets(); },
                ToggleBluetooth = delegate { _lastQs.BluetoothOn = !_lastQs.BluetoothOn; _qsSvc.SetBluetooth(_target, _lastQs.BluetoothOn); PushSnapshotToWidgets(); },
                ToggleDnd = delegate { _lastQs.DndOn = !_lastQs.DndOn; _qsSvc.SetDnd(_target, _lastQs.DndOn); PushSnapshotToWidgets(); },
                StepVolume = StepPhoneVolume,
                MediaPrev = delegate { _adb.RunShellAsync(_target, "input keyevent 88"); },
                MediaPlayPause = TogglePhoneMediaPlayPause,
                MediaNext = delegate { _adb.RunShellAsync(_target, "input keyevent 87"); },
                ShowToast = delegate(string msg) { ShowToast(msg, 2.4); }
            });

            WireCompanionEvents();

            _rootGrid = new Grid();

            // Layer 0: Glassmorphic Wallpaper + Live GPU-Cached Chromatic Caustics + Readability Dimmer
            _wallpaperLayer = new Border { HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch };
            _glassAtmosphere = new LuminaGlassAtmosphere(
                GlobalChromaticSyncService.EffectiveSeedHex(_cfg),
                GlobalChromaticSyncService.EffectiveSecondaryHex(_cfg),
                _cfg.DexGlassLightMotion);
            _wallpaperDimLayer = new Border { HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch, Background = Brushes.Black, Opacity = _cfg.DexWallpaperDim, IsHitTestVisible = false };
            _rootGrid.Children.Add(_wallpaperLayer);
            _rootGrid.Children.Add(_glassAtmosphere.View);
            _rootGrid.Children.Add(_wallpaperDimLayer);

            // Layer 1: Interactive Lumina Desktop Canvas (14 Lumina Widgets + Real Phone Widgets + Draggable Real-Icon Apps)
            _desktopCanvas = new Canvas { Background = Brushes.Transparent, ClipToBounds = true };
            _desktopCanvas.MouseRightButtonUp += OnDesktopRightClick;
            _desktopCanvas.MouseLeftButtonDown += delegate { CloseActiveSheet(); CloseContextPopup(); };
            _rootGrid.Children.Add(_desktopCanvas);

            // Layer 2: In-Window Morphing Capsule Sheet Host
            _morphSheet = new Border
            {
                Visibility = Visibility.Collapsed,
                CornerRadius = new CornerRadius(22),
                Padding = new Thickness(16, 14, 16, 14),
                Background = ThemeTokens.BrushOf("#E60A1122"),
                BorderBrush = ThemeTokens.BrushOf(_t.LuminaRim ?? "#58FFFFFF"),
                BorderThickness = new Thickness(1.0),
                Effect = new DropShadowEffect { Color = Colors.Black, BlurRadius = 30, ShadowDepth = 8, Opacity = 0.56 }
            };
            Panel.SetZIndex(_morphSheet, 80);
            _rootGrid.Children.Add(_morphSheet);

            // Layer 3: 3 SEPARATE FLOATING GLASS CAPSULES (TOP OR BOTTOM!)
            _dockOverlay = new Grid { HorizontalAlignment = HorizontalAlignment.Stretch };
            Panel.SetZIndex(_dockOverlay, 70);

            // ---- CAPSULE 1 (LEFT) ----
            StackPanel leftRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            StackPanel appsBtnSp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            appsBtnSp.Children.Add(VectorIcons.Create("Apps", 14, _t.OnPrimary));
            appsBtnSp.Children.Add(new TextBlock
            {
                Text = fa ? "برنامه‌ها" : "Apps",
                Foreground = ThemeTokens.BrushOf(_t.OnPrimary),
                FontSize = 10.6, FontWeight = FontWeights.Bold,
                Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center
            });
            _tbAllAppsSp = appsBtnSp;
            _tbBtnAllApps = UiFactory.CreatePillButton("", _t.Primary, _t.OnPrimary, 34, 17, 10.4);
            _tbBtnAllApps.Content = _tbAllAppsSp; _tbBtnAllApps.Padding = new Thickness(12, 0, 12, 0); _tbBtnAllApps.Margin = new Thickness(0, 0, 6, 0);
            _tbBtnAllApps.ToolTip = fa ? "باز / بسته کردن کشوی برنامه‌های گوشی" : "Toggle Android App Drawer";
            _tbBtnAllApps.Click += delegate { ToggleSheet("Apps"); };
            leftRow.Children.Add(_tbBtnAllApps);

            Button bWid = UiFactory.CreateIconButton("Widgets", 15, "#FFF1F5F9", "Transparent", 34, fa ? "گالری ویجت‌ها + ویجت‌های گوشی" : "Toggle Widget Gallery (+ Phone Widgets)");
            bWid.Margin = new Thickness(0, 0, 2, 0);
            bWid.Click += delegate { ToggleSheet("Widgets"); };
            leftRow.Children.Add(bWid);

            Button bWall = UiFactory.CreateIconButton("Wallpaper", 15, "#FFF1F5F9", "Transparent", 34, fa ? "استودیوی پس‌زمینه" : "Toggle Wallpaper Studio");
            bWall.Margin = new Thickness(0, 0, 2, 0);
            bWall.Click += delegate { ToggleSheet("Wallpaper"); };
            leftRow.Children.Add(bWall);

            Button bFiles = UiFactory.CreateIconButton("Folder", 15, "#FFF1F5F9", "Transparent", 34, fa ? "باز / بسته کردن فایل‌منیجر دوطرفه" : "Toggle Two-Way File Explorer");
            bFiles.Margin = new Thickness(0, 0, 2, 0);
            bFiles.Click += delegate { ToggleEmbeddedFileExplorer(); };
            leftRow.Children.Add(bFiles);

            Button bAudio = UiFactory.CreateIconButton("Audio", 15, "#FFF1F5F9", "Transparent", 34, fa ? "باز / بسته کردن پنجره استودیوی صوتی" : "Toggle Audio Studio Window (inside DeX)");
            bAudio.Click += delegate { ToggleEmbeddedAudioStudio(); };
            leftRow.Children.Add(bAudio);

            _leftCapsule = new Border
            {
                Height = 46, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center,
                CornerRadius = new CornerRadius(23), Padding = new Thickness(6, 0, 8, 0),
                Background = ThemeTokens.BrushOf("#D20A1122"),
                BorderBrush = ThemeTokens.BrushOf(_t.LuminaRim ?? "#52FFFFFF"), BorderThickness = new Thickness(1.0),
                Effect = new DropShadowEffect { Color = Colors.Black, BlurRadius = 22, ShadowDepth = 4, Opacity = 0.45 },
                Child = leftRow
            };
            _dockOverlay.Children.Add(_leftCapsule);

            // ---- CAPSULE 2 (CENTER): Dynamic Bar + In-Place Morphing Active App Circle/Capsule! ----
            _dynamicCenter = new DexDynamicCenter(
                _cfg, _t, modelName, _iconSvc,
                new DexDynamicHubCallbacks
                {
                    ToggleExpanded = delegate { ToggleSheet("DynamicHub"); },
                    MediaPrev = delegate { bool ok = (_companion.IsConnected && _companion.SendMediaControl("prev")); if (!ok || !_companion.HasMediaSessionAccess) _adb.RunShellAsync(_target, "cmd media_session dispatch previous 2>/dev/null || input keyevent 88"); },
                    MediaPlayPause = TogglePhoneMediaPlayPause,
                    MediaNext = delegate { bool ok = (_companion.IsConnected && _companion.SendMediaControl("next")); if (!ok || !_companion.HasMediaSessionAccess) _adb.RunShellAsync(_target, "cmd media_session dispatch next 2>/dev/null || input keyevent 87"); },
                    MediaSeekMs = SeekPhoneMediaMs,
                    StepVolume = StepPhoneVolumeFromDynamicBar,
                    ToggleLyrics = ToggleLyricsCapsule,
                    OpenAudioStudio = ToggleEmbeddedAudioStudio,
                    TakeScreenshot = CaptureScreenshotToClipboard,
                    PullClipboard = PullPhoneClipboardQuick,
                    PushClipboard = PushPcClipboardQuick,
                    OpenFiles = ToggleEmbeddedFileExplorer,
                    ToggleScreenOff = TogglePhoneScreenPower,
                    ToggleDnd = delegate { _lastQs.DndOn = !_lastQs.DndOn; _qsSvc.SetDnd(_target, _lastQs.DndOn); PushSnapshotToWidgets(); ShowToast(_lastQs.DndOn ? "🔕 DND ON" : "🔔 DND OFF", 1.8); },
                    LaunchApp = OnWindowsNotificationClicked,
                    FocusOpenApp = FocusOpenAppByPackage,
                    CloseOpenApp = CloseOpenAppByPackage
                });
            _centerGroup = _dynamicCenter.View;
            _centerGroup.HorizontalAlignment = HorizontalAlignment.Center;
            _centerGroup.VerticalAlignment = VerticalAlignment.Center;
            _dockOverlay.Children.Add(_centerGroup);

            // ---- CAPSULE 3 (RIGHT) ----
            StackPanel rightRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

            _tbBtnScreen = UiFactory.CreateIconButton("ScreenOff", 14, "#FFF1F5F9", "Transparent", 34, fa ? "خاموش / روشن کردن صفحه گوشی" : "Toggle Phone Screen Off / On");
            _tbBtnScreen.Margin = new Thickness(0, 0, 3, 0);
            _tbBtnScreen.Click += delegate { TogglePhoneScreenPower(); };
            rightRow.Children.Add(_tbBtnScreen);

            StackPanel qsRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            qsRow.Children.Add(VectorIcons.Create("Sliders", 13, "#FFF1F5F9"));
            _tbBatTxt = new TextBlock { Text = "🔋 --%", Foreground = ThemeTokens.BrushOf(_t.OkGreen), FontSize = 10.2, FontWeight = FontWeights.Bold, Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            qsRow.Children.Add(_tbBatTxt);
            Border qsBtn = new Border
            {
                Background = ThemeTokens.BrushOf("#22FFFFFF"), CornerRadius = new CornerRadius(14),
                Padding = new Thickness(9, 5, 9, 5), Margin = new Thickness(0, 0, 4, 0), Cursor = Cursors.Hand,
                ToolTip = fa ? "باز / بسته کردن تنظیمات سریع گوشی و DeX" : "Toggle Quick Settings",
                Child = qsRow
            };
            LuminaMotion.AttachInteractiveSpring(qsBtn, 1.03, 0.96);
            qsBtn.MouseLeftButtonUp += delegate { ToggleSheet("QuickSettings"); };
            rightRow.Children.Add(qsBtn);

            Grid bellHost = new Grid { Margin = new Thickness(0, 0, 3, 0) };
            Button bNotif = UiFactory.CreateIconButton("Bell", 14, "#FFF1F5F9", "Transparent", 34, fa ? "باز / بسته کردن اعلان‌ها و تقویم" : "Toggle Notifications & Calendar");
            bNotif.Click += delegate { ToggleSheet("Notifications"); };
            _tbNotifBadgeTxt = new TextBlock { Text = "0", Foreground = Brushes.White, FontSize = 8.0, FontWeight = FontWeights.Bold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            _tbNotifBadge = new Border
            {
                MinWidth = 15, Height = 15, CornerRadius = new CornerRadius(7.5),
                Background = ThemeTokens.BrushOf("#FFEF4444"),
                HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top,
                Visibility = Visibility.Collapsed, IsHitTestVisible = false,
                Child = _tbNotifBadgeTxt
            };
            bellHost.Children.Add(bNotif); bellHost.Children.Add(_tbNotifBadge);
            rightRow.Children.Add(bellHost);

            StackPanel clkSp = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            _tbClockTime = new TextBlock { Text = DateTime.Now.ToString("h:mm tt"), Foreground = Brushes.White, FontSize = 10.8, FontWeight = FontWeights.Bold, HorizontalAlignment = HorizontalAlignment.Right };
            _tbClockDate = new TextBlock { Text = FormatTaskbarDate(DateTime.Now, fa), Foreground = ThemeTokens.BrushOf("#CCD2DCEB"), FontSize = 8.6, HorizontalAlignment = HorizontalAlignment.Right };
            clkSp.Children.Add(_tbClockTime); clkSp.Children.Add(_tbClockDate);
            Border clkTray = new Border { Background = Brushes.Transparent, CornerRadius = new CornerRadius(12), Padding = new Thickness(7, 3, 7, 3), Margin = new Thickness(0, 0, 4, 0), Cursor = Cursors.Hand, Child = clkSp };
            clkTray.MouseEnter += delegate { clkTray.Background = ThemeTokens.BrushOf("#26FFFFFF"); };
            clkTray.MouseLeave += delegate { clkTray.Background = Brushes.Transparent; };
            clkTray.MouseLeftButtonUp += delegate { ToggleSheet("Notifications"); };
            rightRow.Children.Add(clkTray);

            Button bMinDesk = UiFactory.CreateIconButton("Minimize", 12, "#FFF1F5F9", "Transparent", 28, fa ? "کوچک کردن دسکتاپ" : "Minimize Workspace");
            bMinDesk.Margin = new Thickness(0, 0, 2, 0);
            bMinDesk.Click += delegate { WindowState = WindowState.Minimized; };
            Button bExitDesk = UiFactory.CreateIconButton("Power", 13, "#FFFFE4E6", "#999F1239", 30, fa ? "بازگشت به لانچر" : "Exit DeX Workspace");
            bExitDesk.Click += delegate { NextAction = "Launcher"; Close(); };
            rightRow.Children.Add(bMinDesk); rightRow.Children.Add(bExitDesk);

            _rightCapsule = new Border
            {
                Height = 46, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center,
                CornerRadius = new CornerRadius(23), Padding = new Thickness(8, 0, 8, 0),
                Background = ThemeTokens.BrushOf("#D20A1122"),
                BorderBrush = ThemeTokens.BrushOf(_t.LuminaRim ?? "#52FFFFFF"), BorderThickness = new Thickness(1.0),
                Effect = new DropShadowEffect { Color = Colors.Black, BlurRadius = 22, ShadowDepth = 4, Opacity = 0.45 },
                Child = rightRow
            };
            _dockOverlay.Children.Add(_rightCapsule);

            _rootGrid.Children.Add(_dockOverlay);
            Content = _rootGrid;

            ApplyWallpaper();
            ApplyDockPosition(false);

            _uiTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
            _uiTimer.Tick += OnUiTick;

            _pollTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4.0) };
            _pollTimer.Tick += delegate { PollPhoneAsync(); };

            _clipEvtHandler = delegate(string dir, string txt)
            {
                if (_isClosed) return;
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (_isClosed) return;
                    _widgetHost.RefreshClipboardWidget();
                    ShowToast((dir == "PcToPhone") ? "📋 PC → Phone" : "📋 Phone → PC", 1.8);
                }));
            };

            SourceInitialized += delegate
            {
                try
                {
                    IntPtr h = new System.Windows.Interop.WindowInteropHelper(this).Handle;
                    Win32Native.ApplyWindowIcon(h, UiFactory.AppIconPath);
                    Win32Native.EnableDragDropFilter(h);
                }
                catch { }
            };

            Loaded += delegate
            {
                RebuildDesktopCanvas(true);
                double entY = (_cfg.DexWorkspaceDockPos == "Top") ? -24.0 : 24.0;
                LuminaMotion.AnimateEntrance(_leftCapsule, entY, 0.94, 250);
                LuminaMotion.AnimateEntrance(_centerGroup, entY, 0.94, 280);
                LuminaMotion.AnimateEntrance(_rightCapsule, entY, 0.94, 250);

                _chromaticHandler = OnGlobalChromaticPaletteChanged;
                GlobalChromaticSyncService.PaletteChanged += _chromaticHandler;
                ApplyLiveChromaticMood(
                    GlobalChromaticSyncService.EffectiveSeedHex(_cfg),
                    GlobalChromaticSyncService.EffectiveSecondaryHex(_cfg),
                    GlobalChromaticSyncService.IsMusicPlaying);
                WindowsNotificationBridge.SetClickHandler(OnWindowsNotificationClicked);
                if (GlobalClipboardSyncManager.Current != null) GlobalClipboardSyncManager.Current.OnClipboardEvent += _clipEvtHandler;
                StartWorkspaceAudioBridge();
                if (_ownsCompanion) _companion.StartBridgeAndWakeCompanion();
                else if (_companion.IsConnected)
                {
                    if (_cfg.DexPhoneWidgets != null)
                    {
                        for (int i = 0; i < _cfg.DexPhoneWidgets.Count; i++)
                        {
                            DexPhoneWidgetPin p = _cfg.DexPhoneWidgets[i];
                            _companion.RequestWidgetBind(p.WidgetId, p.Provider, (int)p.W, (int)p.H);
                        }
                    }
                }
                PollPhoneAsync();
                BackgroundPrewarmAppsAndIcons();
                _uiTimer.Start();
                _pollTimer.Start();
                ShowToast(fa ? "میزکار Lumina DeX آماده است" : "Lumina DeX Workspace Ready", 2.6);
            };

            StateChanged += delegate
            {
                if (_glassAtmosphere != null) _glassAtmosphere.SetPaused(WindowState == WindowState.Minimized);
            };
            SizeChanged += delegate { RebuildDesktopCanvas(false); };
            KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.Key == Key.Escape) { CloseActiveSheet(); CloseContextPopup(); }
            };

            Closed += delegate
            {
                _isClosed = true;
                WindowsNotificationBridge.SetClickHandler(null);
                if (GlobalClipboardSyncManager.Current != null) GlobalClipboardSyncManager.Current.OnClipboardEvent -= _clipEvtHandler;
                _uiTimer.Stop();
                _pollTimer.Stop();
                CloseContextPopup();
                CloseLyricsCapsule();
                if (_floatingAudioWin != null) { try { _floatingAudioWin.Close(); } catch { } _floatingAudioWin = null; }
                if (_floatingFilesWin != null) { try { _floatingFilesWin.Close(); } catch { } _floatingFilesWin = null; }
                if (_chromaticHandler != null) GlobalChromaticSyncService.PaletteChanged -= _chromaticHandler;
                if (_glassAtmosphere != null) _glassAtmosphere.Dispose();
                UnwireCompanionEvents();
                _dynamicCenter.Dispose();
                if (_ownsCompanion) _companion.Dispose();
                _handoff.CloseAllChildWindows();
                _sc.Stop(true);
            };
        }

        // =========================================================================
        // TOP / BOTTOM 3-CAPSULE DOCK POSITIONING!
        // =========================================================================
        private void ApplyDockPosition(bool animate)
        {
            bool isTop = string.Equals(_cfg.DexWorkspaceDockPos, "Top", StringComparison.OrdinalIgnoreCase);
            _dockOverlay.VerticalAlignment = isTop ? VerticalAlignment.Top : VerticalAlignment.Bottom;
            _dockOverlay.Margin = isTop ? new Thickness(14, 10, 14, 0) : new Thickness(14, 0, 14, 10);
            if (animate)
            {
                ReflowDesktopForDockPosition(isTop);
                RebuildDesktopCanvas(false);
                double sy = isTop ? -18.0 : 18.0;
                LuminaMotion.AnimateEntrance(_leftCapsule, sy, 0.96, 220);
                LuminaMotion.AnimateEntrance(_centerGroup, sy, 0.96, 240);
                LuminaMotion.AnimateEntrance(_rightCapsule, sy, 0.96, 220);
            }
            RepositionLyricsCapsule();
        }

        /// <summary>
        /// Automatically shifts & clamps ALL Desktop Icons, Lumina Widgets & Real Phone Widgets
        /// so the 3 floating dock capsules NEVER cover any widget or icon when moving Top <-> Bottom!
        /// </summary>
        private void ReflowDesktopForDockPosition(bool isTop)
        {
            double ch = ActualHeight > 200 ? ActualHeight : Height;
            double safeTop = isTop ? 74.0 : 16.0;
            double safeBot = isTop ? (ch - 18.0) : (ch - 76.0);
            double shift = isTop ? 56.0 : -56.0;

            if (_cfg.DexWidgets != null)
            {
                for (int i = 0; i < _cfg.DexWidgets.Count; i++)
                {
                    DexWidgetConfig wc = _cfg.DexWidgets[i];
                    if (wc == null) continue;
                    double curY = wc.Y < 0 ? (ch + wc.Y) : wc.Y;
                    double nextY = Math.Max(safeTop, Math.Min(safeBot - 110.0, curY + shift));
                    wc.Y = (wc.Y < 0) ? (nextY - ch) : nextY;
                }
            }
            if (_cfg.DexDesktopItems != null)
            {
                for (int i = 0; i < _cfg.DexDesktopItems.Count; i++)
                {
                    DexDesktopItem it = _cfg.DexDesktopItems[i];
                    if (it == null) continue;
                    it.Y = Math.Max(safeTop, Math.Min(safeBot - 96.0, it.Y + shift));
                }
            }
            if (_cfg.DexPhoneWidgets != null)
            {
                for (int i = 0; i < _cfg.DexPhoneWidgets.Count; i++)
                {
                    DexPhoneWidgetPin pw = _cfg.DexPhoneWidgets[i];
                    if (pw == null) continue;
                    pw.Y = Math.Max(safeTop, Math.Min(safeBot - Math.Max(100.0, pw.H), pw.Y + shift));
                }
            }
            ConfigStore.SaveAtomic(_cfgPath, _cfg);
        }

        private void RepositionLyricsCapsule()
        {
            if (_lyricsWin == null) return;
            Rect wa = SystemParameters.WorkArea;
            bool isTop = string.Equals(_cfg.DexWorkspaceDockPos, "Top", StringComparison.OrdinalIgnoreCase);
            _lyricsWin.Left = wa.Left + (wa.Width - _lyricsWin.Width) / 2.0;
            _lyricsWin.Top = isTop ? (wa.Top + 68) : (wa.Bottom - 126);
        }

        // =========================================================================
        // PHASE 4 COMPANION BRIDGE EVENTS (EXACT APP ICONS + LIVE PHONE WIDGETS!)
        // =========================================================================
        private void WireCompanionEvents()
        {
            _compConnHandler = delegate(bool connected)
            {
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (_isClosed) return;
                    bool fa = (_cfg.Lang == "FA");
                    if (connected)
                    {
                        ShowToast(fa ? "⚡ سرویس همراه SyncFrame Link متصل شد" : "⚡ SyncFrame Link Companion Connected", 2.8);
                        if (_cfg.DexPhoneWidgets != null)
                        {
                            for (int i = 0; i < _cfg.DexPhoneWidgets.Count; i++)
                            {
                                DexPhoneWidgetPin p = _cfg.DexPhoneWidgets[i];
                                _companion.RequestWidgetBind(p.WidgetId, p.Provider, (int)p.W, (int)p.H);
                            }
                        }
                    }
                    if (_openSheetTag == "Widgets") _morphSheet.Child = BuildFullWidgetGallerySheet();
                }));
            };

            _compDiscHandler = delegate(string reason)
            {
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (_isClosed) return;
                    // Real Safe Disconnect from Phone: close all child windows, stop audio, and exit DeX cleanly back to Launcher!
                    _handoff.CloseAllChildWindows();
                    _sc.Stop(true);
                    NextAction = "Launcher";
                    Close();
                }));
            };

            _compVolHandler = delegate(int cur, int max)
            {
                if (_isClosed || _cfg.AudioRoute != "PC" || _sc == null || _sc.ActiveProcessId <= 0 || max <= 0) return;
                float lv = Math.Max(0.0f, Math.Min(1.0f, (float)cur / (float)max));
                _pcStreamVol = lv;
                WindowsAudioDeviceService.SetProcessAudioVolume(_sc.ActiveProcessId, lv);
                int pct = (int)Math.Round(lv * 100.0);
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (!_isClosed) _dynamicCenter.ShowVolumeHud(pct);
                }));
            };

            _compWidStatusHandler = delegate(string msg)
            {
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (_isClosed) return;
                    if (!string.IsNullOrEmpty(msg)) ShowToast(msg, 3.2);
                    if (_openSheetTag == "Widgets") _morphSheet.Child = BuildFullWidgetGallerySheet();
                }));
            };

            _compIconHandler = delegate(List<CompanionAppIconEntry> icons)
            {
                for (int i = 0; i < icons.Count; i++) _iconSvc.SaveCachedIconBytes(icons[i].PackageName, icons[i].IconPngBytes);
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (_isClosed) return;
                    RebuildDesktopCanvas(false);
                    _dynamicCenter.UpdateOpenAppsBubble(_handoff.GetOpenAppWindows());
                    if (_openSheetTag == "Apps") _morphSheet.Child = BuildInlineAppDrawerSheet();
                }));
            };

            _compWidListHandler = delegate(List<CompanionPhoneWidgetInfo> list)
            {
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (_isClosed) return;
                    if (_openSheetTag == "Widgets") _morphSheet.Child = BuildFullWidgetGallerySheet();
                }));
            };

            _compWidFrameHandler = delegate(CompanionWidgetFrame frame)
            {
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (_isClosed || frame == null || frame.ImagePngBytes == null || frame.ImagePngBytes.Length < 64) return;
                    Border host;
                    if (_phoneWidgetVisuals.TryGetValue(frame.WidgetId, out host) && host != null)
                    {
                        try
                        {
                            using (MemoryStream ms = new MemoryStream(frame.ImagePngBytes))
                            {
                                BitmapImage bi = new BitmapImage();
                                bi.BeginInit(); bi.CacheOption = BitmapCacheOption.OnLoad; bi.StreamSource = ms; bi.EndInit(); bi.Freeze();
                                _phoneWidgetFramesCache[frame.WidgetId] = bi;
                                host.Child = null;
                                host.Background = new ImageBrush { ImageSource = bi, Stretch = Stretch.Uniform };
                            }
                        }
                        catch { }
                    }
                }));
            };

            _compMediaHandler = delegate(CompanionMediaState ms)
            {
                if (_isClosed || ms == null || !ms.Active || string.IsNullOrWhiteSpace(ms.Title)) return;
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (_isClosed) return;
                    _lastMedia = new PhoneNowPlaying
                    {
                        Active = true,
                        IsPlaying = ms.IsPlaying,
                        Title = ms.Title,
                        Artist = ms.Artist ?? "",
                        PositionMs = ms.PositionMs,
                        DurationMs = ms.DurationMs
                    };
                    _mediaPosSec = ms.PositionMs / 1000.0;
                    _lastMediaStep = DateTime.UtcNow;
                    if (ms.HasNewArt && ms.ArtBytes != null && ms.ArtBytes.Length > 128)
                    {
                        try
                        {
                            GlobalChromaticSyncService.ApplyCoverBytes(ms.ArtBytes, (ms.PackageName ?? "") + "|" + (ms.Title ?? ""), ms.IsPlaying);
                            using (MemoryStream ams = new MemoryStream(ms.ArtBytes))
                            {
                                BitmapImage bi = new BitmapImage();
                                bi.BeginInit(); bi.CacheOption = BitmapCacheOption.OnLoad; bi.DecodePixelWidth = 220; bi.StreamSource = ams; bi.EndInit(); bi.Freeze();
                                _lastCoverImg = bi;
                            }
                        }
                        catch { }
                    }
                    _dynamicCenter.UpdateMedia(_lastMedia, _lastCoverImg);
                    _widgetHost.UpdateMedia(_lastMedia, _lastCoverImg, GetCurrentLyricTop());
                }));
            };

            _companion.ConnectionChanged += _compConnHandler;
            _companion.DisconnectRequested += _compDiscHandler;
            _companion.AppIconsReceived += _compIconHandler;
            _companion.PhoneWidgetsCatalogReceived += _compWidListHandler;
            _companion.WidgetFrameReceived += _compWidFrameHandler;
            _companion.MediaStateReceived += _compMediaHandler;
            _companion.PhoneVolumeChanged += _compVolHandler;
            _companion.WidgetStatusChanged += _compWidStatusHandler;
        }

        private void UnwireCompanionEvents()
        {
            if (_companion == null) return;
            if (_compConnHandler != null) _companion.ConnectionChanged -= _compConnHandler;
            if (_compDiscHandler != null) _companion.DisconnectRequested -= _compDiscHandler;
            if (_compIconHandler != null) _companion.AppIconsReceived -= _compIconHandler;
            if (_compWidListHandler != null) _companion.PhoneWidgetsCatalogReceived -= _compWidListHandler;
            if (_compWidFrameHandler != null) _companion.WidgetFrameReceived -= _compWidFrameHandler;
            if (_compMediaHandler != null) _companion.MediaStateReceived -= _compMediaHandler;
            if (_compVolHandler != null) _companion.PhoneVolumeChanged -= _compVolHandler;
            if (_compWidStatusHandler != null) _companion.WidgetStatusChanged -= _compWidStatusHandler;
        }

        // =========================================================================
        // RESILIENT AUDIO BRIDGE (USES BuildAudioStreamPlan + AUTO-WATCHDOG!)
        // =========================================================================
        private void StartWorkspaceAudioBridge()
        {
            if (_isClosed || _audioStarting || _cfg.AudioRoute == "Phone") return;
            _audioStarting = true;
            ScrcpyLaunchPlan plan = _sc.BuildAudioStreamPlan(_target, _cfg, "DesktopAudio");
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    // Brief stagger prevents race with GlobalClipboardSyncManager's scrcpy-server on DeX boot!
                    Thread.Sleep(450);
                    if (_isClosed || _cfg.AudioRoute == "Phone") return;
                    if (_sc.Launch(plan, true) && _cfg.AudioRoute == "PC" && _sc.ActiveProcessId > 0)
                    {
                        Thread.Sleep(300);
                        WindowsAudioDeviceService.SetProcessAudioVolume(_sc.ActiveProcessId, _pcStreamVol);
                    }
                }
                catch { }
                finally { _audioStarting = false; }
            });
        }

        private void ToggleEmbeddedAudioStudio()
        {
            CloseActiveSheet();
            if (_floatingAudioWin != null)
            {
                AudioStudioWindow w = _floatingAudioWin;
                _floatingAudioWin = null;
                try { w.Close(); } catch { }
                return;
            }
            _floatingAudioWin = new AudioStudioWindow(_appVersion, _baseDir, _cfgPath, _cfg, _target, _dev, _scCaps, _fsm, _adb, _sc, true);
            _floatingAudioWin.Closed += delegate { _floatingAudioWin = null; };
            _floatingAudioWin.Show();
        }

        private void ToggleEmbeddedFileExplorer()
        {
            CloseActiveSheet();
            if (_floatingFilesWin != null)
            {
                FileExplorerWindow w = _floatingFilesWin;
                _floatingFilesWin = null;
                try { w.Close(); } catch { }
                return;
            }
            _floatingFilesWin = new FileExplorerWindow(_cfg, _target, _fileSvc);
            _floatingFilesWin.Closed += delegate { _floatingFilesWin = null; };
            _floatingFilesWin.Show();
        }

        private void BackgroundPrewarmAppsAndIcons()
        {
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    List<PhoneAppEntry> apps = _appReg.DiscoverApps(_target, _cfg.PinnedApps, false);
                    if (apps != null && apps.Count > 0)
                    {
                        _cachedPhoneApps = apps;
                        if (!_companion.IsConnected)
                        {
                            _iconSvc.PrewarmIconsAsync(_target, apps, delegate { return _isClosed || _companion.IsConnected; });
                        }
                    }
                }
                catch { }
            });
        }

        // =========================================================================
        // IN-WINDOW MORPHING CAPSULE SHEETS (TOP OR BOTTOM + TOGGLE-TO-CLOSE!)
        // =========================================================================
        private void ToggleSheet(string tag)
        {
            CloseContextPopup();
            if (string.Equals(_openSheetTag, tag, StringComparison.Ordinal))
            {
                CloseActiveSheet();
                return;
            }

            bool isTop = string.Equals(_cfg.DexWorkspaceDockPos, "Top", StringComparison.OrdinalIgnoreCase);
            double originY = isTop ? 0.0 : 1.0;
            double slideY = isTop ? -20.0 : 20.0;
            double topM = isTop ? 68.0 : 0.0;
            double botM = isTop ? 0.0 : 68.0;

            UIElement content = null;
            HorizontalAlignment hAlign = HorizontalAlignment.Left;
            Thickness margin = new Thickness(14, topM, 14, botM);
            Point origin = new Point(0.1, originY);

            if (tag == "Apps") { content = BuildInlineAppDrawerSheet(); hAlign = HorizontalAlignment.Left; margin = new Thickness(14, topM, 0, botM); origin = new Point(0.08, originY); }
            else if (tag == "Widgets") { content = BuildFullWidgetGallerySheet(); hAlign = HorizontalAlignment.Left; margin = new Thickness(14, topM, 0, botM); origin = new Point(0.15, originY); }
            else if (tag == "Wallpaper") { content = BuildWallpaperSheet(); hAlign = HorizontalAlignment.Left; margin = new Thickness(14, topM, 0, botM); origin = new Point(0.20, originY); }
            else if (tag == "DynamicHub") { content = _dynamicCenter.BuildExpandedCommandHub(_cachedPhoneApps, _lastNotifs, _lastBat, _lyricsOpen, CloseActiveSheet); hAlign = HorizontalAlignment.Center; margin = new Thickness(0, topM, 0, botM); origin = new Point(0.5, originY); }
            else if (tag == "QuickSettings") { content = BuildQuickSettingsSheet(); hAlign = HorizontalAlignment.Right; margin = new Thickness(0, topM, 14, botM); origin = new Point(0.88, originY); }
            else if (tag == "Notifications") { content = BuildNotificationsAndCalendarSheet(); hAlign = HorizontalAlignment.Right; margin = new Thickness(0, topM, 14, botM); origin = new Point(0.92, originY); }

            if (content == null) return;

            _openSheetTag = tag;
            _openSheetOrigin = origin;
            _openSheetSlideY = slideY;
            _morphSheet.HorizontalAlignment = hAlign;
            _morphSheet.VerticalAlignment = isTop ? VerticalAlignment.Top : VerticalAlignment.Bottom;
            _morphSheet.Margin = margin;
            _morphSheet.Child = content;
            _dynamicCenter.SetExpandedHighlight(tag == "DynamicHub");
            LuminaMotion.AnimateCapsuleExpand(_morphSheet, origin, slideY, 240);
        }

        private void CloseActiveSheet()
        {
            if (string.IsNullOrEmpty(_openSheetTag)) return;
            _openSheetTag = "";
            _dynamicCenter.SetExpandedHighlight(false);
            LuminaMotion.AnimateCapsuleCollapse(_morphSheet, _openSheetOrigin, _openSheetSlideY * 0.8, 155, delegate
            {
                if (string.IsNullOrEmpty(_openSheetTag)) _morphSheet.Child = null;
            });
        }

        private void FocusOpenAppByPackage(string pkg)
        {
            if (_handoff.FocusAppWindow(pkg))
            {
                _dynamicCenter.UpdateOpenAppsBubble(_handoff.GetOpenAppWindows());
            }
        }

        private void CloseOpenAppByPackage(string pkg, string label)
        {
            _handoff.CloseAppWindow(pkg);
            ShowToast("✕ " + label, 1.8);
            _dynamicCenter.UpdateOpenAppsBubble(_handoff.GetOpenAppWindows());
        }

        // =========================================================================
        // WIDGET GALLERY SHEET (14 LUMINA WIDGETS + PHASE 4 REAL PHONE WIDGETS!)
        // =========================================================================
        private UIElement BuildFullWidgetGallerySheet()
        {
            bool fa = (_cfg.Lang == "FA");
            StackPanel sp = new StackPanel { Width = 560 };
            sp.Children.Add(_widgetHost.BuildWidgetGalleryContent());

            // Phase 4 Real Phone Widgets Section (SyncFrame Link Companion)
            Border sep = new Border { Height = 1, Background = ThemeTokens.BrushOf("#28FFFFFF"), Margin = new Thickness(4, 10, 4, 8) };
            sp.Children.Add(sep);

            DockPanel compHdr = new DockPanel { Margin = new Thickness(2, 0, 2, 6) };
            bool compOn = _companion.IsConnected;
            string badgeTxt = compOn ? (fa ? "● متصل" : "● Connected") : (fa ? "○ اختیاری" : "○ Optional");
            TextBlock stBadge = new TextBlock { Text = badgeTxt, Foreground = ThemeTokens.BrushOf(compOn ? _t.OkGreen : _t.WarnAmber), FontSize = 9.4, FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(stBadge, Dock.Right);
            compHdr.Children.Add(stBadge);
            compHdr.Children.Add(new TextBlock { Text = fa ? "📱 ویجت‌های واقعی گوشی و آیکون دقیق (SyncFrame Link)" : "📱 Real Phone Widgets & Exact Icons (SyncFrame Link)", Foreground = Brushes.White, FontSize = 11.4, FontWeight = FontWeights.Bold });
            sp.Children.Add(compHdr);

            if (!compOn)
            {
                bool isInstalled = _companion.IsCompanionInstalled;
                string apk = _companion.FindLocalApkPath();

                if (isInstalled)
                {
                    string recTxt = fa
                        ? "برنامه SyncFrame Link روی گوشی نصب است اما فعلاً متصل نیست. برای اتصال مجدد کلیک کن."
                        : "SyncFrame Link is already installed on your phone, currently disconnected. Click to reconnect.";
                    sp.Children.Add(new TextBlock { Text = recTxt, Foreground = ThemeTokens.BrushOf(_t.OnSurfaceVar), FontSize = 9.2, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(2, 0, 2, 7) });

                    StackPanel btnRow = new StackPanel { Orientation = Orientation.Horizontal };
                    Button bRec = UiFactory.CreatePillButton(fa ? "🔄 اتصال مجدد به SyncFrame Link" : "🔄 Reconnect SyncFrame Link", _t.Primary, _t.OnPrimary, 31, 10, 9.4);
                    bRec.Padding = new Thickness(12, 0, 12, 0);
                    bRec.Click += delegate
                    {
                        bRec.IsEnabled = false;
                        bRec.Content = fa ? "در حال اتصال..." : "Connecting...";
                        _companion.StartBridgeAndWakeCompanion();
                    };
                    btnRow.Children.Add(bRec);

                    if (!string.IsNullOrEmpty(apk))
                    {
                        Button bUpd = UiFactory.CreatePillButton(fa ? "⬆ آپدیت APK" : "⬆ Update APK", _t.SurfaceHigh, _t.OnSurface, 31, 10, 9.0);
                        bUpd.Padding = new Thickness(10, 0, 10, 0);
                        bUpd.Margin = new Thickness(6, 0, 0, 0);
                        bUpd.Click += delegate
                        {
                            bUpd.IsEnabled = false;
                            bUpd.Content = fa ? "در حال آپدیت..." : "Updating...";
                            ThreadPool.QueueUserWorkItem(delegate
                            {
                                string msg;
                                _companion.InstallAndStartCompanion(out msg);
                                Dispatcher.BeginInvoke(new Action(delegate { if (!_isClosed) ShowToast(msg, 3.2); }));
                            });
                        };
                        btnRow.Children.Add(bUpd);
                    }
                    sp.Children.Add(btnRow);
                }
                else
                {
                    string infoTxt = !string.IsNullOrEmpty(apk)
                        ? (fa ? "فایل SyncFrameLink.apk پیدا شد! برای نصب اختیاری و دریافت ویجت‌های واقعی و آیکون‌های ۱۰۰٪ دقیق گوشی کلیک کن." : "SyncFrameLink.apk found! Click to install for Real Phone Widgets & 100% exact native app icons.")
                        : (fa ? "برای آوردن ویجت‌های واقعی گوشی و آیکون ۱۰۰٪ دقیق، فایل SyncFrameLink.apk را از GitHub Actions بیلد کرده و در پوشه app/bin/ بگذار." : "Build SyncFrameLink.apk via GitHub Actions and place it in app/bin/ to enable Real Phone Widgets & 100% exact app icons.");
                    sp.Children.Add(new TextBlock { Text = infoTxt, Foreground = ThemeTokens.BrushOf(_t.OnSurfaceVar), FontSize = 9.2, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(2, 0, 2, 7) });

                    if (!string.IsNullOrEmpty(apk))
                    {
                        Button bInst = UiFactory.CreatePillButton(fa ? "⚡ نصب و اتصال SyncFrame Link روی گوشی" : "⚡ Install & Connect SyncFrame Link APK", _t.Primary, _t.OnPrimary, 32, 10, 9.6);
                        bInst.Click += delegate
                        {
                            bInst.IsEnabled = false;
                            bInst.Content = fa ? "در حال نصب..." : "Installing...";
                            ThreadPool.QueueUserWorkItem(delegate
                            {
                                string msg;
                                _companion.InstallAndStartCompanion(out msg);
                                Dispatcher.BeginInvoke(new Action(delegate { if (!_isClosed) ShowToast(msg, 3.2); }));
                            });
                        };
                        sp.Children.Add(bInst);
                    }
                }
            }
            else
            {
                if (!string.IsNullOrEmpty(_companion.WidgetStatusHint) || !_companion.HasOverlayPermission)
                {
                    StackPanel permBanner = new StackPanel { Margin = new Thickness(2, 0, 2, 6) };
                    string hintText = !string.IsNullOrEmpty(_companion.WidgetStatusHint)
                        ? _companion.WidgetStatusHint
                        : (fa ? "برای نمایش زنده ویجت‌های گوشی، مجوز Display Over Other Apps را در SyncFrame Link گوشی فعال کن (یا دکمه زیر را بزن)." : "Enable 'Display Over Other Apps' in SyncFrame Link on phone for live phone widgets (or click Auto-Grant below).");
                    permBanner.Children.Add(new TextBlock { Text = "⚠ " + hintText, Foreground = ThemeTokens.BrushOf(_t.WarnAmber), FontSize = 8.9, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 4) });
                    Button bGrant = UiFactory.CreatePillButton(fa ? "⚡ اعطای خودکار مجوز ویجت‌ها (ADB)" : "⚡ Auto-Grant Widget & Overlay Permissions", _t.PrimaryCont, _t.OnPrimaryCont, 25, 8, 8.6);
                    bGrant.HorizontalAlignment = HorizontalAlignment.Left;
                    bGrant.Padding = new Thickness(10, 0, 10, 0);
                    bGrant.Click += delegate
                    {
                        _companion.GrantCompanionPrivilegesAsync();
                        ShowToast(fa ? "✓ مجوز ویجت‌ها و Overlay از ADB ارسال شد" : "✓ Granted Widget & Overlay permissions via ADB", 2.6);
                    };
                    permBanner.Children.Add(bGrant);
                    sp.Children.Add(permBanner);
                }
                List<CompanionPhoneWidgetInfo> wids = _companion.AvailablePhoneWidgets;
                if (wids.Count == 0)
                {
                    StackPanel waitRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4) };
                    waitRow.Children.Add(new TextBlock { Text = fa ? "در حال دریافت لیست ویجت‌های گوشی..." : "Loading installed phone widgets...", Foreground = ThemeTokens.BrushOf(_t.OnSurfaceVar), FontSize = 9.4, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) });
                    Button bRetryW = UiFactory.CreatePillButton(fa ? "🔄 دریافت مجدد" : "🔄 Retry", _t.PrimaryCont, _t.OnPrimaryCont, 24, 8, 8.6);
                    bRetryW.Padding = new Thickness(9, 0, 9, 0);
                    bRetryW.Click += delegate { _companion.RequestRefreshWidgetsCatalog(); };
                    waitRow.Children.Add(bRetryW);
                    sp.Children.Add(waitRow);
                }
                else
                {
                    WrapPanel pwGrid = new WrapPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
                    for (int i = 0; i < wids.Count; i++)
                    {
                        CompanionPhoneWidgetInfo wi = wids[i];
                        StackPanel pwSp = new StackPanel();
                        Border prevBox = new Border
                        {
                            Height = 62,
                            CornerRadius = new CornerRadius(10),
                            Background = ThemeTokens.BrushOf("#2A080E1C"),
                            BorderBrush = ThemeTokens.BrushOf("#22FFFFFF"),
                            BorderThickness = new Thickness(0.8),
                            Margin = new Thickness(0, 0, 0, 5),
                            ClipToBounds = true,
                            Child = VectorIcons.Create("Widgets", 22, _t.Primary)
                        };
                        if (wi.PreviewPngBytes != null && wi.PreviewPngBytes.Length > 64)
                        {
                            try
                            {
                                using (MemoryStream ms = new MemoryStream(wi.PreviewPngBytes))
                                {
                                    BitmapImage pbi = new BitmapImage();
                                    pbi.BeginInit(); pbi.CacheOption = BitmapCacheOption.OnLoad; pbi.DecodePixelWidth = 170; pbi.StreamSource = ms; pbi.EndInit(); pbi.Freeze();
                                    prevBox.Child = new Image { Source = pbi, Stretch = Stretch.Uniform, Margin = new Thickness(3) };
                                }
                            }
                            catch { }
                        }
                        pwSp.Children.Add(prevBox);
                        pwSp.Children.Add(new TextBlock { Text = wi.Label, Foreground = Brushes.White, FontSize = 9.2, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
                        string subLbl = !string.IsNullOrEmpty(wi.AppName) ? wi.AppName : (wi.MinWidthDp + "×" + wi.MinHeightDp + "dp");
                        pwSp.Children.Add(new TextBlock { Text = subLbl, Foreground = ThemeTokens.BrushOf(_t.Primary), FontSize = 7.8, TextTrimming = TextTrimming.CharacterEllipsis });

                        Border pwCard = new Border
                        {
                            Width = 170, Margin = new Thickness(4), Padding = new Thickness(6),
                            CornerRadius = new CornerRadius(13), Background = ThemeTokens.BrushOf(_t.SurfaceCont),
                            BorderBrush = ThemeTokens.BrushOf("#30FFFFFF"), BorderThickness = new Thickness(0.9),
                            Cursor = Cursors.Hand, Child = pwSp
                        };
                        LuminaMotion.AttachInteractiveSpring(pwCard, 1.03, 0.96);
                        pwCard.MouseLeftButtonUp += delegate { PinRealPhoneWidget(wi); CloseActiveSheet(); };
                        pwGrid.Children.Add(pwCard);
                    }
                    sp.Children.Add(new ScrollViewer { MaxHeight = 200, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = pwGrid });
                }
            }

            return sp;
        }

        private void PinRealPhoneWidget(CompanionPhoneWidgetInfo wi)
        {
            if (wi == null) return;
            if (_cfg.DexPhoneWidgets == null) _cfg.DexPhoneWidgets = new List<DexPhoneWidgetPin>();
            int nextId = 1001 + new Random().Next(1, 8000);
            DexPhoneWidgetPin pin = new DexPhoneWidgetPin
            {
                WidgetId = nextId,
                Provider = wi.Provider,
                Label = wi.Label,
                X = 450,
                Y = 170,
                W = Math.Max(220, Math.Min(380, wi.MinWidthDp * 1.15)),
                H = Math.Max(110, Math.Min(280, wi.MinHeightDp * 1.15))
            };
            _cfg.DexPhoneWidgets.Add(pin);
            ConfigStore.SaveAtomic(_cfgPath, _cfg);
            RebuildDesktopCanvas(false);
            _companion.RequestWidgetBind(pin.WidgetId, pin.Provider, (int)pin.W, (int)pin.H);
            ShowToast("📱 " + pin.Label, 2.2);
        }

        // =========================================================================
        // INLINE MORPHED ANDROID-STYLE APP DRAWER
        // =========================================================================
        private UIElement BuildInlineAppDrawerSheet()
        {
            bool fa = (_cfg.Lang == "FA");
            string filterTab = "User";

            Grid root = new Grid { Width = 548, Height = 492, FlowDirection = AppStrings.Dir(_cfg.Lang) };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            Grid hdr = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            StackPanel hL = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            hL.Children.Add(new Border { Width = 28, Height = 28, CornerRadius = new CornerRadius(9), Background = ThemeTokens.BrushOf(_t.PrimaryCont), Margin = new Thickness(0, 0, 8, 0), Child = VectorIcons.Create("Apps", 14, _t.OnPrimaryCont) });
            hL.Children.Add(new TextBlock { Text = fa ? "همه برنامه‌های گوشی" : "All Phone Apps", Foreground = Brushes.White, FontSize = 13.6, FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center });
            hdr.Children.Add(hL);

            StackPanel hR = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            TextBlock txtCnt = new TextBlock { Text = "...", Foreground = ThemeTokens.BrushOf(_t.Primary), FontSize = 9.6, FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
            Button bRef = UiFactory.CreateIconButton("Refresh", 12, _t.Primary, _t.SurfaceHigh, 26, fa ? "اسکن مجدد اپ‌ها و آیکون‌ها" : "Rescan Phone Apps & Icons");
            bRef.Margin = new Thickness(0, 0, 4, 0);
            Button bCl = UiFactory.CreateIconButton("Close", 10, _t.OnErrCont, _t.ErrCont, 26);
            bCl.Click += delegate { CloseActiveSheet(); };
            hR.Children.Add(txtCnt); hR.Children.Add(bRef); hR.Children.Add(bCl);
            hdr.Children.Add(hR);
            Grid.SetRow(hdr, 0); root.Children.Add(hdr);

            TextBox txtSearch = UiFactory.CreateTextBox(_t, 34, 11.6);
            txtSearch.Margin = new Thickness(0, 0, 0, 8);
            Grid.SetRow(txtSearch, 1); root.Children.Add(txtSearch);

            Grid tabGrid = new Grid();
            for (int c = 0; c < 3; c++) { tabGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }); if (c < 2) tabGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(4) }); }
            Button bU = UiFactory.CreatePillButton(fa ? "برنامه‌های کاربر" : "User Apps", _t.PrimaryCont, _t.OnPrimaryCont, 26, 9, 9.4);
            Button bP = UiFactory.CreatePillButton(fa ? "پین‌شده‌ها ★" : "Pinned ★", "Transparent", _t.OnSurfaceVar, 26, 9, 9.4);
            Button bA = UiFactory.CreatePillButton(fa ? "همه (+سیستمی)" : "All (+System)", "Transparent", _t.OnSurfaceVar, 26, 9, 9.4);
            Grid.SetColumn(bU, 0); Grid.SetColumn(bP, 2); Grid.SetColumn(bA, 4);
            tabGrid.Children.Add(bU); tabGrid.Children.Add(bP); tabGrid.Children.Add(bA);
            // FIX: Set Grid.Row on the outer Border (not tabGrid!) so Filter Tabs never overlap the Header!
            Border tabBorder = new Border { Background = ThemeTokens.BrushOf(_t.SurfaceLow), CornerRadius = new CornerRadius(11), Padding = new Thickness(3), Margin = new Thickness(0, 0, 0, 8), Child = tabGrid };
            Grid.SetRow(tabBorder, 2);
            root.Children.Add(tabBorder);

            WrapPanel gridPanel = new WrapPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
            ScrollViewer sv = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = gridPanel };
            Border gridBox = new Border { Background = ThemeTokens.BrushOf(_t.SurfaceLow), CornerRadius = new CornerRadius(16), Padding = new Thickness(6, 8, 6, 8), Child = sv };
            Grid.SetRow(gridBox, 3); root.Children.Add(gridBox);

            Action<bool> renderGrid = delegate(bool anim)
            {
                gridPanel.Children.Clear();
                string q = (txtSearch.Text ?? "").Trim().ToLowerInvariant();
                int shown = 0;
                for (int i = 0; i < _cachedPhoneApps.Count; i++)
                {
                    PhoneAppEntry app = _cachedPhoneApps[i];
                    if (filterTab == "User" && app.IsSystem) continue;
                    if (filterTab == "Pinned" && !app.IsPinned) continue;
                    if (q.Length > 0 && app.Name.ToLowerInvariant().IndexOf(q) < 0 && app.PackageName.ToLowerInvariant().IndexOf(q) < 0) continue;

                    shown++;
                    if (shown > 160) break;
                    PhoneAppEntry capApp = app;

                    StackPanel sp = new StackPanel { Width = 84, HorizontalAlignment = HorizontalAlignment.Center };
                    Border sq = BuildAppSquircleVisual(capApp.PackageName, capApp.Name, capApp.Initials);
                    sp.Children.Add(sq);
                    sp.Children.Add(new TextBlock
                    {
                        Text = capApp.Name, Foreground = Brushes.White, FontSize = 10.0, FontWeight = FontWeights.Medium,
                        TextAlignment = TextAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, MaxHeight = 26, Margin = new Thickness(2, 5, 2, 0)
                    });

                    Button bPinDesk = UiFactory.CreatePillButton(fa ? "+ دسکتاپ" : "+ Desk", _t.PrimaryCont, _t.OnPrimaryCont, 18, 7, 7.6);
                    bPinDesk.Padding = new Thickness(6, 0, 6, 0); bPinDesk.Margin = new Thickness(0, 3, 0, 0); bPinDesk.Opacity = 0.0;
                    bPinDesk.Click += delegate(object s, RoutedEventArgs e)
                    {
                        e.Handled = true;
                        _cfg.PinAppToDexDesktop(capApp.PackageName, capApp.Name);
                        ConfigStore.SaveAtomic(_cfgPath, _cfg);
                        RebuildDesktopCanvas(false);
                        bPinDesk.Content = "✓"; bPinDesk.Background = ThemeTokens.BrushOf(_t.OkGreen); bPinDesk.Foreground = ThemeTokens.BrushOf("#FF08101A");
                        ShowToast((fa ? "✓ به دسکتاپ اضافه شد: " : "✓ Added to Desktop: ") + capApp.Name, 2.2);
                    };
                    sp.Children.Add(bPinDesk);

                    Border tile = new Border { Width = 92, Padding = new Thickness(3, 6, 3, 4), Margin = new Thickness(3), CornerRadius = new CornerRadius(14), Background = Brushes.Transparent, Cursor = Cursors.Hand, ToolTip = capApp.Name + "\n" + capApp.PackageName, Child = sp };
                    tile.MouseEnter += delegate { tile.Background = ThemeTokens.BrushOf("#28FFFFFF"); bPinDesk.Opacity = 1.0; };
                    tile.MouseLeave += delegate { tile.Background = Brushes.Transparent; bPinDesk.Opacity = 0.0; };
                    LuminaMotion.AttachInteractiveSpring(tile, 1.045, 0.94);

                    tile.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
                    {
                        if (GlassWindowHelper.IsInteractiveSource(e.OriginalSource as DependencyObject)) return;
                        CloseActiveSheet();
                        OnWindowsNotificationClicked(capApp.PackageName, capApp.Name);
                    };
                    tile.MouseRightButtonUp += delegate(object s, MouseButtonEventArgs e)
                    {
                        e.Handled = true;
                        StackPanel appCtx = new StackPanel { Width = 228 };
                        AddCtxBtn(appCtx, fa ? "🖥 باز کردن در حالت دسکتاپ عریض" : "🖥 Open in Desktop Wide Window", delegate
                        {
                            _cfg.DexAppWindowModes[capApp.PackageName] = "Desktop";
                            ConfigStore.SaveAtomic(_cfgPath, _cfg);
                            CloseActiveSheet();
                            OnWindowsNotificationClicked(capApp.PackageName, capApp.Name);
                        });
                        AddCtxBtn(appCtx, fa ? "📱 باز کردن در حالت گوشی عمودی" : "📱 Open in Portrait Phone Window", delegate
                        {
                            _cfg.DexAppWindowModes[capApp.PackageName] = "Portrait";
                            ConfigStore.SaveAtomic(_cfgPath, _cfg);
                            CloseActiveSheet();
                            OnWindowsNotificationClicked(capApp.PackageName, capApp.Name);
                        });
                        AddCtxBtn(appCtx, fa ? "📌 افزودن به صفحه دسکتاپ" : "📌 Add Shortcut to Desktop", delegate
                        {
                            _cfg.PinAppToDexDesktop(capApp.PackageName, capApp.Name);
                            ConfigStore.SaveAtomic(_cfgPath, _cfg);
                            RebuildDesktopCanvas(false);
                        });
                        ShowContextPopupAt(appCtx, e.GetPosition(this));
                    };
                    gridPanel.Children.Add(tile);
                }
                txtCnt.Text = shown + (fa ? " اپ" : " apps");
                if (anim && shown > 0) LuminaMotion.AnimateStaggeredChildren(gridPanel, 10, 24);
            };

            Action<string> switchTab = delegate(string tab)
            {
                filterTab = tab;
                bU.Background = ThemeTokens.BrushOf(tab == "User" ? _t.PrimaryCont : "Transparent"); bU.Foreground = ThemeTokens.BrushOf(tab == "User" ? _t.OnPrimaryCont : _t.OnSurfaceVar);
                bP.Background = ThemeTokens.BrushOf(tab == "Pinned" ? _t.PrimaryCont : "Transparent"); bP.Foreground = ThemeTokens.BrushOf(tab == "Pinned" ? _t.OnPrimaryCont : _t.OnSurfaceVar);
                bA.Background = ThemeTokens.BrushOf(tab == "All" ? _t.PrimaryCont : "Transparent"); bA.Foreground = ThemeTokens.BrushOf(tab == "All" ? _t.OnPrimaryCont : _t.OnSurfaceVar);
                renderGrid(true);
            };
            bU.Click += delegate { switchTab("User"); };
            bP.Click += delegate { switchTab("Pinned"); };
            bA.Click += delegate { switchTab("All"); };
            txtSearch.TextChanged += delegate { renderGrid(false); };

            Action<bool> loadList = delegate(bool force)
            {
                txtCnt.Text = fa ? "اسکن..." : "Scanning...";
                if (force && _companion.IsConnected) _companion.SendCommand("get_apps_icons", null);
                ThreadPool.QueueUserWorkItem(delegate
                {
                    List<PhoneAppEntry> list = _appReg.DiscoverApps(_target, _cfg.PinnedApps, force);
                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        if (_isClosed) return;
                        _cachedPhoneApps = list ?? new List<PhoneAppEntry>();
                        renderGrid(true);
                    }));
                });
            };
            bRef.Click += delegate { loadList(true); };

            if (_cachedPhoneApps.Count > 0) renderGrid(true);
            else loadList(false);

            return root;
        }

        private Border BuildAppSquircleVisual(string packageName, string appName, string initials)
        {
            string accent = AppConfig.PickAppAccentHex(packageName);
            string fbKey = DexAppIconService.GetBrandedFallbackIconKey(packageName, appName);
            UIElement fbVisual = !string.IsNullOrEmpty(fbKey)
                ? (UIElement)VectorIcons.Create(fbKey, 23, "#FFFFFFFF", 1.85)
                : new TextBlock { Text = initials, Foreground = Brushes.White, FontSize = 17, FontWeight = FontWeights.Bold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };

            Border sq = new Border
            {
                Width = 50, Height = 50, CornerRadius = new CornerRadius(15),
                Background = MakePresetBrush(accent, ColorMath.SetAlpha(accent, "D8"), "#CC0F172A"),
                BorderBrush = ThemeTokens.BrushOf("#50FFFFFF"), BorderThickness = new Thickness(0.9),
                HorizontalAlignment = HorizontalAlignment.Center,
                Effect = new DropShadowEffect { Color = Colors.Black, BlurRadius = 10, ShadowDepth = 2, Opacity = 0.36 },
                Child = fbVisual
            };

            ImageSource cached = _iconSvc.TryGetCachedIcon(packageName);
            if (cached != null)
            {
                sq.Child = null;
                sq.Background = new ImageBrush { ImageSource = cached, Stretch = Stretch.UniformToFill, AlignmentX = AlignmentX.Center, AlignmentY = AlignmentY.Center };
            }
            else if (!_companion.IsConnected)
            {
                Border capSq = sq;
                _iconSvc.RequestIconAsync(_target, packageName, delegate(ImageSource img)
                {
                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        if (_isClosed || img == null) return;
                        capSq.Child = null;
                        capSq.Background = new ImageBrush { ImageSource = img, Stretch = Stretch.UniformToFill, AlignmentX = AlignmentX.Center, AlignmentY = AlignmentY.Center };
                        LuminaMotion.AnimateCrossFade(capSq, 180);
                    }));
                });
            }
            return sq;
        }

        // =========================================================================
        // WALLPAPER, QUICK SETTINGS (TOP/BOTTOM DOCK + DPI + AUDIO ROUTE) & NOTIFS
        // =========================================================================
        private void OnGlobalChromaticPaletteChanged(ChromaticPaletteEventArgs args)
        {
            if (_isClosed || args == null) return;
            ApplyLiveChromaticMood(args.PrimaryHex, args.SecondaryHex, args.IsPlaying);
        }

        private void ApplyLiveChromaticMood(string primaryHex, string secondaryHex, bool isPlaying)
        {
            if (_isClosed) return;
            string pHex = _cfg.GlobalMusicColorSync ? primaryHex : ColorMath.ClampForUiContrast(_cfg.SeedHex);
            string sHex = _cfg.GlobalMusicColorSync ? secondaryHex : ColorMath.ComplementaryHex(pHex, 42.0);

            // Update live ThemeTokens so ALL buttons, widgets & morphing sheets follow the album cover!
            _t = ThemeTokens.FromConfig(_cfg, pHex);
            if (_glassAtmosphere != null) _glassAtmosphere.SetPalette(pHex, sHex, isPlaying);
            if (_dynamicCenter != null) _dynamicCenter.ApplyChromaticAccent(pHex, sHex);
            if (_widgetHost != null) _widgetHost.ApplyChromaticAccent(pHex, sHex, _t);
            if (_handoff != null) _handoff.UpdateAllChildWindowBorders(pHex);

            try
            {
                byte pr, pg, pb, sr, sg, sb;
                ColorMath.ParseRgb(pHex, out pr, out pg, out pb);
                ColorMath.ParseRgb(sHex, out sr, out sg, out sb);
                LinearGradientBrush capRim = new LinearGradientBrush(
                    Color.FromArgb(0x96, pr, pg, pb),
                    Color.FromArgb(0x4C, sr, sg, sb),
                    new Point(0, 0), new Point(1, 1));
                capRim.Freeze();
                _leftCapsule.BorderBrush = capRim;
                _rightCapsule.BorderBrush = capRim;
                _morphSheet.BorderBrush = capRim;

                // Recolor Left "Apps" primary pill & Right "ScreenOff" pill live!
                if (_tbBtnAllApps != null)
                {
                    _tbBtnAllApps.Background = ThemeTokens.BrushOf(_t.Primary);
                    _tbBtnAllApps.Foreground = ThemeTokens.BrushOf(_t.OnPrimary);
                    if (_tbAllAppsSp != null && _tbAllAppsSp.Children.Count >= 2)
                    {
                        _tbAllAppsSp.Children[0] = VectorIcons.Create("Apps", 14, _t.OnPrimary);
                        TextBlock lbl = _tbAllAppsSp.Children[1] as TextBlock;
                        if (lbl != null) lbl.Foreground = ThemeTokens.BrushOf(_t.OnPrimary);
                    }
                }
                if (_tbBtnScreen != null && _phoneScreenOff)
                {
                    _tbBtnScreen.Background = ThemeTokens.BrushOf(_t.Primary);
                    _tbBtnScreen.Content = VectorIcons.Create("ScreenOff", 14, _t.OnPrimary);
                }

                // Refresh currently open morphing sheet (except Apps while user is typing in search)
                if (!string.IsNullOrEmpty(_openSheetTag) && _openSheetTag != "Apps")
                {
                    if (_openSheetTag == "QuickSettings") _morphSheet.Child = BuildQuickSettingsSheet();
                    else if (_openSheetTag == "Notifications") _morphSheet.Child = BuildNotificationsAndCalendarSheet();
                    else if (_openSheetTag == "Wallpaper") _morphSheet.Child = BuildWallpaperSheet();
                    else if (_openSheetTag == "Widgets") _morphSheet.Child = BuildFullWidgetGallerySheet();
                }
            }
            catch { }

            if (string.Equals(_cfg.DexWallpaper, "MONET", StringComparison.OrdinalIgnoreCase))
            {
                ApplyWallpaper();
            }
        }

        private UIElement BuildWallpaperSheet()
        {
            bool fa = (_cfg.Lang == "FA");
            StackPanel sp = new StackPanel { Width = 446 };
            sp.Children.Add(new TextBlock { Text = fa ? "🖼 استودیوی پس‌زمینه و نورپردازی شیشه‌ای Lumina" : "🖼 Lumina Glass Wallpaper & Chromatic Studio", Foreground = Brushes.White, FontSize = 13.4, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 3) });
            sp.Children.Add(new TextBlock { Text = fa ? "۳ پس‌زمینه شیشه‌ای اختصاصی با واکنش زنده به رنگ کاور موزیک" : "3 Bespoke Dark-Glass Wallpapers engineered for live cover-art light refraction", Foreground = ThemeTokens.BrushOf(_t.OnSurfaceVar), FontSize = 9.0, Margin = new Thickness(0, 0, 0, 9) });

            // 3 Flagship Glassmorphic Wallpapers with Real Visual Thumbnails!
            Grid flagship = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            for (int c = 0; c < 3; c++) { flagship.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }); if (c < 2) flagship.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(7) }); }

            string[,] heroWps = new string[,]
            {
                { "DEFAULT",       "dex_wp_logo.png",    fa ? "لوگوی شیشه‌ای" : "SyncFrame Glass" },
                { "GLASS_ROSE",    "dex_wp_rose.jpg",    fa ? "برگ گل رز" : "Crystal Rose" },
                { "GLASS_FEATHER", "dex_wp_feather.jpg", fa ? "پر پرنده" : "Glass Feather" }
            };
            for (int i = 0; i < 3; i++)
            {
                string key = heroWps[i, 0];
                string file = heroWps[i, 1];
                string lbl = heroWps[i, 2];
                bool act = string.Equals(_cfg.DexWallpaper, key, StringComparison.OrdinalIgnoreCase) ||
                           (key == "DEFAULT" && string.Equals(_cfg.DexWallpaper, "SYNCFRAME_LOGO", StringComparison.OrdinalIgnoreCase));

                StackPanel cardSp = new StackPanel();
                Border thumb = new Border
                {
                    Height = 76,
                    CornerRadius = new CornerRadius(11),
                    Background = ThemeTokens.BrushOf("#FF080D1A"),
                    ClipToBounds = true,
                    Margin = new Thickness(0, 0, 0, 5)
                };
                string fp = Path.Combine(_baseDir, "assets", file);
                if (File.Exists(fp))
                {
                    try
                    {
                        BitmapImage bi = new BitmapImage();
                        bi.BeginInit(); bi.CacheOption = BitmapCacheOption.OnLoad; bi.DecodePixelWidth = 220;
                        bi.UriSource = new Uri(fp, UriKind.Absolute); bi.EndInit(); bi.Freeze();
                        thumb.Background = new ImageBrush { ImageSource = bi, Stretch = Stretch.UniformToFill, AlignmentX = AlignmentX.Center, AlignmentY = AlignmentY.Center };
                    }
                    catch { }
                }
                cardSp.Children.Add(thumb);
                cardSp.Children.Add(new TextBlock { Text = (act ? "✓ " : "") + lbl, Foreground = Brushes.White, FontSize = 9.4, FontWeight = act ? FontWeights.Bold : FontWeights.SemiBold, TextAlignment = TextAlignment.Center });

                Border card = new Border
                {
                    Padding = new Thickness(5, 5, 5, 6),
                    CornerRadius = new CornerRadius(14),
                    Background = ThemeTokens.BrushOf(act ? "#442563EB" : _t.SurfaceCont),
                    BorderBrush = ThemeTokens.BrushOf(act ? _t.Primary : "#34FFFFFF"),
                    BorderThickness = new Thickness(act ? 1.4 : 0.9),
                    Cursor = Cursors.Hand,
                    Child = cardSp
                };
                LuminaMotion.AttachInteractiveSpring(card, 1.03, 0.96);
                card.MouseLeftButtonUp += delegate
                {
                    _cfg.DexWallpaper = key;
                    ConfigStore.SaveAtomic(_cfgPath, _cfg);
                    ApplyWallpaper();
                    _morphSheet.Child = BuildWallpaperSheet();
                };
                Grid.SetColumn(card, i * 2);
                flagship.Children.Add(card);
            }
            sp.Children.Add(flagship);

            // Studio Gradients + Classic Azure Bloom
            Grid presets = new Grid { Margin = new Thickness(0, 0, 0, 9) };
            for (int c = 0; c < 3; c++) { presets.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }); if (c < 2) presets.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) }); }
            presets.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            presets.RowDefinitions.Add(new RowDefinition { Height = new GridLength(6) });
            presets.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            string[,] pList = new string[,]
            {
                { "AZURE_BLOOM", fa ? "گل آبی کلاسیک" : "Azure Bloom" },
                { "AURORA",      fa ? "شفق لومینا" : "Lumina Aurora" },
                { "EMERALD",     fa ? "ابریشم زمردی" : "Emerald Silk" },
                { "SUNSET",      fa ? "افق غروب" : "Sunset Horizon" },
                { "OBSIDIAN",    fa ? "شیشه تیره" : "Obsidian Glass" },
                { "MONET",       fa ? "هم‌رنگ موزیک/تم" : "Live Music Monet" }
            };
            for (int i = 0; i < 6; i++)
            {
                string key = pList[i, 0];
                bool act = string.Equals(_cfg.DexWallpaper, key, StringComparison.OrdinalIgnoreCase);
                Button b = UiFactory.CreatePillButton(pList[i, 1], act ? _t.Primary : _t.SurfaceHigh, act ? _t.OnPrimary : _t.OnSurface, 29, 10, 9.2);
                b.Click += delegate { _cfg.DexWallpaper = key; ConfigStore.SaveAtomic(_cfgPath, _cfg); ApplyWallpaper(); _morphSheet.Child = BuildWallpaperSheet(); };
                Grid.SetRow(b, (i / 3) * 2); Grid.SetColumn(b, (i % 3) * 2);
                presets.Children.Add(b);
            }
            sp.Children.Add(presets);

            Button bCustom = UiFactory.CreatePillButton(fa ? "📁 انتخاب عکس دلخواه از کامپیوتر..." : "📁 Choose Custom Image from PC...", _t.PrimaryCont, _t.OnPrimaryCont, 32, 11, 9.8);
            bCustom.Margin = new Thickness(0, 0, 0, 10);
            bCustom.Click += delegate
            {
                OpenFileDialog ofd = new OpenFileDialog { Filter = "Images (*.jpg;*.jpeg;*.png;*.bmp;*.webp)|*.jpg;*.jpeg;*.png;*.bmp;*.webp|All Files (*.*)|*.*" };
                if (ofd.ShowDialog() == true && File.Exists(ofd.FileName))
                {
                    _cfg.DexWallpaper = ofd.FileName;
                    ConfigStore.SaveAtomic(_cfgPath, _cfg);
                    ApplyWallpaper();
                    CloseActiveSheet();
                }
            };
            sp.Children.Add(bCustom);

            // Stage 2 Chromatic & Glass Light Motion Toggles!
            CheckBox chkMusicSync = UiFactory.CreateToggleSwitch(_t, fa ? "🎵 هماهنگی رنگ کل برنامه با کاور موزیک" : "🎵 Sync Entire App Colors with Music Cover", _cfg.GlobalMusicColorSync, true);
            chkMusicSync.Margin = new Thickness(0, 0, 0, 4);
            chkMusicSync.Click += delegate
            {
                _cfg.GlobalMusicColorSync = (chkMusicSync.IsChecked == true);
                ConfigStore.SaveAtomic(_cfgPath, _cfg);
                if (!_cfg.GlobalMusicColorSync) GlobalChromaticSyncService.ResetToThemeSeed(_cfg);
                else ApplyLiveChromaticMood(GlobalChromaticSyncService.EffectiveSeedHex(_cfg), GlobalChromaticSyncService.EffectiveSecondaryHex(_cfg), GlobalChromaticSyncService.IsMusicPlaying);
            };
            sp.Children.Add(chkMusicSync);

            CheckBox chkLightMotion = UiFactory.CreateToggleSwitch(_t, fa ? "✨ حرکت آرام نور شیشه‌ای روی پس‌زمینه" : "✨ Animated Glass Light Caustics on Wallpaper", _cfg.DexGlassLightMotion, true);
            chkLightMotion.Margin = new Thickness(0, 0, 0, 8);
            chkLightMotion.Click += delegate
            {
                _cfg.DexGlassLightMotion = (chkLightMotion.IsChecked == true);
                ConfigStore.SaveAtomic(_cfgPath, _cfg);
                if (_glassAtmosphere != null) _glassAtmosphere.SetMotionEnabled(_cfg.DexGlassLightMotion);
            };
            sp.Children.Add(chkLightMotion);

            sp.Children.Add(new TextBlock { Text = fa ? "تیرگی ملایم پس‌زمینه (خوانایی بیشتر آیکون‌ها)" : "Wallpaper Dimmer", Foreground = ThemeTokens.BrushOf(_t.OnSurfaceVar), FontSize = 9.4, Margin = new Thickness(2, 0, 0, 3) });
            Slider sDim = new Slider { Minimum = 0.0, Maximum = 0.65, Value = _cfg.DexWallpaperDim, Style = UiFactory.BuildSlimSliderStyle(_t) };
            sDim.ValueChanged += delegate { _cfg.DexWallpaperDim = Math.Round(sDim.Value, 2); _wallpaperDimLayer.Opacity = _cfg.DexWallpaperDim; ConfigStore.SaveAtomic(_cfgPath, _cfg); };
            sp.Children.Add(sDim);
            return sp;
        }

        private UIElement BuildQuickSettingsSheet()
        {
            bool fa = (_cfg.Lang == "FA");
            StackPanel sp = new StackPanel { Width = 354 };
            sp.Children.Add(new TextBlock { Text = fa ? "⚙ تنظیمات سریع گوشی و Lumina DeX" : "⚙ Phone & Lumina Quick Controls", Foreground = Brushes.White, FontSize = 12.6, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 8) });

            // 1. Hardware Toggles
            Grid toggles = new Grid { Margin = new Thickness(0, 0, 0, 9) };
            for (int c = 0; c < 4; c++) { toggles.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }); if (c < 3) toggles.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(5) }); }
            Button bScr = UiFactory.CreatePillButton(_phoneScreenOff ? (fa ? "🌙 خاموش" : "🌙 Off") : (fa ? "☀ صفحه" : "☀ Screen"), _phoneScreenOff ? _t.Primary : _t.SurfaceHigh, _phoneScreenOff ? _t.OnPrimary : _t.OnSurface, 31, 10, 9.0);
            bScr.Click += delegate { TogglePhoneScreenPower(); _morphSheet.Child = BuildQuickSettingsSheet(); };
            Button bW = UiFactory.CreatePillButton("Wi-Fi", _lastQs.WifiOn ? _t.Primary : _t.SurfaceHigh, _lastQs.WifiOn ? _t.OnPrimary : _t.OnSurface, 31, 10, 9.2);
            bW.Click += delegate { _lastQs.WifiOn = !_lastQs.WifiOn; _qsSvc.SetWifi(_target, _lastQs.WifiOn); PushSnapshotToWidgets(); _morphSheet.Child = BuildQuickSettingsSheet(); };
            Button bB = UiFactory.CreatePillButton("BT", _lastQs.BluetoothOn ? _t.Primary : _t.SurfaceHigh, _lastQs.BluetoothOn ? _t.OnPrimary : _t.OnSurface, 31, 10, 9.2);
            bB.Click += delegate { _lastQs.BluetoothOn = !_lastQs.BluetoothOn; _qsSvc.SetBluetooth(_target, _lastQs.BluetoothOn); PushSnapshotToWidgets(); _morphSheet.Child = BuildQuickSettingsSheet(); };
            Button bD = UiFactory.CreatePillButton("DND", _lastQs.DndOn ? _t.Primary : _t.SurfaceHigh, _lastQs.DndOn ? _t.OnPrimary : _t.OnSurface, 31, 10, 9.2);
            bD.Click += delegate { _lastQs.DndOn = !_lastQs.DndOn; _qsSvc.SetDnd(_target, _lastQs.DndOn); PushSnapshotToWidgets(); _morphSheet.Child = BuildQuickSettingsSheet(); };
            Grid.SetColumn(bScr, 0); Grid.SetColumn(bW, 2); Grid.SetColumn(bB, 4); Grid.SetColumn(bD, 6);
            toggles.Children.Add(bScr); toggles.Children.Add(bW); toggles.Children.Add(bB); toggles.Children.Add(bD);
            sp.Children.Add(toggles);

            // 2. 3-Capsule Dock Position (Bottom vs Top!)
            sp.Children.Add(new TextBlock { Text = fa ? "📍 مکان کپسول‌های تسک‌بار DeX" : "📍 Floating Capsules Position", Foreground = ThemeTokens.BrushOf(_t.OnSurfaceVar), FontSize = 9.2, Margin = new Thickness(0, 0, 0, 4) });
            Grid posGrid = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            posGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            posGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
            posGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            bool isTop = string.Equals(_cfg.DexWorkspaceDockPos, "Top", StringComparison.OrdinalIgnoreCase);
            Button bBot = UiFactory.CreatePillButton(fa ? "⬇ پایین صفحه" : "⬇ Bottom", !isTop ? _t.PrimaryCont : _t.SurfaceHigh, !isTop ? _t.OnPrimaryCont : _t.OnSurface, 28, 9, 9.2);
            bBot.Click += delegate { _cfg.DexWorkspaceDockPos = "Bottom"; ConfigStore.SaveAtomic(_cfgPath, _cfg); CloseActiveSheet(); ApplyDockPosition(true); };
            Button bTop = UiFactory.CreatePillButton(fa ? "⬆ بالای صفحه" : "⬆ Top", isTop ? _t.PrimaryCont : _t.SurfaceHigh, isTop ? _t.OnPrimaryCont : _t.OnSurface, 28, 9, 9.2);
            bTop.Click += delegate { _cfg.DexWorkspaceDockPos = "Top"; ConfigStore.SaveAtomic(_cfgPath, _cfg); CloseActiveSheet(); ApplyDockPosition(true); };
            Grid.SetColumn(bBot, 0); Grid.SetColumn(bTop, 2);
            posGrid.Children.Add(bBot); posGrid.Children.Add(bTop);
            sp.Children.Add(posGrid);

            // 3. App Window Desktop Density (DPI) — fixes Telegram showing 5 vs 12+ chat rows!
            sp.Children.Add(new TextBlock { Text = fa ? "🖥 تراکم نمایش اپ‌ها (DPI کمتر = ردیف‌های بیشتر مثل دسکتاپ)" : "🖥 App Window Density (Lower DPI = More Rows like Desktop)", Foreground = ThemeTokens.BrushOf(_t.OnSurfaceVar), FontSize = 9.0, Margin = new Thickness(0, 0, 0, 4) });
            Grid dpiGrid = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            int[] dpis = new int[] { 120, 140, 160, 200, 240 };
            for (int c = 0; c < 5; c++) { dpiGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }); if (c < 4) dpiGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(4) }); }
            for (int i = 0; i < 5; i++)
            {
                int val = dpis[i];
                bool act = (_cfg.DexAppDpi == val);
                Button bd = UiFactory.CreatePillButton(val + " DPI", act ? _t.PrimaryCont : _t.SurfaceHigh, act ? _t.OnPrimaryCont : _t.OnSurface, 26, 9, 8.8);
                bd.Click += delegate { _cfg.DexAppDpi = val; ConfigStore.SaveAtomic(_cfgPath, _cfg); ShowToast("App Density: " + val + " DPI", 1.8); _morphSheet.Child = BuildQuickSettingsSheet(); };
                Grid.SetColumn(bd, i * 2); dpiGrid.Children.Add(bd);
            }
            sp.Children.Add(dpiGrid);

            // 4. Audio Output Route + Restart Audio Stream Button
            sp.Children.Add(new TextBlock { Text = fa ? "🎧 مسیر پخش صدای DeX" : "🎧 DeX Audio Output Route", Foreground = ThemeTokens.BrushOf(_t.OnSurfaceVar), FontSize = 9.2, Margin = new Thickness(0, 0, 0, 4) });
            Grid audGrid = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            for (int c = 0; c < 3; c++) { audGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }); if (c < 2) audGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(5) }); }
            string[] routes = new string[] { "PC", "Phone", "Both" };
            string[] rLbls = fa ? new string[] { "💻 کامپیوتر", "📱 گوشی", "🔊 هر دو" } : new string[] { "💻 PC", "📱 Phone", "🔊 Both" };
            for (int i = 0; i < 3; i++)
            {
                string rKey = routes[i];
                bool act = (_cfg.AudioRoute == rKey);
                Button br = UiFactory.CreatePillButton(rLbls[i], act ? _t.PrimaryCont : _t.SurfaceHigh, act ? _t.OnPrimaryCont : _t.OnSurface, 27, 9, 9.0);
                br.Click += delegate
                {
                    _cfg.AudioRoute = rKey;
                    ConfigStore.SaveAtomic(_cfgPath, _cfg);
                    _sc.Stop(true);
                    if (rKey != "Phone") StartWorkspaceAudioBridge();
                    _morphSheet.Child = BuildQuickSettingsSheet();
                };
                Grid.SetColumn(br, i * 2); audGrid.Children.Add(br);
            }
            sp.Children.Add(audGrid);

            // 5. Volume & Brightness Sliders
            sp.Children.Add(new TextBlock { Text = fa ? "🔊 صدای مدیای گوشی" : "🔊 Phone Media Volume", Foreground = ThemeTokens.BrushOf(_t.OnSurfaceVar), FontSize = 9.2 });
            Slider sVol = new Slider { Minimum = 0, Maximum = Math.Max(1, _lastQs.VolumeMax), Value = _lastQs.VolumeCur, Style = UiFactory.BuildSlimSliderStyle(_t), Margin = new Thickness(0, 2, 0, 6) };
            sVol.PreviewMouseLeftButtonUp += delegate { _lastQs.VolumeCur = (int)Math.Round(sVol.Value); _qsSvc.SetVolume(_target, _lastQs.VolumeCur); };
            sp.Children.Add(sVol);

            sp.Children.Add(new TextBlock { Text = fa ? "☀ روشنایی صفحه گوشی" : "☀ Phone Brightness", Foreground = ThemeTokens.BrushOf(_t.OnSurfaceVar), FontSize = 9.2 });
            Slider sBri = new Slider { Minimum = 10, Maximum = 255, Value = Math.Max(10, _lastQs.Brightness), Style = UiFactory.BuildSlimSliderStyle(_t), Margin = new Thickness(0, 2, 0, 7) };
            sBri.PreviewMouseLeftButtonUp += delegate { _lastQs.Brightness = (int)Math.Round(sBri.Value); _qsSvc.SetBrightness(_target, _lastQs.Brightness); };
            sp.Children.Add(sBri);

            CheckBox chkAutoHide = UiFactory.CreateToggleSwitch(_t, fa ? "مخفی شدن خودکار کپسول‌ها" : "Auto-Hide Floating Capsules", _cfg.DexTaskbarAutoHide, true);
            chkAutoHide.Click += delegate
            {
                _cfg.DexTaskbarAutoHide = (chkAutoHide.IsChecked == true);
                ConfigStore.SaveAtomic(_cfgPath, _cfg);
                if (!_cfg.DexTaskbarAutoHide) _dockOverlay.Visibility = Visibility.Visible;
            };
            sp.Children.Add(chkAutoHide);

            // Bottom Links (Widget Gallery + Classic DeX)
            Grid quickLinks = new Grid { Margin = new Thickness(0, 7, 0, 0) };
            quickLinks.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            quickLinks.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
            quickLinks.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            Button bWids = UiFactory.CreatePillButton(fa ? "🧩 ویجت‌ها و Link" : "🧩 Widgets & Link", _t.PrimaryCont, _t.OnPrimaryCont, 29, 10, 9.0);
            bWids.Click += delegate { ToggleSheet("Widgets"); };
            Button bClassic = UiFactory.CreatePillButton(fa ? "⚡ نوار کلاسیک" : "⚡ Classic DeX", _t.SurfaceHigh, _t.OnSurface, 29, 10, 9.0);
            bClassic.Click += delegate { _cfg.DeskModeStyle = "ClassicBar"; ConfigStore.SaveAtomic(_cfgPath, _cfg); CloseActiveSheet(); NextAction = "Desktop"; Close(); };
            Grid.SetColumn(bWids, 0); Grid.SetColumn(bClassic, 2);
            quickLinks.Children.Add(bWids); quickLinks.Children.Add(bClassic);
            sp.Children.Add(quickLinks);
            return sp;
        }

        private UIElement BuildNotificationsAndCalendarSheet()
        {
            bool fa = (_cfg.Lang == "FA");
            StackPanel sp = new StackPanel { Width = 356 };
            sp.Children.Add(new TextBlock { Text = "📅  " + DexWidgetHost.FormatLocalizedDate(DateTime.Now, fa), Foreground = ThemeTokens.BrushOf(_t.Primary), FontSize = 11.4, FontWeight = FontWeights.Bold, Margin = new Thickness(2, 0, 0, 8) });
            sp.Children.Add(new TextBlock { Text = fa ? "🔔 اعلان‌های گوشی (کلیک = باز کردن در پنجره DeX)" : "🔔 Phone Notifications (Click to Open in DeX)", Foreground = Brushes.White, FontSize = 11.8, FontWeight = FontWeights.Bold, Margin = new Thickness(2, 0, 0, 7) });

            if (_lastNotifs == null || _lastNotifs.Count == 0)
            {
                sp.Children.Add(new TextBlock { Text = fa ? "اعلان فعالی وجود ندارد." : "No active notifications.", Foreground = ThemeTokens.BrushOf(_t.OnSurfaceVar), FontSize = 10.2, Margin = new Thickness(4, 10, 4, 10) });
            }
            else
            {
                StackPanel list = new StackPanel();
                for (int i = 0; i < _lastNotifs.Count && i < 12; i++)
                {
                    PhoneNotificationItem n = _lastNotifs[i];
                    StackPanel rowSp = new StackPanel();
                    DockPanel top = new DockPanel();
                    if (!string.IsNullOrEmpty(n.OtpCode))
                    {
                        string otp = n.OtpCode;
                        Button bOtp = UiFactory.CreatePillButton((fa ? "کپی " : "Copy ") + otp, _t.OkGreen, "#FF0B0E16", 21, 8, 8.6);
                        bOtp.Padding = new Thickness(7, 0, 7, 0);
                        bOtp.Click += delegate(object s, RoutedEventArgs e) { e.Handled = true; try { Clipboard.SetText(otp); ShowToast("✓ OTP: " + otp, 2.2); } catch { } };
                        DockPanel.SetDock(bOtp, Dock.Right);
                        top.Children.Add(bOtp);
                    }
                    top.Children.Add(new TextBlock { Text = n.AppName + (string.IsNullOrEmpty(n.Title) ? "" : (" • " + n.Title)), Foreground = Brushes.White, FontSize = 10.4, FontWeight = FontWeights.Bold, TextTrimming = TextTrimming.CharacterEllipsis });
                    rowSp.Children.Add(top);
                    if (!string.IsNullOrEmpty(n.Text))
                        rowSp.Children.Add(new TextBlock { Text = n.Text, Foreground = ThemeTokens.BrushOf(_t.OnSurfaceVar), FontSize = 9.4, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) });

                    Border card = new Border { Background = ThemeTokens.BrushOf(_t.SurfaceCont), CornerRadius = new CornerRadius(12), Padding = new Thickness(9, 7, 9, 7), Margin = new Thickness(0, 2, 0, 3), Cursor = Cursors.Hand, Child = rowSp };
                    LuminaMotion.AttachInteractiveSpring(card, 1.015, 0.98);
                    card.MouseLeftButtonUp += delegate { CloseActiveSheet(); OnWindowsNotificationClicked(n.PackageName, n.AppName); };
                    list.Children.Add(card);
                }
                sp.Children.Add(new ScrollViewer { MaxHeight = 310, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = list });
            }
            return sp;
        }

        // =========================================================================
        // WALLPAPER, DESKTOP CANVAS (LUMINA WIDGETS + REAL PHONE WIDGETS + APPS)
        // =========================================================================
        private void ApplyWallpaper()
        {
            _wallpaperDimLayer.Opacity = Math.Max(0.0, Math.Min(0.70, _cfg.DexWallpaperDim));
            string wp = _cfg.DexWallpaper ?? "DEFAULT";

            if (string.Equals(wp, "DEFAULT", StringComparison.OrdinalIgnoreCase) || string.Equals(wp, "SYNCFRAME_LOGO", StringComparison.OrdinalIgnoreCase))
            {
                string logoWp = Path.Combine(_baseDir, "assets", "dex_wp_logo.png");
                if (File.Exists(logoWp) && TryApplyImageWallpaper(logoWp))
                {
                    if (_glassAtmosphere != null) _glassAtmosphere.SetWallpaperMask(Path.Combine(_baseDir, "assets", "dex_wp_logo_mask.png"));
                    return;
                }
            }
            if (string.Equals(wp, "GLASS_ROSE", StringComparison.OrdinalIgnoreCase))
            {
                string roseWp = Path.Combine(_baseDir, "assets", "dex_wp_rose.jpg");
                if (File.Exists(roseWp) && TryApplyImageWallpaper(roseWp))
                {
                    if (_glassAtmosphere != null) _glassAtmosphere.SetWallpaperMask(Path.Combine(_baseDir, "assets", "dex_wp_rose_mask.png"));
                    return;
                }
            }
            if (string.Equals(wp, "GLASS_FEATHER", StringComparison.OrdinalIgnoreCase))
            {
                string feathWp = Path.Combine(_baseDir, "assets", "dex_wp_feather.jpg");
                if (File.Exists(feathWp) && TryApplyImageWallpaper(feathWp))
                {
                    if (_glassAtmosphere != null) _glassAtmosphere.SetWallpaperMask(Path.Combine(_baseDir, "assets", "dex_wp_feather_mask.png"));
                    return;
                }
            }

            // Other presets / custom images use seamless full-viewport ambient spill (no contour mask)
            if (_glassAtmosphere != null) _glassAtmosphere.SetWallpaperMask(null);

            if (string.Equals(wp, "AZURE_BLOOM", StringComparison.OrdinalIgnoreCase))
            {
                string bloomWp = Path.Combine(_baseDir, "assets", "dex_wallpaper.jpg");
                if (File.Exists(bloomWp) && TryApplyImageWallpaper(bloomWp)) return;
            }
            if (string.Equals(wp, "AURORA", StringComparison.OrdinalIgnoreCase)) { _wallpaperLayer.Background = MakePresetBrush("#FF050814", "#FF1E1B4B", "#FF06B6D4"); return; }
            if (string.Equals(wp, "EMERALD", StringComparison.OrdinalIgnoreCase)) { _wallpaperLayer.Background = MakePresetBrush("#FF030D0D", "#FF0F766E", "#FF10B981"); return; }
            if (string.Equals(wp, "SUNSET", StringComparison.OrdinalIgnoreCase)) { _wallpaperLayer.Background = MakePresetBrush("#FF12081D", "#FF831843", "#FFF59E0B"); return; }
            if (string.Equals(wp, "OBSIDIAN", StringComparison.OrdinalIgnoreCase)) { _wallpaperLayer.Background = MakePresetBrush("#FF030509", "#FF0C1220", "#FF182235"); return; }
            if (string.Equals(wp, "MONET", StringComparison.OrdinalIgnoreCase))
            {
                string pHex = GlobalChromaticSyncService.EffectiveSeedHex(_cfg);
                string sHex = GlobalChromaticSyncService.EffectiveSecondaryHex(_cfg);
                _wallpaperLayer.Background = MakePresetBrush("#FF040710", ColorMath.SetAlpha(pHex, "CC"), ColorMath.SetAlpha(sHex, "AA"));
                return;
            }
            if (File.Exists(wp) && TryApplyImageWallpaper(wp)) return;
            _wallpaperLayer.Background = MakePresetBrush("#FF03050B", "#FF0F172A", "#FF1E293B");
        }

        private bool TryApplyImageWallpaper(string filePath)
        {
            try
            {
                BitmapImage bi = new BitmapImage();
                bi.BeginInit(); bi.CacheOption = BitmapCacheOption.OnLoad; bi.UriSource = new Uri(filePath, UriKind.Absolute); bi.EndInit(); bi.Freeze();
                _wallpaperLayer.Background = new ImageBrush { ImageSource = bi, Stretch = Stretch.UniformToFill, AlignmentX = AlignmentX.Center, AlignmentY = AlignmentY.Center };
                return true;
            }
            catch { return false; }
        }

        private static Color ParseColorSafe(string hex)
        {
            try { if (!string.IsNullOrWhiteSpace(hex)) return (Color)ColorConverter.ConvertFromString(hex); } catch { }
            return Color.FromArgb(0xFF, 0x1E, 0x29, 0x3B);
        }

        private static Brush MakePresetBrush(string c1, string c2, string c3)
        {
            LinearGradientBrush lgb = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
            lgb.GradientStops.Add(new GradientStop(ParseColorSafe(c1), 0.0));
            lgb.GradientStops.Add(new GradientStop(ParseColorSafe(c2), 0.55));
            lgb.GradientStops.Add(new GradientStop(ParseColorSafe(c3), 1.0));
            lgb.Freeze();
            return lgb;
        }

        private void RebuildDesktopCanvas(bool animateEntrance)
        {
            if (_desktopCanvas == null) return;
            _desktopCanvas.Children.Clear();
            _widgetHost.ResetRefs();
            _phoneWidgetVisuals.Clear();

            double cw = ActualWidth > 200 ? ActualWidth : Width;
            double ch = ActualHeight > 200 ? ActualHeight : Height;
            bool isTop = string.Equals(_cfg.DexWorkspaceDockPos, "Top", StringComparison.OrdinalIgnoreCase);
            double topSafe = isTop ? 68.0 : 14.0;

            // 1. Built-in Lumina Widgets
            _cfg.EnsureDefaultDexLayout();
            for (int i = 0; i < _cfg.DexWidgets.Count; i++)
            {
                DexWidgetConfig wc = _cfg.DexWidgets[i];
                if (wc == null || !wc.Visible) continue;
                FrameworkElement el = _widgetHost.BuildWidget(wc);
                if (el == null) continue;
                double px;
                if (Math.Abs(wc.X - AppConfig.DexCenterAnchorX) < 1.0)
                {
                    el.Measure(new Size(cw, ch));
                    double estW = (el.DesiredSize.Width > 80) ? el.DesiredSize.Width : 458.0;
                    px = Math.Max(16.0, (cw - estW) / 2.0);
                }
                else
                {
                    px = wc.X < 0 ? Math.Max(16, cw + wc.X) : wc.X;
                }
                double py = wc.Y < 0 ? Math.Max(topSafe, ch + wc.Y) : Math.Max(topSafe, wc.Y);
                Canvas.SetLeft(el, Math.Max(10, Math.Min(cw - 140, px)));
                Canvas.SetTop(el, Math.Max(topSafe, Math.Min(ch - 110, py)));
                AttachWidgetDrag(el, wc);
                _desktopCanvas.Children.Add(el);
                if (animateEntrance) LuminaMotion.AnimateEntrance(el, 12.0, 0.95, 240);
            }

            // 2. Phase 4 Real Android Phone Widgets (via SyncFrame Link Companion!)
            if (_cfg.DexPhoneWidgets != null)
            {
                for (int i = 0; i < _cfg.DexPhoneWidgets.Count; i++)
                {
                    DexPhoneWidgetPin pin = _cfg.DexPhoneWidgets[i];
                    Border pw = BuildRealPhoneWidgetElement(pin);
                    Canvas.SetLeft(pw, Math.Max(10, Math.Min(cw - pin.W - 10, pin.X)));
                    Canvas.SetTop(pw, Math.Max(topSafe, Math.Min(ch - pin.H - 70, pin.Y)));
                    _desktopCanvas.Children.Add(pw);
                }
            }

            // 3. Desktop System & App Icons
            for (int i = 0; i < _cfg.DexDesktopItems.Count; i++)
            {
                DexDesktopItem it = _cfg.DexDesktopItems[i];
                if (it == null) continue;
                Border tile = BuildDesktopIconTile(it);
                Canvas.SetLeft(tile, Math.Max(10, Math.Min(cw - 92, it.X)));
                Canvas.SetTop(tile, Math.Max(topSafe, Math.Min(ch - 148, it.Y)));
                _desktopCanvas.Children.Add(tile);
            }

            UpdateClockVisuals();
            PushSnapshotToWidgets();
            _widgetHost.ApplyChromaticAccent(GlobalChromaticSyncService.EffectiveSeedHex(_cfg), GlobalChromaticSyncService.EffectiveSecondaryHex(_cfg));
        }

        private Border BuildRealPhoneWidgetElement(DexPhoneWidgetPin pin)
        {
            Border imgHost = new Border
            {
                Width = pin.W, Height = pin.H,
                CornerRadius = new CornerRadius(18),
                Background = ThemeTokens.BrushOf("#840D1426"),
                BorderBrush = ThemeTokens.BrushOf(_t.LuminaRim ?? "#48FFFFFF"),
                BorderThickness = new Thickness(1),
                Cursor = Cursors.Hand,
                Effect = new DropShadowEffect { Color = Colors.Black, BlurRadius = 20, ShadowDepth = 4, Opacity = 0.40 },
                Child = new TextBlock { Text = "📱 " + pin.Label, Foreground = Brushes.White, FontSize = 11, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
            };
            ImageSource cachedImg;
            if (_phoneWidgetFramesCache.TryGetValue(pin.WidgetId, out cachedImg) && cachedImg != null)
            {
                imgHost.Child = null;
                imgHost.Background = new ImageBrush { ImageSource = cachedImg, Stretch = Stretch.Uniform };
            }
            _phoneWidgetVisuals[pin.WidgetId] = imgHost;

            bool dragging = false, moved = false;
            Point orig = new Point();
            double oL = 0, oT = 0;
            imgHost.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true; dragging = true; moved = false;
                orig = e.GetPosition(_desktopCanvas); oL = Canvas.GetLeft(imgHost); oT = Canvas.GetTop(imgHost);
                imgHost.CaptureMouse(); Panel.SetZIndex(imgHost, 36);
            };
            imgHost.MouseMove += delegate(object s, MouseEventArgs e)
            {
                if (!dragging) return;
                Point cur = e.GetPosition(_desktopCanvas);
                if (!moved && (Math.Abs(cur.X - orig.X) > 6 || Math.Abs(cur.Y - orig.Y) > 6)) moved = true;
                if (moved) { Canvas.SetLeft(imgHost, Math.Max(8, oL + (cur.X - orig.X))); Canvas.SetTop(imgHost, Math.Max(12, oT + (cur.Y - orig.Y))); }
            };
            imgHost.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                if (!dragging) return;
                e.Handled = true; dragging = false; imgHost.ReleaseMouseCapture(); Panel.SetZIndex(imgHost, 6);
                if (moved)
                {
                    pin.X = Canvas.GetLeft(imgHost); pin.Y = Canvas.GetTop(imgHost);
                    ConfigStore.SaveAtomic(_cfgPath, _cfg);
                }
                else
                {
                    Point p = e.GetPosition(imgHost);
                    _companion.SendWidgetTap(pin.WidgetId, p.X / Math.Max(1, imgHost.ActualWidth), p.Y / Math.Max(1, imgHost.ActualHeight));
                    // Smart DeX Redirect: if tapping the widget launched its app on Phone Display 0, pull it seamlessly into a DeX window!
                    string wPkg = (!string.IsNullOrEmpty(pin.Provider) && pin.Provider.Contains("/")) ? pin.Provider.Substring(0, pin.Provider.IndexOf('/')) : "";
                    string wLbl = pin.Label;
                    if (!string.IsNullOrEmpty(wPkg))
                    {
                        ThreadPool.QueueUserWorkItem(delegate
                        {
                            try
                            {
                                Thread.Sleep(550);
                                if (_isClosed) return;
                                AdbResult res = _adb.Shell(_target, "dumpsys activity activities 2>/dev/null | grep -E 'topResumedActivity|mResumedActivity' | head -n 1", 1500);
                                if (res.Success && !string.IsNullOrEmpty(res.Output) && res.Output.IndexOf(wPkg, StringComparison.OrdinalIgnoreCase) >= 0)
                                {
                                    // Return phone screen cleanly to Home and spawn the app inside a DeX window!
                                    _adb.RunShellAsync(_target, "input keyevent 3");
                                    Dispatcher.BeginInvoke(new Action(delegate { if (!_isClosed) OnWindowsNotificationClicked(wPkg, wLbl); }));
                                }
                            }
                            catch { }
                        });
                    }
                }
            };
            imgHost.MouseRightButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                bool fa = (_cfg.Lang == "FA");
                StackPanel sp = new StackPanel { Width = 216 };
                string wPkgCtx = (!string.IsNullOrEmpty(pin.Provider) && pin.Provider.Contains("/")) ? pin.Provider.Substring(0, pin.Provider.IndexOf('/')) : "";
                if (!string.IsNullOrEmpty(wPkgCtx))
                {
                    AddCtxBtn(sp, fa ? "❐ باز کردن برنامه در پنجره DeX" : "❐ Open App in DeX Window", delegate
                    {
                        OnWindowsNotificationClicked(wPkgCtx, pin.Label);
                    });
                }
                AddCtxBtn(sp, fa ? "🔄 تازه‌سازی ویجت" : "🔄 Refresh Widget", delegate
                {
                    _companion.RequestWidgetBind(pin.WidgetId, pin.Provider, (int)pin.W, (int)pin.H);
                });
                AddCtxBtn(sp, fa ? "⤢ تغییر اندازه (بزرگ‌تر / کوچک‌تر)" : "⤢ Cycle Size (Compact / Medium / Large)", delegate
                {
                    if (pin.W < 260) { pin.W = 300; pin.H = 180; }
                    else if (pin.W < 340) { pin.W = 380; pin.H = 240; }
                    else { pin.W = 220; pin.H = 130; }
                    ConfigStore.SaveAtomic(_cfgPath, _cfg);
                    RebuildDesktopCanvas(false);
                    _companion.RequestWidgetBind(pin.WidgetId, pin.Provider, (int)pin.W, (int)pin.H);
                });
                AddCtxBtn(sp, fa ? "🗑 حذف ویجت گوشی" : "🗑 Remove Phone Widget", delegate
                {
                    _companion.RequestWidgetUnbind(pin.WidgetId);
                    _phoneWidgetFramesCache.Remove(pin.WidgetId);
                    _cfg.DexPhoneWidgets.Remove(pin);
                    ConfigStore.SaveAtomic(_cfgPath, _cfg);
                    RebuildDesktopCanvas(false);
                });
                ShowContextPopupAt(sp, e.GetPosition(this));
            };
            return imgHost;
        }

        private Border BuildDesktopIconTile(DexDesktopItem item)
        {
            StackPanel sp = new StackPanel { Width = 80, HorizontalAlignment = HorizontalAlignment.Center };
            Border squircle;
            if (item.Kind == "System")
            {
                squircle = new Border
                {
                    Width = 52, Height = 52, CornerRadius = new CornerRadius(16),
                    Background = MakePresetBrush(item.AccentHex, ColorMath.SetAlpha(item.AccentHex, "D8"), "#CC0F172A"),
                    BorderBrush = ThemeTokens.BrushOf("#55FFFFFF"), BorderThickness = new Thickness(1),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Effect = new DropShadowEffect { Color = Colors.Black, BlurRadius = 12, ShadowDepth = 3, Opacity = 0.42 },
                    Child = VectorIcons.Create(item.IconKey, 25, "#FFFFFFFF", 1.85)
                };
            }
            else
            {
                string init = string.IsNullOrWhiteSpace(item.Title) ? "A" : (item.Title.Trim().Length >= 2 ? item.Title.Trim().Substring(0, 2).ToUpperInvariant() : item.Title.Trim().ToUpperInvariant());
                squircle = BuildAppSquircleVisual(item.PackageName, item.Title, init);
                squircle.Width = 52; squircle.Height = 52; squircle.CornerRadius = new CornerRadius(16);
            }
            sp.Children.Add(squircle);
            sp.Children.Add(new TextBlock
            {
                Text = item.Title, Foreground = Brushes.White, FontSize = 10.6, FontWeight = FontWeights.SemiBold,
                TextAlignment = TextAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(2, 5, 2, 0),
                Effect = new DropShadowEffect { Color = Colors.Black, BlurRadius = 6, ShadowDepth = 1, Opacity = 0.85 }
            });

            Border tile = new Border { Width = 84, Padding = new Thickness(2, 5, 2, 5), CornerRadius = new CornerRadius(14), Background = Brushes.Transparent, Cursor = Cursors.Hand, Child = sp };
            tile.MouseEnter += delegate { tile.Background = ThemeTokens.BrushOf("#2EFFFFFF"); };
            tile.MouseLeave += delegate { tile.Background = Brushes.Transparent; };
            LuminaMotion.AttachInteractiveSpring(tile, 1.045, 0.95);

            bool dragging = false, moved = false;
            Point dragOrigin = new Point();
            double origLeft = 0, origTop = 0;

            tile.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true; CloseActiveSheet(); CloseContextPopup();
                dragging = true; moved = false; dragOrigin = e.GetPosition(_desktopCanvas);
                origLeft = Canvas.GetLeft(tile); origTop = Canvas.GetTop(tile);
                tile.CaptureMouse(); Panel.SetZIndex(tile, 40);
            };
            tile.MouseMove += delegate(object s, MouseEventArgs e)
            {
                if (!dragging) return;
                Point cur = e.GetPosition(_desktopCanvas);
                double dx = cur.X - dragOrigin.X, dy = cur.Y - dragOrigin.Y;
                if (!moved && (Math.Abs(dx) > 5 || Math.Abs(dy) > 5)) moved = true;
                if (moved)
                {
                    double cw = ActualWidth > 200 ? ActualWidth : Width;
                    double ch = ActualHeight > 200 ? ActualHeight : Height;
                    Canvas.SetLeft(tile, Math.Max(8, Math.Min(cw - 92, origLeft + dx)));
                    Canvas.SetTop(tile, Math.Max(8, Math.Min(ch - 148, origTop + dy)));
                }
            };
            tile.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                if (!dragging) return;
                e.Handled = true; dragging = false; tile.ReleaseMouseCapture(); Panel.SetZIndex(tile, 10);
                if (moved)
                {
                    double nx = Canvas.GetLeft(tile), ny = Canvas.GetTop(tile);
                    if (_cfg.DexGridSnap)
                    {
                        nx = AppConfig.SnapToDexGrid(nx, 94.0, 32.0);
                        ny = AppConfig.SnapToDexGrid(ny, 104.0, 28.0);
                        LuminaMotion.AnimateSnapPosition(tile, nx, ny, 190);
                    }
                    item.X = nx; item.Y = ny;
                    ConfigStore.SaveAtomic(_cfgPath, _cfg);
                }
                else
                {
                    LuminaMotion.AnimateScalePop(squircle, 1.14, 180);
                    LaunchDesktopItem(item);
                }
            };
            tile.MouseRightButtonUp += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; OpenIconContextMenu(item, e.GetPosition(this)); };
            return tile;
        }

        private void AttachWidgetDrag(FrameworkElement el, DexWidgetConfig wc)
        {
            bool dragging = false;
            Point origin = new Point();
            double origLeft = 0, origTop = 0;
            el.PreviewMouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                if (GlassWindowHelper.IsInteractiveSource(e.OriginalSource as DependencyObject)) return;
                dragging = true; origin = e.GetPosition(_desktopCanvas);
                origLeft = Canvas.GetLeft(el); origTop = Canvas.GetTop(el);
                el.CaptureMouse(); Panel.SetZIndex(el, 35);
            };
            el.PreviewMouseMove += delegate(object s, MouseEventArgs e)
            {
                if (!dragging) return;
                Point cur = e.GetPosition(_desktopCanvas);
                double cw = ActualWidth > 200 ? ActualWidth : Width;
                double ch = ActualHeight > 200 ? ActualHeight : Height;
                Canvas.SetLeft(el, Math.Max(8, Math.Min(cw - Math.Max(120, el.ActualWidth), origLeft + (cur.X - origin.X))));
                Canvas.SetTop(el, Math.Max(8, Math.Min(ch - Math.Max(90, el.ActualHeight + 70), origTop + (cur.Y - origin.Y))));
            };
            el.PreviewMouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                if (!dragging) return;
                dragging = false; el.ReleaseMouseCapture(); Panel.SetZIndex(el, 5);
                wc.X = Canvas.GetLeft(el); wc.Y = Canvas.GetTop(el);
                ConfigStore.SaveAtomic(_cfgPath, _cfg);
            };
        }

        // =========================================================================
        // ACTIONS, CONTEXT MENU, MEDIA & SHARED POLL + AUDIO WATCHDOG
        // =========================================================================
        private void TogglePhoneScreenPower()
        {
            bool fa = (_cfg.Lang == "FA");
            _phoneScreenOff = !_phoneScreenOff;
            _tbBtnScreen.Background = ThemeTokens.BrushOf(_phoneScreenOff ? _t.Primary : "Transparent");
            _tbBtnScreen.Content = VectorIcons.Create(_phoneScreenOff ? "ScreenOff" : "ScreenOn", 14, _phoneScreenOff ? _t.OnPrimary : "#FFF1F5F9");
            PushSnapshotToWidgets();
            bool turnOff = _phoneScreenOff;
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    if (_power != null) _power.SetPanelPower(_target, !turnOff, _dev);
                    else _adb.Shell(_target, turnOff ? "input keyevent 223" : "input keyevent 224", 1500);
                }
                catch { }
            });
            ShowToast(turnOff ? (fa ? "🌙 صفحه گوشی خاموش شد" : "🌙 Phone screen off") : (fa ? "☀ صفحه گوشی روشن شد" : "☀ Phone screen on"), 2.0);
        }

        private void StepPhoneVolume(int delta)
        {
            // When audio is routed exclusively to PC, adjust ONLY scrcpy.exe's Windows PC volume (NEVER raise phone speaker!)
            if (_cfg.AudioRoute == "PC" && _sc != null && _sc.ActiveProcessId > 0)
            {
                _pcStreamVol = Math.Max(0.0f, Math.Min(1.0f, _pcStreamVol + (delta > 0 ? 0.06f : -0.06f)));
                WindowsAudioDeviceService.SetProcessAudioVolume(_sc.ActiveProcessId, _pcStreamVol);
                int pcPct = (int)Math.Round(_pcStreamVol * 100.0);
                _dynamicCenter.ShowVolumeHud(pcPct);
                return;
            }
            int next = Math.Max(0, Math.Min(Math.Max(1, _lastQs.VolumeMax), _lastQs.VolumeCur + delta));
            _lastQs.VolumeCur = next;
            if (!_companion.SetPhoneVolume(next)) _qsSvc.SetVolume(_target, next);
            int pct = (int)Math.Round((next * 100.0) / Math.Max(1, _lastQs.VolumeMax));
            _dynamicCenter.ShowVolumeHud(pct);
        }

        private void StepPhoneVolumeFromDynamicBar(int delta)
        {
            StepPhoneVolume(delta);
        }

        private void SeekPhoneMediaMs(long posMs)
        {
            if (_companion != null && _companion.IsConnected)
            {
                _companion.SeekMedia(posMs);
                _mediaPosSec = posMs / 1000.0;
                _lastMediaStep = DateTime.UtcNow;
                UpdateLyricsText();
            }
            else
            {
                ShowToast(_cfg.Lang == "FA" ? "برای سیک‌بار گوشی، SyncFrame Link را وصل کنید" : "Connect SyncFrame Link for live SeekBar", 2.4);
            }
        }

        private void CaptureScreenshotToClipboard()
        {
            bool fa = (_cfg.Lang == "FA");
            ShowToast(fa ? "📷 در حال ثبت اسکرین‌شات..." : "📷 Capturing screenshot...", 2.0);
            ThreadPool.QueueUserWorkItem(delegate
            {
                byte[] png = _adb.CaptureScreenshotBytes(_target);
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (_isClosed) return;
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
                            ShowToast(fa ? "✓ اسکرین‌شات در کلیپ‌بورد کپی شد" : "✓ Screenshot copied to Clipboard", 2.5);
                        }
                        catch { }
                    }
                    else ShowToast(fa ? "خطا در ثبت اسکرین‌شات" : "Screenshot failed", 2.4);
                }));
            });
        }

        private void PullPhoneClipboardQuick()
        {
            bool fa = (_cfg.Lang == "FA");
            ThreadPool.QueueUserWorkItem(delegate
            {
                GlobalClipboardSyncManager mgr = GlobalClipboardSyncManager.Current;
                string txt = (mgr != null) ? mgr.PullTextFromPhone(900) : "";
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (_isClosed) return;
                    if (!string.IsNullOrEmpty(txt)) { try { Clipboard.SetText(txt); } catch { } ShowToast(fa ? "✓ کلیپ‌بورد گوشی دریافت شد" : "✓ Pulled phone clipboard", 2.2); }
                    else ShowToast(fa ? "متنی در کلیپ‌بورد گوشی نبود" : "Phone clipboard empty", 2.0);
                }));
            });
        }

        private void PushPcClipboardQuick()
        {
            bool fa = (_cfg.Lang == "FA");
            try
            {
                if (!Clipboard.ContainsText()) { ShowToast(fa ? "کلیپ‌بورد سیستم خالی است" : "PC clipboard empty", 1.8); return; }
                string txt = Clipboard.GetText();
                ThreadPool.QueueUserWorkItem(delegate
                {
                    bool ok = GlobalClipboardSyncManager.Current != null && GlobalClipboardSyncManager.Current.PushTextToPhone(txt);
                    Dispatcher.BeginInvoke(new Action(delegate { if (!_isClosed) ShowToast(ok ? (fa ? "✓ به گوشی ارسال شد" : "✓ Pushed to phone") : "Push failed", 2.0); }));
                });
            }
            catch { }
        }

        private void LaunchDesktopItem(DexDesktopItem item)
        {
            if (item == null) return;
            bool fa = (_cfg.Lang == "FA");
            if (item.Kind == "System")
            {
                if (item.PackageName == "SYNCFRAME:Mirror") { NextAction = "Mirror"; Close(); return; }
                if (item.PackageName == "SYNCFRAME:Audio") { ToggleEmbeddedAudioStudio(); return; }
                if (item.PackageName == "SYNCFRAME:Webcam") { NextAction = "Webcam"; Close(); return; }
                if (item.PackageName == "SYNCFRAME:Files") { ToggleEmbeddedFileExplorer(); return; }
                if (item.PackageName == "SYNCFRAME:Settings")
                {
                    SettingsWindow sw = new SettingsWindow(_cfg, _cfgPath, new DeviceProfiler(_adb), _target);
                    sw.ShowDialog();
                    if (_cfg.DeskModeStyle != "Workspace") { NextAction = "Desktop"; Close(); }
                    return;
                }
                if (item.PackageName == "SYNCFRAME:Calls") { LaunchSystemAndroidCategory("dialer", fa ? "تلفن" : "Phone", "android.intent.action.DIAL"); return; }
                if (item.PackageName == "SYNCFRAME:Contacts") { LaunchSystemAndroidCategory("contacts", fa ? "مخاطبین" : "Contacts", "android.intent.action.VIEW content://contacts/people/"); return; }
                if (item.PackageName == "SYNCFRAME:Sms") { LaunchSystemAndroidCategory("messaging", fa ? "پیام‌ها" : "Messages", "android.intent.action.MAIN -c android.intent.category.APP_MESSAGING"); return; }
                return;
            }
            OnWindowsNotificationClicked(item.PackageName, item.Title);
        }

        private void LaunchSystemAndroidCategory(string kind, string label, string intentFallback)
        {
            ShowToast("▶ " + label + "...", 2.2);
            ThreadPool.QueueUserWorkItem(delegate
            {
                string cmd = (kind == "dialer") ? "cmd package resolve-activity --brief -a android.intent.action.DIAL 2>/dev/null | tail -n 1"
                    : ((kind == "contacts") ? "cmd package resolve-activity --brief -a android.intent.action.MAIN -c android.intent.category.APP_CONTACTS 2>/dev/null | tail -n 1"
                    : "cmd package resolve-activity --brief -a android.intent.action.MAIN -c android.intent.category.APP_MESSAGING 2>/dev/null | tail -n 1");
                string pkg = "";
                AdbResult r = _adb.Shell(_target, cmd, 1800);
                if (r.Success && !string.IsNullOrWhiteSpace(r.Output)) { int sl = r.Output.Trim().IndexOf('/'); if (sl > 2) pkg = r.Output.Trim().Substring(0, sl).Trim(); }
                if (string.IsNullOrEmpty(pkg))
                    pkg = (kind == "dialer") ? "com.google.android.dialer" : ((kind == "contacts") ? "com.google.android.contacts" : "com.google.android.apps.messaging");
                if (!_handoff.SpawnIndependentAppWindow(_target, pkg, label, _cfg, _dev, _scCaps, null, UiFactory.AppIconPath, _t.Primary))
                    _adb.RunShellAsync(_target, "am start -a " + intentFallback + " 2>/dev/null || true");
                Dispatcher.BeginInvoke(new Action(delegate { if (!_isClosed) _dynamicCenter.UpdateOpenAppsBubble(_handoff.GetOpenAppWindows()); }));
            });
        }

        private void OnDesktopRightClick(object sender, MouseButtonEventArgs e)
        {
            if (e.OriginalSource != _desktopCanvas) return;
            e.Handled = true; CloseActiveSheet(); CloseContextPopup();
            bool fa = (_cfg.Lang == "FA");
            bool isTop = string.Equals(_cfg.DexWorkspaceDockPos, "Top", StringComparison.OrdinalIgnoreCase);
            StackPanel sp = new StackPanel { Width = 252 };
            AddCtxBtn(sp, fa ? "➕ افزودن برنامه به دسکتاپ" : "➕ Add App to Desktop", delegate { ToggleSheet("Apps"); });
            AddCtxBtn(sp, fa ? "🧩 گالری ویجت‌ها + ویجت گوشی" : "🧩 Widget Gallery & Phone Widgets", delegate { ToggleSheet("Widgets"); });
            AddCtxBtn(sp, fa ? "🖼 استودیوی پس‌زمینه" : "🖼 Wallpaper Studio", delegate { ToggleSheet("Wallpaper"); });
            AddCtxBtn(sp, isTop ? (fa ? "⬇ انتقال کپسول‌ها به پایین صفحه" : "⬇ Move Floating Capsules to Bottom") : (fa ? "⬆ انتقال کپسول‌ها به بالای صفحه" : "⬆ Move Floating Capsules to Top"), delegate
            {
                _cfg.DexWorkspaceDockPos = isTop ? "Bottom" : "Top";
                ConfigStore.SaveAtomic(_cfgPath, _cfg);
                ApplyDockPosition(true);
            });
            AddCtxBtn(sp, (_cfg.DexGridSnap ? "✓ " : "") + (fa ? "تراز خودکار روی شبکه (Grid Snap)" : "Auto Align to Grid"), delegate
            {
                _cfg.DexGridSnap = !_cfg.DexGridSnap; ConfigStore.SaveAtomic(_cfgPath, _cfg);
                ShowToast(_cfg.DexGridSnap ? "Grid Snap ON" : "Free Placement ON", 1.8);
            });
            AddCtxBtn(sp, fa ? "↺ بازنشانی چیدمان پیش‌فرض" : "↺ Reset Default Layout", delegate
            {
                _cfg.ApplyHarmoniousLuminaLayout(false);
                ConfigStore.SaveAtomic(_cfgPath, _cfg); RebuildDesktopCanvas(true);
            });
            AddCtxBtn(sp, fa ? "⚡ سوییچ به نوار کلاسیک DeX" : "⚡ Switch to Classic DeX Bar", delegate
            {
                _cfg.DeskModeStyle = "ClassicBar"; ConfigStore.SaveAtomic(_cfgPath, _cfg); NextAction = "Desktop"; Close();
            });
            ShowContextPopupAt(sp, e.GetPosition(this));
        }

        private void OpenIconContextMenu(DexDesktopItem item, Point pt)
        {
            CloseActiveSheet(); CloseContextPopup();
            bool fa = (_cfg.Lang == "FA");
            StackPanel sp = new StackPanel { Width = 216 };
            AddCtxBtn(sp, fa ? "▶ باز کردن" : "▶ Open " + item.Title, delegate { LaunchDesktopItem(item); });
            if (item.Kind == "App")
            {
                string curMode = _cfg.ResolveAppWindowMode(item.PackageName);
                string nextMode = (curMode == "Portrait") ? "Desktop" : "Portrait";
                AddCtxBtn(sp, nextMode == "Portrait" ? (fa ? "📱 باز کردن در حالت گوشی عمودی (Portrait)" : "📱 Open as Phone Portrait Window") : (fa ? "🖥 باز کردن در حالت دسکتاپ عریض (Flex)" : "🖥 Open as Desktop Wide Window"), delegate
                {
                    _cfg.DexAppWindowModes[item.PackageName] = nextMode;
                    ConfigStore.SaveAtomic(_cfgPath, _cfg);
                    ShowToast(item.Title + " → " + nextMode, 2.0);
                    OnWindowsNotificationClicked(item.PackageName, item.Title);
                });
                AddCtxBtn(sp, fa ? "🗑 حذف از دسکتاپ" : "🗑 Remove from Desktop", delegate
                {
                    _cfg.RemoveDexDesktopItem(item.Id); ConfigStore.SaveAtomic(_cfgPath, _cfg); RebuildDesktopCanvas(false);
                });
            }
            ShowContextPopupAt(sp, pt);
        }

        private void AddCtxBtn(StackPanel sp, string text, Action onClick)
        {
            Button b = UiFactory.CreatePillButton(text, "Transparent", "#FFF1F5F9", 30, 9, 10.0);
            b.HorizontalContentAlignment = HorizontalAlignment.Left;
            b.Padding = new Thickness(10, 0, 10, 0); b.Margin = new Thickness(0, 1, 0, 1);
            b.Click += delegate { CloseContextPopup(); if (onClick != null) onClick(); };
            sp.Children.Add(b);
        }

        private void ShowContextPopupAt(UIElement content, Point localPt)
        {
            CloseContextPopup();
            Window pop = new Window
            {
                Width = 276, SizeToContent = SizeToContent.Height,
                WindowStyle = WindowStyle.None, AllowsTransparency = true,
                Background = Brushes.Transparent, Topmost = true, ShowInTaskbar = false,
                FontFamily = new FontFamily("Segoe UI, Tahoma")
            };
            pop.Content = UiFactory.CreateHighContrastPopupShell(_t, new Thickness(12, 10, 12, 10), content, 18.0);
            GlassWindowHelper.AttachGlass(pop, _cfg, 18.0);
            pop.Left = Math.Max(Left + 8, Math.Min(Left + ActualWidth - 288, Left + localPt.X));
            pop.Top = Math.Max(Top + 8, Math.Min(Top + ActualHeight - 280, Top + localPt.Y));
            pop.Deactivated += delegate { try { pop.Close(); } catch { } };
            pop.Closed += delegate { if (_contextPopup == pop) _contextPopup = null; };
            _contextPopup = pop;
            pop.Show();
        }

        private void CloseContextPopup()
        {
            if (_contextPopup != null) { Window w = _contextPopup; _contextPopup = null; try { w.Close(); } catch { } }
        }

        private void TogglePhoneMediaPlayPause()
        {
            bool hasActive = (_lastMedia != null && _lastMedia.Active && !string.IsNullOrWhiteSpace(_lastMedia.Title));
            bool wantPlay = !(_lastMedia != null && _lastMedia.IsPlaying);
            if (_lastMedia != null) _lastMedia.IsPlaying = wantPlay;
            _dynamicCenter.UpdateMedia(_lastMedia, _lastCoverImg);
            _widgetHost.UpdateMedia(_lastMedia, _lastCoverImg, GetCurrentLyricTop());

            ThreadPool.QueueUserWorkItem(delegate
            {
                // First-Click Cold Start Fix: if NO media session is active yet on the phone, wake the preferred
                // (or first installed) phone music app first so Android registers a MediaSession and starts playing!
                if (wantPlay && !hasActive)
                {
                    string playerPkg = _cfg.AudioPhonePlayerPkg;
                    if (string.IsNullOrWhiteSpace(playerPkg))
                    {
                        try
                        {
                            List<AudioPlayerChoice> apps = PlayerPickerService.DetectPhoneMusicApps(_adb, _target);
                            if (apps != null && apps.Count > 0) playerPkg = apps[0].PathOrPackage;
                        }
                        catch { }
                    }
                    if (!string.IsNullOrWhiteSpace(playerPkg))
                    {
                        _adb.Shell(_target, "monkey -p " + playerPkg + " -c android.intent.category.LAUNCHER 1 2>/dev/null", 1800);
                        Thread.Sleep(550);
                    }
                }

                bool ok = (_companion.IsConnected && _companion.SendMediaControl(wantPlay ? "play" : "pause"));
                if (!ok || !_companion.HasMediaSessionAccess || !hasActive)
                {
                    _adb.Shell(_target, wantPlay ? "cmd media_session dispatch play 2>/dev/null || input keyevent 126" : "cmd media_session dispatch pause 2>/dev/null || input keyevent 127", 1500);
                }

                if (wantPlay && !hasActive)
                {
                    Thread.Sleep(450);
                    if (_companion.IsConnected) _companion.SendCommand("get_media", null);
                    Dispatcher.BeginInvoke(new Action(delegate { if (!_isClosed) PollPhoneAsync(); }));
                }
            });
        }

        private void OnWindowsNotificationClicked(string pkg, string appName)
        {
            if (_isClosed || string.IsNullOrWhiteSpace(pkg)) return;
            string lbl = string.IsNullOrWhiteSpace(appName) ? pkg : appName;
            ShowToast("▶ " + lbl + "...", 2.2);
            ThreadPool.QueueUserWorkItem(delegate
            {
                bool ok = _handoff.SpawnIndependentAppWindow(_target, pkg, lbl, _cfg, _dev, _scCaps, null, UiFactory.AppIconPath, _t.Primary);
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (_isClosed) return;
                    _dynamicCenter.UpdateOpenAppsBubble(_handoff.GetOpenAppWindows());
                    ShowToast(ok ? ("❐ " + lbl) : ("Could not open " + lbl), 2.4);
                }));
            });
        }

        private void ToggleLyricsCapsule()
        {
            _lyricsOpen = !_lyricsOpen;
            _dynamicCenter.SetLyricsActive(_lyricsOpen);
            if (!_lyricsOpen) { CloseLyricsCapsule(); return; }

            if (_lyricsWin == null)
            {
                _lyricsWin = new Window
                {
                    Title = "SyncFrame DeX Lyrics", Width = 452, SizeToContent = SizeToContent.Height,
                    WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = Brushes.Transparent,
                    Topmost = true, ShowInTaskbar = false, FontFamily = new FontFamily("Segoe UI, Tahoma")
                };
                StackPanel sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                _lyrTop = new TextBlock { Text = "♪ ...", Foreground = ThemeTokens.BrushOf(_t.Primary), FontSize = 11.2, FontWeight = FontWeights.Bold, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap };
                _lyrBot = new TextBlock { Text = "", Foreground = ThemeTokens.BrushOf(_t.OnSurfaceVar), FontSize = 9.4, Opacity = 0.88, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 1, 0, 0), Visibility = Visibility.Collapsed };
                sp.Children.Add(_lyrTop); sp.Children.Add(_lyrBot);
                _lyricsWin.Content = UiFactory.CreateGlassShell(_t, new Thickness(16, 7, 16, 7), sp, 16.0, false);
                GlassWindowHelper.AttachGlass(_lyricsWin, _cfg, 16.0);
                RepositionLyricsCapsule();
                _lyricsWin.Show();
            }
            UpdateLyricsText();
        }

        private void CloseLyricsCapsule()
        {
            if (_lyricsWin != null) { Window w = _lyricsWin; _lyricsWin = null; _lyrTop = null; _lyrBot = null; try { w.Close(); } catch { } }
        }

        private void PollPhoneAsync()
        {
            if (_pollInFlight || _isClosed || AdbFileSyncService.IsAnyTransferActive || VirtualDragOutService.IsTransferActive) return;
            _pollInFlight = true;
            _pollTicks++;
            bool checkStorage = (_pollTicks == 1 || (_pollTicks % 5) == 0);

            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    // Auto-recover Audio Bridge if scrcpy audio stream ever dropped!
                    if (!_audioStarting && _cfg.AudioRoute != "Phone" && !_sc.IsRunning)
                    {
                        _sc.PollWatchdog(_target);
                    }

                    BatteryThermalSnapshot bat = _batSvc.Poll(_target);
                    List<PhoneNotificationItem> notifs = _notifSvc.PollActive(_target);
                    WindowsNotificationBridge.PublishBatch(notifs);
                    PhoneNowPlaying media = _audSvc.ReadPhoneNowPlaying(_target);
                    QuickControlState qs = _qsSvc.ReadState(_target);

                    double usedGb = _storageUsedGb, totalGb = _storageTotalGb;
                    if (checkStorage)
                    {
                        AdbResult df = _adb.Shell(_target, "df -k /data 2>/dev/null | tail -n 1", 1600);
                        if (df.Success && !string.IsNullOrWhiteSpace(df.Output))
                        {
                            MatchCollection nums = Regex.Matches(df.Output, @"\b(\d{4,})\b");
                            long totKb, usedKb;
                            if (nums.Count >= 2 && long.TryParse(nums[0].Value, out totKb) && long.TryParse(nums[1].Value, out usedKb) && totKb > 0)
                            {
                                totalGb = totKb / (1024.0 * 1024.0);
                                usedGb = usedKb / (1024.0 * 1024.0);
                            }
                        }
                    }

                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        if (_isClosed) return;
                        _lastBat = bat;
                        _lastNotifs = notifs ?? new List<PhoneNotificationItem>();
                        _lastQs = qs;
                        _lastMedia = media ?? new PhoneNowPlaying();
                        _storageUsedGb = usedGb;
                        _storageTotalGb = totalGb;

                        _tbBatTxt.Text = bat.ShortChipText;
                        _tbBatTxt.Foreground = ThemeTokens.BrushOf(bat.ShouldThrottle ? _t.OnErrCont : (bat.IsWarm ? _t.WarnAmber : _t.OkGreen));
                        _dynamicCenter.UpdateTelemetry(bat);
                        PushSnapshotToWidgets();

                        if (_lastNotifs.Count > 0)
                        {
                            _tbNotifBadgeTxt.Text = _lastNotifs.Count > 9 ? "9+" : _lastNotifs.Count.ToString();
                            _tbNotifBadge.Visibility = Visibility.Visible;
                            if (_lastNotifs[0].Signature != _lastNotifSig)
                            {
                                _lastNotifSig = _lastNotifs[0].Signature;
                                _dynamicCenter.ShowNotification(_lastNotifs[0]);
                            }
                        }
                        else _tbNotifBadge.Visibility = Visibility.Collapsed;

                        if (_lastMedia.Active && !string.IsNullOrWhiteSpace(_lastMedia.Title))
                        {
                            _mediaPosSec = _lastMedia.PositionMs / 1000.0;
                            _lastMediaStep = DateTime.UtcNow;
                            if (!string.Equals(_lastMediaTitle, _lastMedia.Title, StringComparison.OrdinalIgnoreCase))
                            {
                                _lastMediaTitle = _lastMedia.Title;
                                _mediaLyrics = new List<LrcLine>();
                                _lastCoverImg = null;
                                FetchMediaArtAndLyrics(_lastMedia);
                            }
                        }
                        _dynamicCenter.UpdateMedia(_lastMedia, _lastCoverImg);
                        _widgetHost.UpdateMedia(_lastMedia, _lastCoverImg, GetCurrentLyricTop());
                    }));
                }
                catch { }
                finally { _pollInFlight = false; }
            });
        }

        private void PushSnapshotToWidgets()
        {
            _widgetHost.UpdateDeviceSnapshot(_lastBat, _lastQs, _phoneScreenOff, _storageUsedGb, _storageTotalGb);
            _widgetHost.UpdateMedia(_lastMedia, _lastCoverImg, GetCurrentLyricTop());
            _widgetHost.RefreshClipboardWidget();
        }

        private void FetchMediaArtAndLyrics(PhoneNowPlaying np)
        {
            int seq = Interlocked.Increment(ref _mediaMetaSeq);
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    List<AudioTrack> cachedIdx = _audSvc.LoadLibraryIndex(_cfg.AudioMusicRoot);
                    AudioLibraryService.StreamResolvedMedia r = _audSvc.ResolveStreamCoverAndLyrics(_target, np, cachedIdx);
                    if (seq != _mediaMetaSeq || _isClosed) return;
                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        if (seq != _mediaMetaSeq || _isClosed) return;
                        _mediaLyrics = r.Lyrics ?? new List<LrcLine>();
                        if (r.CoverBytes != null && r.CoverBytes.Length > 256)
                        {
                            try
                            {
                                GlobalChromaticSyncService.ApplyCoverBytes(r.CoverBytes, np.Title, np.IsPlaying);
                                using (MemoryStream ms = new MemoryStream(r.CoverBytes))
                                {
                                    BitmapImage bi = new BitmapImage();
                                    bi.BeginInit(); bi.CacheOption = BitmapCacheOption.OnLoad; bi.DecodePixelWidth = 220; bi.StreamSource = ms; bi.EndInit(); bi.Freeze();
                                    _lastCoverImg = bi;
                                }
                            }
                            catch { }
                        }
                        _dynamicCenter.UpdateMedia(_lastMedia, _lastCoverImg);
                        UpdateLyricsText();
                    }));
                }
                catch { }
            });
        }

        private string GetCurrentLyricTop()
        {
            if (_mediaLyrics == null || _mediaLyrics.Count == 0) return "";
            int idx = LrcParser.FindActiveIndex(_mediaLyrics, _mediaPosSec);
            if (idx < 0) idx = 0;
            return _mediaLyrics[idx].PrimaryText;
        }

        private void UpdateLyricsText()
        {
            string top = "", bot = "";
            if (_mediaLyrics != null && _mediaLyrics.Count > 0)
            {
                int idx = LrcParser.FindActiveIndex(_mediaLyrics, _mediaPosSec);
                if (idx < 0) idx = 0;
                top = _mediaLyrics[idx].PrimaryText;
                bot = _mediaLyrics[idx].SecondaryText;
            }
            _widgetHost.UpdateMedia(_lastMedia, _lastCoverImg, top);
            if (_lyrTop != null)
            {
                _lyrTop.Text = string.IsNullOrEmpty(top) ? (_cfg.Lang == "FA" ? "♪ لایریکس برای این آهنگ پیدا نشد" : "♪ No synced lyrics") : top;
                if (_lyrBot != null) { _lyrBot.Text = bot ?? ""; _lyrBot.Visibility = string.IsNullOrEmpty(bot) ? Visibility.Collapsed : Visibility.Visible; }
                if (_lyricsWin != null) GlassWindowHelper.RefreshClip(_lyricsWin, 16.0);
            }
        }

        private void OnUiTick(object sender, EventArgs e)
        {
            if (_isClosed) return;
            _uiTicks++;

            if ((_uiTicks % 3) == 0) UpdateClockVisuals();
            if ((_uiTicks % 4) == 0)
            {
                _handoff.SyncForegroundActiveApp();
                _dynamicCenter.UpdateOpenAppsBubble(_handoff.GetOpenAppWindows());
                _dynamicCenter.TickRefresh(AdbFileSyncService.IsAnyTransferActive || VirtualDragOutService.IsTransferActive);
            }

            if (_cfg.DexTaskbarAutoHide)
            {
                Win32Native.POINT cpt;
                bool mouseNearDock = false;
                bool isTop = string.Equals(_cfg.DexWorkspaceDockPos, "Top", StringComparison.OrdinalIgnoreCase);
                if (Win32Native.GetCursorPos(out cpt))
                {
                    PresentationSource src = PresentationSource.FromVisual(this);
                    double dy = (src != null && src.CompositionTarget != null) ? src.CompositionTarget.TransformFromDevice.M22 : 1.0;
                    double my = cpt.Y * dy;
                    mouseNearDock = isTop ? (my <= Top + 68) : (my >= Top + ActualHeight - 68);
                }
                if (mouseNearDock || !string.IsNullOrEmpty(_openSheetTag) || _dynamicCenter.IsAppCapsuleExpanded)
                {
                    _dockRevealUntil = DateTime.UtcNow.AddMilliseconds(950);
                    if (_dockOverlay.Visibility != Visibility.Visible) _dockOverlay.Visibility = Visibility.Visible;
                }
                else if (DateTime.UtcNow > _dockRevealUntil && _dockOverlay.Visibility == Visibility.Visible)
                {
                    _dockOverlay.Visibility = Visibility.Collapsed;
                }
            }

            if (_lastMedia != null && _lastMedia.Active && _lastMedia.IsPlaying)
            {
                DateTime nowU = DateTime.UtcNow;
                double dt = (nowU - _lastMediaStep).TotalSeconds;
                if (dt > 0 && dt < 1.5) _mediaPosSec += dt;
                _lastMediaStep = nowU;
                if ((_uiTicks % 2) == 0) UpdateLyricsText();
            }
        }

        private void UpdateClockVisuals()
        {
            DateTime now = DateTime.Now;
            _tbClockTime.Text = now.ToString("h:mm tt");
            _tbClockDate.Text = FormatTaskbarDate(now, _cfg.Lang == "FA");
            _widgetHost.UpdateClocks();
        }

        private static string FormatTaskbarDate(DateTime dt, bool persian)
        {
            if (persian)
            {
                try
                {
                    System.Globalization.PersianCalendar pc = new System.Globalization.PersianCalendar();
                    return string.Format("{0}/{1:00}/{2:00}", pc.GetYear(dt), pc.GetMonth(dt), pc.GetDayOfMonth(dt));
                }
                catch { }
            }
            return dt.ToString("M/d/yyyy");
        }

        private void ShowToast(string msg, double seconds)
        {
            _dynamicCenter.ShowToast(msg, seconds);
        }
    }
}
