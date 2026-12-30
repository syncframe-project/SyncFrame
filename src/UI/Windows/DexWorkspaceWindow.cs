using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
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
        private Action<string> _compAutoUpdHandler;
        private Action<string> _compClipHandler;
        private Action<BatteryThermalSnapshot> _compTelemetryHandler;
        private Action<IncomingCallState> _compCallHandler;
        private Action<string> _compMonetHandler;
        private Action<List<PhoneNotificationItem>> _compNotifsHandler;
        private Action<string, string> _compShareHandler;
        private Action _superHubChangedHandler;
        private Action<bool> _winDragStateHandler;
        private Action<Dictionary<string, object>> _dexMagicHandler;
        private LaserOverlayWindow _dexLaserWin;
        private CalibrationOverlayWindow _dexCalWin;
        private readonly MagicHomographySolver _dexHomography = new MagicHomographySolver();
        private Border _privacyShieldOverlay;
        private Window _privacyShieldWin;
        private Window _morphSheetWin;
        private HorizontalAlignment _morphSheetAlign = HorizontalAlignment.Left;
        private bool _morphSheetTop = false;
        private int _sheetAnimToken = 0;
        private BitmapSource _dexWidgetBlurBmp;
        private Action<string, string, int, double> _compStp2ProgHandler;
        private bool _privacyShieldActive = false;
        private Action<bool> _compPrivacyHandler;
        private Action<string> _compScrcpyDropHandler;
        private Action _compHandshakeWpHandler;
        private Action _dexGlassChangedHandler;
        private static readonly Regex RxImeSubtype1 = new Regex(@"mCurrent(?:InputMethod)?Subtype[^\r\n]*?locale=([A-Za-z_-]+)", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex RxImeSubtype2 = new Regex(@"subtype=[^\r\n]*?locale=([A-Za-z_-]+)", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private HwndSource _mediaHotkeySrc;
        private bool _mediaHotkeysRegistered;
        private Action<string> _liveConfigSyncHandler;
        private ConnectionSupervisor _supervisor;
        private Action<int> _unifiedVolHandler;
        private AudioStudioWindow _floatingAudioWin;
        private FileExplorerWindow _floatingFilesWin;
        private string _widgetSearchText = "";
        private ThemeTokens _t;

        private readonly Grid _rootGrid;
        private readonly Border _wallpaperLayer;
        private readonly LuminaGlassAtmosphere _glassAtmosphere;
        private readonly Border _wallpaperDimLayer;
        private readonly BlurEffect _dexSheetBlurFx;
        private DateTime _lastScreenToggleUtc = DateTime.MinValue;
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
        private readonly Dictionary<string, ImageBrush> _wpThumbCache = new Dictionary<string, ImageBrush>(StringComparer.OrdinalIgnoreCase);

        // Left & Right Capsule Controls (ALL wired for instant album-cover chromatic sync!)
        private readonly Button _tbBtnAllApps;
        private readonly Border _tbAllAppsIconHost;
        private readonly TextBlock _tbAllAppsTxt;
        private readonly Button _tbBtnWidgets;
        private readonly Button _tbBtnWall;
        private readonly Button _tbBtnFiles;
        private readonly Button _tbBtnAudio;
        private readonly Button _tbBtnScreen;
        private readonly Button _tbBtnNotif;
        private readonly Border _tbQsIconHost;
        private readonly TextBlock _tbNotifBadgeTxt;
        private readonly Border _tbNotifBadge;
        private readonly Border _qsChipBtn;
        private readonly TextBlock _tbBatTxt;
        private readonly TextBlock _tbClockTime;
        private readonly TextBlock _tbClockDate;

        private int _calViewYear = 0;
        private int _calViewMonth = 0;
        private DateTime _calSelectedDate = DateTime.Today;
        private TextBlock _calLiveClockTxt;

        private Border _companionPromptCard;
        private bool _companionPromptDismissedThisSession = false;

        private readonly DispatcherTimer _iconRefreshTimer;
        private bool _pendingIconRefresh = false;
        private string _widgetGalleryTab = "Lumina";
        private string _qsTab = "Controls";
        private int _lastFgKbLangId = 0;
        private bool _wasChildScrcpyFocused = false;
        private bool? _androidKnownPersian = null;
        private volatile bool _kbSyncInFlight = false;
        private DateTime _lastLangSwitchSentUtc = DateTime.MinValue;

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
        private string _lastKnownMediaPkg = "";
        private string _lastNotifSig = "";
        private string _lastLyrDispSig = "";
        private string _lastClockMin = "";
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
                LaunchSystem = delegate(string key) { LaunchDesktopItem(new DexDesktopItem { Kind = "System", PackageName = key, Title = key }); },
                ShowToast = delegate(string msg) { ShowToast(msg, 2.4); }
            });

            _widgetHost.ReloadPlugins(_baseDir);
            WireCompanionEvents();

            _rootGrid = new Grid();

            // Layer 0: Glassmorphic Wallpaper + Live GPU-Cached Chromatic Caustics + Readability Dimmer
            // CRITICAL GPU FIX: NEVER attach BlurEffect at startup or alongside BitmapCache!
            // In WPF D3D9, Effect != null (even Radius=0) + BitmapCache on a 1920x1080 surface causes
            // full-screen shader passes every frame AND render-target texture aliasing onto widgets!
            _dexSheetBlurFx = new BlurEffect { Radius = 0.0, RenderingBias = RenderingBias.Performance };
            _wallpaperLayer = new Border { HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch };
            LuminaMotion.EnableGpuCache(_wallpaperLayer);
            _glassAtmosphere = new LuminaGlassAtmosphere(
                GlobalChromaticSyncService.EffectiveSeedHex(_cfg),
                GlobalChromaticSyncService.EffectiveSecondaryHex(_cfg),
                _cfg.DexGlassLightMotion,
                _cfg.DexGlassLightIntensity,
                _cfg.DexGlassFloorReflection);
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
            bool isGlassInit = (_t == null || _t.IsGlass);
            _morphSheet = new Border
            {
                Visibility = Visibility.Collapsed,
                CornerRadius = new CornerRadius(isGlassInit ? 22 : 26),
                Padding = new Thickness(16, 14, 16, 14),
                Background = ThemeTokens.BrushOf(isGlassInit ? _t.GlassSheetBg : _t.SurfaceOverlay),
                BorderBrush = ThemeTokens.BrushOf(isGlassInit ? (_t.LuminaRim ?? "#58FFFFFF") : _t.WinBorder),
                BorderThickness = new Thickness(isGlassInit ? 1.0 : 1.55),
                Effect = new DropShadowEffect { Color = Colors.Black, BlurRadius = isGlassInit ? 24 : 28, ShadowDepth = 6, Opacity = isGlassInit ? 0.52 : 0.64, RenderingBias = RenderingBias.Performance }
            };
            _morphSheet.Visibility = Visibility.Visible;
            _morphSheet.Effect = null;

            // Layer 3: 3 SEPARATE FLOATING GLASS CAPSULES (TOP OR BOTTOM!)
            _dockOverlay = new Grid { HorizontalAlignment = HorizontalAlignment.Stretch };
            Panel.SetZIndex(_dockOverlay, 70);

            // ---- CAPSULE 1 (LEFT) ----
            StackPanel leftRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            StackPanel appsBtnSp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _tbAllAppsIconHost = new Border { VerticalAlignment = VerticalAlignment.Center, Child = VectorIcons.Create("Apps", 14, _t.OnPrimary) };
            _tbAllAppsTxt = new TextBlock
            {
                Text = fa ? "برنامه‌ها" : "Apps",
                Foreground = ThemeTokens.BrushOf(_t.OnPrimary),
                FontSize = 10.6, FontWeight = FontWeights.Bold,
                Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center
            };
            appsBtnSp.Children.Add(_tbAllAppsIconHost);
            appsBtnSp.Children.Add(_tbAllAppsTxt);
            _tbBtnAllApps = UiFactory.CreatePillButton("", _t.Primary, _t.OnPrimary, 34, 17, 10.4);
            _tbBtnAllApps.Content = appsBtnSp; _tbBtnAllApps.Padding = new Thickness(12, 0, 12, 0); _tbBtnAllApps.Margin = new Thickness(0, 0, 6, 0);
            _tbBtnAllApps.ToolTip = fa ? "باز / بسته کردن کشوی برنامه‌های گوشی" : "Toggle Android App Drawer";
            _tbBtnAllApps.Click += delegate { ToggleSheet("Apps"); };
            leftRow.Children.Add(_tbBtnAllApps);

            _tbBtnWidgets = UiFactory.CreateIconButton("Widgets", 15, "#FFF1F5F9", "Transparent", 34, fa ? "گالری ویجت‌ها + ویجت‌های گوشی" : "Toggle Widget Gallery (+ Phone Widgets)");
            _tbBtnWidgets.Margin = new Thickness(0, 0, 2, 0);
            _tbBtnWidgets.Click += delegate { ToggleSheet("Widgets"); };
            leftRow.Children.Add(_tbBtnWidgets);

            _tbBtnWall = UiFactory.CreateIconButton("Wallpaper", 15, "#FFF1F5F9", "Transparent", 34, fa ? "استودیوی پس‌زمینه" : "Toggle Wallpaper Studio");
            _tbBtnWall.Margin = new Thickness(0, 0, 2, 0);
            _tbBtnWall.Click += delegate { ToggleSheet("Wallpaper"); };
            leftRow.Children.Add(_tbBtnWall);

            _tbBtnFiles = UiFactory.CreateIconButton("Folder", 15, "#FFF1F5F9", "Transparent", 34, fa ? "باز / بسته کردن فایل‌منیجر دوطرفه" : "Toggle Two-Way File Explorer");
            _tbBtnFiles.Margin = new Thickness(0, 0, 2, 0);
            _tbBtnFiles.Click += delegate { ToggleEmbeddedFileExplorer(); };
            leftRow.Children.Add(_tbBtnFiles);

            _tbBtnAudio = UiFactory.CreateIconButton("Audio", 15, "#FFF1F5F9", "Transparent", 34, fa ? "باز / بسته کردن پنجره استودیوی صوتی" : "Toggle Audio Studio Window (inside DeX)");
            _tbBtnAudio.Click += delegate { ToggleEmbeddedAudioStudio(); };
            leftRow.Children.Add(_tbBtnAudio);

            _leftCapsule = new Border
            {
                Height = isGlassInit ? 46 : 48, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom,
                CornerRadius = new CornerRadius(isGlassInit ? 23 : 24), Padding = new Thickness(6, 0, 8, 0),
                Background = ThemeTokens.BrushOf(isGlassInit ? _t.GlassCapsuleBg : _t.WinBg),
                BorderBrush = ThemeTokens.BrushOf(isGlassInit ? (_t.LuminaRim ?? "#52FFFFFF") : _t.WinBorder), BorderThickness = new Thickness(isGlassInit ? 1.0 : 1.55),
                Effect = new DropShadowEffect { Color = Colors.Black, BlurRadius = isGlassInit ? 18 : 22, ShadowDepth = 4, Opacity = isGlassInit ? 0.42 : 0.56, RenderingBias = RenderingBias.Performance },
                Child = leftRow
            };
            LuminaMotion.EnableGpuCache(_leftCapsule);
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
                    CloseOpenApp = CloseOpenAppByPackage,
                    AnswerCall = delegate(string route)
                    {
                        if (_lastMedia != null && _lastMedia.IsPlaying) TogglePhoneMediaPlayPause();
                        CallRoutingService.AnswerCallAsync(_target, route, _adb, _companion, delegate(string fb)
                        {
                            Dispatcher.BeginInvoke(new Action(delegate { if (!_isClosed) ShowToast(fb, 2.5); }));
                        });
                    },
                    DeclineCall = delegate { CallRoutingService.DeclineCallAsync(_target, _adb, _companion); },
                    OpenAppContextMenu = OpenRunningAppContextMenu,
                    DialPhoneNumber = DialLocalPhoneNumber,
                    StartDocScan = StartPhoneDocScan,
                    TogglePrivacyShield = delegate { SetPrivacyShield(!_privacyShieldActive); }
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
            _tbQsIconHost = new Border { VerticalAlignment = VerticalAlignment.Center, Child = VectorIcons.Create("Sliders", 13, _t.Primary) };
            qsRow.Children.Add(_tbQsIconHost);
            _tbBatTxt = new TextBlock { Text = "--%", Foreground = ThemeTokens.BrushOf(_t.OkGreen), FontSize = 10.2, FontWeight = FontWeights.Bold, Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            qsRow.Children.Add(_tbBatTxt);
            _qsChipBtn = new Border
            {
                Background = ThemeTokens.BrushOf(isGlassInit ? "#22FFFFFF" : _t.SurfaceHigh),
                BorderBrush = ThemeTokens.BrushOf(isGlassInit ? "#26FFFFFF" : _t.WinBorder2),
                BorderThickness = new Thickness(isGlassInit ? 0.7 : 1.0),
                CornerRadius = new CornerRadius(isGlassInit ? 14 : 17),
                Padding = new Thickness(9, 5, 9, 5), Margin = new Thickness(0, 0, 4, 0), Cursor = Cursors.Hand,
                ToolTip = fa ? "باز / بسته کردن تنظیمات سریع گوشی و DeX" : "Toggle Quick Settings",
                Child = qsRow
            };
            LuminaMotion.AttachInteractiveSpring(_qsChipBtn, 1.03, 0.96);
            _qsChipBtn.MouseLeftButtonUp += delegate { ToggleSheet("QuickSettings"); };
            rightRow.Children.Add(_qsChipBtn);

            Grid bellHost = new Grid { Margin = new Thickness(0, 0, 3, 0) };
            _tbBtnNotif = UiFactory.CreateIconButton("Bell", 14, "#FFF1F5F9", "Transparent", 34, fa ? "اعلان‌های گوشی" : "Phone Notifications");
            _tbBtnNotif.Click += delegate { ToggleSheet("Notifications"); };
            _tbNotifBadgeTxt = new TextBlock { Text = "0", Foreground = Brushes.White, FontSize = 8.0, FontWeight = FontWeights.Bold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            _tbNotifBadge = new Border
            {
                MinWidth = 15, Height = 15, CornerRadius = new CornerRadius(7.5),
                Background = ThemeTokens.BrushOf("#FFEF4444"),
                HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top,
                Visibility = Visibility.Collapsed, IsHitTestVisible = false,
                Child = _tbNotifBadgeTxt
            };
            bellHost.Children.Add(_tbBtnNotif); bellHost.Children.Add(_tbNotifBadge);
            rightRow.Children.Add(bellHost);

            bool initPersianCal = string.Equals(_cfg.DexCalendarMode, "Persian", StringComparison.OrdinalIgnoreCase);
            StackPanel clkSp = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            _tbClockTime = new TextBlock { Text = DateTime.Now.ToString("h:mm tt"), Foreground = Brushes.White, FontSize = 10.8, FontWeight = FontWeights.Bold, HorizontalAlignment = HorizontalAlignment.Right };
            _tbClockDate = new TextBlock { Text = DexCalendarHelper.FormatShortDate(DateTime.Now, initPersianCal), Foreground = ThemeTokens.BrushOf("#CCD2DCEB"), FontSize = 8.6, HorizontalAlignment = HorizontalAlignment.Right };
            clkSp.Children.Add(_tbClockTime); clkSp.Children.Add(_tbClockDate);
            Border clkTray = new Border { Background = Brushes.Transparent, CornerRadius = new CornerRadius(12), Padding = new Thickness(7, 3, 7, 3), Margin = new Thickness(0, 0, 4, 0), Cursor = Cursors.Hand, ToolTip = fa ? "ساعت و تقویم (شمسی / میلادی)" : "Clock & Calendar (Persian / Gregorian)", Child = clkSp };
            clkTray.MouseEnter += delegate { clkTray.Background = ThemeTokens.BrushOf("#26FFFFFF"); };
            clkTray.MouseLeave += delegate { clkTray.Background = Brushes.Transparent; };
            clkTray.MouseLeftButtonUp += delegate { ToggleSheet("CalendarClock"); };
            rightRow.Children.Add(clkTray);

            Button bMinDesk = UiFactory.CreateIconButton("Minimize", 12, "#FFF1F5F9", "Transparent", 28, fa ? "کوچک کردن دسکتاپ" : "Minimize Workspace");
            bMinDesk.Margin = new Thickness(0, 0, 2, 0);
            bMinDesk.Click += delegate { WindowState = WindowState.Minimized; };
            Button bExitDesk = UiFactory.CreateIconButton("Power", 13, "#FFFFE4E6", "#999F1239", 30, fa ? "بازگشت به لانچر" : "Exit DeX Workspace");
            bExitDesk.Click += delegate { NextAction = "Launcher"; Close(); };
            rightRow.Children.Add(bMinDesk); rightRow.Children.Add(bExitDesk);

            _rightCapsule = new Border
            {
                Height = isGlassInit ? 46 : 48, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom,
                CornerRadius = new CornerRadius(isGlassInit ? 23 : 24), Padding = new Thickness(8, 0, 8, 0),
                Background = ThemeTokens.BrushOf(isGlassInit ? _t.GlassCapsuleBg : _t.WinBg),
                BorderBrush = ThemeTokens.BrushOf(isGlassInit ? (_t.LuminaRim ?? "#52FFFFFF") : _t.WinBorder), BorderThickness = new Thickness(isGlassInit ? 1.0 : 1.55),
                Effect = new DropShadowEffect { Color = Colors.Black, BlurRadius = isGlassInit ? 18 : 22, ShadowDepth = 4, Opacity = isGlassInit ? 0.42 : 0.56, RenderingBias = RenderingBias.Performance },
                Child = rightRow
            };
            LuminaMotion.EnableGpuCache(_rightCapsule);
            _dockOverlay.Children.Add(_rightCapsule);

            _rootGrid.Children.Add(_dockOverlay);

            // Phase 3 Privacy Shield Overlay (Ctrl+Alt+P or 1-tap from Phone -> instant frosted privacy veil!)
            StackPanel privSp = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
            privSp.Children.Add(new Border
            {
                Width = 64, Height = 64, CornerRadius = new CornerRadius(20),
                Background = ThemeTokens.BrushOf(_t.PrimaryCont), HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 14),
                Child = VectorIcons.Create("Eye", 30, _t.OnPrimaryCont)
            });
            privSp.Children.Add(new TextBlock
            {
                Text = fa ? "پرده حریم خصوصی SyncFrame فعال است" : "SyncFrame Privacy Shield Active",
                Foreground = Brushes.White, FontSize = 18.0, FontWeight = FontWeights.Bold, HorizontalAlignment = HorizontalAlignment.Center
            });
            privSp.Children.Add(new TextBlock
            {
                Text = fa ? "اعلان‌ها و میزکار موقتاً مخفی شدند — برای بازگشت Ctrl+Alt+P بزن یا روی دکمه زیر کلیک کن" : "Workspace & notifications hidden — press Ctrl+Alt+P or click below to resume",
                Foreground = ThemeTokens.BrushOf(_t.OnSurfaceVar), FontSize = 11.0, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 6, 0, 16)
            });
            Button bUnlockPriv = UiFactory.CreatePillButton(fa ? "باز کردن پرده حریم خصوصی" : "Disable Privacy Shield", _t.Primary, _t.OnPrimary, 36, 12, 10.6);
            bUnlockPriv.Width = 220;
            bUnlockPriv.Click += delegate { SetPrivacyShield(false); };
            privSp.Children.Add(bUnlockPriv);
            _privacyShieldOverlay = new Border
            {
                Background = ThemeTokens.BrushOf("#F505070C"),
                Visibility = Visibility.Collapsed,
                Child = privSp
            };
            Panel.SetZIndex(_privacyShieldOverlay, 95);
            _rootGrid.Children.Add(_privacyShieldOverlay);
            AllowDrop = true;
            PreviewDragOver += delegate(object s, DragEventArgs e)
            {
                if (e.Data != null && e.Data.GetDataPresent(DataFormats.FileDrop))
                {
                    e.Effects = DragDropEffects.Copy;
                    e.Handled = true;
                }
            };
            PreviewDrop += delegate(object s, DragEventArgs e)
            {
                if (e.Data == null || !e.Data.GetDataPresent(DataFormats.FileDrop)) return;
                if (_openSheetTag == "SuperHub") return;
                string[] files = e.Data.GetData(DataFormats.FileDrop) as string[];
                if (files == null || files.Length == 0 || !File.Exists(files[0])) return;
                e.Handled = true;
                SharePcFileToActiveDexAppAsync(files[0]);
            };
            Content = _rootGrid;

            ApplyWallpaper();
            ApplyDockPosition(false);

            _uiTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
            _uiTimer.Tick += OnUiTick;

            _pollTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4.0) };
            _pollTimer.Tick += delegate { PollPhoneAsync(); };

            _iconRefreshTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(350) };
            _iconRefreshTimer.Tick += delegate
            {
                _iconRefreshTimer.Stop();
                if (_isClosed || !_pendingIconRefresh) return;
                _pendingIconRefresh = false;
                RebuildDesktopCanvas(false);
                _dynamicCenter.UpdateOpenAppsBubble(_handoff.GetOpenAppWindows());
                if (_openSheetTag == "Apps") _morphSheet.Child = BuildInlineAppDrawerSheet();
            };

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
                RegisterDexMediaHotkeys();
                LoadDexMonitorCalibration();
                _dexGlassChangedHandler = delegate { Dispatcher.BeginInvoke(new Action(delegate { if (!_isClosed) RefreshGlassVisualsOnly(); })); };
                GlassWindowHelper.GlassAppearanceChanged += _dexGlassChangedHandler;
                try
                {
                    IntPtr h = new System.Windows.Interop.WindowInteropHelper(this).Handle;
                    Win32Native.ApplyWindowIcon(h, UiFactory.AppIconPath);
                    Win32Native.EnableDragDropFilter(h);
                }
                catch { }
            };

            _winDragStateHandler = delegate(bool isDragging)
            {
                if (_isClosed || _glassAtmosphere == null) return;
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (_glassAtmosphere != null) _glassAtmosphere.SetInteractionBusy(isDragging || !string.IsNullOrEmpty(_openSheetTag));
                }));
            };
            GlassWindowHelper.WindowDragStateChanged += _winDragStateHandler;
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
                UnifiedVolumeService.Initialize(_cfg);
                _unifiedVolHandler = delegate(int pct)
                {
                    if (_isClosed) return;
                    Dispatcher.BeginInvoke(new Action(delegate { if (!_isClosed) _dynamicCenter.ShowVolumeHud(pct); }));
                };
                UnifiedVolumeService.VolumeChangedPercent += _unifiedVolHandler;
                WindowsNotificationBridge.SetClickHandler(OnWindowsNotificationClicked);
                if (GlobalClipboardSyncManager.Current != null) GlobalClipboardSyncManager.Current.OnClipboardEvent += _clipEvtHandler;
                if (_power != null) ThreadPool.QueueUserWorkItem(delegate { try { _power.AcquireSessionKeepAwake(_target); } catch { } });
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
                _supervisor = new ConnectionSupervisor(_adb, _target);
                _supervisor.Start();
                _uiTimer.Start();
                _pollTimer.Start();
                CheckAndPromptCompanionInstallAsync();
                ShowToast(fa ? "میزکار Lumina DeX آماده است" : "Lumina DeX Workspace Ready", 2.6);
            };

            StateChanged += delegate
            {
                if (_glassAtmosphere != null) _glassAtmosphere.SetPaused(WindowState == WindowState.Minimized);
            };
            SizeChanged += delegate { RebuildDesktopCanvas(false); Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(delegate { if (!_isClosed) { RebuildWidgetBlurredWallpaper(); RefreshAllWidgetBlurCrops(); } })); };
            PreviewKeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.Key == Key.Escape) { CloseActiveSheet(); CloseContextPopup(); return; }
                ModifierKeys mods = Keyboard.Modifiers;
                if (mods == ModifierKeys.None && e.Key == Key.Space && string.IsNullOrEmpty(_openSheetTag))
                {
                    DependencyObject foc = Keyboard.FocusedElement as DependencyObject;
                    bool inText = (foc is System.Windows.Controls.Primitives.TextBoxBase) || (foc is PasswordBox);
                    if (!inText)
                    {
                        e.Handled = true;
                        if (e.IsRepeat) return;
                        TogglePhoneScreenPower();
                        return;
                    }
                }
                if ((mods & ModifierKeys.Alt) == ModifierKeys.Alt)
                {
                    Key realKey = (e.Key == Key.System) ? e.SystemKey : e.Key;
                    if (realKey == Key.Space) { e.Handled = true; ToggleSheet("DynamicHub"); return; }
                    if (realKey >= Key.D1 && realKey <= Key.D6)
                    {
                        int idx = (int)(realKey - Key.D1);
                        List<ChildAppWindowInfo> open = _handoff.GetOpenAppWindows();
                        if (idx >= 0 && idx < open.Count)
                        {
                            e.Handled = true;
                            _handoff.FocusAppWindow(open[idx].PackageName);
                        }
                        return;
                    }
                    if (realKey == Key.Left || realKey == Key.Right)
                    {
                        List<ChildAppWindowInfo> open = _handoff.GetOpenAppWindows();
                        if (open.Count > 0)
                        {
                            e.Handled = true;
                            bool isTopNow = string.Equals(_cfg.DexWorkspaceDockPos, "Top", StringComparison.OrdinalIgnoreCase);
                            _handoff.SnapAppWindow(open[0].PackageName, realKey == Key.Left ? "Left" : "Right", isTopNow ? 74.0 : 12.0, isTopNow ? 16.0 : 76.0);
                        }
                        return;
                    }
                }
                if ((mods & (ModifierKeys.Control | ModifierKeys.Shift)) == (ModifierKeys.Control | ModifierKeys.Shift) && e.Key == Key.H)
                {
                    e.Handled = true;
                    ToggleSheet("SuperHub");
                    return;
                }
                if ((mods & (ModifierKeys.Control | ModifierKeys.Alt)) == (ModifierKeys.Control | ModifierKeys.Alt) && e.Key == Key.P)
                {
                    e.Handled = true;
                    SetPrivacyShield(!_privacyShieldActive);
                }
            };

            Closed += delegate
            {
                UnregisterDexMediaHotkeys();
                if (_dexGlassChangedHandler != null) { GlassWindowHelper.GlassAppearanceChanged -= _dexGlassChangedHandler; _dexGlassChangedHandler = null; }
                _isClosed = true;
                WindowsNotificationBridge.PrivacyShieldMuted = false;
                WindowsNotificationBridge.SetClickHandler(null);
                if (GlobalClipboardSyncManager.Current != null) GlobalClipboardSyncManager.Current.OnClipboardEvent -= _clipEvtHandler;
                _uiTimer.Stop();
                _pollTimer.Stop();
                _iconRefreshTimer.Stop();
                if (_supervisor != null) { try { _supervisor.Dispose(); } catch { } _supervisor = null; }
                CloseContextPopup();
                CloseLyricsCapsule();
                if (_morphSheetWin != null) { Window sw = _morphSheetWin; _morphSheetWin = null; try { sw.Close(); } catch { } }
                if (_privacyShieldWin != null) { Window pw = _privacyShieldWin; _privacyShieldWin = null; try { pw.Close(); } catch { } }
                if (_floatingAudioWin != null) { try { _floatingAudioWin.Close(); } catch { } _floatingAudioWin = null; }
                if (_floatingFilesWin != null) { try { _floatingFilesWin.Close(); } catch { } _floatingFilesWin = null; }
                if (_chromaticHandler != null) GlobalChromaticSyncService.PaletteChanged -= _chromaticHandler;
                if (_unifiedVolHandler != null) UnifiedVolumeService.VolumeChangedPercent -= _unifiedVolHandler;
                if (_superHubChangedHandler != null) SuperHubService.ItemsChanged -= _superHubChangedHandler;
                if (_winDragStateHandler != null) GlassWindowHelper.WindowDragStateChanged -= _winDragStateHandler;
                if (_dexLaserWin != null) { try { _dexLaserWin.SetLaserState(false); _dexLaserWin.Close(); } catch { } _dexLaserWin = null; }
                if (_dexCalWin != null) { try { _dexCalWin.Close(); } catch { } _dexCalWin = null; }
                if (_glassAtmosphere != null) _glassAtmosphere.Dispose();
                UnwireCompanionEvents();
                _dynamicCenter.Dispose();
                if (_ownsCompanion) _companion.Dispose();
                _handoff.CloseAllChildWindows();
                _handoff.CleanupSessionAppsFromRecents(_target);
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
            _leftCapsule.VerticalAlignment = VerticalAlignment.Center;
            _centerGroup.VerticalAlignment = VerticalAlignment.Center;
            _rightCapsule.VerticalAlignment = VerticalAlignment.Center;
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
                        DismissCompanionPromptOverlay();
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
                    // Real Safe Disconnect from Phone: close all child windows, clean Recents, stop audio, and exit DeX cleanly back to Launcher!
                    _handoff.CloseAllChildWindows();
                    _handoff.CleanupSessionAppsFromRecents(_target);
                    _sc.Stop(true);
                    NextAction = "Launcher";
                    Close();
                }));
            };

            _compVolHandler = delegate(int cur, int max)
            {
                if (_isClosed || max <= 0) return;
                UnifiedVolumeService.SyncFromPhoneHardwareVolume(cur, max, _cfg, _sc);
            };

            _compAutoUpdHandler = delegate(string msg)
            {
                Dispatcher.BeginInvoke(new Action(delegate { if (!_isClosed && !string.IsNullOrEmpty(msg)) ShowToast("⚡ " + msg, 3.2); }));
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
                bool labelsUpdated = _appReg.MergeCompanionLabels(icons);
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (_isClosed) return;
                    if (labelsUpdated && _cfg.DexDesktopItems != null)
                    {
                        bool cfgDirty = false;
                        for (int i = 0; i < _cfg.DexDesktopItems.Count; i++)
                        {
                            DexDesktopItem it = _cfg.DexDesktopItems[i];
                            if (it != null && it.Kind == "App" && !string.IsNullOrWhiteSpace(it.PackageName))
                            {
                                string real = _appReg.ResolveBestLabel(it.PackageName, it.Title);
                                if (!string.IsNullOrWhiteSpace(real) && !string.Equals(real, it.Title, StringComparison.Ordinal))
                                {
                                    it.Title = real;
                                    cfgDirty = true;
                                }
                            }
                        }
                        if (cfgDirty) ConfigStore.SaveAtomic(_cfgPath, _cfg);
                    }
                    _pendingIconRefresh = true;
                    _iconRefreshTimer.Stop();
                    _iconRefreshTimer.Start();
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
                                ImageBrush fIb = new ImageBrush { ImageSource = bi, Stretch = Stretch.Uniform }; try { if (bi.IsFrozen && fIb.CanFreeze) fIb.Freeze(); } catch { } host.Background = fIb;
                                host.BorderBrush = Brushes.Transparent;
                                host.BorderThickness = new Thickness(0);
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
                    if (!string.IsNullOrWhiteSpace(ms.PackageName))
                    {
                        _lastKnownMediaPkg = ms.PackageName.Trim();
                        if (!string.Equals(_cfg.AudioPhonePlayerPkg, _lastKnownMediaPkg, StringComparison.OrdinalIgnoreCase))
                        {
                            _cfg.AudioPhonePlayerPkg = _lastKnownMediaPkg;
                            ConfigStore.SaveAtomic(_cfgPath, _cfg);
                        }
                    }
                    bool trackChanged = !string.Equals(_lastMediaTitle, ms.Title, StringComparison.OrdinalIgnoreCase);
                    _lastMedia = new PhoneNowPlaying
                    {
                        Active = true,
                        IsPlaying = ms.IsPlaying,
                        PackageName = ms.PackageName ?? "",
                        Title = ms.Title,
                        Artist = ms.Artist ?? "",
                        PositionMs = ms.PositionMs,
                        DurationMs = ms.DurationMs
                    };
                    _mediaPosSec = ms.PositionMs / 1000.0;
                    _lastMediaStep = DateTime.UtcNow;
                    bool gotArt = false;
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
                                gotArt = true;
                            }
                        }
                        catch { }
                    }
                    else
                    {
                        GlobalChromaticSyncService.SetPlayingState(ms.IsPlaying);
                    }
                    if (trackChanged)
                    {
                        _lastMediaTitle = ms.Title;
                        _mediaLyrics = new List<LrcLine>();
                        if (!gotArt) _lastCoverImg = null;
                        FetchMediaArtAndLyrics(_lastMedia, gotArt);
                    }
                    _dynamicCenter.UpdateMedia(_lastMedia, _lastCoverImg, GetCurrentLyricTop(), GetCurrentLyricBot());
                    _widgetHost.UpdateMedia(_lastMedia, _lastCoverImg, GetCurrentLyricTop(), GetCurrentLyricBot());
                }));
            };

            _compHandshakeWpHandler = delegate { if (_companion != null) _companion.PushDexWallpaperToPhone(_cfg.DexWallpaper ?? "DEFAULT"); };
            _companion.HandshakeCompleted += _compHandshakeWpHandler;
            _companion.ConnectionChanged += _compConnHandler;
            _companion.DisconnectRequested += _compDiscHandler;
            _companion.AppIconsReceived += _compIconHandler;
            _companion.PhoneWidgetsCatalogReceived += _compWidListHandler;
            _companion.WidgetFrameReceived += _compWidFrameHandler;
            _companion.MediaStateReceived += _compMediaHandler;
            _companion.PhoneVolumeChanged += _compVolHandler;
            _companion.WidgetStatusChanged += _compWidStatusHandler;
            _compClipHandler = delegate(string clipTxt)
            {
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (_isClosed) return;
                    _widgetHost.RefreshClipboardWidget();
                    ShowToast((_cfg.Lang == "FA") ? "کلیپ‌بورد از گوشی دریافت شد" : "Clipboard received from Phone", 2.0);
                }));
            };
            _compTelemetryHandler = delegate(BatteryThermalSnapshot snap)
            {
                if (_isClosed || snap == null) return;
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (_isClosed) return;
                    _lastBat = snap;
                    _tbBatTxt.Text = snap.ShortChipText;
                    _tbBatTxt.Foreground = ThemeTokens.BrushOf(snap.ShouldThrottle ? _t.OnErrCont : (snap.IsWarm ? _t.WarnAmber : _t.OkGreen));
                    _dynamicCenter.UpdateTelemetry(snap);
                    PushSnapshotToWidgets();
                }));
            };
            _compCallHandler = delegate(IncomingCallState call)
            {
                if (_isClosed || call == null) return;
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (_isClosed) return;
                    _dynamicCenter.ShowIncomingCall(call);
                }));
            };
            _companion.CompanionAutoUpdated += _compAutoUpdHandler;
            _companion.PhoneClipboardReceived += _compClipHandler;
            _companion.TelemetryReceived += _compTelemetryHandler;
            _compMonetHandler = delegate(string hex)
            {
                if (_isClosed || string.IsNullOrWhiteSpace(hex) || GlobalChromaticSyncService.IsMusicPlaying) return;
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (_isClosed || GlobalChromaticSyncService.IsMusicPlaying) return;
                    ApplyLiveChromaticMood(hex, ColorMath.ComplementaryHex(hex, 42.0), false);
                }));
            };
            _companion.CallStateReceived += _compCallHandler;
            _compNotifsHandler = delegate(List<PhoneNotificationItem> pushed)
            {
                if (_isClosed || pushed == null) return;
                WindowsNotificationBridge.PublishBatch(pushed);
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (_isClosed) return;
                    _lastNotifs = pushed;
                    UpdateNotificationBadgesAndDynamicBar(pushed);
                    if (_openSheetTag == "Notifications") _morphSheet.Child = BuildNotificationsAndCalendarSheet();
                }));
            };
            _compShareHandler = delegate(string kind, string payload)
            {
                if (_isClosed) return;
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (_isClosed) return;
                    bool faNow = (_cfg.Lang == "FA");
                    bool isStp2 = (kind == "stp2_file" || kind == "stp2_scan");
                    bool isFileLike = (kind == "file" || kind == "scan" || isStp2);
                    string msg = isFileLike
                        ? ((isStp2 ? "[STP/2] " : "") + (faNow ? "فایل از گوشی دریافت شد: " : "Received from Phone: ") + Path.GetFileName(payload))
                        : (kind == "url"
                            ? (faNow ? "لینک از گوشی در مرورگر باز شد" : "Opened link shared from Phone")
                            : (faNow ? "متن به Lumina SuperHub اضافه شد" : "Added shared text to Lumina SuperHub"));
                    ShowToast(msg, 3.0);
                    if (_openSheetTag == "SuperHub") _morphSheet.Child = BuildSuperHubSheet();
                }));
            };
            _superHubChangedHandler = delegate
            {
                if (_isClosed) return;
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (!_isClosed && _openSheetTag == "SuperHub") _morphSheet.Child = BuildSuperHubSheet();
                }));
            };
            SuperHubService.ItemsChanged += _superHubChangedHandler;
            _companion.MonetAccentReceived += _compMonetHandler;
            _companion.NotificationsPushReceived += _compNotifsHandler;
            _dexMagicHandler = delegate(Dictionary<string, object> evt)
            {
                if (_isClosed || evt == null) return;
                string kind = evt.ContainsKey("kind") ? (Convert.ToString(evt["kind"]) ?? "") : "";
                if (kind == "cal_start")
                {
                    _dexHomography.StartWizard();
                    Dispatcher.BeginInvoke(new Action(delegate { OpenDexCalibrationOverlay(); }));
                    return;
                }
                if (kind == "cal_cancel")
                {
                    _dexHomography.CancelWizard();
                    Dispatcher.BeginInvoke(new Action(delegate { CloseDexCalibrationOverlay(); }));
                    return;
                }
                if (kind == "cal_capture")
                {
                    Quat4 qc = evt.ContainsKey("qx")
                        ? new Quat4(Convert.ToDouble(evt["qx"]), Convert.ToDouble(evt["qy"]), Convert.ToDouble(evt["qz"]), Convert.ToDouble(evt["qw"]))
                        : _dexHomography.LastQuat;
                    bool finished = _dexHomography.CaptureWizardPoint(qc);
                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        if (finished || _dexHomography.WizardStep < 0)
                        {
                            SaveDexMonitorCalibration();
                            CloseDexCalibrationOverlay();
                            ShowToast((_cfg.Lang == "FA") ? "✓ کالیبراسیون ۵ نقطه‌ای موس جادویی ذخیره و فعال شد!" : "✓ 5-Point Air-Mouse Saved & Calibrated!", 2.8);
                        }
                        else if (_dexCalWin != null) _dexCalWin.SetStep(_dexHomography.WizardStep);
                    }));
                    return;
                }
                if (kind == "cal_recenter")
                {
                    if (evt.ContainsKey("qx"))
                        _dexHomography.Recenter(new Quat4(Convert.ToDouble(evt["qx"]), Convert.ToDouble(evt["qy"]), Convert.ToDouble(evt["qz"]), Convert.ToDouble(evt["qw"])));
                    else _dexHomography.Recenter(_dexHomography.LastQuat);
                    return;
                }
                if (kind == "cal_toggle")
                {
                    _dexHomography.Enabled = evt.ContainsKey("active") && Convert.ToBoolean(evt["active"]);
                    return;
                }
                if (kind == "laser")
                {
                    bool on = evt.ContainsKey("active") && Convert.ToBoolean(evt["active"]);
                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        if (_isClosed) return;
                        if (on && _dexLaserWin == null) _dexLaserWin = new LaserOverlayWindow(_cfg.MagicLaserColor);
                        if (_dexLaserWin != null) _dexLaserWin.SetLaserState(on);
                    }));
                    return;
                }
                if (!_cfg.MagicInputInDex) return;
                if (kind == "quat")
                {
                    Quat4 q = new Quat4(Convert.ToDouble(evt["qx"]), Convert.ToDouble(evt["qy"]), Convert.ToDouble(evt["qz"]), Convert.ToDouble(evt["qw"]));
                    _dexHomography.LastQuat = q;
                    double nx, ny;
                    if (_dexHomography.Enabled && _dexHomography.IsCalibrated && _dexHomography.MapToScreenNormalized(q, 0.016, out nx, out ny, evt.ContainsKey("ts") ? Convert.ToInt64(evt["ts"]) : 0L, _cfg != null ? _cfg.MagicSensitivity : 1.0))
                    {
                        MagicInputInjector.MoveAbsoluteNormalized(nx, ny);
                        if (_dexLaserWin != null && _dexLaserWin.IsLaserActive)
                            Dispatcher.BeginInvoke(new Action(delegate { if (_dexLaserWin != null) _dexLaserWin.SetLaserState(true); }));
                    }
                    return;
                }
                if (kind == "move")
                {
                    double dx = evt.ContainsKey("dx") ? Convert.ToDouble(evt["dx"]) : 0.0;
                    double dy = evt.ContainsKey("dy") ? Convert.ToDouble(evt["dy"]) : 0.0;
                    MagicInputInjector.MoveRelative(dx, dy, _cfg.MagicSensitivity);
                    if (_dexLaserWin != null && _dexLaserWin.IsLaserActive)
                        Dispatcher.BeginInvoke(new Action(delegate { if (_dexLaserWin != null) _dexLaserWin.SetLaserState(true); }));
                }
                else if (kind == "click") { _dexHomography.TriggerClickFreeze(); MagicInputInjector.MouseButton(evt.ContainsKey("button") ? Convert.ToString(evt["button"]) : "left", evt.ContainsKey("action") ? Convert.ToString(evt["action"]) : "click"); }
                else if (kind == "scroll") MagicInputInjector.MouseScroll(evt.ContainsKey("dy") ? Convert.ToInt32(evt["dy"]) : 0, evt.ContainsKey("dx") ? Convert.ToInt32(evt["dx"]) : 0);
                else if (kind == "shortcut") MagicInputInjector.SendShortcut(evt.ContainsKey("name") ? Convert.ToString(evt["name"]) : "");
                else if (kind == "text") MagicInputInjector.InjectUnicodeText(evt.ContainsKey("text") ? Convert.ToString(evt["text"]) : "");

            };
            _companion.ShareToPcReceived += _compShareHandler;
            _compStp2ProgHandler = delegate(string dir, string fname, int pct, double mbps)
            {
                if (_isClosed) return;
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (!_isClosed && _dynamicCenter != null)
                        _dynamicCenter.UpdateTransferRing(dir, fname, pct, mbps);
                }));
            };
            _companion.Stp2TransferProgress += _compStp2ProgHandler;
            _compPrivacyHandler = delegate(bool on)
            {
                if (_isClosed) return;
                Dispatcher.BeginInvoke(new Action(delegate { SetPrivacyShield(on, true); }));
            };
            _compScrcpyDropHandler = delegate(string droppedFileName)
            {
                if (_isClosed || string.IsNullOrWhiteSpace(droppedFileName)) return;
                // A file was dragged directly from Windows onto an open scrcpy app window (--push-target)!
                // Dispatch it straight into the active open DeX app on its exact virtual display!
                ThreadPool.QueueUserWorkItem(delegate
                {
                    List<ChildAppWindowInfo> open = _handoff.GetOpenAppWindows();
                    string pkg = (open != null && open.Count > 0) ? open[0].PackageName : "";
                    string lbl = (open != null && open.Count > 0) ? open[0].Label : "Share Sheet";
                    string remotePath = CompanionBridgeService.SharedExtFilesDir + "/" + droppedFileName;
                    bool ok = _companion.DispatchShareFileToApp(remotePath, pkg);
                    if (ok)
                    {
                        Dispatcher.BeginInvoke(new Action(delegate
                        {
                            if (!_isClosed) ShowToast(((_cfg.Lang == "FA") ? "✓ فایل آماده ارسال در " : "✓ Ready to share in ") + lbl + ": " + droppedFileName, 2.6);
                        }));
                    }
                });
            };
            _companion.MagicInputReceived += _dexMagicHandler;
            _companion.PrivacyShieldRequested += _compPrivacyHandler;
            _liveConfigSyncHandler = delegate(string src)
            {
                if (_isClosed) return;
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (_isClosed) return;
                    ApplySkinToWorkspace();
                    if (_openSheetTag == "QuickSettings") _morphSheet.Child = BuildQuickSettingsSheet();
                    ShowToast((_cfg.Lang == "FA") ? "✓ تنظیمات به‌صورت آنی با گوشی همگام شد" : "✓ Settings live-synced with phone", 1.8);
                }));
            };
            _companion.ScrcpyDropDetected += _compScrcpyDropHandler;
            CompanionBridgeService.LiveConfigApplied += _liveConfigSyncHandler;
        }

        private void UnwireCompanionEvents()
        {
            if (_companion == null) return;
            if (_compHandshakeWpHandler != null) _companion.HandshakeCompleted -= _compHandshakeWpHandler;
            if (_compConnHandler != null) _companion.ConnectionChanged -= _compConnHandler;
            if (_compDiscHandler != null) _companion.DisconnectRequested -= _compDiscHandler;
            if (_compIconHandler != null) _companion.AppIconsReceived -= _compIconHandler;
            if (_compWidListHandler != null) _companion.PhoneWidgetsCatalogReceived -= _compWidListHandler;
            if (_compWidFrameHandler != null) _companion.WidgetFrameReceived -= _compWidFrameHandler;
            if (_compMediaHandler != null) _companion.MediaStateReceived -= _compMediaHandler;
            if (_compVolHandler != null) _companion.PhoneVolumeChanged -= _compVolHandler;
            if (_compWidStatusHandler != null) _companion.WidgetStatusChanged -= _compWidStatusHandler;
            if (_compAutoUpdHandler != null) _companion.CompanionAutoUpdated -= _compAutoUpdHandler;
            if (_compClipHandler != null) _companion.PhoneClipboardReceived -= _compClipHandler;
            if (_compTelemetryHandler != null) _companion.TelemetryReceived -= _compTelemetryHandler;
            if (_compCallHandler != null) _companion.CallStateReceived -= _compCallHandler;
            if (_compMonetHandler != null) _companion.MonetAccentReceived -= _compMonetHandler;
            if (_compNotifsHandler != null) _companion.NotificationsPushReceived -= _compNotifsHandler;
            if (_compShareHandler != null) _companion.ShareToPcReceived -= _compShareHandler;
            if (_compStp2ProgHandler != null) _companion.Stp2TransferProgress -= _compStp2ProgHandler;
            if (_dexMagicHandler != null) _companion.MagicInputReceived -= _dexMagicHandler;
            if (_compPrivacyHandler != null) _companion.PrivacyShieldRequested -= _compPrivacyHandler;
            if (_compScrcpyDropHandler != null) _companion.ScrcpyDropDetected -= _compScrcpyDropHandler;
            if (_liveConfigSyncHandler != null) CompanionBridgeService.LiveConfigApplied -= _liveConfigSyncHandler;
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
                        UnifiedVolumeService.ApplyToActiveScrcpy(_sc, _cfg);
                    }
                }
                catch { }
                finally { _audioStarting = false; }
            });
        }

        private void OpenDexCalibrationOverlay()
        {
            CloseDexCalibrationOverlay();
            _dexCalWin = new CalibrationOverlayWindow(_cfg, delegate
            {
                bool done = _dexHomography.CaptureWizardPoint(_dexHomography.LastQuat);
                if (done || _dexHomography.WizardStep < 0)
                {
                    SaveDexMonitorCalibration();
                    CloseDexCalibrationOverlay();
                    ShowToast((_cfg.Lang == "FA") ? "✓ کالیبراسیون ۵ نقطه‌ای کامل شد!" : "✓ 5-Point Calibration Complete!", 2.6);
                }
                else if (_dexCalWin != null) _dexCalWin.SetStep(_dexHomography.WizardStep);
            }, delegate { _dexHomography.CancelWizard(); CloseDexCalibrationOverlay(); });
            _dexCalWin.Show();
        }

        private void CloseDexCalibrationOverlay()
        {
            if (_dexCalWin != null) { CalibrationOverlayWindow w = _dexCalWin; _dexCalWin = null; try { w.Close(); } catch { } }
        }

        public void SetPrivacyShield(bool active, bool notifyPhone = true)
        {
            _privacyShieldActive = active;
            WindowsNotificationBridge.PrivacyShieldMuted = active;
            if (_privacyShieldOverlay != null) _privacyShieldOverlay.Visibility = Visibility.Collapsed;
            if (active)
            {
                CloseActiveSheet();
                CloseContextPopup();
                if (_privacyShieldWin == null)
                {
                    bool fa = (_cfg.Lang == "FA");
                    StackPanel sp = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                    sp.Children.Add(new Border
                    {
                        Width = 72, Height = 72, CornerRadius = new CornerRadius(36),
                        Background = ThemeTokens.BrushOf("#20FFFFFF"),
                        BorderBrush = ThemeTokens.BrushOf(_t.Primary),
                        BorderThickness = new Thickness(1.6),
                        Margin = new Thickness(0, 0, 0, 16),
                        Child = VectorIcons.Create("Shield", 34, _t.Primary)
                    });
                    sp.Children.Add(new TextBlock
                    {
                        Text = fa ? "پرده حریم خصوصی فعال است" : "Privacy Shield Active",
                        Foreground = Brushes.White, FontSize = 22, FontWeight = FontWeights.Bold,
                        HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 6)
                    });
                    sp.Children.Add(new TextBlock
                    {
                        Text = fa ? "تمامی پنجره‌های DeX و برنامه‌های باز پنهان شدند • برای بازگشت کلیک کنید یا Esc بزنید" : "All DeX windows and open apps are shielded • Click Unlock or press Esc",
                        Foreground = ThemeTokens.BrushOf("#B8CBD5E1"), FontSize = 12,
                        HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 20)
                    });
                    Button bUnl = UiFactory.CreatePillButton(fa ? "باز کردن صفحه" : "Unlock Screen", _t.Primary, _t.OnPrimary, 38, 19, 12.0);
                    bUnl.Padding = new Thickness(24, 0, 24, 0);
                    bUnl.HorizontalAlignment = HorizontalAlignment.Center;
                    bUnl.Click += delegate { SetPrivacyShield(false, true); };
                    sp.Children.Add(bUnl);

                    Window pw = new Window
                    {
                        Title = "SyncFrame Privacy Shield",
                        WindowStyle = WindowStyle.None,
                        AllowsTransparency = false,
                        Background = ThemeTokens.BrushOf("#FF04060C"),
                        Topmost = true,
                        ShowInTaskbar = false,
                        ResizeMode = ResizeMode.NoResize,
                        Left = Left, Top = Top, Width = ActualWidth > 100 ? ActualWidth : SystemParameters.PrimaryScreenWidth,
                        Height = ActualHeight > 100 ? ActualHeight : SystemParameters.PrimaryScreenHeight,
                        FontFamily = new FontFamily("Segoe UI, Tahoma"),
                        Content = new Grid { Background = ThemeTokens.BrushOf("#FF04060C"), Children = { sp } }
                    };
                    pw.KeyDown += delegate(object ks, KeyEventArgs ke)
                    {
                        if (ke.Key == Key.Escape) { ke.Handled = true; SetPrivacyShield(false, true); }
                    };
                    pw.Closed += delegate { if (_privacyShieldWin == pw) _privacyShieldWin = null; };
                    _privacyShieldWin = pw;
                    pw.Show();
                    pw.Activate();
                }
            }
            else
            {
                if (_privacyShieldWin != null)
                {
                    Window pw = _privacyShieldWin;
                    _privacyShieldWin = null;
                    try { pw.Close(); } catch { }
                }
            }
            if (notifyPhone && _companion != null && _companion.IsConnected)
            {
                _companion.SendPrivacyShieldState(active);
            }
        }

        private void DialLocalPhoneNumber(string rawNumber)
        {
            if (string.IsNullOrWhiteSpace(rawNumber)) return;
            string clean = Regex.Replace(rawNumber.Trim(), @"[^0-9+*#]", "");
            if (string.IsNullOrEmpty(clean)) return;
            _adb.RunShellAsync(_target, "am start -a android.intent.action.DIAL -d 'tel:" + clean + "' 2>/dev/null || true");
            ShowToast(((_cfg.Lang == "FA") ? "شماره‌گیری محلی: " : "Local Dialing: ") + clean, 2.4);
        }

        private void StartPhoneDocScan()
        {
            bool fa = (_cfg.Lang == "FA");
            if (_companion.IsConnected && _companion.SendStartDocScan())
            {
                ShowToast(fa ? "دوربین اسکن سند روی گوشی باز شد..." : "Document scanner opened on phone...", 2.6);
            }
            else
            {
                _adb.RunShellAsync(_target, "am start -n com.syncframe.link/.QuickScanActivity 2>/dev/null || true");
                ShowToast(fa ? "در حال باز کردن اسکنر سند روی گوشی..." : "Opening Document Scanner on phone...", 2.4);
            }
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

        private void SharePcFileToActiveDexAppAsync(string localFile)
        {
            if (string.IsNullOrWhiteSpace(localFile) || !File.Exists(localFile)) return;
            bool fa = (_cfg.Lang == "FA");
            string fname = Path.GetFileName(localFile);
            List<ChildAppWindowInfo> open = _handoff.GetOpenAppWindows();
            string targetPkg = (open != null && open.Count > 0) ? open[0].PackageName : "";
            string targetLbl = (open != null && open.Count > 0) ? open[0].Label : (fa ? "منوی اشتراک گوشی" : "Phone Share Sheet");
            ShowToast((fa ? "در حال ارسال فایل به " : "Sending file to ") + targetLbl + ": " + fname, 2.6);

            ThreadPool.QueueUserWorkItem(delegate
            {
                string remoteDir = CompanionBridgeService.SharedExtFilesDir;
                _fileSvc.EnsureRemoteDirectory(_target, remoteDir);
                string remotePath = remoteDir + "/" + fname;
                string upErr;
                bool ok = _fileSvc.UploadFile(_target, localFile, remoteDir, null, null, out upErr);
                bool dispatched = ok && _companion.DispatchShareFileToApp(remotePath, targetPkg);
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (_isClosed) return;
                    if (dispatched)
                    {
                        ShowToast((fa ? "✓ آماده ارسال در " : "✓ Ready to send in ") + targetLbl, 2.6);
                    }
                    else if (ok)
                    {
                        ShowToast((fa ? "✓ ذخیره شد در Download گوشی: " : "✓ Saved to phone Download: ") + fname, 2.6);
                    }
                    else
                    {
                        ShowToast("Upload error: " + upErr, 3.0);
                    }
                }));
            });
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
            _floatingFilesWin = new FileExplorerWindow(_cfg, _target, _fileSvc, _handoff.GetOpenAppWindows);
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
        private void UpdateAtmosphereBusyState()
        {
            bool sheetOpen = !string.IsNullOrEmpty(_openSheetTag);
            if (_glassAtmosphere != null) _glassAtmosphere.SetInteractionBusy(sheetOpen);
            // Keep full-screen DeX wallpaper 100% sharp; real hardware DWM blur runs on _morphSheetWin itself!
            if (_wallpaperLayer != null)
            {
                if (_wallpaperLayer.Effect != null) _wallpaperLayer.Effect = null;
                LuminaMotion.EnableGpuCache(_wallpaperLayer);
            }
        }

        private void CheckAndPromptCompanionInstallAsync()
        {
            if (_companion == null || _companionPromptDismissedThisSession) return;
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    Thread.Sleep(1100);
                    if (_isClosed || _companion == null || _companion.IsConnected) return;
                    bool installed = _companion.CheckCompanionInstalled(true);
                    if (!installed && !_isClosed)
                    {
                        Dispatcher.BeginInvoke(new Action(delegate
                        {
                            if (!_isClosed && !_companion.IsConnected && !_companionPromptDismissedThisSession)
                                ShowCompanionInstallPromptOverlay();
                        }));
                    }
                }
                catch { }
            });
        }

        private void ShowCompanionInstallPromptOverlay()
        {
            if (_companionPromptCard != null || _isClosed) return;
            bool fa = (_cfg.Lang == "FA");
            bool isGlass = _t.IsGlass;
            bool isTop = string.Equals(_cfg.DexWorkspaceDockPos, "Top", StringComparison.OrdinalIgnoreCase);

            StackPanel sp = new StackPanel { Width = 440, FlowDirection = AppStrings.Dir(_cfg.Lang) };

            Grid hdr = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            StackPanel hLeft = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            hLeft.Children.Add(new Border
            {
                Width = 34, Height = 34, CornerRadius = new CornerRadius(isGlass ? 11 : 17),
                Background = ThemeTokens.BrushOf(_t.PrimaryCont), Margin = new Thickness(0, 0, 10, 0),
                Child = VectorIcons.Create("SyncFrame", 18, _t.OnPrimaryCont)
            });
            StackPanel hCol = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            hCol.Children.Add(new TextBlock
            {
                Text = fa ? "نصب برنامه همراه SyncFrame Link روی گوشی" : "Install SyncFrame Link on Your Phone",
                Foreground = ThemeTokens.BrushOf(_t.OnSurface),
                FontSize = 12.6, FontWeight = FontWeights.Bold
            });
            hCol.Children.Add(new TextBlock
            {
                Text = fa ? "برای فعال‌سازی امکانات حرفه‌ای میزکار DeX" : "Unlock full pro features in DeX Workspace",
                Foreground = ThemeTokens.BrushOf(_t.Primary),
                FontSize = 9.0, FontWeight = FontWeights.SemiBold
            });
            hLeft.Children.Add(hCol);
            hdr.Children.Add(hLeft);

            Button bX = UiFactory.CreateIconButton("Close", 10, _t.OnSurfaceVar, isGlass ? "#22FFFFFF" : _t.SurfaceHigh, 26, fa ? "بستن" : "Later");
            bX.HorizontalAlignment = HorizontalAlignment.Right;
            bX.Click += delegate { _companionPromptDismissedThisSession = true; DismissCompanionPromptOverlay(); };
            hdr.Children.Add(bX);
            sp.Children.Add(hdr);

            sp.Children.Add(new TextBlock
            {
                Text = fa
                    ? "با نصب اپ سبک SyncFrame Link روی گوشی، به آیکون واقعی برنامه‌ها، ویجت‌های زنده گوشی روی دسکتاپ، کاور و سیک‌بار زنده موزیک و همگام‌سازی فوری کلیپ‌بورد دسترسی خواهید داشت."
                    : "Installing the lightweight SyncFrame Link companion unlocks real phone app icons, live Android widgets on your desktop, album cover art & live seekbar, and 1-tap clipboard sync.",
                Foreground = ThemeTokens.BrushOf(_t.OnSurfaceVar),
                FontSize = 9.8, TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(2, 0, 2, 10)
            });

            TextBlock txtStat = new TextBlock
            {
                Text = "",
                Foreground = ThemeTokens.BrushOf(_t.Primary),
                FontSize = 9.2, TextWrapping = TextWrapping.Wrap,
                Visibility = Visibility.Collapsed,
                Margin = new Thickness(2, 0, 2, 8)
            };
            sp.Children.Add(txtStat);

            Grid btnRow = new Grid();
            btnRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            btnRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            btnRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            Button bInstall = UiFactory.CreatePillButton(fa ? "نصب سریع روی گوشی (۱ کلیک)" : "Install on Phone (1-Click)", _t.Primary, _t.OnPrimary, 34, isGlass ? 11 : 17, 10.0);
            Button bLater = UiFactory.CreatePillButton(fa ? "بعداً یادآوری کن" : "Remind Me Later", isGlass ? "#24FFFFFF" : _t.SurfaceHigh, _t.OnSurface, 34, isGlass ? 11 : 17, 9.6);
            bLater.Padding = new Thickness(14, 0, 14, 0);
            bLater.Click += delegate { _companionPromptDismissedThisSession = true; DismissCompanionPromptOverlay(); };

            bInstall.Click += delegate
            {
                bInstall.IsEnabled = false;
                txtStat.Text = fa ? "در حال نصب SyncFrame Link روی گوشی..." : "Installing SyncFrame Link on phone...";
                txtStat.Visibility = Visibility.Visible;
                ThreadPool.QueueUserWorkItem(delegate
                {
                    string msg;
                    bool ok = _companion.InstallAndStartCompanion(out msg);
                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        if (_isClosed) return;
                        txtStat.Text = msg;
                        txtStat.Foreground = ThemeTokens.BrushOf(ok ? _t.OkGreen : _t.WarnAmber);
                        if (ok)
                        {
                            ShowToast(fa ? "✓ SyncFrame Link با موفقیت نصب شد!" : "✓ SyncFrame Link installed!", 3.0);
                            DismissCompanionPromptOverlay();
                        }
                        else
                        {
                            bInstall.IsEnabled = true;
                        }
                    }));
                });
            };

            Grid.SetColumn(bInstall, 0); Grid.SetColumn(bLater, 2);
            btnRow.Children.Add(bInstall); btnRow.Children.Add(bLater);
            sp.Children.Add(btnRow);

            _companionPromptCard = UiFactory.CreateHighContrastPopupShell(_t, new Thickness(16, 14, 16, 14), sp, isGlass ? 20.0 : 24.0);
            _companionPromptCard.HorizontalAlignment = HorizontalAlignment.Center;
            _companionPromptCard.VerticalAlignment = isTop ? VerticalAlignment.Bottom : VerticalAlignment.Top;
            _companionPromptCard.Margin = isTop ? new Thickness(0, 0, 0, 22) : new Thickness(0, 22, 0, 0);
            LuminaMotion.EnableGpuCache(_companionPromptCard);
            Panel.SetZIndex(_companionPromptCard, 92);
            _rootGrid.Children.Add(_companionPromptCard);
            LuminaMotion.AnimateEntrance(_companionPromptCard, isTop ? 16.0 : -16.0, 0.94, 240);
        }

        private void DismissCompanionPromptOverlay()
        {
            if (_companionPromptCard == null) return;
            Border card = _companionPromptCard;
            _companionPromptCard = null;
            try { _rootGrid.Children.Remove(card); } catch { }
        }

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
            double slideY = isTop ? -18.0 : 18.0;
            double topM = isTop ? 68.0 : 0.0;
            double botM = isTop ? 0.0 : 68.0;

            UIElement content = null;
            HorizontalAlignment hAlign = HorizontalAlignment.Left;
            Thickness margin = new Thickness(14, topM, 14, botM);
            Point origin = new Point(0.1, originY);

            if (tag == "Apps") { content = BuildInlineAppDrawerSheet(); hAlign = HorizontalAlignment.Left; margin = new Thickness(14, topM, 0, botM); origin = new Point(0.08, originY); }
            else if (tag == "Widgets") { content = BuildFullWidgetGallerySheet(); hAlign = HorizontalAlignment.Left; margin = new Thickness(14, topM, 0, botM); origin = new Point(0.15, originY); }
            else if (tag == "Wallpaper") { content = BuildWallpaperSheet(); hAlign = HorizontalAlignment.Left; margin = new Thickness(14, topM, 0, botM); origin = new Point(0.20, originY); }
            else if (tag == "DynamicHub")
            {
                content = _dynamicCenter.BuildExpandedCommandHub(_cachedPhoneApps, _lastNotifs, _lastBat, _lyricsOpen, CloseActiveSheet, _phoneScreenOff, _lastQs.DndOn, isTop);
                hAlign = HorizontalAlignment.Center; margin = new Thickness(0, topM, 0, botM); origin = new Point(0.5, originY);
            }
            else if (tag == "QuickSettings") { content = BuildQuickSettingsSheet(); hAlign = HorizontalAlignment.Right; margin = new Thickness(0, topM, 14, botM); origin = new Point(0.88, originY); }
            else if (tag == "Notifications") { content = BuildNotificationsAndCalendarSheet(); hAlign = HorizontalAlignment.Right; margin = new Thickness(0, topM, 14, botM); origin = new Point(0.90, originY); }
            else if (tag == "SuperHub") { content = BuildSuperHubSheet(); hAlign = HorizontalAlignment.Right; margin = new Thickness(0, topM, 14, botM); origin = new Point(0.86, originY); }
            else if (tag == "CalendarClock")
            {
                bool persianCal = string.Equals(_cfg.DexCalendarMode, "Persian", StringComparison.OrdinalIgnoreCase);
                DexCalendarHelper.GetCurrentYearMonth(DateTime.Now, persianCal, out _calViewYear, out _calViewMonth);
                _calSelectedDate = DateTime.Today;
                content = BuildCalendarClockSheet();
                hAlign = HorizontalAlignment.Right; margin = new Thickness(0, topM, 14, botM); origin = new Point(0.94, originY);
            }

            if (content == null) return;

            _openSheetTag = tag;
            _openSheetOrigin = origin;
            _openSheetSlideY = slideY;
            _morphSheetAlign = hAlign;
            _morphSheetTop = isTop;

            EnsureMorphSheetWindow();
            _morphSheet.Margin = new Thickness(0);
            _morphSheet.CornerRadius = new CornerRadius(_t.IsGlass ? 22 : 26);
            _morphSheet.Child = content;
            _dynamicCenter.SetExpandedHighlight(tag == "DynamicHub");
            UpdateAtmosphereBusyState();

            if (_morphSheetWin != null)
            {
                int animTok = ++_sheetAnimToken;
                _morphSheetWin.BeginAnimation(Window.OpacityProperty, null);
                _morphSheetWin.BeginAnimation(Window.TopProperty, null);
                // Immediately hide old window BEFORE swapping content so switching menus NEVER flashes the previous menu!
                _morphSheetWin.Opacity = 0.0;
                if (_morphSheetWin.IsVisible)
                {
                    try { _morphSheetWin.Hide(); } catch { }
                }

                // Measure new content to place window at its exact final coordinates BEFORE showing!
                _morphSheet.Measure(new Size(SystemParameters.WorkArea.Width, SystemParameters.WorkArea.Height));
                double preW = Math.Max(260.0, _morphSheet.DesiredSize.Width);
                double preH = Math.Max(140.0, _morphSheet.DesiredSize.Height);
                double initL, initT;
                ComputeMorphSheetTargetPos(out initL, out initT, preW, preH);
                _morphSheetWin.Left = initL;
                _morphSheetWin.Top = initT;
                _morphSheetWin.Show();

                Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(delegate
                {
                    if (_isClosed || _morphSheetWin == null || !_morphSheetWin.IsVisible || animTok != _sheetAnimToken) return;
                    double targetL, targetT;
                    ComputeMorphSheetTargetPos(out targetL, out targetT);
                    _morphSheetWin.Left = targetL;
                    _morphSheetWin.Top = targetT;
                    GlassWindowHelper.ApplyGlassBackdrop(_morphSheetWin, _cfg);
                    GlassWindowHelper.RefreshClip(_morphSheetWin, _t.IsGlass ? 22.0 : 26.0);

                    // Pure GPU-composited Fade + Internal Content Glide (ZERO Win32 Window.Top DWM stutter!)
                    QuinticEase easeOut = new QuinticEase { EasingMode = EasingMode.EaseOut };
                    DoubleAnimation opAnim = new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(185)) { EasingFunction = easeOut };
                    _morphSheetWin.BeginAnimation(Window.OpacityProperty, opAnim);

                    UIElement inner = _morphSheet.Child;
                    if (inner != null)
                    {
                        TranslateTransform tt = new TranslateTransform(0.0, isTop ? -14.0 : 14.0);
                        inner.RenderTransform = tt;
                        DoubleAnimation slideAnim = new DoubleAnimation(isTop ? -14.0 : 14.0, 0.0, TimeSpan.FromMilliseconds(220)) { EasingFunction = easeOut };
                        tt.BeginAnimation(TranslateTransform.YProperty, slideAnim);
                    }
                }));
            }
        }

        private void EnsureMorphSheetWindow()
        {
            if (_morphSheetWin != null) return;
            double rad = (_t != null && _t.IsGlass) ? 22.0 : 26.0;
            Window sw = new Window
            {
                Title = "SyncFrame DeX Menu",
                SizeToContent = SizeToContent.WidthAndHeight,
                WindowStyle = WindowStyle.None,
                AllowsTransparency = true,
                Background = Brushes.Transparent,
                ShowInTaskbar = false,
                ResizeMode = ResizeMode.NoResize,
                Opacity = 0.0,
                Tag = "NoEntranceAnim",
                FontFamily = new FontFamily("Segoe UI, Tahoma"),
                Owner = this,
                Content = _morphSheet
            };
            GlassWindowHelper.AttachGlass(sw, _cfg, rad);
            sw.SizeChanged += delegate
            {
                if (sw.IsVisible && sw.Opacity > 0.5)
                {
                    RepositionMorphSheetWindow();
                    GlassWindowHelper.RefreshClip(sw, (_t != null && _t.IsGlass) ? 22.0 : 26.0);
                }
            };
            sw.KeyDown += delegate(object ks, KeyEventArgs ke) { if (ke.Key == Key.Escape) { ke.Handled = true; CloseActiveSheet(); } };
            sw.Closed += delegate { if (_morphSheetWin == sw) { _morphSheetWin = null; _openSheetTag = ""; } };
            _morphSheetWin = sw;
        }

        private void ComputeMorphSheetTargetPos(out double clampedL, out double clampedT, double overrideW = -1.0, double overrideH = -1.0)
        {
            double hostW = ActualWidth > 200 ? ActualWidth : SystemParameters.WorkArea.Width;
            double hostH = ActualHeight > 200 ? ActualHeight : SystemParameters.WorkArea.Height;
            double hostL = Left;
            double hostT = Top;
            double swW = overrideW > 40 ? overrideW : ((_morphSheetWin != null && _morphSheetWin.ActualWidth > 40) ? _morphSheetWin.ActualWidth : 380);
            double swH = overrideH > 40 ? overrideH : ((_morphSheetWin != null && _morphSheetWin.ActualHeight > 40) ? _morphSheetWin.ActualHeight : 420);

            double targetL;
            if (_morphSheetAlign == HorizontalAlignment.Left) targetL = hostL + 14.0;
            else if (_morphSheetAlign == HorizontalAlignment.Right) targetL = hostL + hostW - swW - 14.0;
            else targetL = hostL + (hostW - swW) * 0.5;

            double targetT = _morphSheetTop ? (hostT + 66.0) : (hostT + hostH - swH - 66.0);
            clampedL = Math.Max(hostL + 8.0, Math.Min(hostL + hostW - swW - 8.0, targetL));
            clampedT = Math.Max(hostT + 8.0, Math.Min(hostT + hostH - swH - 8.0, targetT));
        }

        private void RepositionMorphSheetWindow()
        {
            if (_morphSheetWin == null || !_morphSheetWin.IsVisible) return;
            try
            {
                double clL, clT;
                ComputeMorphSheetTargetPos(out clL, out clT);
                _morphSheetWin.BeginAnimation(Window.TopProperty, null);
                _morphSheetWin.Left = clL;
                _morphSheetWin.Top = clT;
            }
            catch { }
        }

        private void CloseActiveSheet()
        {
            if (string.IsNullOrEmpty(_openSheetTag)) return;
            _openSheetTag = "";
            _calLiveClockTxt = null;
            _dynamicCenter.SetExpandedHighlight(false);
            UpdateAtmosphereBusyState();
            if (_morphSheetWin != null && _morphSheetWin.IsVisible)
            {
                int closeTok = ++_sheetAnimToken;
                CubicEase easeIn = new CubicEase { EasingMode = EasingMode.EaseIn };
                DoubleAnimation opAnim = new DoubleAnimation(_morphSheetWin.Opacity, 0.0, TimeSpan.FromMilliseconds(115)) { EasingFunction = easeIn };
                opAnim.Completed += delegate
                {
                    if (closeTok != _sheetAnimToken || _morphSheetWin == null) return;
                    try { _morphSheetWin.Hide(); } catch { }
                    if (string.IsNullOrEmpty(_openSheetTag)) _morphSheet.Child = null;
                };
                _morphSheetWin.BeginAnimation(Window.OpacityProperty, opAnim);
                UIElement inner = _morphSheet.Child;
                if (inner != null)
                {
                    TranslateTransform tt = inner.RenderTransform as TranslateTransform;
                    if (tt == null) { tt = new TranslateTransform(); inner.RenderTransform = tt; }
                    tt.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0.0, _morphSheetTop ? -10.0 : 10.0, TimeSpan.FromMilliseconds(115)) { EasingFunction = easeIn });
                }
            }
            else
            {
                _morphSheet.Child = null;
            }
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
            bool isGlass = _t.IsGlass;
            StackPanel sp = new StackPanel { Width = 556, FlowDirection = AppStrings.Dir(_cfg.Lang) };

            Grid hdr = new Grid { Margin = new Thickness(0, 0, 0, 9), FlowDirection = FlowDirection.LeftToRight };
            hdr.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            hdr.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            hdr.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            Grid tabSeg = new Grid();
            tabSeg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.15, GridUnitType.Star) });
            tabSeg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.05, GridUnitType.Star) });
            tabSeg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.90, GridUnitType.Star) });

            bool isLuminaTab = (_widgetGalleryTab == "Lumina");
            bool isPhoneTab = (_widgetGalleryTab == "Phone");
            bool isPlugTab = (_widgetGalleryTab == "Plugins");
            bool compOn = _companion.IsConnected;
            int pwCnt = (compOn && _companion.AvailablePhoneWidgets != null) ? _companion.AvailablePhoneWidgets.Count : 0;
            int plCnt = (_widgetHost.LoadedPlugins != null) ? _widgetHost.LoadedPlugins.Count : 0;
            string pwTabLbl = fa
                ? ("ویجت‌های گوشی" + (pwCnt > 0 ? (" (" + pwCnt + ")") : ""))
                : ("Phone Widgets" + (pwCnt > 0 ? (" (" + pwCnt + ")") : ""));
            string plTabLbl = fa ? ("پلاگین‌ها (" + plCnt + ")") : ("Plugins (" + plCnt + ")");

            Button bTabLum = UiFactory.CreatePillButton(fa ? "ویجت‌های Lumina (۲۱)" : "Lumina Widgets (21)", isLuminaTab ? _t.Primary : "Transparent", isLuminaTab ? _t.OnPrimary : _t.OnSurfaceVar, 30, isGlass ? 10 : 14, 9.3);
            Button bTabPhn = UiFactory.CreatePillButton(pwTabLbl, isPhoneTab ? _t.Primary : "Transparent", isPhoneTab ? _t.OnPrimary : _t.OnSurfaceVar, 30, isGlass ? 10 : 14, 9.3);
            Button bTabPlg = UiFactory.CreatePillButton(plTabLbl, isPlugTab ? _t.Primary : "Transparent", isPlugTab ? _t.OnPrimary : _t.OnSurfaceVar, 30, isGlass ? 10 : 14, 9.3);
            Grid.SetColumn(bTabLum, 0); Grid.SetColumn(bTabPhn, 1); Grid.SetColumn(bTabPlg, 2);
            tabSeg.Children.Add(bTabLum); tabSeg.Children.Add(bTabPhn); tabSeg.Children.Add(bTabPlg);

            Border segBorder = new Border
            {
                Background = ThemeTokens.BrushOf(isGlass ? "#1EFFFFFF" : _t.SurfaceLow),
                BorderBrush = ThemeTokens.BrushOf(isGlass ? "#28FFFFFF" : _t.WinBorder2),
                BorderThickness = new Thickness(0.85),
                CornerRadius = new CornerRadius(isGlass ? 13 : 16),
                Padding = new Thickness(3),
                Child = tabSeg
            };
            Grid.SetColumn(segBorder, 0);
            hdr.Children.Add(segBorder);

            Button bClW = UiFactory.CreateIconButton("Close", 10, _t.OnSurfaceVar, isGlass ? "#1EFFFFFF" : _t.SurfaceHigh, 32, fa ? "بستن" : "Close");
            bClW.Click += delegate { CloseActiveSheet(); };
            Grid.SetColumn(bClW, 2);
            hdr.Children.Add(bClW);
            sp.Children.Add(hdr);

            Grid searchHost = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            TextBox txtWidSearch = UiFactory.CreateTextBox(_t, 36, 10.8);
            txtWidSearch.Padding = new Thickness(32, 6, 10, 6);
            txtWidSearch.Text = _widgetSearchText ?? "";
            UIElement sIco = VectorIcons.Create("Scan", 13.5, _t.Primary);
            FrameworkElement sIcoFe = sIco as FrameworkElement;
            if (sIcoFe != null) { sIcoFe.HorizontalAlignment = HorizontalAlignment.Left; sIcoFe.VerticalAlignment = VerticalAlignment.Center; sIcoFe.Margin = new Thickness(11, 0, 0, 0); }
            TextBlock searchPh = new TextBlock
            {
                Text = fa ? "جستجوی نام برنامه یا ویجت..." : "Search widget or app name...",
                Foreground = ThemeTokens.BrushOf(_t.OnSurfaceVar),
                Opacity = 0.62, FontSize = 9.8,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(34, 0, 12, 0),
                IsHitTestVisible = false,
                Visibility = string.IsNullOrEmpty(txtWidSearch.Text) ? Visibility.Visible : Visibility.Collapsed
            };
            searchHost.Children.Add(txtWidSearch);
            searchHost.Children.Add(sIco);
            searchHost.Children.Add(searchPh);
            sp.Children.Add(searchHost);

            Border bodyHost = new Border();
            sp.Children.Add(bodyHost);

            Func<UIElement> buildPhoneWidgetsTab = delegate
            {
                StackPanel pSp = new StackPanel();
                DockPanel compHdr = new DockPanel { Margin = new Thickness(2, 0, 2, 8) };
                string badgeTxt = compOn ? (fa ? "● متصل" : "● Connected") : (fa ? "○ آماده نصب" : "○ Optional");
                TextBlock stBadge = new TextBlock { Text = badgeTxt, Foreground = ThemeTokens.BrushOf(compOn ? _t.OkGreen : _t.WarnAmber), FontSize = 9.4, FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center };
                DockPanel.SetDock(stBadge, Dock.Right);
                compHdr.Children.Add(stBadge);
                compHdr.Children.Add(new TextBlock { Text = fa ? "ویجت‌های واقعی گوشی (SyncFrame Link)" : "Real Phone Widgets (SyncFrame Link)", Foreground = ThemeTokens.BrushOf(_t.OnSurface), FontSize = 11.4, FontWeight = FontWeights.Bold });
                pSp.Children.Add(compHdr);

                if (!compOn)
                {
                    bool isInstalled = _companion.IsCompanionInstalled;
                    string apk = _companion.FindLocalApkPath();
                    if (isInstalled)
                    {
                        pSp.Children.Add(new TextBlock { Text = fa ? "برنامه SyncFrame Link روی گوشی نصب است اما فعلاً متصل نیست." : "SyncFrame Link is installed on your phone, currently disconnected.", Foreground = ThemeTokens.BrushOf(_t.OnSurfaceVar), FontSize = 9.4, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(2, 0, 2, 10) });
                        StackPanel btnRow = new StackPanel { Orientation = Orientation.Horizontal };
                        Button bRec = UiFactory.CreatePillButton(fa ? "اتصال مجدد به SyncFrame Link" : "Reconnect SyncFrame Link", _t.Primary, _t.OnPrimary, 32, 11, 9.6);
                        bRec.Padding = new Thickness(14, 0, 14, 0);
                        bRec.Click += delegate { bRec.IsEnabled = false; bRec.Content = fa ? "در حال اتصال..." : "Connecting..."; _companion.StartBridgeAndWakeCompanion(); };
                        btnRow.Children.Add(bRec);
                        if (!string.IsNullOrEmpty(apk))
                        {
                            Button bUpd = UiFactory.CreatePillButton(fa ? "آپدیت APK" : "Update APK", _t.SurfaceHigh, _t.OnSurface, 32, 11, 9.2);
                            bUpd.Padding = new Thickness(12, 0, 12, 0); bUpd.Margin = new Thickness(8, 0, 0, 0);
                            bUpd.Click += delegate
                            {
                                bUpd.IsEnabled = false;
                                ThreadPool.QueueUserWorkItem(delegate { string msg; bool ok = _companion.InstallAndStartCompanion(out msg); Dispatcher.BeginInvoke(new Action(delegate { if (!_isClosed) { if (!ok) bUpd.IsEnabled = true; ShowToast(msg, 4.0); } })); });
                            };
                            btnRow.Children.Add(bUpd);
                        }
                        pSp.Children.Add(btnRow);
                    }
                    else
                    {
                        pSp.Children.Add(new TextBlock { Text = !string.IsNullOrEmpty(apk) ? (fa ? "برای آوردن ویجت‌های زنده گوشی و آیکون‌های واقعی، SyncFrame Link را با یک کلیک نصب کن." : "Install SyncFrame Link with 1 click for Real Phone Widgets & exact app icons.") : (fa ? "فایل SyncFrameLink.apk در app/bin/ یافت نشد." : "Place SyncFrameLink.apk in app/bin/ to enable Real Phone Widgets."), Foreground = ThemeTokens.BrushOf(_t.OnSurfaceVar), FontSize = 9.4, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(2, 0, 2, 10) });
                        if (!string.IsNullOrEmpty(apk))
                        {
                            Button bInst = UiFactory.CreatePillButton(fa ? "نصب و اتصال SyncFrame Link روی گوشی" : "Install & Connect SyncFrame Link", _t.Primary, _t.OnPrimary, 34, 12, 9.8);
                            TextBlock installDiag = new TextBlock { Text = "", Foreground = ThemeTokens.BrushOf(_t.WarnAmber), FontSize = 8.9, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(2, 6, 2, 0), Visibility = Visibility.Collapsed };
                            bInst.Click += delegate
                            {
                                bInst.IsEnabled = false;
                                bInst.Content = fa ? "در حال نصب..." : "Installing...";
                                installDiag.Visibility = Visibility.Collapsed;
                                ThreadPool.QueueUserWorkItem(delegate
                                {
                                    string msg;
                                    bool ok = _companion.InstallAndStartCompanion(out msg);
                                    Dispatcher.BeginInvoke(new Action(delegate
                                    {
                                        if (_isClosed) return;
                                        if (!ok)
                                        {
                                            bInst.IsEnabled = true;
                                            bInst.Content = fa ? "تلاش مجدد نصب SyncFrame Link" : "Retry Install SyncFrame Link APK";
                                            installDiag.Text = msg;
                                            installDiag.Visibility = Visibility.Visible;
                                        }
                                        ShowToast(msg, ok ? 3.2 : 5.5);
                                    }));
                                });
                            };
                            pSp.Children.Add(bInst);
                            pSp.Children.Add(installDiag);
                        }
                    }
                    return pSp;
                }

                if (!string.IsNullOrEmpty(_companion.WidgetStatusHint) || !_companion.HasOverlayPermission)
                {
                    StackPanel permBanner = new StackPanel { Margin = new Thickness(2, 0, 2, 8) };
                    string hintText = !string.IsNullOrEmpty(_companion.WidgetStatusHint) ? _companion.WidgetStatusHint : (fa ? "برای نمایش زنده ویجت‌های گوشی، دکمه اعطای خودکار مجوز زیر را بزن." : "Click below to auto-grant Overlay & Widget permissions via ADB.");
                    permBanner.Children.Add(new TextBlock { Text = hintText, Foreground = ThemeTokens.BrushOf(_t.WarnAmber), FontSize = 8.9, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 5) });
                    Button bGrant = UiFactory.CreatePillButton(fa ? "اعطای خودکار مجوز ویجت‌ها (ADB)" : "Auto-Grant Widget Permissions", _t.PrimaryCont, _t.OnPrimaryCont, 26, 9, 8.8);
                    bGrant.HorizontalAlignment = HorizontalAlignment.Left; bGrant.Padding = new Thickness(11, 0, 11, 0);
                    bGrant.Click += delegate { _companion.GrantCompanionPrivilegesAsync(); ShowToast(fa ? "مجوز ویجت‌ها ارسال شد" : "Granted Widget permissions", 2.5); };
                    permBanner.Children.Add(bGrant);
                    pSp.Children.Add(permBanner);
                }

                List<CompanionPhoneWidgetInfo> wids = _companion.AvailablePhoneWidgets;
                if (wids == null || wids.Count == 0)
                {
                    StackPanel waitRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 14, 4, 14) };
                    waitRow.Children.Add(new TextBlock { Text = fa ? "در حال دریافت لیست ویجت‌های گوشی..." : "Loading installed phone widgets...", Foreground = ThemeTokens.BrushOf(_t.OnSurfaceVar), FontSize = 9.6, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) });
                    Button bRetryW = UiFactory.CreatePillButton(fa ? "دریافت مجدد" : "Retry", _t.PrimaryCont, _t.OnPrimaryCont, 26, 9, 8.8);
                    bRetryW.Padding = new Thickness(10, 0, 10, 0);
                    bRetryW.Click += delegate { _companion.RequestRefreshWidgetsCatalog(); };
                    waitRow.Children.Add(bRetryW);
                    pSp.Children.Add(waitRow);
                    return pSp;
                }

                WrapPanel pwGrid = new WrapPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
                string q = (_widgetSearchText ?? "").Trim().ToLowerInvariant();
                int shownPw = 0;
                for (int i = 0; i < wids.Count; i++)
                {
                    CompanionPhoneWidgetInfo wi = wids[i];
                    if (q.Length > 0 &&
                        (wi.Label ?? "").ToLowerInvariant().IndexOf(q) < 0 &&
                        (wi.AppName ?? "").ToLowerInvariant().IndexOf(q) < 0 &&
                        (wi.PackageName ?? "").ToLowerInvariant().IndexOf(q) < 0 &&
                        (wi.Provider ?? "").ToLowerInvariant().IndexOf(q) < 0)
                        continue;

                    shownPw++;
                    StackPanel pwSp = new StackPanel();
                    Border prevBox = new Border
                    {
                        Height = 76, CornerRadius = new CornerRadius(12),
                        Background = ThemeTokens.BrushOf(_t.SurfaceLow),
                        BorderBrush = ThemeTokens.BrushOf("#22FFFFFF"), BorderThickness = new Thickness(0.8),
                        Margin = new Thickness(0, 0, 0, 6), ClipToBounds = true,
                        Child = VectorIcons.Create("Widgets", 24, _t.Primary)
                    };
                    if (wi.PreviewPngBytes != null && wi.PreviewPngBytes.Length > 64)
                    {
                        try
                        {
                            using (MemoryStream ms = new MemoryStream(wi.PreviewPngBytes))
                            {
                                BitmapImage pbi = new BitmapImage();
                                pbi.BeginInit(); pbi.CacheOption = BitmapCacheOption.OnLoad; pbi.DecodePixelWidth = 220; pbi.StreamSource = ms; pbi.EndInit(); pbi.Freeze();
                                prevBox.Child = new Image { Source = pbi, Stretch = Stretch.Uniform, Margin = new Thickness(4) };
                            }
                        }
                        catch { }
                    }
                    pwSp.Children.Add(prevBox);
                    pwSp.Children.Add(new TextBlock { Text = wi.Label, Foreground = Brushes.White, FontSize = 9.8, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
                    string subLbl = !string.IsNullOrEmpty(wi.AppName) ? wi.AppName : (wi.MinWidthDp + "×" + wi.MinHeightDp + "dp");
                    pwSp.Children.Add(new TextBlock { Text = subLbl, Foreground = ThemeTokens.BrushOf(_t.Primary), FontSize = 8.0, TextTrimming = TextTrimming.CharacterEllipsis });

                    Border pwCard = new Border
                    {
                        Width = 252, Margin = new Thickness(5), Padding = new Thickness(8),
                        CornerRadius = new CornerRadius(isGlass ? 15 : 19), Background = ThemeTokens.BrushOf(_t.SurfaceCont),
                        BorderBrush = ThemeTokens.BrushOf("#2CFFFFFF"), BorderThickness = new Thickness(0.9),
                        Cursor = Cursors.Hand, Child = pwSp
                    };
                    LuminaMotion.AttachInteractiveSpring(pwCard, 1.022, 0.97);
                    pwCard.MouseLeftButtonUp += delegate { PinRealPhoneWidget(wi); CloseActiveSheet(); };
                    pwGrid.Children.Add(pwCard);
                }
                if (shownPw == 0)
                {
                    pwGrid.Children.Add(new TextBlock { Text = fa ? "ویجت گوشی با این نام پیدا نشد." : "No phone widgets match this search.", Foreground = ThemeTokens.BrushOf(_t.OnSurfaceVar), FontSize = 9.4, Margin = new Thickness(8, 20, 8, 20) });
                }
                pSp.Children.Add(new ScrollViewer { MaxHeight = 350, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = pwGrid });
                return pSp;
            };

            Func<UIElement> buildPluginsTab = delegate
            {
                _widgetHost.ReloadPlugins(_baseDir);
                StackPanel pSp = new StackPanel();
                DockPanel hdrP = new DockPanel { Margin = new Thickness(2, 0, 2, 8) };
                Button bOpenDir = UiFactory.CreatePillButton(fa ? "باز کردن پوشه پلاگین‌ها ↗" : "Open Plugins Folder ↗", _t.PrimaryCont, _t.OnPrimaryCont, 26, 9, 8.6);
                bOpenDir.Padding = new Thickness(10, 0, 10, 0);
                bOpenDir.Click += delegate
                {
                    string dir = WidgetPluginService.GetUserPluginsDirectory(_baseDir);
                    try { Process.Start(new ProcessStartInfo("explorer.exe", dir) { UseShellExecute = true }); } catch { }
                };
                DockPanel.SetDock(bOpenDir, Dock.Right);
                hdrP.Children.Add(bOpenDir);
                hdrP.Children.Add(new TextBlock { Text = fa ? "پلاگین‌های ویجت سفارشی (JSON)" : "Community Widget Plugins (JSON)", Foreground = ThemeTokens.BrushOf(_t.OnSurface), FontSize = 11.4, FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center });
                pSp.Children.Add(hdrP);

                pSp.Children.Add(new TextBlock
                {
                    Text = fa ? "هر فایل .json ویجت را در پوشه پلاگین‌ها قرار بده تا بدون کدنویسی به دسکتاپ Lumina اضافه شود." : "Drop any custom .json widget definition in the Plugins folder to pin it onto Lumina DeX.",
                    Foreground = ThemeTokens.BrushOf(_t.OnSurfaceVar), FontSize = 9.0, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(2, 0, 2, 8)
                });

                List<WidgetPluginDefinition> plugs = _widgetHost.LoadedPlugins;
                if (plugs == null || plugs.Count == 0)
                {
                    pSp.Children.Add(new TextBlock { Text = fa ? "هیچ پلاگینی یافت نشد." : "No JSON widget plugins found.", Foreground = ThemeTokens.BrushOf(_t.OnSurfaceVar), FontSize = 9.4, Margin = new Thickness(6, 14, 6, 14) });
                    return pSp;
                }

                WrapPanel pg = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center };
                for (int i = 0; i < plugs.Count; i++)
                {
                    WidgetPluginDefinition def = plugs[i];
                    DexWidgetConfig wc = _cfg.GetWidgetConfig(def.Id);
                    bool act = (wc != null && wc.Visible);
                    DockPanel row = new DockPanel();
                    TextBlock badge = new TextBlock { Text = act ? "✓" : "+", Foreground = ThemeTokens.BrushOf(act ? _t.OnPrimary : _t.OnSurfaceVar), FontSize = 11.0, FontWeight = FontWeights.Bold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                    Border pill = new Border { Width = 23, Height = 23, CornerRadius = new CornerRadius(11.5), Background = ThemeTokens.BrushOf(act ? _t.OkGreen : "#28FFFFFF"), Child = badge };
                    DockPanel.SetDock(pill, Dock.Right);
                    row.Children.Add(pill);

                    StackPanel meta = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(2, 0, 6, 0) };
                    meta.Children.Add(new TextBlock { Text = def.Title, Foreground = Brushes.White, FontSize = 10.4, FontWeight = FontWeights.Bold, TextTrimming = TextTrimming.CharacterEllipsis });
                    meta.Children.Add(new TextBlock { Text = def.Subtitle + "  •  " + def.Items.Count + " items", Foreground = ThemeTokens.BrushOf(_t.Primary), FontSize = 8.2, TextTrimming = TextTrimming.CharacterEllipsis });
                    row.Children.Add(meta);

                    Border card = new Border
                    {
                        Width = 252, Margin = new Thickness(5), Padding = new Thickness(11, 10, 11, 10),
                        CornerRadius = new CornerRadius(isGlass ? 15 : 19),
                        Background = ThemeTokens.BrushOf(act ? ColorMath.SetAlpha(_t.Primary, "28") : _t.SurfaceCont),
                        BorderBrush = ThemeTokens.BrushOf(act ? _t.Primary : "#2CFFFFFF"),
                        BorderThickness = new Thickness(act ? 1.25 : 0.9), Cursor = Cursors.Hand, Child = row
                    };
                    LuminaMotion.AttachInteractiveSpring(card, 1.022, 0.97);
                    card.MouseLeftButtonUp += delegate
                    {
                        if (wc == null) return;
                        wc.Visible = !wc.Visible;
                        bool on = wc.Visible;
                        pill.Background = ThemeTokens.BrushOf(on ? _t.OkGreen : "#28FFFFFF");
                        badge.Text = on ? "✓" : "+";
                        badge.Foreground = ThemeTokens.BrushOf(on ? _t.OnPrimary : _t.OnSurfaceVar);
                        card.Background = ThemeTokens.BrushOf(on ? ColorMath.SetAlpha(_t.Primary, "28") : _t.SurfaceCont);
                        card.BorderBrush = ThemeTokens.BrushOf(on ? _t.Primary : "#2CFFFFFF");
                        ConfigStore.SaveAtomic(_cfgPath, _cfg);
                        RebuildDesktopCanvas(false);
                    };
                    pg.Children.Add(card);
                }
                pSp.Children.Add(new ScrollViewer { MaxHeight = 310, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = pg });
                return pSp;
            };

            Action<bool> renderActiveTab = delegate(bool anim)
            {
                bool lum = (_widgetGalleryTab == "Lumina");
                bool phn = (_widgetGalleryTab == "Phone");
                bool plg = (_widgetGalleryTab == "Plugins");
                bTabLum.Background = ThemeTokens.BrushOf(lum ? _t.Primary : "Transparent");
                bTabLum.Foreground = ThemeTokens.BrushOf(lum ? _t.OnPrimary : _t.OnSurfaceVar);
                bTabPhn.Background = ThemeTokens.BrushOf(phn ? _t.Primary : "Transparent");
                bTabPhn.Foreground = ThemeTokens.BrushOf(phn ? _t.OnPrimary : _t.OnSurfaceVar);
                bTabPlg.Background = ThemeTokens.BrushOf(plg ? _t.Primary : "Transparent");
                bTabPlg.Foreground = ThemeTokens.BrushOf(plg ? _t.OnPrimary : _t.OnSurfaceVar);
                bodyHost.Child = lum ? _widgetHost.BuildWidgetGalleryContent(_widgetSearchText) : (phn ? buildPhoneWidgetsTab() : buildPluginsTab());
                if (anim) LuminaMotion.AnimateSheetContentSwap(bodyHost, 160);
            };

            bTabLum.Click += delegate { if (_widgetGalleryTab != "Lumina") { _widgetGalleryTab = "Lumina"; renderActiveTab(true); } };
            bTabPhn.Click += delegate { if (_widgetGalleryTab != "Phone") { _widgetGalleryTab = "Phone"; renderActiveTab(true); } };
            bTabPlg.Click += delegate { if (_widgetGalleryTab != "Plugins") { _widgetGalleryTab = "Plugins"; renderActiveTab(true); } };

            txtWidSearch.TextChanged += delegate
            {
                _widgetSearchText = txtWidSearch.Text ?? "";
                searchPh.Visibility = string.IsNullOrEmpty(_widgetSearchText) ? Visibility.Visible : Visibility.Collapsed;
                renderActiveTab(false);
            };

            renderActiveTab(false);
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
                W = Math.Max(180, Math.Min(340, wi.MinWidthDp * 1.05)),
                H = Math.Max(84, Math.Min(240, wi.MinHeightDp * 1.05))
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
            bool isGlass = _t.IsGlass;

            Grid root = new Grid { Width = 552, Height = 496, FlowDirection = AppStrings.Dir(_cfg.Lang) };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            Grid hdr = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            StackPanel hL = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            hL.Children.Add(new Border
            {
                Width = 28, Height = 28, CornerRadius = new CornerRadius(isGlass ? 9 : 14),
                Background = ThemeTokens.BrushOf(_t.PrimaryCont), Margin = new Thickness(0, 0, 8, 0),
                Child = VectorIcons.Create("Apps", 14, _t.OnPrimaryCont)
            });
            hL.Children.Add(new TextBlock { Text = fa ? "همه برنامه‌های گوشی" : "All Phone Apps", Foreground = ThemeTokens.BrushOf(_t.OnSurface), FontSize = 13.4, FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center });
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

            Grid searchWrap = new Grid { Margin = new Thickness(0, 0, 0, 9) };
            TextBox txtSearch = UiFactory.CreateTextBox(_t, 36, 11.4);
            txtSearch.Padding = new Thickness(32, 6, 10, 6);
            UIElement srchIco = VectorIcons.Create("Scan", 13.5, _t.Primary);
            FrameworkElement srchIcoFe = srchIco as FrameworkElement;
            if (srchIcoFe != null) { srchIcoFe.HorizontalAlignment = HorizontalAlignment.Left; srchIcoFe.VerticalAlignment = VerticalAlignment.Center; srchIcoFe.Margin = new Thickness(11, 0, 0, 0); }
            TextBlock srchPh = new TextBlock { Text = fa ? "جستجوی نام برنامه یا پکیج..." : "Search phone apps or package...", Foreground = ThemeTokens.BrushOf(_t.OnSurfaceVar), Opacity = 0.62, FontSize = 10.0, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(34, 0, 12, 0), IsHitTestVisible = false };
            txtSearch.TextChanged += delegate { srchPh.Visibility = string.IsNullOrEmpty(txtSearch.Text) ? Visibility.Visible : Visibility.Collapsed; };
            searchWrap.Children.Add(txtSearch);
            searchWrap.Children.Add(srchIco);
            searchWrap.Children.Add(srchPh);
            Grid.SetRow(searchWrap, 1); root.Children.Add(searchWrap);

            // Phase 2 Virtualized App Drawer (5-App Rows inside Recycling VirtualizingStackPanel -> <30ms instant open!)
            ListBox virtualList = new ListBox
            {
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Padding = new Thickness(0),
                HorizontalContentAlignment = HorizontalAlignment.Stretch
            };
            ScrollViewer.SetHorizontalScrollBarVisibility(virtualList, ScrollBarVisibility.Disabled);
            ScrollViewer.SetVerticalScrollBarVisibility(virtualList, ScrollBarVisibility.Auto);
            ScrollViewer.SetCanContentScroll(virtualList, true);
            VirtualizingPanel.SetIsVirtualizing(virtualList, true);
            VirtualizingPanel.SetVirtualizationMode(virtualList, VirtualizationMode.Recycling);
            VirtualizingPanel.SetScrollUnit(virtualList, ScrollUnit.Pixel);
            VirtualizingPanel.SetCacheLengthUnit(virtualList, VirtualizationCacheLengthUnit.Page);
            VirtualizingPanel.SetCacheLength(virtualList, new VirtualizationCacheLength(1.5, 1.5));
            AttachSmoothInertiaWheelScroll(virtualList);
            Border gridBox = new Border { Background = ThemeTokens.BrushOf(_t.SurfaceLow), CornerRadius = new CornerRadius(isGlass ? 16 : 20), Padding = new Thickness(6, 6, 6, 6), Child = virtualList };
            Grid.SetRow(gridBox, 2); root.Children.Add(gridBox);

            Func<PhoneAppEntry, Border> buildTile = delegate(PhoneAppEntry capApp)
            {
                StackPanel sp = new StackPanel { Width = 84, HorizontalAlignment = HorizontalAlignment.Center };
                Border sq = BuildAppSquircleVisual(capApp.PackageName, capApp.Name, capApp.Initials, false);
                sp.Children.Add(sq);
                sp.Children.Add(new TextBlock
                {
                    Text = capApp.Name, Foreground = ThemeTokens.BrushOf(_t.OnSurface), FontSize = 10.0, FontWeight = FontWeights.Medium,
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

                Border tile = new Border { Width = 96, Padding = new Thickness(3, 6, 3, 4), Margin = new Thickness(3), CornerRadius = new CornerRadius(14), Background = Brushes.Transparent, Cursor = Cursors.Hand, ToolTip = capApp.Name + "\n" + capApp.PackageName, Child = sp };
                tile.MouseEnter += delegate { tile.Background = ThemeTokens.BrushOf("#24FFFFFF"); bPinDesk.Opacity = 1.0; };
                tile.MouseLeave += delegate { tile.Background = Brushes.Transparent; bPinDesk.Opacity = 0.0; };
                LuminaMotion.AttachInteractiveSpring(tile, 1.04, 0.95);

                tile.PreviewMouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
                {
                    DependencyObject cur = e.OriginalSource as DependencyObject;
                    while (cur != null && cur != tile)
                    {
                        if (cur is System.Windows.Controls.Primitives.ButtonBase) return;
                        cur = (cur is Visual) ? VisualTreeHelper.GetParent(cur) : LogicalTreeHelper.GetParent(cur);
                    }
                    e.Handled = true;
                    CloseActiveSheet();
                    OnWindowsNotificationClicked(capApp.PackageName, capApp.Name);
                };
                tile.MouseRightButtonUp += delegate(object s, MouseButtonEventArgs e)
                {
                    e.Handled = true;
                    StackPanel appCtx = new StackPanel { Width = 248, FlowDirection = AppStrings.Dir(_cfg.Lang) };
                    appCtx.Children.Add(UiFactory.CreateMenuHeader(_t, "Apps", capApp.Name, capApp.PackageName));
                    AddLuminaCtxItem(appCtx, "Desktop", fa ? "باز کردن در حالت دسکتاپ عریض" : "Open in Desktop Wide Window", delegate
                    {
                        _cfg.DexAppWindowModes[capApp.PackageName] = "Desktop";
                        ConfigStore.SaveAtomic(_cfgPath, _cfg);
                        CloseActiveSheet();
                        OnWindowsNotificationClicked(capApp.PackageName, capApp.Name);
                    }, "Flex");
                    AddLuminaCtxItem(appCtx, "Mirror", fa ? "باز کردن در حالت گوشی عمودی" : "Open in Portrait Phone Window", delegate
                    {
                        _cfg.DexAppWindowModes[capApp.PackageName] = "Portrait";
                        ConfigStore.SaveAtomic(_cfgPath, _cfg);
                        CloseActiveSheet();
                        OnWindowsNotificationClicked(capApp.PackageName, capApp.Name);
                    }, "9:16");
                    appCtx.Children.Add(UiFactory.CreateMenuDivider(_t));
                    AddLuminaCtxItem(appCtx, "Pin", fa ? "افزودن میانبر به دسکتاپ" : "Pin Shortcut to Desktop", delegate
                    {
                        _cfg.PinAppToDexDesktop(capApp.PackageName, capApp.Name);
                        ConfigStore.SaveAtomic(_cfgPath, _cfg);
                        RebuildDesktopCanvas(false);
                    });
                    ShowContextPopupAt(appCtx, e.GetPosition(this));
                };
                return tile;
            };

            Action<bool> renderGrid = delegate(bool anim)
            {
                virtualList.Items.Clear();
                string q = (txtSearch.Text ?? "").Trim().ToLowerInvariant();
                List<PhoneAppEntry> filtered = new List<PhoneAppEntry>();
                for (int i = 0; i < _cachedPhoneApps.Count; i++)
                {
                    PhoneAppEntry app = _cachedPhoneApps[i];
                    if (q.Length > 0 && app.Name.ToLowerInvariant().IndexOf(q) < 0 && app.PackageName.ToLowerInvariant().IndexOf(q) < 0) continue;
                    filtered.Add(app);
                    if (filtered.Count >= 220) break;
                }
                for (int r = 0; r < filtered.Count; r += 5)
                {
                    StackPanel rowSp = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
                    int end = Math.Min(filtered.Count, r + 5);
                    for (int c = r; c < end; c++) rowSp.Children.Add(buildTile(filtered[c]));
                    virtualList.Items.Add(rowSp);
                }
                txtCnt.Text = filtered.Count + (fa ? " اپ" : " apps");
            };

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

        private static void AttachSmoothInertiaWheelScroll(ListBox listBox)
        {
            if (listBox == null) return;
            double targetOffset = 0.0;
            bool animRunning = false;
            ScrollViewer cachedSv = null;
            EventHandler renderHandler = null;

            Func<DependencyObject, ScrollViewer> findSv = null;
            findSv = delegate(DependencyObject root)
            {
                if (root == null) return null;
                if (root is ScrollViewer) return (ScrollViewer)root;
                int count = VisualTreeHelper.GetChildrenCount(root);
                for (int i = 0; i < count; i++)
                {
                    ScrollViewer found = findSv(VisualTreeHelper.GetChild(root, i));
                    if (found != null) return found;
                }
                return null;
            };

            renderHandler = delegate
            {
                if (cachedSv == null)
                {
                    CompositionTarget.Rendering -= renderHandler;
                    animRunning = false;
                    return;
                }
                double cur = cachedSv.VerticalOffset;
                double diff = targetOffset - cur;
                if (Math.Abs(diff) < 0.6)
                {
                    cachedSv.ScrollToVerticalOffset(targetOffset);
                    CompositionTarget.Rendering -= renderHandler;
                    animRunning = false;
                }
                else
                {
                    cachedSv.ScrollToVerticalOffset(cur + diff * 0.24);
                }
            };

            listBox.PreviewMouseWheel += delegate(object s, MouseWheelEventArgs e)
            {
                if (cachedSv == null) cachedSv = findSv(listBox);
                if (cachedSv == null) return;
                e.Handled = true;
                if (!animRunning) targetOffset = cachedSv.VerticalOffset;
                double step = -e.Delta * 0.68;
                targetOffset = Math.Max(0.0, Math.Min(cachedSv.ScrollableHeight, targetOffset + step));
                if (!animRunning)
                {
                    animRunning = true;
                    CompositionTarget.Rendering += renderHandler;
                }
            };
            listBox.Unloaded += delegate
            {
                if (animRunning)
                {
                    CompositionTarget.Rendering -= renderHandler;
                    animRunning = false;
                }
            };
        }

        private Border BuildAppSquircleVisual(string packageName, string appName, string initials, bool withShadow = true)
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
                Effect = withShadow ? new DropShadowEffect { Color = Colors.Black, BlurRadius = 10, ShadowDepth = 2, Opacity = 0.36, RenderingBias = RenderingBias.Performance } : null,
                Child = fbVisual
            };

            ImageSource cached = _iconSvc.TryGetCachedIcon(packageName);
            if (cached != null)
            {
                sq.Child = null;
                ImageBrush icIb = new ImageBrush { ImageSource = cached, Stretch = Stretch.UniformToFill, AlignmentX = AlignmentX.Center, AlignmentY = AlignmentY.Center }; try { if (cached.IsFrozen && icIb.CanFreeze) icIb.Freeze(); } catch { } sq.Background = icIb;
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
            if (_dynamicCenter != null) _dynamicCenter.ApplyChromaticAccent(pHex, sHex, _t);
            if (_widgetHost != null) _widgetHost.ApplyChromaticAccent(pHex, sHex, _t);
            if (_handoff != null) _handoff.UpdateAllChildWindowBorders(pHex);

            try
            {
                byte pr, pg, pb, sr, sg, sb;
                ColorMath.ParseRgb(pHex, out pr, out pg, out pb);
                ColorMath.ParseRgb(sHex, out sr, out sg, out sb);
                bool isGlassNow = _t.IsGlass;
                LinearGradientBrush capRim = new LinearGradientBrush(
                    Color.FromArgb(0x96, pr, pg, pb),
                    Color.FromArgb(0x4C, sr, sg, sb),
                    new Point(0, 0), new Point(1, 1));
                capRim.Freeze();
                Brush effRim = isGlassNow ? (Brush)capRim : (Brush)ThemeTokens.BrushOf(_t.WinBorder);
                _leftCapsule.Background = ThemeTokens.BrushOf(isGlassNow ? _t.GlassCapsuleBg : _t.WinBg);
                _rightCapsule.Background = ThemeTokens.BrushOf(isGlassNow ? _t.GlassCapsuleBg : _t.WinBg);
                if (_morphSheetWin != null) GlassWindowHelper.ApplyGlassBackdrop(_morphSheetWin, _cfg);
                else _morphSheet.Background = ThemeTokens.BrushOf(isGlassNow ? _t.GlassSheetBg : _t.SurfaceOverlay);
                _leftCapsule.BorderBrush = effRim;
                _rightCapsule.BorderBrush = effRim;
                _morphSheet.BorderBrush = effRim;
                _leftCapsule.BorderThickness = new Thickness(isGlassNow ? 1.0 : 1.55);
                _rightCapsule.BorderThickness = new Thickness(isGlassNow ? 1.0 : 1.55);
                _morphSheet.BorderThickness = new Thickness(isGlassNow ? 1.0 : 1.55);
                if (_qsChipBtn != null)
                {
                    _qsChipBtn.Background = ThemeTokens.BrushOf(isGlassNow ? ColorMath.SetAlpha(pHex, "22") : _t.SurfaceHigh);
                    _qsChipBtn.BorderBrush = ThemeTokens.BrushOf(isGlassNow ? ColorMath.SetAlpha(pHex, "58") : _t.WinBorder);
                }

                // Recolor Left "Apps" primary pill & icon cleanly via Border.Child (ZERO UIElementCollection indexer crash!)
                if (_tbBtnAllApps != null)
                {
                    _tbBtnAllApps.Background = ThemeTokens.BrushOf(_t.Primary);
                    _tbBtnAllApps.Foreground = ThemeTokens.BrushOf(_t.OnPrimary);
                    if (_tbAllAppsIconHost != null) _tbAllAppsIconHost.Child = VectorIcons.Create("Apps", 14, _t.OnPrimary);
                    if (_tbAllAppsTxt != null) _tbAllAppsTxt.Foreground = ThemeTokens.BrushOf(_t.OnPrimary);
                }
                if (_tbBtnScreen != null)
                {
                    _tbBtnScreen.Background = ThemeTokens.BrushOf(_phoneScreenOff ? _t.Primary : "Transparent");
                    _tbBtnScreen.Content = VectorIcons.Create(_phoneScreenOff ? "ScreenOff" : "ScreenOn", 14, _phoneScreenOff ? _t.OnPrimary : _t.Primary);
                }
                string softTint = ColorMath.LerpHex("#FFF1F5F9", pHex, 0.35);
                if (_tbBtnWidgets != null) _tbBtnWidgets.Content = VectorIcons.Create("Widgets", 15, _openSheetTag == "Widgets" ? _t.Primary : softTint);
                if (_tbBtnWall != null) _tbBtnWall.Content = VectorIcons.Create("Wallpaper", 15, _openSheetTag == "Wallpaper" ? _t.Primary : softTint);
                if (_tbBtnFiles != null) _tbBtnFiles.Content = VectorIcons.Create("Folder", 15, softTint);
                if (_tbBtnAudio != null) _tbBtnAudio.Content = VectorIcons.Create("Audio", 15, softTint);
                if (_tbBtnNotif != null) _tbBtnNotif.Content = VectorIcons.Create("Bell", 14, _openSheetTag == "Notifications" ? _t.Primary : softTint);
                if (_tbQsIconHost != null) _tbQsIconHost.Child = VectorIcons.Create("Sliders", 13, _t.Primary);
                if (_tbClockDate != null) _tbClockDate.Foreground = ThemeTokens.BrushOf(softTint);

                if (!string.IsNullOrEmpty(_openSheetTag) && _openSheetTag != "Apps" && _openSheetTag != "Widgets")
                {
                    if (_openSheetTag == "QuickSettings") _morphSheet.Child = BuildQuickSettingsSheet();
                    else if (_openSheetTag == "Notifications") _morphSheet.Child = BuildNotificationsAndCalendarSheet();
                    else if (_openSheetTag == "CalendarClock") _morphSheet.Child = BuildCalendarClockSheet();
                    else if (_openSheetTag == "Wallpaper") _morphSheet.Child = BuildWallpaperSheet();
                }
            }
            catch { }

            if (string.Equals(_cfg.DexWallpaper, "MONET", StringComparison.OrdinalIgnoreCase))
            {
                ApplyWallpaper();
            }
        }

        private void RefreshGlassVisualsOnly()
        {
            if (_isClosed) return;
            _t = ThemeTokens.FromConfig(_cfg, GlobalChromaticSyncService.EffectiveSeedHex(_cfg));
            if (_dynamicCenter != null) _dynamicCenter.ApplySkinTokens(_t);
            if (_widgetHost != null) _widgetHost.ApplySkinTokens(_t);
            ApplyLiveChromaticMood(
                GlobalChromaticSyncService.EffectiveSeedHex(_cfg),
                GlobalChromaticSyncService.EffectiveSecondaryHex(_cfg),
                GlobalChromaticSyncService.IsMusicPlaying);
            UpdateAtmosphereBusyState();
            RebuildWidgetBlurredWallpaper();
            RefreshAllWidgetBlurCrops();
        }

        private void ApplySkinToWorkspace()
        {
            _t = ThemeTokens.FromConfig(_cfg, GlobalChromaticSyncService.EffectiveSeedHex(_cfg));
            UiFactory.ApplyGlobalThemeStyles(Application.Current, _t);
            bool isGlass = _t.IsGlass;
            _leftCapsule.Height = isGlass ? 46 : 48;
            _rightCapsule.Height = isGlass ? 46 : 48;
            _leftCapsule.CornerRadius = new CornerRadius(isGlass ? 23 : 24);
            _rightCapsule.CornerRadius = new CornerRadius(isGlass ? 23 : 24);
            _morphSheet.CornerRadius = new CornerRadius(isGlass ? 22 : 26);
            if (_dynamicCenter != null) _dynamicCenter.ApplySkinTokens(_t);
            if (_widgetHost != null) _widgetHost.ApplySkinTokens(_t);
            ApplyLiveChromaticMood(
                GlobalChromaticSyncService.EffectiveSeedHex(_cfg),
                GlobalChromaticSyncService.EffectiveSecondaryHex(_cfg),
                GlobalChromaticSyncService.IsMusicPlaying);
            UpdateAtmosphereBusyState();
            RebuildWidgetBlurredWallpaper();
            RebuildDesktopCanvas(false);
        }

        private UIElement BuildWallpaperSheet()
        {
            bool fa = (_cfg.Lang == "FA");
            StackPanel sp = new StackPanel { Width = 446 };
            sp.Children.Add(new TextBlock { Text = fa ? "🖼 استودیوی پس‌زمینه و نورپردازی شیشه‌ای Lumina" : "🖼 Lumina Glass Wallpaper & Chromatic Studio", Foreground = Brushes.White, FontSize = 13.4, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 3) });
            sp.Children.Add(new TextBlock { Text = fa ? "۴ پس‌زمینه شیشه‌ای اختصاصی با شکست نور زنده هم‌رنگ کاور موزیک" : "4 Bespoke Dark-Glass Wallpapers with live cover-art glass contour lighting", Foreground = ThemeTokens.BrushOf(_t.OnSurfaceVar), FontSize = 9.0, Margin = new Thickness(0, 0, 0, 9) });

            // 4 Flagship Glassmorphic Wallpapers (2x2 Visual Thumbnail Grid!)
            Grid flagship = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            flagship.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            flagship.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(7) });
            flagship.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            flagship.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            flagship.RowDefinitions.Add(new RowDefinition { Height = new GridLength(7) });
            flagship.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            string[,] heroWps = new string[,]
            {
                { "DEFAULT",       "dex_wp_logo.png",    fa ? "لوگوی شیشه‌ای" : "SyncFrame Glass" },
                { "GLASS_ROSE",    "dex_wp_rose.jpg",    fa ? "برگ گل رز" : "Crystal Rose" },
                { "GLASS_FEATHER", "dex_wp_feather.jpg", fa ? "رستم کریستالی" : "Crystal Rostam" },
                { "GLASS_OWL",     "dex_wp_owl.jpg",     fa ? "جغد و پر طاووس" : "Crystal Owl" }
            };
            for (int i = 0; i < 4; i++)
            {
                string key = heroWps[i, 0];
                string file = heroWps[i, 1];
                string lbl = heroWps[i, 2];
                bool act = string.Equals(_cfg.DexWallpaper, key, StringComparison.OrdinalIgnoreCase) ||
                           (key == "DEFAULT" && string.Equals(_cfg.DexWallpaper, "SYNCFRAME_LOGO", StringComparison.OrdinalIgnoreCase));

                StackPanel cardSp = new StackPanel();
                Border thumb = new Border
                {
                    Height = 68,
                    CornerRadius = new CornerRadius(11),
                    Background = ThemeTokens.BrushOf("#FF080D1A"),
                    ClipToBounds = true,
                    Margin = new Thickness(0, 0, 0, 4)
                };
                ImageBrush cachedThumb;
                if (_wpThumbCache.TryGetValue(file, out cachedThumb) && cachedThumb != null)
                {
                    thumb.Background = cachedThumb;
                }
                else
                {
                    string fp = Path.Combine(_baseDir, "assets", file);
                    if (File.Exists(fp))
                    {
                        try
                        {
                            BitmapImage bi = new BitmapImage();
                            bi.BeginInit(); bi.CacheOption = BitmapCacheOption.OnLoad; bi.DecodePixelWidth = 220;
                            bi.UriSource = new Uri(fp, UriKind.Absolute); bi.EndInit(); bi.Freeze();
                            ImageBrush ib = new ImageBrush { ImageSource = bi, Stretch = Stretch.UniformToFill, AlignmentX = AlignmentX.Center, AlignmentY = AlignmentY.Center };
                            try { if (bi.IsFrozen && ib.CanFreeze) ib.Freeze(); } catch { }
                            _wpThumbCache[file] = ib;
                            thumb.Background = ib;
                        }
                        catch { }
                    }
                }
                cardSp.Children.Add(thumb);
                cardSp.Children.Add(new TextBlock { Text = (act ? "✓ " : "") + lbl, Foreground = Brushes.White, FontSize = 9.4, FontWeight = act ? FontWeights.Bold : FontWeights.SemiBold, TextAlignment = TextAlignment.Center });

                Border card = new Border
                {
                    Padding = new Thickness(5, 5, 5, 5),
                    CornerRadius = new CornerRadius(14),
                    Background = ThemeTokens.BrushOf(act ? _t.PrimaryCont : _t.SurfaceCont),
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
                Grid.SetRow(card, (i / 2) * 2);
                Grid.SetColumn(card, (i % 2) * 2);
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

            Grid customRow = new Grid { Margin = new Thickness(0, 0, 0, 9) };
            customRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            customRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
            customRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            Button bCustom = UiFactory.CreatePillButton(fa ? "انتخاب عکس دلخواه..." : "Import Custom Image...", _t.PrimaryCont, _t.OnPrimaryCont, 31, 11, 9.4);
            bCustom.Click += delegate
            {
                OpenFileDialog ofd = new OpenFileDialog { Filter = "SyncFrame Wallpapers & Images (*.sfwall;*.png;*.jpg;*.jpeg;*.bmp;*.webp)|*.sfwall;*.png;*.jpg;*.jpeg;*.bmp;*.webp|SyncFrame 3D Crystal Pack (*.sfwall)|*.sfwall|All Files (*.*)|*.*" };
                if (ofd.ShowDialog() == true && File.Exists(ofd.FileName))
                {
                    _cfg.DexWallpaper = ofd.FileName;
                    ConfigStore.SaveAtomic(_cfgPath, _cfg);
                    ApplyWallpaper();
                    CloseActiveSheet();
                }
            };

            const string aiPromptTemplate =
                "Studio macro 3D render of [YOUR SUBJECT], sculpted entirely from pure colorless cut diamond " +
                "and clear optical crystal with sharp high-contrast internal obsidian reflections. Strictly " +
                "achromatic silver, pure white specular highlights, and deep black refractive shadows (zero " +
                "colored tint, zero gold, pink, or blue cast). Centered on a solid pitch-black #000000 void " +
                "resting on a subtle glossy black mirror floor catching faint monochrome reflections directly " +
                "beneath the base. Crisp studio rim lighting, zero background noise, zero fog, ultra-sharp 4K " +
                "optical clarity, 16:9 widescreen desktop wallpaper with wide empty pure black margins on the " +
                "left, right, and top for desktop icons, no text, no watermark.";

            Button bCopyPrompt = UiFactory.CreatePillButton(fa ? "کپی پرامپت ساخت پس‌زمینه AI" : "Copy AI Wallpaper Prompt", _t.SurfaceHigh, _t.Primary, 31, 11, 9.2);
            bCopyPrompt.ToolTip = fa
                ? "پرامپت اختصاصی سبک کریستال شیشه‌ای SyncFrame را کپی کن، [YOUR SUBJECT] را به سوژه دلخواهت تغییر بده و عکس بساز!"
                : "Copy SyncFrame's studio dark-glass prompt, replace [YOUR SUBJECT] with anything you want, generate, and import!";
            bCopyPrompt.Click += delegate
            {
                try
                {
                    Clipboard.SetText(aiPromptTemplate);
                    ShowToast(fa ? "پرامپت ساخت پس‌زمینه کپی شد! [YOUR SUBJECT] را به سوژه دلخواه تغییر بده." : "AI Wallpaper Prompt copied! Replace [YOUR SUBJECT] and generate.", 3.4);
                }
                catch { }
            };
            Grid.SetColumn(bCustom, 0); Grid.SetColumn(bCopyPrompt, 2);
            customRow.Children.Add(bCustom); customRow.Children.Add(bCopyPrompt);
            sp.Children.Add(customRow);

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
            chkLightMotion.Margin = new Thickness(0, 0, 0, 4);
            chkLightMotion.Click += delegate
            {
                _cfg.DexGlassLightMotion = (chkLightMotion.IsChecked == true);
                ConfigStore.SaveAtomic(_cfgPath, _cfg);
                if (_glassAtmosphere != null) _glassAtmosphere.SetMotionEnabled(_cfg.DexGlassLightMotion);
            };
            sp.Children.Add(chkLightMotion);

            CheckBox chkFloorReflect = UiFactory.CreateToggleSwitch(_t, fa ? "سایه و بازتاب نور جسم روی زمینه" : "Floor Shadow & Ground Light Reflection", _cfg.DexGlassFloorReflection, true);
            chkFloorReflect.Margin = new Thickness(0, 0, 0, 8);
            chkFloorReflect.Click += delegate
            {
                _cfg.DexGlassFloorReflection = (chkFloorReflect.IsChecked == true);
                ConfigStore.SaveAtomic(_cfgPath, _cfg);
                if (_glassAtmosphere != null) _glassAtmosphere.SetFloorReflectionEnabled(_cfg.DexGlassFloorReflection);
            };
            sp.Children.Add(chkFloorReflect);

            DockPanel lightHdr = new DockPanel { Margin = new Thickness(2, 0, 2, 3) };
            TextBlock lightPctTxt = new TextBlock { Text = Math.Round(_cfg.DexGlassLightIntensity * 100.0) + "%", Foreground = ThemeTokens.BrushOf(_t.Primary), FontSize = 9.2, FontWeight = FontWeights.Bold };
            DockPanel.SetDock(lightPctTxt, Dock.Right);
            lightHdr.Children.Add(lightPctTxt);
            lightHdr.Children.Add(new TextBlock { Text = fa ? "شدت نور پس‌زمینه شیشه‌ای" : "Glass Wallpaper Light Intensity", Foreground = ThemeTokens.BrushOf(_t.OnSurfaceVar), FontSize = 9.4 });
            sp.Children.Add(lightHdr);
            Slider sLight = new Slider { Minimum = 0.0, Maximum = 1.5, Value = _cfg.DexGlassLightIntensity, Style = UiFactory.BuildSlimSliderStyle(_t), Margin = new Thickness(0, 0, 0, 8) };
            sLight.ValueChanged += delegate
            {
                _cfg.DexGlassLightIntensity = Math.Round(sLight.Value, 2);
                lightPctTxt.Text = Math.Round(_cfg.DexGlassLightIntensity * 100.0) + "%";
                if (_glassAtmosphere != null) _glassAtmosphere.SetIntensity(_cfg.DexGlassLightIntensity);
            };
            sLight.PreviewMouseLeftButtonUp += delegate { ConfigStore.SaveAtomic(_cfgPath, _cfg); };
            sLight.LostMouseCapture += delegate { ConfigStore.SaveAtomic(_cfgPath, _cfg); };
            sp.Children.Add(sLight);

            sp.Children.Add(new TextBlock { Text = fa ? "تیرگی ملایم پس‌زمینه (خوانایی بیشتر آیکون‌ها)" : "Wallpaper Dimmer", Foreground = ThemeTokens.BrushOf(_t.OnSurfaceVar), FontSize = 9.4, Margin = new Thickness(2, 0, 0, 3) });
            Slider sDim = new Slider { Minimum = 0.0, Maximum = 0.65, Value = _cfg.DexWallpaperDim, Style = UiFactory.BuildSlimSliderStyle(_t) };
            sDim.ValueChanged += delegate { _cfg.DexWallpaperDim = Math.Round(sDim.Value, 2); _wallpaperDimLayer.Opacity = _cfg.DexWallpaperDim; };
            sDim.PreviewMouseLeftButtonUp += delegate { ConfigStore.SaveAtomic(_cfgPath, _cfg); };
            sDim.LostMouseCapture += delegate { ConfigStore.SaveAtomic(_cfgPath, _cfg); };
            sp.Children.Add(sDim);
            return new ScrollViewer { MaxHeight = 520, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = sp };
        }

        private UIElement BuildQuickSettingsSheet()
        {
            bool fa = (_cfg.Lang == "FA");
            bool isGlass = _t.IsGlass;
            StackPanel root = new StackPanel { Width = 376, FlowDirection = AppStrings.Dir(_cfg.Lang) };

            // Compact Header
            Grid hdr = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            StackPanel hLeft = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            hLeft.Children.Add(new Border
            {
                Width = 26, Height = 26,
                CornerRadius = new CornerRadius(isGlass ? 9 : 13),
                Background = ThemeTokens.BrushOf(_t.PrimaryCont),
                Margin = new Thickness(0, 0, 8, 0),
                Child = VectorIcons.Create("Sliders", 13.5, _t.OnPrimaryCont)
            });
            StackPanel hCol = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            hCol.Children.Add(new TextBlock { Text = fa ? "تنظیمات سریع Lumina DeX" : "Lumina Quick Settings", Foreground = ThemeTokens.BrushOf(_t.OnSurface), FontSize = 12.2, FontWeight = FontWeights.Bold });
            hCol.Children.Add(new TextBlock { Text = isGlass ? (fa ? "فراستی گلس" : "Frosty Glass") : (fa ? "متریال ۳ اکسپرسیو" : "Material 3 Expressive"), Foreground = ThemeTokens.BrushOf(_t.OnSurfaceVar), FontSize = 8.2, Opacity = 0.80 });
            hLeft.Children.Add(hCol);
            hdr.Children.Add(hLeft);

            Border batPill = new Border
            {
                Background = ThemeTokens.BrushOf(isGlass ? "#22FFFFFF" : _t.SurfaceHigh),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(8, 3, 8, 3),
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock { Text = _lastBat.ShortChipText, Foreground = ThemeTokens.BrushOf(_t.OkGreen), FontSize = 9.0, FontWeight = FontWeights.Bold }
            };
            hdr.Children.Add(batPill);
            root.Children.Add(hdr);

            // Clean 2-Tab Segmented Switcher (keeps Quick Settings compact & organized!)
            bool isCtrlTab = (_qsTab != "Workspace");
            Grid qsTabs = new Grid();
            qsTabs.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            qsTabs.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(5) });
            qsTabs.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            Button bTabCtrl = UiFactory.CreatePillButton(fa ? "کنترل و صدا" : "Controls & Audio", isCtrlTab ? _t.Primary : "Transparent", isCtrlTab ? _t.OnPrimary : _t.OnSurfaceVar, 27, isGlass ? 9 : 13, 9.0);
            Button bTabWs = UiFactory.CreatePillButton(fa ? "میزکار و ورودی" : "Workspace & Input", !isCtrlTab ? _t.Primary : "Transparent", !isCtrlTab ? _t.OnPrimary : _t.OnSurfaceVar, 27, isGlass ? 9 : 13, 9.0);
            bTabCtrl.Click += delegate { if (_qsTab != "Controls") { _qsTab = "Controls"; _morphSheet.Child = BuildQuickSettingsSheet(); } };
            bTabWs.Click += delegate { if (_qsTab != "Workspace") { _qsTab = "Workspace"; _morphSheet.Child = BuildQuickSettingsSheet(); } };
            Grid.SetColumn(bTabCtrl, 0); Grid.SetColumn(bTabWs, 2);
            qsTabs.Children.Add(bTabCtrl); qsTabs.Children.Add(bTabWs);
            root.Children.Add(new Border
            {
                Background = ThemeTokens.BrushOf(_t.SurfaceLow),
                CornerRadius = new CornerRadius(isGlass ? 11 : 15),
                Padding = new Thickness(3),
                Margin = new Thickness(0, 0, 0, 9),
                Child = qsTabs
            });

            StackPanel sp = new StackPanel();
            if (isCtrlTab)
            {
                // 2x2 Hardware Toggles
                Grid hwGrid = new Grid { Margin = new Thickness(0, 0, 0, 8) };
                hwGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                hwGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
                hwGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                hwGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                hwGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(6) });
                hwGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

                Func<string, string, string, bool, Action, Button> makeTile = delegate(string iconKey, string label, string stateSub, bool active, Action onAct)
                {
                    StackPanel tRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                    tRow.Children.Add(new Border
                    {
                        Width = 26, Height = 26,
                        CornerRadius = new CornerRadius(isGlass ? 8 : 13),
                        Background = ThemeTokens.BrushOf(active ? ColorMath.SetAlpha(_t.OnPrimary, "28") : (isGlass ? "#22FFFFFF" : _t.SurfaceLow)),
                        Margin = new Thickness(0, 0, 7, 0),
                        Child = VectorIcons.Create(iconKey, 13, active ? _t.OnPrimary : _t.Primary)
                    });
                    StackPanel tTxt = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                    tTxt.Children.Add(new TextBlock { Text = label, Foreground = ThemeTokens.BrushOf(active ? _t.OnPrimary : _t.OnSurface), FontSize = 9.4, FontWeight = FontWeights.Bold });
                    tTxt.Children.Add(new TextBlock { Text = stateSub, Foreground = ThemeTokens.BrushOf(active ? _t.OnPrimary : _t.OnSurfaceVar), FontSize = 7.8, Opacity = 0.82 });
                    tRow.Children.Add(tTxt);

                    Button btn = UiFactory.CreatePillButton("", active ? _t.Primary : (isGlass ? "#22FFFFFF" : _t.SurfaceHigh), active ? _t.OnPrimary : _t.OnSurface, 42, isGlass ? 12 : 16, 9.2);
                    btn.Content = tRow;
                    btn.HorizontalContentAlignment = HorizontalAlignment.Left;
                    btn.Padding = new Thickness(8, 0, 8, 0);
                    btn.Click += delegate { onAct(); };
                    return btn;
                };

                Button bScr = makeTile(_phoneScreenOff ? "ScreenOff" : "ScreenOn", fa ? "صفحه گوشی" : "Phone Screen", _phoneScreenOff ? (fa ? "خاموش" : "Off") : (fa ? "روشن" : "On"), _phoneScreenOff,
                    delegate { TogglePhoneScreenPower(); _morphSheet.Child = BuildQuickSettingsSheet(); });
                Button bW = makeTile("Wifi", "Wi-Fi", _lastQs.WifiOn ? (fa ? "متصل" : "On") : (fa ? "خاموش" : "Off"), _lastQs.WifiOn,
                    delegate { _lastQs.WifiOn = !_lastQs.WifiOn; _qsSvc.SetWifi(_target, _lastQs.WifiOn); PushSnapshotToWidgets(); _morphSheet.Child = BuildQuickSettingsSheet(); });
                Button bB = makeTile("Bluetooth", "Bluetooth", _lastQs.BluetoothOn ? (fa ? "روشن" : "On") : (fa ? "خاموش" : "Off"), _lastQs.BluetoothOn,
                    delegate { _lastQs.BluetoothOn = !_lastQs.BluetoothOn; _qsSvc.SetBluetooth(_target, _lastQs.BluetoothOn); PushSnapshotToWidgets(); _morphSheet.Child = BuildQuickSettingsSheet(); });
                Button bD = makeTile("Dnd", fa ? "مزاحم نشوید" : "Do Not Disturb", _lastQs.DndOn ? (fa ? "فعال" : "Active") : (fa ? "خاموش" : "Off"), _lastQs.DndOn,
                    delegate { _lastQs.DndOn = !_lastQs.DndOn; _qsSvc.SetDnd(_target, _lastQs.DndOn); PushSnapshotToWidgets(); _morphSheet.Child = BuildQuickSettingsSheet(); });

                Grid.SetRow(bScr, 0); Grid.SetColumn(bScr, 0); hwGrid.Children.Add(bScr);
                Grid.SetRow(bW,   0); Grid.SetColumn(bW,   2); hwGrid.Children.Add(bW);
                Grid.SetRow(bB,   2); Grid.SetColumn(bB,   0); hwGrid.Children.Add(bB);
                Grid.SetRow(bD,   2); Grid.SetColumn(bD,   2); hwGrid.Children.Add(bD);
                sp.Children.Add(hwGrid);

                // Sliders Card (Volume + Brightness)
                StackPanel slCardSp = new StackPanel();
                Grid volRow = new Grid { Margin = new Thickness(0, 0, 0, 4) };
                volRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(24) });
                volRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                UIElement vIco = VectorIcons.Create("Volume", 13, _t.Primary);
                Grid.SetColumn(vIco, 0); volRow.Children.Add(vIco);
                Slider sVol = new Slider { Minimum = 0, Maximum = Math.Max(1, _lastQs.VolumeMax), Value = _lastQs.VolumeCur, Style = UiFactory.BuildSlimSliderStyle(_t), VerticalAlignment = VerticalAlignment.Center };
                sVol.PreviewMouseLeftButtonUp += delegate { _lastQs.VolumeCur = (int)Math.Round(sVol.Value); _qsSvc.SetVolume(_target, _lastQs.VolumeCur); };
                Grid.SetColumn(sVol, 1); volRow.Children.Add(sVol);
                slCardSp.Children.Add(volRow);

                Grid briRow = new Grid();
                briRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(24) });
                briRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                UIElement bIco = VectorIcons.Create("ScreenOn", 13, _t.WarnAmber);
                Grid.SetColumn(bIco, 0); briRow.Children.Add(bIco);
                Slider sBri = new Slider { Minimum = 10, Maximum = 255, Value = Math.Max(10, _lastQs.Brightness), Style = UiFactory.BuildSlimSliderStyle(_t), VerticalAlignment = VerticalAlignment.Center };
                sBri.PreviewMouseLeftButtonUp += delegate { _lastQs.Brightness = (int)Math.Round(sBri.Value); _qsSvc.SetBrightness(_target, _lastQs.Brightness); };
                Grid.SetColumn(sBri, 1); briRow.Children.Add(sBri);
                slCardSp.Children.Add(briRow);

                sp.Children.Add(new Border
                {
                    Background = ThemeTokens.BrushOf(isGlass ? "#1CFFFFFF" : _t.SurfaceCont),
                    BorderBrush = ThemeTokens.BrushOf(isGlass ? "#26FFFFFF" : _t.WinBorder2),
                    BorderThickness = new Thickness(0.85),
                    CornerRadius = new CornerRadius(isGlass ? 12 : 16),
                    Padding = new Thickness(10, 7, 10, 7),
                    Margin = new Thickness(0, 0, 0, 8),
                    Child = slCardSp
                });

                // Audio Output Route + 1-Click Reset
                sp.Children.Add(new TextBlock { Text = fa ? "مسیر پخش صدای DeX" : "DeX Audio Output Route", Foreground = ThemeTokens.BrushOf(_t.OnSurfaceVar), FontSize = 8.8, FontWeight = FontWeights.SemiBold, Margin = new Thickness(2, 0, 0, 3) });
                Grid audGrid = new Grid { Margin = new Thickness(0, 0, 0, 7) };
                for (int c = 0; c < 3; c++) { audGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }); audGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(5) }); }
                audGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                string[] routes = new string[] { "PC", "Phone", "Both" };
                string[] rLbls = fa ? new string[] { "کامپیوتر", "گوشی", "هر دو" } : new string[] { "PC Audio", "Phone", "Both" };
                for (int i = 0; i < 3; i++)
                {
                    string rKey = routes[i];
                    bool act = (_cfg.AudioRoute == rKey);
                    Button br = UiFactory.CreatePillButton(rLbls[i], act ? _t.PrimaryCont : _t.SurfaceHigh, act ? _t.OnPrimaryCont : _t.OnSurface, 26, isGlass ? 9 : 13, 8.8);
                    br.Click += delegate
                    {
                        _cfg.AudioRoute = rKey;
                        ConfigSyncManifest.MarkKeyUpdated(_cfg, "AudioRoute");
                        ConfigStore.SaveAtomic(_cfgPath, _cfg);
                        if (_companion != null) _companion.SendConfigPatch("AudioRoute", rKey);
                        _sc.Stop(true);
                        if (rKey != "Phone") StartWorkspaceAudioBridge();
                        _morphSheet.Child = BuildQuickSettingsSheet();
                    };
                    Grid.SetColumn(br, i * 2); audGrid.Children.Add(br);
                }
                Button bAudReset = UiFactory.CreateIconButton("Refresh", 11.0, _t.Primary, _t.SurfaceHigh, 26, fa ? "ریست فوری پل صوتی" : "Reset Audio Bridge");
                bAudReset.Click += delegate
                {
                    _sc.Stop(true);
                    if (_cfg.AudioRoute != "Phone") StartWorkspaceAudioBridge();
                    ShowToast(fa ? "پل صوتی مجدداً راه‌اندازی شد" : "Audio bridge restarted", 2.0);
                };
                Grid.SetColumn(bAudReset, 6); audGrid.Children.Add(bAudReset);
                sp.Children.Add(audGrid);

                // Call Answer Route Selector (Phone vs PC via Bluetooth HFP)
                sp.Children.Add(new TextBlock { Text = fa ? "شیوه پاسخ به تماس ورودی" : "Incoming Call Answer Route", Foreground = ThemeTokens.BrushOf(_t.OnSurfaceVar), FontSize = 8.8, FontWeight = FontWeights.SemiBold, Margin = new Thickness(2, 0, 0, 3) });
                Grid callGrid = new Grid { Margin = new Thickness(0, 0, 0, 8) };
                callGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                callGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(5) });
                callGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                callGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(5) });
                callGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                bool callPc = string.Equals(_cfg.CallAnswerMode, "PC", StringComparison.OrdinalIgnoreCase);
                Button bCallPh = UiFactory.CreatePillButton(fa ? "روی گوشی" : "On Phone", !callPc ? _t.PrimaryCont : _t.SurfaceHigh, !callPc ? _t.OnPrimaryCont : _t.OnSurface, 26, isGlass ? 9 : 13, 8.7);
                bCallPh.Click += delegate
                {
                    _cfg.CallAnswerMode = "Phone";
                    ConfigSyncManifest.MarkKeyUpdated(_cfg, "CallAnswerMode");
                    ConfigStore.SaveAtomic(_cfgPath, _cfg);
                    if (_companion != null) _companion.SendConfigPatch("CallAnswerMode", "Phone");
                    ShowToast(fa ? "پاسخ تماس: روی گوشی" : "Call Answer: On Phone", 2.0);
                    _morphSheet.Child = BuildQuickSettingsSheet();
                };
                Button bCallPc = UiFactory.CreatePillButton(fa ? "روی سیستم (HFP)" : "On PC (HFP)", callPc ? _t.PrimaryCont : _t.SurfaceHigh, callPc ? _t.OnPrimaryCont : _t.OnSurface, 26, isGlass ? 9 : 13, 8.7);
                bCallPc.Click += delegate
                {
                    _cfg.CallAnswerMode = "PC";
                    ConfigSyncManifest.MarkKeyUpdated(_cfg, "CallAnswerMode");
                    ConfigStore.SaveAtomic(_cfgPath, _cfg);
                    if (_companion != null) _companion.SendConfigPatch("CallAnswerMode", "PC");
                    ShowToast(fa ? "پاسخ تماس: روی سیستم (بلوتوث HFP)" : "Call Answer: On PC (Bluetooth HFP)", 2.4);
                    _morphSheet.Child = BuildQuickSettingsSheet();
                };
                Button bCallBt = UiFactory.CreatePillButton(fa ? "بلوتوث ↗" : "BT ↗", _t.SurfaceHigh, _t.Primary, 26, isGlass ? 9 : 13, 8.4);
                bCallBt.Padding = new Thickness(8, 0, 8, 0);
                bCallBt.ToolTip = fa ? "باز کردن تنظیمات بلوتوث ویندوز برای اتصال صدای دوطرفه تماس" : "Open Windows Bluetooth settings for HFP two-way call audio";
                bCallBt.Click += delegate { CallRoutingService.OpenWindowsBluetoothSettings(); };
                Grid.SetColumn(bCallPh, 0); Grid.SetColumn(bCallPc, 2); Grid.SetColumn(bCallBt, 4);
                callGrid.Children.Add(bCallPh); callGrid.Children.Add(bCallPc); callGrid.Children.Add(bCallBt);
                sp.Children.Add(callGrid);

                // Quick Actions 2x2 Grid (SuperHub, Find My Phone, Widgets, Wallpaper)
                Grid actGrid = new Grid();
                actGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                actGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
                actGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                actGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                actGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(6) });
                actGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

                Button bHub = UiFactory.CreatePillButton((fa ? "سینی SuperHub (" : "SuperHub (") + SuperHubService.Count + ")", _t.PrimaryCont, _t.OnPrimaryCont, 28, isGlass ? 9 : 13, 8.9);
                bHub.Click += delegate { ToggleSheet("SuperHub"); };
                Button bRing = UiFactory.CreatePillButton(fa ? "پیدا کردن گوشی (زنگ)" : "Find My Phone (Ring)", _t.SurfaceHigh, _t.Primary, 28, isGlass ? 9 : 13, 8.9);
                bRing.Click += delegate
                {
                    bool sent = _companion.IsConnected && _companion.SendFindMyPhone(true);
                    if (!sent) _adb.RunShellAsync(_target, "cmd notification post -S bigtext -t 'Find My Phone' 'sf_ring' 'SyncFrame is ringing your phone' 2>/dev/null || true");
                    ShowToast(fa ? "در حال به صدا درآوردن زنگ گوشی (۱۰ ثانیه)..." : "Ringing phone at full volume (10s)...", 3.0);
                };
                Button bWids = UiFactory.CreatePillButton(fa ? "ویجت‌ها و Link" : "Widgets & Link", _t.SurfaceHigh, _t.OnSurface, 28, isGlass ? 9 : 13, 8.9);
                bWids.Click += delegate { ToggleSheet("Widgets"); };
                Button bWp = UiFactory.CreatePillButton(fa ? "پس‌زمینه و نور" : "Wallpaper Studio", _t.SurfaceHigh, _t.OnSurface, 28, isGlass ? 9 : 13, 8.9);
                bWp.Click += delegate { ToggleSheet("Wallpaper"); };

                Grid.SetRow(bHub, 0);  Grid.SetColumn(bHub, 0);  actGrid.Children.Add(bHub);
                Grid.SetRow(bRing, 0); Grid.SetColumn(bRing, 2); actGrid.Children.Add(bRing);
                Grid.SetRow(bWids, 2); Grid.SetColumn(bWids, 0); actGrid.Children.Add(bWids);
                Grid.SetRow(bWp, 2);   Grid.SetColumn(bWp, 2);   actGrid.Children.Add(bWp);
                sp.Children.Add(actGrid);
            }
            else
            {
                // Tab 2: Workspace, Display Density, Keyboard & Toggles
                sp.Children.Add(new TextBlock { Text = fa ? "پوسته ظاهری میزکار" : "Workspace Skin", Foreground = ThemeTokens.BrushOf(_t.OnSurfaceVar), FontSize = 8.8, FontWeight = FontWeights.SemiBold, Margin = new Thickness(2, 0, 0, 4) });
                Grid skinSeg = new Grid { Margin = new Thickness(0, 0, 0, 8) };
                skinSeg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                skinSeg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
                skinSeg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                Button bSkGlass = UiFactory.CreatePillButton(fa ? "فراستی گلس" : "Frosty Glass", isGlass ? _t.PrimaryCont : _t.SurfaceHigh, isGlass ? _t.OnPrimaryCont : _t.OnSurface, 27, isGlass ? 9 : 13, 9.0);
                bSkGlass.Click += delegate { if (_cfg.Theme != "Glass") { _cfg.Theme = "Glass"; ConfigSyncManifest.MarkKeyUpdated(_cfg, "ThemeSkin"); ConfigStore.SaveAtomic(_cfgPath, _cfg); if (_companion != null) _companion.SendConfigPatch("ThemeSkin", "Glass"); ApplySkinToWorkspace(); _morphSheet.Child = BuildQuickSettingsSheet(); } };
                Button bSkMat = UiFactory.CreatePillButton(fa ? "متریال ۳" : "Material 3", !isGlass ? _t.Primary : _t.SurfaceHigh, !isGlass ? _t.OnPrimary : _t.OnSurface, 27, isGlass ? 9 : 13, 9.0);
                bSkMat.Click += delegate { if (_cfg.Theme != "Material") { _cfg.Theme = "Material"; ConfigSyncManifest.MarkKeyUpdated(_cfg, "ThemeSkin"); ConfigStore.SaveAtomic(_cfgPath, _cfg); if (_companion != null) _companion.SendConfigPatch("ThemeSkin", "Material"); ApplySkinToWorkspace(); _morphSheet.Child = BuildQuickSettingsSheet(); } };
                Grid.SetColumn(bSkGlass, 0); Grid.SetColumn(bSkMat, 2);
                skinSeg.Children.Add(bSkGlass); skinSeg.Children.Add(bSkMat);
                sp.Children.Add(skinSeg);

                sp.Children.Add(new TextBlock { Text = fa ? "مکان کپسول‌های تسک‌بار DeX" : "Floating Capsules Position", Foreground = ThemeTokens.BrushOf(_t.OnSurfaceVar), FontSize = 8.8, FontWeight = FontWeights.SemiBold, Margin = new Thickness(2, 0, 0, 4) });
                Grid posGrid = new Grid { Margin = new Thickness(0, 0, 0, 8) };
                posGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                posGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
                posGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                bool isTop = string.Equals(_cfg.DexWorkspaceDockPos, "Top", StringComparison.OrdinalIgnoreCase);
                Button bBot = UiFactory.CreatePillButton(fa ? "پایین صفحه" : "Bottom Dock", !isTop ? _t.PrimaryCont : _t.SurfaceHigh, !isTop ? _t.OnPrimaryCont : _t.OnSurface, 27, isGlass ? 9 : 13, 9.0);
                bBot.Click += delegate { _cfg.DexWorkspaceDockPos = "Bottom"; ConfigStore.SaveAtomic(_cfgPath, _cfg); CloseActiveSheet(); ApplyDockPosition(true); };
                Button bTop = UiFactory.CreatePillButton(fa ? "بالای صفحه" : "Top Dock", isTop ? _t.PrimaryCont : _t.SurfaceHigh, isTop ? _t.OnPrimaryCont : _t.OnSurface, 27, isGlass ? 9 : 13, 9.0);
                bTop.Click += delegate { _cfg.DexWorkspaceDockPos = "Top"; ConfigStore.SaveAtomic(_cfgPath, _cfg); CloseActiveSheet(); ApplyDockPosition(true); };
                Grid.SetColumn(bBot, 0); Grid.SetColumn(bTop, 2);
                posGrid.Children.Add(bBot); posGrid.Children.Add(bTop);
                sp.Children.Add(posGrid);

                sp.Children.Add(new TextBlock { Text = fa ? "تراکم نمایش اپ‌ها (Desktop App DPI)" : "App Window Density (Desktop DPI)", Foreground = ThemeTokens.BrushOf(_t.OnSurfaceVar), FontSize = 8.8, FontWeight = FontWeights.SemiBold, Margin = new Thickness(2, 0, 0, 4) });
                Grid dpiGrid = new Grid { Margin = new Thickness(0, 0, 0, 8) };
                int[] dpis = new int[] { 120, 140, 160, 200, 240 };
                for (int c = 0; c < 5; c++) { dpiGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }); if (c < 4) dpiGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(4) }); }
                for (int i = 0; i < 5; i++)
                {
                    int val = dpis[i];
                    bool act = (_cfg.DexAppDpi == val);
                    Button bd = UiFactory.CreatePillButton(val.ToString(), act ? _t.Primary : _t.SurfaceHigh, act ? _t.OnPrimary : _t.OnSurface, 26, isGlass ? 9 : 13, 8.7);
                    bd.Padding = new Thickness(4, 0, 4, 0);
                    bd.Click += delegate { _cfg.DexAppDpi = val; ConfigSyncManifest.MarkKeyUpdated(_cfg, "DexAppDpi"); ConfigStore.SaveAtomic(_cfgPath, _cfg); if (_companion != null) _companion.SendConfigPatch("DexAppDpi", val); ShowToast("App Density: " + val + " DPI", 1.8); _morphSheet.Child = BuildQuickSettingsSheet(); };
                    Grid.SetColumn(bd, i * 2); dpiGrid.Children.Add(bd);
                }
                sp.Children.Add(dpiGrid);

                sp.Children.Add(new TextBlock { Text = fa ? "حالت کیبورد و تغییر زبان" : "Keyboard Mode & Language Switch", Foreground = ThemeTokens.BrushOf(_t.OnSurfaceVar), FontSize = 8.8, FontWeight = FontWeights.SemiBold, Margin = new Thickness(2, 0, 0, 4) });
                Grid kbGrid = new Grid { Margin = new Thickness(0, 0, 0, 8) };
                kbGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                kbGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(5) });
                kbGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                kbGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(5) });
                kbGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                bool isUhid = !string.Equals(_cfg.KeyboardMode, "SDK", StringComparison.OrdinalIgnoreCase);
                Button bKbUhid = UiFactory.CreatePillButton(fa ? "UHID (خودکار)" : "UHID (Auto)", isUhid ? _t.PrimaryCont : _t.SurfaceHigh, isUhid ? _t.OnPrimaryCont : _t.OnSurface, 26, isGlass ? 9 : 13, 8.6);
                bKbUhid.Click += delegate { _cfg.KeyboardMode = "UHID"; ConfigSyncManifest.MarkKeyUpdated(_cfg, "KeyboardMode"); ConfigStore.SaveAtomic(_cfgPath, _cfg); if (_companion != null) _companion.SendConfigPatch("KeyboardMode", "UHID"); ShowToast(fa ? "حالت کیبورد: UHID" : "Keyboard: UHID", 2.0); _morphSheet.Child = BuildQuickSettingsSheet(); };
                Button bKbSdk = UiFactory.CreatePillButton(fa ? "SDK (مستقیم)" : "SDK (Direct)", !isUhid ? _t.PrimaryCont : _t.SurfaceHigh, !isUhid ? _t.OnPrimaryCont : _t.OnSurface, 26, isGlass ? 9 : 13, 8.6);
                bKbSdk.Click += delegate { _cfg.KeyboardMode = "SDK"; ConfigSyncManifest.MarkKeyUpdated(_cfg, "KeyboardMode"); ConfigStore.SaveAtomic(_cfgPath, _cfg); if (_companion != null) _companion.SendConfigPatch("KeyboardMode", "SDK"); ShowToast(fa ? "حالت کیبورد: SDK" : "Keyboard: SDK", 2.0); _morphSheet.Child = BuildQuickSettingsSheet(); };
                Button bKbFlip = UiFactory.CreatePillButton(fa ? "⇄ هم‌تراز" : "⇄ Align", _t.SurfaceHigh, _t.Primary, 26, isGlass ? 9 : 13, 8.4);
                bKbFlip.Padding = new Thickness(7, 0, 7, 0); bKbFlip.Margin = new Thickness(0, 0, 4, 0);
                bKbFlip.Click += delegate
                {
                    _adb.RunShellAsync(_target, "input keyevent 204 2>/dev/null || true");
                    uint pTmp; int curWin = Win32Native.GetForegroundKeyboardLangId(out pTmp);
                    _androidKnownPersian = ((curWin & 0x3FF) == 0x29);
                    ShowToast(fa ? "⇄ زبان کیبورد گوشی با ویندوز هم‌تراز شد" : "⇄ Aligned phone keyboard with Windows", 2.2);
                };
                Button bKbPhone = UiFactory.CreatePillButton(fa ? "زبان ↗" : "Layouts ↗", _t.SurfaceHigh, _t.OnSurfaceVar, 26, isGlass ? 9 : 13, 8.3);
                bKbPhone.Padding = new Thickness(7, 0, 7, 0);
                bKbPhone.Click += delegate
                {
                    _adb.RunShellAsync(_target, "am start -a android.settings.HARD_KEYBOARD_SETTINGS 2>/dev/null || am start -a android.settings.INPUT_METHOD_SETTINGS 2>/dev/null || true");
                    ShowToast(fa ? "در صفحه بازشده روی گوشی، چیدمان SyncFrame Persian (گ و پ) را انتخاب کن" : "Select SyncFrame Persian (Windows ISIRI-9147) in Physical Keyboard layouts", 3.6);
                };
                StackPanel kbRightSp = new StackPanel { Orientation = Orientation.Horizontal };
                kbRightSp.Children.Add(bKbFlip); kbRightSp.Children.Add(bKbPhone);
                Grid.SetColumn(bKbUhid, 0); Grid.SetColumn(bKbSdk, 2); Grid.SetColumn(kbRightSp, 4);
                kbGrid.Children.Add(bKbUhid); kbGrid.Children.Add(bKbSdk); kbGrid.Children.Add(kbRightSp);
                sp.Children.Add(kbGrid);

                CheckBox chkLockLayout = UiFactory.CreateToggleSwitch(_t, fa ? "قفل چیدمان دسکتاپ (جلوگیری از جابه‌جایی)" : "Lock Desktop Layout (Prevent Accidental Drag)", _cfg.DexLayoutLocked, true);
                chkLockLayout.Margin = new Thickness(0, 0, 0, 4);
                chkLockLayout.Click += delegate
                {
                    _cfg.DexLayoutLocked = (chkLockLayout.IsChecked == true);
                    ConfigStore.SaveAtomic(_cfgPath, _cfg);
                    ShowToast(_cfg.DexLayoutLocked ? (fa ? "چیدمان دسکتاپ قفل شد" : "Desktop layout locked") : (fa ? "چیدمان دسکتاپ باز شد" : "Desktop layout unlocked"), 2.0);
                };
                sp.Children.Add(chkLockLayout);

                CheckBox chkGamepad = UiFactory.CreateToggleSwitch(_t, fa ? "حالت گیمینگ: دسته بازی UHID (--gamepad=uhid)" : "Gaming Mode: PC Gamepad UHID (--gamepad=uhid)", _cfg.GamingGamepadUhid, true);
                chkGamepad.Margin = new Thickness(0, 0, 0, 4);
                chkGamepad.Click += delegate
                {
                    _cfg.GamingGamepadUhid = (chkGamepad.IsChecked == true);
                    ConfigStore.SaveAtomic(_cfgPath, _cfg);
                    ShowToast(_cfg.GamingGamepadUhid ? (fa ? "پشتیبانی دسته بازی UHID فعال شد" : "PC Gamepad UHID enabled") : (fa ? "دسته بازی UHID غیرفعال شد" : "PC Gamepad UHID disabled"), 2.2);
                };
                sp.Children.Add(chkGamepad);

                CheckBox chkMagicDex = UiFactory.CreateToggleSwitch(_t, fa ? "موس جادویی و پرزنتر در حالت DeX" : "Magic Mouse & Presenter in DeX", _cfg.MagicInputInDex, true);
                chkMagicDex.Margin = new Thickness(0, 0, 0, 4);
                chkMagicDex.Click += delegate
                {
                    _cfg.MagicInputInDex = (chkMagicDex.IsChecked == true);
                    ConfigSyncManifest.MarkKeyUpdated(_cfg, "MagicInputInDex");
                    ConfigStore.SaveAtomic(_cfgPath, _cfg);
                    if (_companion != null) _companion.SendConfigPatch("MagicInputInDex", _cfg.MagicInputInDex);
                    ShowToast(_cfg.MagicInputInDex ? (fa ? "موس جادویی در DeX فعال شد" : "Magic Input enabled in DeX") : (fa ? "موس جادویی در DeX غیرفعال شد" : "Magic Input disabled in DeX"), 2.0);
                };
                sp.Children.Add(chkMagicDex);

                CheckBox chkAutoHide = UiFactory.CreateToggleSwitch(_t, fa ? "مخفی شدن خودکار کپسول‌ها" : "Auto-Hide Floating Capsules", _cfg.DexTaskbarAutoHide, true);
                chkAutoHide.Click += delegate
                {
                    _cfg.DexTaskbarAutoHide = (chkAutoHide.IsChecked == true);
                    ConfigStore.SaveAtomic(_cfgPath, _cfg);
                    if (!_cfg.DexTaskbarAutoHide) _dockOverlay.Visibility = Visibility.Visible;
                };
                sp.Children.Add(chkAutoHide);
            }

            root.Children.Add(new ScrollViewer { MaxHeight = 415, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = sp });
            return root;
        }

        private UIElement BuildNotificationsAndCalendarSheet()
        {
            bool fa = (_cfg.Lang == "FA");
            bool isGlass = _t.IsGlass;
            StackPanel sp = new StackPanel { Width = 364, FlowDirection = AppStrings.Dir(_cfg.Lang) };

            StackPanel dateRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(2, 0, 0, 8) };
            dateRow.Children.Add(new Border
            {
                Width = 24, Height = 24, CornerRadius = new CornerRadius(isGlass ? 8 : 12),
                Background = ThemeTokens.BrushOf(_t.PrimaryCont), Margin = new Thickness(0, 0, 8, 0),
                Child = VectorIcons.Create("Calendar", 12.5, _t.OnPrimaryCont)
            });
            dateRow.Children.Add(new TextBlock { Text = DexWidgetHost.FormatLocalizedDate(DateTime.Now, fa), Foreground = ThemeTokens.BrushOf(_t.Primary), FontSize = 11.4, FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center });
            sp.Children.Add(dateRow);

            StackPanel bellRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(2, 0, 0, 8) };
            bellRow.Children.Add(VectorIcons.Create("Bell", 13.5, _t.OnSurface));
            bellRow.Children.Add(new TextBlock { Text = fa ? "اعلان‌های گوشی (کلیک = باز کردن در پنجره DeX)" : "Phone Notifications (Click to Open in DeX)", Foreground = ThemeTokens.BrushOf(_t.OnSurface), FontSize = 11.2, FontWeight = FontWeights.Bold, Margin = new Thickness(7, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
            sp.Children.Add(bellRow);

            if (_lastNotifs == null || _lastNotifs.Count == 0)
            {
                sp.Children.Add(new Border
                {
                    Background = ThemeTokens.BrushOf(isGlass ? "#18FFFFFF" : _t.SurfaceCont),
                    CornerRadius = new CornerRadius(isGlass ? 13 : 17),
                    Padding = new Thickness(12, 14, 12, 14),
                    Child = new TextBlock { Text = fa ? "اعلان فعالی وجود ندارد." : "No active notifications right now.", Foreground = ThemeTokens.BrushOf(_t.OnSurfaceVar), FontSize = 10.0, HorizontalAlignment = HorizontalAlignment.Center }
                });
            }
            else
            {
                StackPanel list = new StackPanel();
                for (int i = 0; i < _lastNotifs.Count && i < 12; i++)
                {
                    PhoneNotificationItem n = _lastNotifs[i];
                    StackPanel rowSp = new StackPanel();
                    DockPanel top = new DockPanel();

                    Button bDis = UiFactory.CreateIconButton("Close", 8.5, _t.OnSurfaceVar, "#22FFFFFF", 20, fa ? "بستن در ویندوز و گوشی" : "Dismiss on PC & Phone");
                    bDis.Margin = new Thickness(4, 0, 0, 0);
                    bDis.Click += delegate(object s, RoutedEventArgs e)
                    {
                        e.Handled = true;
                        if (!string.IsNullOrEmpty(n.NotificationKey) && _companion.IsConnected)
                            _companion.SendDismissNotification(n.NotificationKey);
                        _lastNotifs.Remove(n);
                        UpdateNotificationBadgesAndDynamicBar(_lastNotifs);
                        if (_openSheetTag == "Notifications") _morphSheet.Child = BuildNotificationsAndCalendarSheet();
                    };
                    DockPanel.SetDock(bDis, Dock.Right);
                    top.Children.Add(bDis);

                    if (!string.IsNullOrEmpty(n.OtpCode))
                    {
                        string otp = n.OtpCode;
                        Button bOtp = UiFactory.CreatePillButton((fa ? "کپی " : "Copy ") + otp, _t.OkGreen, "#FF0B0E16", 22, 8, 8.6);
                        bOtp.Padding = new Thickness(8, 0, 8, 0);
                        bOtp.Click += delegate(object s, RoutedEventArgs e) { e.Handled = true; try { Clipboard.SetText(otp); ShowToast("OTP: " + otp, 2.2); } catch { } };
                        DockPanel.SetDock(bOtp, Dock.Right);
                        top.Children.Add(bOtp);
                    }
                    string notifUrl = OtpDetector.ExtractFirstUrl((n.Title ?? "") + " " + (n.Text ?? ""));
                    if (!string.IsNullOrEmpty(notifUrl))
                    {
                        string capUrl = notifUrl;
                        Button bCopyLnk = UiFactory.CreatePillButton(fa ? "کپی لینک" : "Copy Link", _t.PrimaryCont, _t.OnPrimaryCont, 22, 8, 8.2);
                        bCopyLnk.Padding = new Thickness(7, 0, 7, 0); bCopyLnk.Margin = new Thickness(3, 0, 0, 0);
                        bCopyLnk.Click += delegate(object s, RoutedEventArgs e) { e.Handled = true; try { Clipboard.SetText(capUrl); ShowToast(fa ? "✓ لینک کپی شد" : "✓ Link copied", 2.0); } catch { } };
                        DockPanel.SetDock(bCopyLnk, Dock.Right);
                        top.Children.Add(bCopyLnk);
                    }
                    string livePrefix = n.IsLiveActivity ? "● LIVE • " : "";
                    top.Children.Add(new TextBlock { Text = livePrefix + n.AppName + (string.IsNullOrEmpty(n.Title) ? "" : (" • " + n.Title)), Foreground = ThemeTokens.BrushOf(n.IsLiveActivity ? _t.Primary : _t.OnSurface), FontSize = 10.4, FontWeight = FontWeights.Bold, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center });
                    rowSp.Children.Add(top);
                    if (!string.IsNullOrEmpty(n.Text))
                        rowSp.Children.Add(new TextBlock { Text = n.Text, Foreground = ThemeTokens.BrushOf(_t.OnSurfaceVar), FontSize = 9.4, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) });

                    if (n.CanReply && !string.IsNullOrEmpty(n.NotificationKey) && _companion.IsConnected)
                    {
                        Grid repRow = new Grid { Margin = new Thickness(0, 6, 0, 0) };
                        repRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                        repRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(5) });
                        repRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                        TextBox tbRep = UiFactory.CreateTextBox(_t, 26, 9.6);
                        tbRep.Padding = new Thickness(8, 2, 8, 2);
                        tbRep.ToolTip = fa ? "پاسخ سریع را بنویس و Enter بزن" : "Type quick reply and press Enter";
                        Button bSend = UiFactory.CreatePillButton(fa ? "ارسال" : "Reply", _t.Primary, _t.OnPrimary, 26, 8, 8.8);
                        bSend.Padding = new Thickness(10, 0, 10, 0);
                        Action doReply = delegate
                        {
                            string msg = (tbRep.Text ?? "").Trim();
                            if (string.IsNullOrEmpty(msg)) return;
                            _companion.SendReplyNotification(n.NotificationKey, msg);
                            tbRep.Text = "";
                            ShowToast((fa ? "پاسخ ارسال شد به " : "Reply sent to ") + n.AppName, 2.2);
                        };
                        bSend.Click += delegate(object s, RoutedEventArgs e) { e.Handled = true; doReply(); };
                        tbRep.KeyDown += delegate(object s, KeyEventArgs e) { if (e.Key == Key.Enter) { e.Handled = true; doReply(); } };
                        tbRep.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; };
                        Grid.SetColumn(tbRep, 0); Grid.SetColumn(bSend, 2);
                        repRow.Children.Add(tbRep); repRow.Children.Add(bSend);
                        rowSp.Children.Add(repRow);
                    }

                    Border card = new Border
                    {
                        Background = ThemeTokens.BrushOf(isGlass ? "#22FFFFFF" : _t.SurfaceCont),
                        BorderBrush = ThemeTokens.BrushOf(isGlass ? "#26FFFFFF" : _t.WinBorder2),
                        BorderThickness = new Thickness(0.85),
                        CornerRadius = new CornerRadius(isGlass ? 13 : 17),
                        Padding = new Thickness(10, 8, 10, 8),
                        Margin = new Thickness(0, 2, 0, 4),
                        Cursor = Cursors.Hand,
                        Child = rowSp
                    };
                    LuminaMotion.AttachInteractiveSpring(card, 1.018, 0.975);
                    card.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
                    {
                        if (GlassWindowHelper.IsInteractiveSource(e.OriginalSource as DependencyObject)) return;
                        CloseActiveSheet();
                        OnWindowsNotificationClicked(n.PackageName, n.AppName);
                    };
                    list.Children.Add(card);
                }
                LuminaMotion.AnimateStaggeredChildren(list, 18, 12);
                sp.Children.Add(new ScrollViewer { MaxHeight = 330, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = list });
            }
            return sp;
        }

        private UIElement BuildSuperHubSheet()
        {
            bool fa = (_cfg.Lang == "FA");
            bool isGlass = _t.IsGlass;
            StackPanel sp = new StackPanel { Width = 384, FlowDirection = AppStrings.Dir(_cfg.Lang) };

            DockPanel hdr = new DockPanel { Margin = new Thickness(2, 0, 2, 8) };
            Button bClr = UiFactory.CreatePillButton(fa ? "پاک‌سازی همه" : "Clear All", _t.SurfaceHigh, _t.OnSurfaceVar, 24, 9, 8.4);
            bClr.Padding = new Thickness(9, 0, 9, 0);
            bClr.Click += delegate { SuperHubService.ClearAll(); };
            DockPanel.SetDock(bClr, Dock.Right);
            hdr.Children.Add(bClr);
            hdr.Children.Add(new TextBlock { Text = fa ? "سینی اشتراک Lumina SuperHub" : "Lumina SuperHub Shelf", Foreground = ThemeTokens.BrushOf(_t.OnSurface), FontSize = 12.6, FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center });
            sp.Children.Add(hdr);

            Grid addRow = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            addRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            addRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
            addRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            Button bAddClip = UiFactory.CreatePillButton(fa ? "+ افزودن از کلیپ‌بورد ویندوز" : "+ Capture PC Clipboard", _t.PrimaryCont, _t.OnPrimaryCont, 29, 10, 9.0);
            bAddClip.Click += delegate
            {
                try
                {
                    if (Clipboard.ContainsText())
                    {
                        SuperHubService.AddTextOrLink(Clipboard.GetText(), "PC");
                        ShowToast(fa ? "به SuperHub اضافه شد" : "Added clipboard to SuperHub", 1.8);
                    }
                    else if (Clipboard.ContainsFileDropList())
                    {
                        foreach (string fp in Clipboard.GetFileDropList()) SuperHubService.AddFile(fp, "PC");
                        ShowToast(fa ? "فایل‌ها به SuperHub اضافه شدند" : "Added files to SuperHub", 2.0);
                    }
                }
                catch { }
            };
            Button bCopyAll = UiFactory.CreatePillButton(fa ? "کپی همه متن‌ها" : "Copy All", _t.Primary, _t.OnPrimary, 29, 10, 9.0);
            bCopyAll.Padding = new Thickness(11, 0, 11, 0);
            bCopyAll.Click += delegate
            {
                List<SuperHubItem> all = SuperHubService.GetSnapshot();
                StringBuilder sb = new StringBuilder();
                for (int i = 0; i < all.Count; i++)
                {
                    if (all[i].Kind != "File") sb.AppendLine(all[i].Content);
                }
                if (sb.Length > 0)
                {
                    try { Clipboard.SetText(sb.ToString().Trim()); ShowToast(fa ? "همه متن‌های SuperHub کپی شدند" : "Copied all SuperHub text", 2.0); } catch { }
                }
            };
            Grid.SetColumn(bAddClip, 0); Grid.SetColumn(bCopyAll, 2);
            addRow.Children.Add(bAddClip); addRow.Children.Add(bCopyAll);
            sp.Children.Add(addRow);

            try
            {
                if (Clipboard.ContainsText())
                {
                    string clipTxt = (Clipboard.GetText() ?? "").Trim();
                    if (!string.IsNullOrEmpty(clipTxt))
                    {
                        WrapPanel chips = new WrapPanel { Margin = new Thickness(0, 0, 0, 7) };
                        string otp = OtpDetector.FindOtp("", clipTxt);
                        if (!string.IsNullOrEmpty(otp))
                        {
                            Button bOtp = UiFactory.CreatePillButton((fa ? "کپی کد OTP: " : "Copy OTP: ") + otp, _t.Primary, _t.OnPrimary, 24, 10, 8.6);
                            bOtp.Margin = new Thickness(0, 0, 5, 4);
                            bOtp.Click += delegate { try { Clipboard.SetText(otp); ShowToast("OTP " + otp + " copied", 1.8); } catch { } };
                            chips.Children.Add(bOtp);
                        }
                        string foundUrl = OtpDetector.ExtractFirstUrl(clipTxt);
                        if (!string.IsNullOrEmpty(foundUrl))
                        {
                            string uCap = foundUrl;
                            Button bCopyU = UiFactory.CreatePillButton(fa ? "کپی لینک" : "Copy Link", _t.SurfaceHigh, _t.OnSurface, 24, 10, 8.6);
                            bCopyU.Margin = new Thickness(0, 0, 5, 4);
                            bCopyU.Click += delegate { try { Clipboard.SetText(uCap); ShowToast(fa ? "✓ لینک کپی شد" : "✓ Link copied", 1.8); } catch { } };
                            chips.Children.Add(bCopyU);

                            Button bUrl = UiFactory.CreatePillButton(fa ? "باز کردن لینک ↗" : "Open Link ↗", _t.PrimaryCont, _t.OnPrimaryCont, 24, 10, 8.6);
                            bUrl.Margin = new Thickness(0, 0, 5, 4);
                            bUrl.Click += delegate { try { Process.Start(new ProcessStartInfo(uCap) { UseShellExecute = true }); } catch { } };
                            chips.Children.Add(bUrl);
                        }
                        if (chips.Children.Count > 0) sp.Children.Add(chips);
                    }
                }
            }
            catch { }

            Border dropBox = new Border
            {
                AllowDrop = true,
                Background = ThemeTokens.BrushOf(_t.SurfaceLow),
                BorderBrush = ThemeTokens.BrushOf(_t.Primary),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(10, 7, 10, 7),
                Margin = new Thickness(0, 0, 0, 8),
                Child = new TextBlock
                {
                    Text = fa ? "فایل‌ها را اینجا بینداز یا از منوی Share گوشی بفرست" : "Drop PC files here — or use Share -> SyncFrame PC on phone",
                    Foreground = ThemeTokens.BrushOf(_t.OnSurfaceVar),
                    FontSize = 8.9, TextAlignment = TextAlignment.Center
                }
            };
            dropBox.Drop += delegate(object s, DragEventArgs e)
            {
                if (e.Data != null && e.Data.GetDataPresent(DataFormats.FileDrop))
                {
                    string[] files = e.Data.GetData(DataFormats.FileDrop) as string[];
                    if (files != null)
                    {
                        for (int i = 0; i < files.Length; i++) SuperHubService.AddFile(files[i], "PC");
                    }
                }
            };
            sp.Children.Add(dropBox);

            List<SuperHubItem> items = SuperHubService.GetSnapshot();
            if (items.Count == 0)
            {
                sp.Children.Add(new TextBlock
                {
                    Text = fa ? "سینی فعلاً خالی است." : "SuperHub shelf is empty.",
                    Foreground = ThemeTokens.BrushOf(_t.OnSurfaceVar),
                    FontSize = 9.4, HorizontalAlignment = HorizontalAlignment.Center,
                    Margin = new Thickness(6, 14, 6, 14)
                });
            }
            else
            {
                StackPanel list = new StackPanel();
                for (int i = 0; i < items.Count; i++)
                {
                    SuperHubItem it = items[i];
                    DockPanel row = new DockPanel();
                    Button bRm = UiFactory.CreateIconButton("Close", 8.5, _t.OnSurfaceVar, "#22FFFFFF", 20);
                    bRm.Click += delegate(object s, RoutedEventArgs e) { e.Handled = true; SuperHubService.RemoveById(it.Id); };
                    DockPanel.SetDock(bRm, Dock.Right);
                    row.Children.Add(bRm);

                    StackPanel meta = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) };
                    meta.Children.Add(new TextBlock { Text = it.Title, Foreground = ThemeTokens.BrushOf(_t.OnSurface), FontSize = 9.8, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
                    meta.Children.Add(new TextBlock { Text = it.Kind + "  •  " + it.Source, Foreground = ThemeTokens.BrushOf(_t.Primary), FontSize = 8.0 });
                    row.Children.Add(meta);

                    Border card = new Border
                    {
                        Background = ThemeTokens.BrushOf(isGlass ? "#22FFFFFF" : _t.SurfaceCont),
                        BorderBrush = ThemeTokens.BrushOf(_t.WinBorder2),
                        BorderThickness = new Thickness(0.8),
                        CornerRadius = new CornerRadius(11),
                        Padding = new Thickness(9, 6, 9, 6),
                        Margin = new Thickness(0, 2, 0, 3),
                        Cursor = Cursors.Hand,
                        Child = row
                    };
                    card.MouseLeftButtonUp += delegate
                    {
                        if (it.Kind == "Link") { try { Process.Start(new ProcessStartInfo(it.Content) { UseShellExecute = true }); } catch { } }
                        else if (it.Kind == "File" && File.Exists(it.Content)) { try { Process.Start(new ProcessStartInfo("explorer.exe", "/select,\"" + it.Content + "\"") { UseShellExecute = true }); } catch { } }
                        else { try { Clipboard.SetText(it.Content); ShowToast(fa ? "کپی شد" : "Copied!", 1.6); } catch { } }
                    };
                    list.Children.Add(card);
                }
                sp.Children.Add(new ScrollViewer { MaxHeight = 260, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = list });
            }
            return sp;
        }

        private void UpdateNotificationBadgesAndDynamicBar(List<PhoneNotificationItem> notifs)
        {
            int cnt = (notifs != null) ? notifs.Count : 0;
            _tbNotifBadge.Visibility = cnt > 0 ? Visibility.Visible : Visibility.Collapsed;
            _tbNotifBadgeTxt.Text = cnt > 9 ? "9+" : cnt.ToString();
            if (notifs != null)
            {
                for (int i = 0; i < notifs.Count; i++)
                {
                    if (notifs[i].IsLiveActivity)
                    {
                        _dynamicCenter.ShowLiveActivity(notifs[i]);
                        break;
                    }
                }
            }
        }

        private void OpenRunningAppContextMenu(string pkg, string lbl, Point pt)
        {
            if (string.IsNullOrWhiteSpace(pkg)) return;
            bool fa = (_cfg.Lang == "FA");
            bool isTopNow = string.Equals(_cfg.DexWorkspaceDockPos, "Top", StringComparison.OrdinalIgnoreCase);
            double topRes = isTopNow ? 74.0 : 12.0;
            double botRes = isTopNow ? 16.0 : 76.0;

            StackPanel sp = new StackPanel { Width = 246, FlowDirection = AppStrings.Dir(_cfg.Lang) };
            sp.Children.Add(UiFactory.CreateMenuHeader(_t, "Desktop", lbl, pkg));
            AddLuminaCtxItem(sp, "Desktop", fa ? "چسباندن به نیمه چپ (۵۰٪)" : "Snap Left Half (50%)", delegate
            {
                _handoff.SnapAppWindow(pkg, "Left", topRes, botRes);
                ShowToast(fa ? "چیدمان نیمه چپ" : "Snapped Left 50%", 1.6);
            }, "Alt+←");
            AddLuminaCtxItem(sp, "Desktop", fa ? "چسباندن به نیمه راست (۵۰٪)" : "Snap Right Half (50%)", delegate
            {
                _handoff.SnapAppWindow(pkg, "Right", topRes, botRes);
                ShowToast(fa ? "چیدمان نیمه راست" : "Snapped Right 50%", 1.6);
            }, "Alt+→");
            AddLuminaCtxItem(sp, "Expand", fa ? "بزرگ‌نمایی تمام‌عرض دسکتاپ" : "Snap Maximize", delegate
            {
                _handoff.SnapAppWindow(pkg, "Maximize", topRes, botRes);
            });
            AddLuminaCtxItem(sp, "Grid", fa ? "چیدمان وسط صفحه" : "Center Window", delegate
            {
                _handoff.SnapAppWindow(pkg, "Center", topRes, botRes);
            });
            sp.Children.Add(UiFactory.CreateMenuDivider(_t));
            AddLuminaCtxItem(sp, "Close", fa ? "بستن پنجره برنامه" : "Close App Window", delegate
            {
                CloseOpenAppByPackage(pkg, lbl);
            }, null, null, true);
            ShowContextPopupAt(sp, pt);
        }

        // =========================================================================
        // DEDICATED INTERACTIVE CLOCK & DUAL PERSIAN / GREGORIAN CALENDAR SHEET (#4)
        // =========================================================================
        private UIElement BuildCalendarClockSheet()
        {
            bool fa = (_cfg.Lang == "FA");
            bool isGlass = _t.IsGlass;
            bool persianMode = string.Equals(_cfg.DexCalendarMode, "Persian", StringComparison.OrdinalIgnoreCase);
            if (_calViewYear <= 0 || _calViewMonth <= 0)
            {
                DexCalendarHelper.GetCurrentYearMonth(DateTime.Now, persianMode, out _calViewYear, out _calViewMonth);
            }

            DexCalendarMonthData md = DexCalendarHelper.BuildMonth(_calViewYear, _calViewMonth, persianMode, fa);

            StackPanel sp = new StackPanel { Width = 356, FlowDirection = persianMode ? FlowDirection.RightToLeft : FlowDirection.LeftToRight };

            StackPanel clkHeader = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 10) };
            _calLiveClockTxt = new TextBlock
            {
                Text = DateTime.Now.ToString("HH:mm:ss"),
                Foreground = ThemeTokens.BrushOf(_t.OnSurface),
                FontSize = 28.0, FontWeight = FontWeights.Bold,
                HorizontalAlignment = HorizontalAlignment.Center,
                FlowDirection = FlowDirection.LeftToRight
            };
            clkHeader.Children.Add(_calLiveClockTxt);
            clkHeader.Children.Add(new TextBlock
            {
                Text = DexCalendarHelper.FormatFullDate(DateTime.Now, persianMode, fa),
                Foreground = ThemeTokens.BrushOf(_t.Primary),
                FontSize = 11.0, FontWeight = FontWeights.SemiBold,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 2, 0, 0)
            });
            clkHeader.Children.Add(new TextBlock
            {
                Text = DexCalendarHelper.FormatFullDate(DateTime.Now, !persianMode, fa),
                Foreground = ThemeTokens.BrushOf(_t.OnSurfaceVar),
                FontSize = 8.9, Opacity = 0.78,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 1, 0, 0)
            });
            sp.Children.Add(clkHeader);

            Grid modeSeg = new Grid { Margin = new Thickness(0, 0, 0, 10), FlowDirection = FlowDirection.LeftToRight };
            modeSeg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            modeSeg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
            modeSeg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            Button bFaCal = UiFactory.CreatePillButton(fa ? "تقویم شمسی (شنبه)" : "Persian / Jalali (Sat)", persianMode ? _t.Primary : (isGlass ? "#22FFFFFF" : _t.SurfaceHigh), persianMode ? _t.OnPrimary : _t.OnSurface, 28, isGlass ? 10 : 14, 9.0);
            bFaCal.Click += delegate
            {
                if (_cfg.DexCalendarMode != "Persian")
                {
                    _cfg.DexCalendarMode = "Persian";
                    ConfigStore.SaveAtomic(_cfgPath, _cfg);
                    DexCalendarHelper.GetCurrentYearMonth(_calSelectedDate, true, out _calViewYear, out _calViewMonth);
                    _lastClockMin = "";
                    UpdateClockVisuals();
                    RebuildDesktopCanvas(false);
                    _morphSheet.Child = BuildCalendarClockSheet();
                }
            };
            Button bEnCal = UiFactory.CreatePillButton(fa ? "تقویم میلادی (دوشنبه)" : "Gregorian (Mon)", !persianMode ? _t.Primary : (isGlass ? "#22FFFFFF" : _t.SurfaceHigh), !persianMode ? _t.OnPrimary : _t.OnSurface, 28, isGlass ? 10 : 14, 9.0);
            bEnCal.Click += delegate
            {
                if (_cfg.DexCalendarMode != "Gregorian")
                {
                    _cfg.DexCalendarMode = "Gregorian";
                    ConfigStore.SaveAtomic(_cfgPath, _cfg);
                    DexCalendarHelper.GetCurrentYearMonth(_calSelectedDate, false, out _calViewYear, out _calViewMonth);
                    _lastClockMin = "";
                    UpdateClockVisuals();
                    RebuildDesktopCanvas(false);
                    _morphSheet.Child = BuildCalendarClockSheet();
                }
            };
            Grid.SetColumn(bFaCal, 0); Grid.SetColumn(bEnCal, 2);
            modeSeg.Children.Add(bFaCal); modeSeg.Children.Add(bEnCal);
            sp.Children.Add(modeSeg);

            Grid navBar = new Grid { Margin = new Thickness(0, 0, 0, 8), FlowDirection = FlowDirection.LeftToRight };
            navBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            navBar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            navBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            navBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            Button bPrevM = UiFactory.CreatePillButton("‹", isGlass ? "#22FFFFFF" : _t.SurfaceHigh, _t.OnSurface, 26, 9, 13.0);
            bPrevM.Width = 28; bPrevM.Padding = new Thickness(0);
            bPrevM.Click += delegate { DexCalendarHelper.StepMonth(ref _calViewYear, ref _calViewMonth, persianMode ? 1 : -1); _morphSheet.Child = BuildCalendarClockSheet(); };

            Button bNextM = UiFactory.CreatePillButton("›", isGlass ? "#22FFFFFF" : _t.SurfaceHigh, _t.OnSurface, 26, 9, 13.0);
            bNextM.Width = 28; bNextM.Padding = new Thickness(0);
            bNextM.Click += delegate { DexCalendarHelper.StepMonth(ref _calViewYear, ref _calViewMonth, persianMode ? -1 : 1); _morphSheet.Child = BuildCalendarClockSheet(); };

            Button bToday = UiFactory.CreatePillButton(fa ? "امروز" : "Today", _t.PrimaryCont, _t.OnPrimaryCont, 24, 9, 8.6);
            bToday.Padding = new Thickness(9, 0, 9, 0);
            bToday.Margin = new Thickness(0, 0, 6, 0);
            bToday.Click += delegate
            {
                _calSelectedDate = DateTime.Today;
                DexCalendarHelper.GetCurrentYearMonth(DateTime.Today, persianMode, out _calViewYear, out _calViewMonth);
                _morphSheet.Child = BuildCalendarClockSheet();
            };

            TextBlock mTitle = new TextBlock
            {
                Text = md.MonthTitle,
                Foreground = ThemeTokens.BrushOf(_t.OnSurface),
                FontSize = 12.2, FontWeight = FontWeights.Bold,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(bPrevM, 0); Grid.SetColumn(mTitle, 1); Grid.SetColumn(bToday, 2); Grid.SetColumn(bNextM, 3);
            navBar.Children.Add(bPrevM); navBar.Children.Add(mTitle); navBar.Children.Add(bToday); navBar.Children.Add(bNextM);
            sp.Children.Add(navBar);

            Grid calGrid = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            for (int c = 0; c < 7; c++) calGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            for (int r = 0; r < 7; r++) calGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(32) });

            for (int c = 0; c < 7; c++)
            {
                bool isWkndCol = (c == 6);
                TextBlock dh = new TextBlock
                {
                    Text = md.WeekdayHeaders[c],
                    Foreground = ThemeTokens.BrushOf(isWkndCol ? "#FFFB7185" : _t.Primary),
                    FontSize = 9.4, FontWeight = FontWeights.Bold,
                    HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
                };
                Grid.SetRow(dh, 0); Grid.SetColumn(dh, c); calGrid.Children.Add(dh);
            }

            for (int i = 0; i < md.Days.Count; i++)
            {
                DexCalendarDayCell dc = md.Days[i];
                int r = 1 + dc.Row;
                if (r >= 7) break;
                bool isSel = (dc.Date.Year == _calSelectedDate.Year && dc.Date.Month == _calSelectedDate.Month && dc.Date.Day == _calSelectedDate.Day);

                Border cell = new Border
                {
                    Width = 30, Height = 30,
                    CornerRadius = new CornerRadius(15),
                    Background = dc.IsToday
                        ? ThemeTokens.BrushOf(_t.Primary)
                        : (isSel ? ThemeTokens.BrushOf(_t.PrimaryCont) : (dc.IsHoliday ? ThemeTokens.BrushOf("#28FB7185") : Brushes.Transparent)),
                    BorderBrush = isSel && !dc.IsToday ? ThemeTokens.BrushOf(_t.Primary) : Brushes.Transparent,
                    BorderThickness = new Thickness(isSel && !dc.IsToday ? 1.1 : 0.0),
                    HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                    Cursor = Cursors.Hand,
                    ToolTip = !string.IsNullOrEmpty(dc.HolidayName) ? dc.HolidayName : DexCalendarHelper.FormatFullDate(dc.Date, !persianMode, fa),
                    Child = new TextBlock
                    {
                        Text = dc.DayNumber.ToString(),
                        Foreground = ThemeTokens.BrushOf(dc.IsToday ? _t.OnPrimary : (isSel ? _t.OnPrimaryCont : (dc.IsHoliday ? "#FFFDA4AF" : _t.OnSurface))),
                        FontSize = 10.2,
                        FontWeight = (dc.IsToday || dc.IsHoliday || isSel) ? FontWeights.Bold : FontWeights.Normal,
                        HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
                    }
                };
                DateTime capDt = dc.Date;
                cell.MouseLeftButtonUp += delegate { _calSelectedDate = capDt; _morphSheet.Child = BuildCalendarClockSheet(); };
                Grid.SetRow(cell, r); Grid.SetColumn(cell, dc.Col); calGrid.Children.Add(cell);
            }

            sp.Children.Add(new Border
            {
                Background = ThemeTokens.BrushOf(isGlass ? "#18FFFFFF" : _t.SurfaceCont),
                BorderBrush = ThemeTokens.BrushOf(isGlass ? "#24FFFFFF" : _t.WinBorder2),
                BorderThickness = new Thickness(0.85),
                CornerRadius = new CornerRadius(isGlass ? 15 : 19),
                Padding = new Thickness(6, 6, 6, 6),
                Margin = new Thickness(0, 0, 0, 8),
                Child = calGrid
            });

            string selHol = DexCalendarHelper.GetHolidayName(_calSelectedDate, persianMode, fa);
            bool selWknd = persianMode ? (_calSelectedDate.DayOfWeek == DayOfWeek.Friday) : (_calSelectedDate.DayOfWeek == DayOfWeek.Sunday);
            StackPanel selSp = new StackPanel();
            selSp.Children.Add(new TextBlock
            {
                Text = DexCalendarHelper.FormatFullDate(_calSelectedDate, persianMode, fa) + "  •  " + DexCalendarHelper.FormatShortDate(_calSelectedDate, !persianMode),
                Foreground = ThemeTokens.BrushOf(_t.OnSurface),
                FontSize = 9.4, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap
            });
            if (!string.IsNullOrEmpty(selHol))
            {
                selSp.Children.Add(new TextBlock
                {
                    Text = (fa ? "تعطیل رسمی: " : "Official Holiday: ") + selHol,
                    Foreground = ThemeTokens.BrushOf("#FFFDA4AF"),
                    FontSize = 9.0, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 2, 0, 0)
                });
            }
            else if (selWknd)
            {
                selSp.Children.Add(new TextBlock
                {
                    Text = persianMode ? (fa ? "تعطیل هفتگی (جمعه)" : "Weekend (Friday)") : (fa ? "تعطیل هفتگی (یکشنبه)" : "Weekend (Sunday)"),
                    Foreground = ThemeTokens.BrushOf("#FFFDA4AF"),
                    FontSize = 8.8, Margin = new Thickness(0, 2, 0, 0)
                });
            }
            sp.Children.Add(new Border
            {
                Background = ThemeTokens.BrushOf(isGlass ? "#1EFFFFFF" : _t.SurfaceHigh),
                CornerRadius = new CornerRadius(isGlass ? 12 : 15),
                Padding = new Thickness(10, 7, 10, 7),
                Margin = new Thickness(0, 0, 0, md.Holidays.Count > 0 ? 7 : 0),
                Child = selSp
            });

            if (md.Holidays.Count > 0)
            {
                StackPanel holList = new StackPanel();
                holList.Children.Add(new TextBlock
                {
                    Text = fa ? "مناسبت‌ها و تعطیلات رسمی این ماه:" : "Official Holidays This Month:",
                    Foreground = ThemeTokens.BrushOf("#FFFDA4AF"),
                    FontSize = 8.8, FontWeight = FontWeights.Bold, Margin = new Thickness(2, 0, 2, 4)
                });
                for (int i = 0; i < md.Holidays.Count && i < 6; i++)
                {
                    DexCalendarDayCell h = md.Holidays[i];
                    holList.Children.Add(new TextBlock
                    {
                        Text = "• " + h.DayNumber + " " + md.MonthTitle.Split(' ')[0] + " — " + h.HolidayName,
                        Foreground = ThemeTokens.BrushOf(_t.OnSurfaceVar),
                        FontSize = 8.6, Margin = new Thickness(2, 1, 2, 1), TextWrapping = TextWrapping.Wrap
                    });
                }
                sp.Children.Add(new ScrollViewer { MaxHeight = 96, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = holList });
            }

            return sp;
        }

        // =========================================================================
        // WALLPAPER, DESKTOP CANVAS (LUMINA WIDGETS + REAL PHONE WIDGETS + APPS)
        // =========================================================================
        private void ApplyWallpaper()
        {
            ApplyWallpaperCore();
            RebuildWidgetBlurredWallpaper();
            RefreshAllWidgetBlurCrops();
        }

        private void RebuildWidgetBlurredWallpaper()
        {
            try
            {
                if (_wallpaperLayer == null || _wallpaperLayer.Background == null || _cfg == null || _cfg.Theme == "Material" || _cfg.DexGlassBlurRadius <= 0)
                {
                    _dexWidgetBlurBmp = null;
                    return;
                }
                double rw = (_rootGrid != null && _rootGrid.ActualWidth > 200.0) ? _rootGrid.ActualWidth : 1920.0;
                double rh = (_rootGrid != null && _rootGrid.ActualHeight > 200.0) ? _rootGrid.ActualHeight : 1080.0;
                int w = Math.Max(320, (int)Math.Round(rw * 0.5));
                int h = Math.Max(180, (int)Math.Round(rh * 0.5));
                Border sample = new Border
                {
                    Width = w,
                    Height = h,
                    Background = _wallpaperLayer.Background,
                    Effect = new BlurEffect { Radius = 28.0, KernelType = KernelType.Gaussian, RenderingBias = RenderingBias.Quality }
                };
                sample.Measure(new Size(w, h));
                sample.Arrange(new Rect(0, 0, w, h));
                RenderTargetBitmap rtb = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
                rtb.Render(sample);
                rtb.Freeze();
                _dexWidgetBlurBmp = rtb;
            }
            catch { _dexWidgetBlurBmp = null; }
        }

        private void RefreshAllWidgetBlurCrops()
        {
            if (_widgetHost == null || _isClosed) return;
            bool wantBlur = (_t != null && _t.IsGlass && _cfg != null && _cfg.DexGlassBlurRadius > 0 && _dexWidgetBlurBmp != null);
            _widgetHost.UpdateAllWidgetBlurBackdrops(_dexWidgetBlurBmp, _rootGrid, wantBlur);
        }

        private void ApplyWallpaperCore()
        {
            _wallpaperDimLayer.Opacity = Math.Max(0.0, Math.Min(0.70, _cfg.DexWallpaperDim));
            string wp = _cfg.DexWallpaper ?? "DEFAULT";
            if (_companion != null && _companion.IsConnected) _companion.PushDexWallpaperToPhone(wp);

            if (string.Equals(wp, "DEFAULT", StringComparison.OrdinalIgnoreCase) || string.Equals(wp, "SYNCFRAME_LOGO", StringComparison.OrdinalIgnoreCase))
            {
                string logoPack = Path.Combine(_baseDir, "assets", "dex_wp_logo.sfwall");
                string logoWp = File.Exists(logoPack) ? logoPack : Path.Combine(_baseDir, "assets", "dex_wp_logo.png");
                if (File.Exists(logoWp) && TryApplyImageWallpaper(logoWp))
                {
                    if (_glassAtmosphere != null) _glassAtmosphere.SetWallpaperSource(logoWp);
                    return;
                }
            }
            if (string.Equals(wp, "GLASS_ROSE", StringComparison.OrdinalIgnoreCase))
            {
                string rosePack = Path.Combine(_baseDir, "assets", "dex_wp_rose.sfwall");
                string roseWp = File.Exists(rosePack) ? rosePack : Path.Combine(_baseDir, "assets", "dex_wp_rose.jpg");
                if (File.Exists(roseWp) && TryApplyImageWallpaper(roseWp))
                {
                    if (_glassAtmosphere != null) _glassAtmosphere.SetWallpaperSource(roseWp);
                    return;
                }
            }
            if (string.Equals(wp, "GLASS_FEATHER", StringComparison.OrdinalIgnoreCase) || string.Equals(wp, "GLASS_ROSTAM", StringComparison.OrdinalIgnoreCase))
            {
                string rostamPack = Path.Combine(_baseDir, "assets", "dex_wp_rostam.sfwall");
                string rostamWp = File.Exists(rostamPack) ? rostamPack : Path.Combine(_baseDir, "assets", "dex_wp_feather.jpg");
                if (File.Exists(rostamWp) && TryApplyImageWallpaper(rostamWp))
                {
                    if (_glassAtmosphere != null) _glassAtmosphere.SetWallpaperSource(rostamWp);
                    return;
                }
            }
            if (string.Equals(wp, "GLASS_OWL", StringComparison.OrdinalIgnoreCase))
            {
                string owlPack = Path.Combine(_baseDir, "assets", "dex_wp_owl.sfwall");
                string owlWp = File.Exists(owlPack) ? owlPack : Path.Combine(_baseDir, "assets", "dex_wp_owl.jpg");
                if (File.Exists(owlWp) && TryApplyImageWallpaper(owlWp))
                {
                    if (_glassAtmosphere != null) _glassAtmosphere.SetWallpaperSource(owlWp);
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
            if (File.Exists(wp) && TryApplyImageWallpaper(wp)) { if (_glassAtmosphere != null) _glassAtmosphere.SetWallpaperSource(wp); return; }
            _wallpaperLayer.Background = MakePresetBrush("#FF03050B", "#FF0F172A", "#FF1E293B");
        }

        private bool TryApplyImageWallpaper(string filePath)
        {
            try
            {
                BitmapImage bi;
                if (filePath.EndsWith(".sfwall", StringComparison.OrdinalIgnoreCase))
                {
                    bi = LuminaGlassAtmosphere.TryLoadSfwallAlbedo(filePath);
                    if (bi == null) return false;
                }
                else
                {
                    bi = new BitmapImage();
                    bi.BeginInit(); bi.CacheOption = BitmapCacheOption.OnLoad; bi.UriSource = new Uri(filePath, UriKind.Absolute); bi.EndInit(); bi.Freeze();
                }
                ImageBrush wpIb = new ImageBrush { ImageSource = bi, Stretch = Stretch.UniformToFill, AlignmentX = AlignmentX.Center, AlignmentY = AlignmentY.Center };
                try { if (bi.IsFrozen && wpIb.CanFreeze) wpIb.Freeze(); } catch { }
                _wallpaperLayer.Background = wpIb;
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
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(delegate
            {
                if (_isClosed) return;
                if (_dexWidgetBlurBmp == null && _cfg != null && _cfg.DexGlassBlurRadius > 0 && _t != null && _t.IsGlass) RebuildWidgetBlurredWallpaper();
                RefreshAllWidgetBlurCrops();
            }));
        }

        private Border BuildRealPhoneWidgetElement(DexPhoneWidgetPin pin)
        {
            Border imgHost = new Border
            {
                Width = pin.W, Height = pin.H,
                CornerRadius = new CornerRadius(18),
                Background = ThemeTokens.BrushOf(_t.GlassWidgetBg),
                BorderBrush = ThemeTokens.BrushOf(_t.LuminaRim ?? "#48FFFFFF"),
                BorderThickness = new Thickness(1),
                Cursor = Cursors.Hand,
                Effect = new DropShadowEffect { Color = Colors.Black, BlurRadius = 16, ShadowDepth = 4, Opacity = 0.38, RenderingBias = RenderingBias.Performance },
                Child = new TextBlock { Text = "📱 " + pin.Label, Foreground = Brushes.White, FontSize = 11, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
            };
            ImageSource cachedImg;
            if (_phoneWidgetFramesCache.TryGetValue(pin.WidgetId, out cachedImg) && cachedImg != null)
            {
                imgHost.Child = null;
                imgHost.Background = new ImageBrush { ImageSource = cachedImg, Stretch = Stretch.Uniform };
                imgHost.BorderBrush = Brushes.Transparent;
                imgHost.BorderThickness = new Thickness(0);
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
                if (!dragging || _cfg.DexLayoutLocked) return;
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
                StackPanel sp = new StackPanel { Width = 248, FlowDirection = AppStrings.Dir(_cfg.Lang) };
                sp.Children.Add(UiFactory.CreateMenuHeader(_t, "Widgets", pin.Label, fa ? "ویجت زنده گوشی" : "Live Phone Widget"));
                string wPkgCtx = (!string.IsNullOrEmpty(pin.Provider) && pin.Provider.Contains("/")) ? pin.Provider.Substring(0, pin.Provider.IndexOf('/')) : "";
                if (!string.IsNullOrEmpty(wPkgCtx))
                {
                    AddLuminaCtxItem(sp, "Desktop", fa ? "باز کردن برنامه در پنجره DeX" : "Open App in DeX Window", delegate
                    {
                        OnWindowsNotificationClicked(wPkgCtx, pin.Label);
                    });
                }
                AddLuminaCtxItem(sp, "Refresh", fa ? "تازه‌سازی فوری ویجت" : "Refresh Widget Now", delegate
                {
                    _companion.RequestWidgetBind(pin.WidgetId, pin.Provider, (int)pin.W, (int)pin.H);
                });
                AddLuminaCtxItem(sp, "Expand", fa ? "تغییر اندازه ویجت" : "Cycle Widget Size", delegate
                {
                    if (pin.W < 250) { pin.W = 280; pin.H = 142; }
                    else if (pin.W < 320) { pin.W = 350; pin.H = 175; }
                    else if (pin.W < 370) { pin.W = 380; pin.H = 260; }
                    else { pin.W = 220; pin.H = 108; }
                    ConfigStore.SaveAtomic(_cfgPath, _cfg);
                    RebuildDesktopCanvas(false);
                    _companion.RequestWidgetBind(pin.WidgetId, pin.Provider, (int)pin.W, (int)pin.H);
                }, ((int)pin.W) + "×" + ((int)pin.H));
                sp.Children.Add(UiFactory.CreateMenuDivider(_t));
                AddLuminaCtxItem(sp, "Trash", fa ? "حذف ویجت از دسکتاپ" : "Remove Phone Widget", delegate
                {
                    _companion.RequestWidgetUnbind(pin.WidgetId);
                    _phoneWidgetFramesCache.Remove(pin.WidgetId);
                    _cfg.DexPhoneWidgets.Remove(pin);
                    ConfigStore.SaveAtomic(_cfgPath, _cfg);
                    RebuildDesktopCanvas(false);
                }, null, null, true);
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
                    Effect = new DropShadowEffect { Color = Colors.Black, BlurRadius = 10, ShadowDepth = 2, Opacity = 0.36, RenderingBias = RenderingBias.Performance },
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
                Effect = new DropShadowEffect { Color = Colors.Black, BlurRadius = 4, ShadowDepth = 1, Opacity = 0.78, RenderingBias = RenderingBias.Performance }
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
                if (!dragging || _cfg.DexLayoutLocked) return;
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
                if (_cfg.DexLayoutLocked || GlassWindowHelper.IsInteractiveSource(e.OriginalSource as DependencyObject)) return;
                dragging = true; origin = e.GetPosition(_desktopCanvas);
                origLeft = Canvas.GetLeft(el); origTop = Canvas.GetTop(el);
                if (_glassAtmosphere != null) _glassAtmosphere.SetInteractionBusy(true);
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
                if (_dexWidgetBlurBmp != null && _t != null && _t.IsGlass && _cfg.DexGlassBlurRadius > 0)
                    _widgetHost.UpdateSingleWidgetBlurBackdrop(el, _dexWidgetBlurBmp, _rootGrid, true);
            };
            el.PreviewMouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                if (!dragging) return;
                dragging = false; el.ReleaseMouseCapture(); Panel.SetZIndex(el, 5);
                UpdateAtmosphereBusyState();
                wc.X = Canvas.GetLeft(el); wc.Y = Canvas.GetTop(el);
                ConfigStore.SaveAtomic(_cfgPath, _cfg);
                if (_dexWidgetBlurBmp != null && _t != null && _t.IsGlass && _cfg.DexGlassBlurRadius > 0) _widgetHost.UpdateSingleWidgetBlurBackdrop(el, _dexWidgetBlurBmp, _rootGrid, true);
            };
            el.PreviewMouseRightButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                OpenBuiltInWidgetContextMenu(wc, e.GetPosition(this));
            };
        }

        private void OpenBuiltInWidgetContextMenu(DexWidgetConfig wc, Point pt)
        {
            if (wc == null) return;
            bool fa = (_cfg.Lang == "FA");
            string title = wc.Id;
            for (int i = 0; i < DexWidgetHost.Catalog.Length; i++)
            {
                if (string.Equals(DexWidgetHost.Catalog[i].Id, wc.Id, StringComparison.OrdinalIgnoreCase))
                {
                    title = fa ? DexWidgetHost.Catalog[i].TitleFa : DexWidgetHost.Catalog[i].TitleEn;
                    break;
                }
            }
            StackPanel sp = new StackPanel { Width = 248, FlowDirection = AppStrings.Dir(_cfg.Lang) };
            sp.Children.Add(UiFactory.CreateMenuHeader(_t, "Widgets", title, fa ? "ویجت پیش‌فرض Lumina" : "Lumina Built-In Widget"));
            AddLuminaCtxItem(sp, "Widgets", fa ? "تغییر / افزودن ویجت از گالری..." : "Change / Browse Widget Gallery...", delegate
            {
                ToggleSheet("Widgets");
            });
            AddLuminaCtxItem(sp, "Refresh", fa ? "بازنشانی مکان ویجت" : "Reset Widget Position", delegate
            {
                AppConfig fresh = new AppConfig();
                fresh.EnsureDefaultDexLayout();
                DexWidgetConfig defWc = fresh.GetWidgetConfig(wc.Id);
                if (defWc != null) { wc.X = defWc.X; wc.Y = defWc.Y; }
                ConfigStore.SaveAtomic(_cfgPath, _cfg);
                RebuildDesktopCanvas(false);
                ShowToast(fa ? "مکان ویجت بازنشانی شد" : "Widget position reset", 1.8);
            });
            AddLuminaCtxItem(sp, "Settings", _cfg.DexLayoutLocked ? (fa ? "باز کردن قفل چیدمان دسکتاپ" : "Unlock Desktop Layout") : (fa ? "قفل چیدمان دسکتاپ" : "Lock Desktop Layout"), delegate
            {
                _cfg.DexLayoutLocked = !_cfg.DexLayoutLocked;
                ConfigStore.SaveAtomic(_cfgPath, _cfg);
                ShowToast(_cfg.DexLayoutLocked ? (fa ? "چیدمان قفل شد" : "Layout locked") : (fa ? "چیدمان باز شد" : "Layout unlocked"), 1.8);
            });
            sp.Children.Add(UiFactory.CreateMenuDivider(_t));
            AddLuminaCtxItem(sp, "Close", fa ? "حذف این ویجت از دسکتاپ" : "Remove Widget from Desktop", delegate
            {
                wc.Visible = false;
                ConfigStore.SaveAtomic(_cfgPath, _cfg);
                RebuildDesktopCanvas(false);
                ShowToast((fa ? "ویجت حذف شد: " : "Removed widget: ") + title, 2.0);
            }, null, null, true);
            ShowContextPopupAt(sp, pt);
        }

        // =========================================================================
        // ACTIONS, CONTEXT MENU, MEDIA & SHARED POLL + AUDIO WATCHDOG
        // =========================================================================
        private void TogglePhoneScreenPower()
        {
            DateTime nowUtc = DateTime.UtcNow;
            if ((nowUtc - _lastScreenToggleUtc).TotalMilliseconds < 550.0) return;
            _lastScreenToggleUtc = nowUtc;
            bool fa = (_cfg.Lang == "FA");
            _phoneScreenOff = !_phoneScreenOff;
            _tbBtnScreen.Background = ThemeTokens.BrushOf(_phoneScreenOff ? _t.Primary : "Transparent");
            _tbBtnScreen.Content = VectorIcons.Create(_phoneScreenOff ? "ScreenOff" : "ScreenOn", 14, _phoneScreenOff ? _t.OnPrimary : _t.Primary);
            PushSnapshotToWidgets();
            if (_openSheetTag == "DynamicHub")
            {
                bool isTop = string.Equals(_cfg.DexWorkspaceDockPos, "Top", StringComparison.OrdinalIgnoreCase);
                _morphSheet.Child = _dynamicCenter.BuildExpandedCommandHub(_cachedPhoneApps, _lastNotifs, _lastBat, _lyricsOpen, CloseActiveSheet, _phoneScreenOff, _lastQs.DndOn, isTop);
            }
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
            int curVol = _lastQs.VolumeCur;
            int pct = UnifiedVolumeService.StepVolume(delta, _cfg, _sc, _companion, _qsSvc, _target, ref curVol, Math.Max(1, _lastQs.VolumeMax));
            _lastQs.VolumeCur = curVol;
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
                    if (sw.ThemeChanged) ApplySkinToWorkspace();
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
            bool isGlass = _t.IsGlass;

            StackPanel sp = new StackPanel { Width = 264, FlowDirection = AppStrings.Dir(_cfg.Lang) };
            sp.Children.Add(UiFactory.CreateMenuHeader(_t, "SyncFrame", fa ? "میزکار Lumina DeX" : "Lumina DeX Workspace", isGlass ? (fa ? "فراستی گلس" : "Frosty Glass") : (fa ? "متریال ۳" : "Material 3")));

            AddLuminaCtxItem(sp, "Apps", fa ? "افزودن برنامه به دسکتاپ" : "Add App to Desktop", delegate { ToggleSheet("Apps"); });
            AddLuminaCtxItem(sp, "Widgets", fa ? "گالری ویجت‌ها و ویجت گوشی" : "Widget Gallery & Phone Widgets", delegate { ToggleSheet("Widgets"); });
            AddLuminaCtxItem(sp, "Wallpaper", fa ? "استودیوی پس‌زمینه و نور" : "Wallpaper & Chromatic Studio", delegate { ToggleSheet("Wallpaper"); });

            sp.Children.Add(UiFactory.CreateMenuDivider(_t));

            AddLuminaCtxItem(sp, isTop ? "ArrowDown" : "ArrowUp",
                isTop ? (fa ? "انتقال کپسول‌ها به پایین صفحه" : "Move Capsules to Bottom") : (fa ? "انتقال کپسول‌ها به بالای صفحه" : "Move Capsules to Top"),
                delegate
                {
                    _cfg.DexWorkspaceDockPos = isTop ? "Bottom" : "Top";
                    ConfigStore.SaveAtomic(_cfgPath, _cfg);
                    ApplyDockPosition(true);
                },
                isTop ? "Bottom" : "Top");

            AddLuminaCtxItem(sp, "Palette",
                isGlass ? (fa ? "تغییر پوسته به متریال ۳" : "Switch Skin to Material 3") : (fa ? "تغییر پوسته به فراستی گلس" : "Switch Skin to Frosty Glass"),
                delegate
                {
                    _cfg.Theme = isGlass ? "Material" : "Glass";
                    ConfigStore.SaveAtomic(_cfgPath, _cfg);
                    ApplySkinToWorkspace();
                },
                isGlass ? "M3" : "Glass");

            AddLuminaCtxItem(sp, "Grid",
                fa ? "تراز خودکار روی شبکه (Grid Snap)" : "Auto Align to Grid",
                delegate
                {
                    _cfg.DexGridSnap = !_cfg.DexGridSnap; ConfigStore.SaveAtomic(_cfgPath, _cfg);
                    ShowToast(_cfg.DexGridSnap ? "Grid Snap ON" : "Free Placement ON", 1.8);
                },
                _cfg.DexGridSnap ? "ON" : "OFF");

            sp.Children.Add(UiFactory.CreateMenuDivider(_t));

            AddLuminaCtxItem(sp, "Refresh", fa ? "بازنشانی چیدمان پیش‌فرض" : "Reset Default Layout", delegate
            {
                _cfg.ApplyHarmoniousLuminaLayout(false);
                ConfigStore.SaveAtomic(_cfgPath, _cfg); RebuildDesktopCanvas(true);
            });
            AddLuminaCtxItem(sp, "Sliders", fa ? "تنظیمات سریع DeX" : "Open Quick Settings", delegate { ToggleSheet("QuickSettings"); });

            ShowContextPopupAt(sp, e.GetPosition(this));
        }

        private void OpenIconContextMenu(DexDesktopItem item, Point pt)
        {
            CloseActiveSheet(); CloseContextPopup();
            bool fa = (_cfg.Lang == "FA");
            StackPanel sp = new StackPanel { Width = 248, FlowDirection = AppStrings.Dir(_cfg.Lang) };
            sp.Children.Add(UiFactory.CreateMenuHeader(_t, item.Kind == "System" ? item.IconKey : "Apps", item.Title, item.Kind == "App" ? item.PackageName : "Lumina Shortcut"));

            AddLuminaCtxItem(sp, "Play", fa ? ("باز کردن " + item.Title) : ("Open " + item.Title), delegate { LaunchDesktopItem(item); });
            if (item.Kind == "App")
            {
                string curMode = _cfg.ResolveAppWindowMode(item.PackageName);
                string nextMode = (curMode == "Portrait") ? "Desktop" : "Portrait";
                AddLuminaCtxItem(sp, nextMode == "Portrait" ? "Mirror" : "Desktop",
                    nextMode == "Portrait" ? (fa ? "باز کردن در حالت گوشی عمودی" : "Open as Phone Portrait") : (fa ? "باز کردن در حالت دسکتاپ عریض" : "Open as Desktop Wide"),
                    delegate
                    {
                        _cfg.DexAppWindowModes[item.PackageName] = nextMode;
                        ConfigStore.SaveAtomic(_cfgPath, _cfg);
                        ShowToast(item.Title + " → " + nextMode, 2.0);
                        OnWindowsNotificationClicked(item.PackageName, item.Title);
                    },
                    nextMode);
                sp.Children.Add(UiFactory.CreateMenuDivider(_t));
                AddLuminaCtxItem(sp, "Trash", fa ? "حذف میانبر از دسکتاپ" : "Remove from Desktop", delegate
                {
                    _cfg.RemoveDexDesktopItem(item.Id); ConfigStore.SaveAtomic(_cfgPath, _cfg); RebuildDesktopCanvas(false);
                }, null, null, true);
            }
            ShowContextPopupAt(sp, pt);
        }

        private void AddLuminaCtxItem(StackPanel sp, string iconKey, string text, Action onClick, string badge = null, string accentHex = null, bool isDanger = false)
        {
            Button b = UiFactory.CreateMenuItemButton(_t, iconKey, text, delegate { CloseContextPopup(); if (onClick != null) onClick(); }, badge, accentHex, isDanger);
            sp.Children.Add(b);
        }

        private void AddCtxBtn(StackPanel sp, string text, Action onClick)
        {
            AddLuminaCtxItem(sp, "Sparkles", text, onClick);
        }

        private void ShowContextPopupAt(UIElement content, Point localPt)
        {
            CloseContextPopup();
            double popRad = _t.IsGlass ? 18.0 : 22.0;
            Window pop = new Window
            {
                SizeToContent = SizeToContent.WidthAndHeight,
                MinWidth = 260,
                WindowStyle = WindowStyle.None, AllowsTransparency = true,
                Background = Brushes.Transparent, Topmost = true, ShowInTaskbar = false,
                Tag = "NoEntranceAnim",
                FontFamily = new FontFamily("Segoe UI, Tahoma")
            };
            Border shell = UiFactory.CreateHighContrastPopupShell(_t, new Thickness(9, 8, 9, 8), content, popRad);
            pop.Content = shell;
            GlassWindowHelper.AttachGlass(pop, _cfg, popRad);
            pop.Left = Math.Max(Left + 8, Math.Min(Left + ActualWidth - 296, Left + localPt.X));
            pop.Top = Math.Max(Top + 8, Math.Min(Top + ActualHeight - 360, Top + localPt.Y));
            pop.Loaded += delegate
            {
                LuminaMotion.AnimateMenuOpen(shell, 9.0, 185);
                Panel pList = content as Panel;
                if (pList != null) LuminaMotion.AnimateStaggeredChildren(pList, 14, 14);
            };
            pop.Deactivated += delegate { try { pop.Close(); } catch { } };
            pop.Closed += delegate { if (_contextPopup == pop) _contextPopup = null; };
            _contextPopup = pop;
            pop.Show();
        }

        private void CloseContextPopup()
        {
            if (_contextPopup != null) { Window w = _contextPopup; _contextPopup = null; try { w.Close(); } catch { } }
        }

        private void LoadDexMonitorCalibration()
        {
            try
            {
                if (_cfg == null || _cfg.MonitorCalibrationProfiles == null) return;
                string monKey = ((int)SystemParameters.PrimaryScreenWidth) + "x" + ((int)SystemParameters.PrimaryScreenHeight);
                MonitorCalibrationEntry saved;
                if (_cfg.MonitorCalibrationProfiles.TryGetValue(monKey, out saved) && saved != null)
                    _dexHomography.ImportCalibrationEntry(saved);
            }
            catch { }
        }

        private void SaveDexMonitorCalibration()
        {
            try
            {
                if (_cfg == null) return;
                string monKey = ((int)SystemParameters.PrimaryScreenWidth) + "x" + ((int)SystemParameters.PrimaryScreenHeight);
                MonitorCalibrationEntry entry = _dexHomography.ExportCalibrationEntry(monKey);
                if (entry != null)
                {
                    _cfg.EnsureWorkspaceProfiles();
                    _cfg.MonitorCalibrationProfiles[monKey] = entry;
                    ConfigStore.SaveAtomic(_cfgPath, _cfg);
                }
            }
            catch { }
        }

        private void RegisterDexMediaHotkeys()
        {
            if (_mediaHotkeysRegistered || _cfg == null || !_cfg.EnableMediaHotkeys) return;
            try
            {
                IntPtr h = new WindowInteropHelper(this).Handle;
                if (h == IntPtr.Zero) return;
                _mediaHotkeySrc = HwndSource.FromHwnd(h);
                if (_mediaHotkeySrc != null) _mediaHotkeySrc.AddHook(DexMediaHotkeyHook);
                Win32Native.RegisterHotKey(h, 9101, 0, Win32Native.VK_MEDIA_PLAY_PAUSE);
                Win32Native.RegisterHotKey(h, 9102, 0, Win32Native.VK_MEDIA_NEXT_TRACK);
                Win32Native.RegisterHotKey(h, 9103, 0, Win32Native.VK_MEDIA_PREV_TRACK);
                _mediaHotkeysRegistered = true;
            }
            catch { }
        }

        private void UnregisterDexMediaHotkeys()
        {
            if (!_mediaHotkeysRegistered) return;
            _mediaHotkeysRegistered = false;
            try
            {
                IntPtr h = new WindowInteropHelper(this).Handle;
                if (h != IntPtr.Zero)
                {
                    Win32Native.UnregisterHotKey(h, 9101);
                    Win32Native.UnregisterHotKey(h, 9102);
                    Win32Native.UnregisterHotKey(h, 9103);
                }
                if (_mediaHotkeySrc != null) { _mediaHotkeySrc.RemoveHook(DexMediaHotkeyHook); _mediaHotkeySrc = null; }
            }
            catch { }
        }

        private IntPtr DexMediaHotkeyHook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == Win32Native.WM_HOTKEY && _cfg != null && _cfg.EnableMediaHotkeys)
            {
                int id = wParam.ToInt32();
                if (id == 9101) { TogglePhoneMediaPlayPause(); handled = true; }
                else if (id == 9102) { if (_companion != null && _companion.IsConnected) _companion.SendMediaControl("next"); handled = true; }
                else if (id == 9103) { if (_companion != null && _companion.IsConnected) _companion.SendMediaControl("prev"); handled = true; }
            }
            return IntPtr.Zero;
        }

        private void TogglePhoneMediaPlayPause()
        {
            bool hasActive = (_lastMedia != null && _lastMedia.Active && !string.IsNullOrWhiteSpace(_lastMedia.Title));
            bool wantPlay = !(_lastMedia != null && _lastMedia.IsPlaying);
            if (_lastMedia != null) _lastMedia.IsPlaying = wantPlay;
            _dynamicCenter.UpdateMedia(_lastMedia, _lastCoverImg, GetCurrentLyricTop(), GetCurrentLyricBot());
            _widgetHost.UpdateMedia(_lastMedia, _lastCoverImg, GetCurrentLyricTop(), GetCurrentLyricBot());

            ThreadPool.QueueUserWorkItem(delegate
            {
                // Smart Resume: always try resuming the active/last-used MediaSession FIRST (never force AIMP!)
                bool ok = (_companion.IsConnected && _companion.SendMediaControl(wantPlay ? "play" : "pause"));
                if (!ok || !_companion.HasMediaSessionAccess || !hasActive)
                {
                    _adb.Shell(_target, wantPlay ? "cmd media_session dispatch play 2>/dev/null || input keyevent 126" : "cmd media_session dispatch pause 2>/dev/null || input keyevent 127", 1500);
                }

                // Cold-start fallback ONLY if user explicitly had a remembered last-used player and playback didn't resume
                if (wantPlay && !hasActive)
                {
                    Thread.Sleep(380);
                    bool resumedNow = (_lastMedia != null && _lastMedia.IsPlaying);
                    string lastPkg = !string.IsNullOrWhiteSpace(_lastKnownMediaPkg) ? _lastKnownMediaPkg : _cfg.AudioPhonePlayerPkg;
                    if (!resumedNow && !string.IsNullOrWhiteSpace(lastPkg))
                    {
                        _adb.Shell(_target, "monkey -p " + lastPkg + " -c android.intent.category.LAUNCHER 1 2>/dev/null", 1600);
                        Thread.Sleep(450);
                        if (_companion.IsConnected) _companion.SendMediaControl("play");
                        else _adb.Shell(_target, "cmd media_session dispatch play 2>/dev/null || input keyevent 126", 1500);
                    }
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
                if (_power != null) _power.EnsureAwakeBeforeAppLaunch(_target, _dev, _phoneScreenOff);
                bool ok = _handoff.SpawnIndependentAppWindow(_target, pkg, lbl, _cfg, _dev, _scCaps, null, UiFactory.AppIconPath, _t.Primary);
                if (!ok)
                {
                    if (_adb.EnsureConnected(_target, true))
                    {
                        ok = _handoff.SpawnIndependentAppWindow(_target, pkg, lbl, _cfg, _dev, _scCaps, null, UiFactory.AppIconPath, _t.Primary);
                    }
                }
                if (ok && _phoneScreenOff && _power != null)
                {
                    Thread.Sleep(1200);
                    if (!_isClosed && _phoneScreenOff) _power.EnforceBlankedPanelIfNeeded(_target, _dev);
                }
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
            _pollTicks++;
            // Eco-Throttle when DeX workspace is minimized (poll every 12s instead of 4s to save phone battery!)
            if (WindowState == WindowState.Minimized && (_pollTicks % 3) != 0) return;

            _pollInFlight = true;
            bool checkStorage = (_pollTicks == 1 || (_pollTicks % 5) == 0);
            bool musicActiveNow = (_lastMedia != null && _lastMedia.Active && _lastMedia.IsPlaying);
            bool checkQs = (_pollTicks == 1 || (_pollTicks % (musicActiveNow ? 4 : 2)) == 0);
            bool pushPcTelemetry = (_companion != null && _companion.IsConnected && (_pollTicks == 1 || (_pollTicks % 2) == 0));
            // Single Source of Truth: when Companion is streaming live MediaSession, skip redundant ADB dumpsys media_session!
            bool companionHasLiveMedia = (_companion != null && _companion.IsConnected && _companion.HasMediaSessionAccess &&
                                          (DateTime.UtcNow - _companion.LastMediaReceivedUtc).TotalSeconds < 12.0);
            bool companionHasLiveTelemetry = (_companion != null && _companion.IsConnected &&
                                              (DateTime.UtcNow - _companion.LastTelemetryReceivedUtc).TotalSeconds < 24.0);
            bool companionHasLiveNotifs = (_companion != null && _companion.IsConnected &&
                                           (DateTime.UtcNow - _companion.LastNotifsPushUtc).TotalSeconds < 20.0);

            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    if (_power != null && (_pollTicks % 3) == 0)
                    {
                        bool playingNow = (_lastMedia != null && _lastMedia.Active && _lastMedia.IsPlaying);
                        _power.PulseKeepAwakeAndEnforceBlank(_target, _dev, _phoneScreenOff, playingNow);
                    }

                    if (!_audioStarting && _cfg.AudioRoute != "Phone" && !_sc.IsRunning)
                    {
                        if (_adb.EnsureConnected(_target, true))
                        {
                            _sc.PollWatchdog(_target);
                        }
                    }

                    if (pushPcTelemetry)
                    {
                        int ramPct; double pcUsedGb, pcTotalGb;
                        Win32Native.GetSystemMemoryStats(out ramPct, out pcUsedGb, out pcTotalGb);
                        int pcBat = -1; bool onAc = true;
                        try
                        {
                            System.Windows.Forms.PowerStatus ps = System.Windows.Forms.SystemInformation.PowerStatus;
                            if (ps != null && ps.BatteryLifePercent >= 0f && ps.BatteryLifePercent <= 1.0f)
                            {
                                pcBat = (int)Math.Round(ps.BatteryLifePercent * 100f);
                                onAc = (ps.PowerLineStatus == System.Windows.Forms.PowerLineStatus.Online);
                            }
                        }
                        catch { }
                        _companion.SendPcTelemetry(ramPct, pcBat, onAc, "DeX", _privacyShieldActive);
                    }
                    BatteryThermalSnapshot bat = companionHasLiveTelemetry ? _lastBat : _batSvc.Poll(_target);
                    List<PhoneNotificationItem> notifs = companionHasLiveNotifs ? _lastNotifs : _notifSvc.PollActive(_target);
                    WindowsNotificationBridge.PublishBatch(notifs);
                    PhoneNowPlaying media = companionHasLiveMedia ? null : _audSvc.ReadPhoneNowPlaying(_target);
                    QuickControlState qs = checkQs ? _qsSvc.ReadState(_target) : _lastQs;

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
                        if (qs != null) _lastQs = qs;
                        if (!companionHasLiveMedia && media != null) _lastMedia = media;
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

                        if (!companionHasLiveMedia && _lastMedia != null && _lastMedia.Active && !string.IsNullOrWhiteSpace(_lastMedia.Title))
                        {
                            _mediaPosSec = _lastMedia.PositionMs / 1000.0;
                            _lastMediaStep = DateTime.UtcNow;
                            if (!string.Equals(_lastMediaTitle, _lastMedia.Title, StringComparison.OrdinalIgnoreCase))
                            {
                                _lastMediaTitle = _lastMedia.Title;
                                _mediaLyrics = new List<LrcLine>();
                                _lastCoverImg = null;
                                FetchMediaArtAndLyrics(_lastMedia, false);
                            }
                        }
                        _dynamicCenter.UpdateMedia(_lastMedia, _lastCoverImg, GetCurrentLyricTop(), GetCurrentLyricBot());
                        _widgetHost.UpdateMedia(_lastMedia, _lastCoverImg, GetCurrentLyricTop(), GetCurrentLyricBot());
                    }));
                }
                catch { }
                finally { _pollInFlight = false; }
            });
        }

        private void PushSnapshotToWidgets()
        {
            _widgetHost.UpdateDeviceSnapshot(_lastBat, _lastQs, _phoneScreenOff, _storageUsedGb, _storageTotalGb);
            _widgetHost.UpdateMedia(_lastMedia, _lastCoverImg, GetCurrentLyricTop(), GetCurrentLyricBot());
            _widgetHost.RefreshClipboardWidget();
        }

        private void FetchMediaArtAndLyrics(PhoneNowPlaying np, bool keepExistingCover = false)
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
                        if ((!keepExistingCover || _lastCoverImg == null) && r.CoverBytes != null && r.CoverBytes.Length > 256)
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

        private string GetCurrentLyricBot()
        {
            if (_mediaLyrics == null || _mediaLyrics.Count == 0) return "";
            int idx = LrcParser.FindActiveIndex(_mediaLyrics, _mediaPosSec);
            if (idx < 0) idx = 0;
            return _mediaLyrics[idx].SecondaryText ?? "";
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
            string sig = (top ?? "") + "\n" + (bot ?? "");
            if (!string.Equals(_lastLyrDispSig, sig, StringComparison.Ordinal))
            {
                _lastLyrDispSig = sig;
                _widgetHost.UpdateMedia(_lastMedia, _lastCoverImg, top, bot);
                _dynamicCenter.UpdateMedia(_lastMedia, _lastCoverImg, top, bot);
                if (_lyrTop != null)
                {
                    _lyrTop.Text = string.IsNullOrEmpty(top) ? (_cfg.Lang == "FA" ? "♪ لایریکس برای این آهنگ پیدا نشد" : "♪ No synced lyrics") : top;
                    if (_lyrBot != null) { _lyrBot.Text = bot ?? ""; _lyrBot.Visibility = string.IsNullOrEmpty(bot) ? Visibility.Collapsed : Visibility.Visible; }
                    if (_lyricsWin != null) GlassWindowHelper.RefreshClip(_lyricsWin, 16.0);
                }
            }
        }

        private void OnUiTick(object sender, EventArgs e)
        {
            if (_isClosed || GlassWindowHelper.IsAnyWindowDragging) return;
            _uiTicks++;

            if ((_uiTicks % 5) == 0) UpdateClockVisuals();
            if ((_uiTicks % 4) == 0)
            {
                _handoff.SyncForegroundActiveApp();
                List<ChildAppWindowInfo> openApps = _handoff.GetOpenAppWindows();
                SyncWindowsKeyboardLanguageToAndroid(openApps);
                _dynamicCenter.UpdateOpenAppsBubble(openApps);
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

        public static bool? ParseAndroidSubtypeIsPersian(string dumpsysIme)
        {
            if (string.IsNullOrWhiteSpace(dumpsysIme)) return null;
            // Match mCurrentSubtype / mCurrentInputMethodSubtype locale (e.g. locale=fa_IR or locale=fa or locale=en_US)
            Match m = RxImeSubtype1.Match(dumpsysIme);
            if (!m.Success) m = RxImeSubtype2.Match(dumpsysIme);
            if (!m.Success) return null;
            string loc = m.Groups[1].Value.Trim().ToLowerInvariant();
            if (loc.StartsWith("fa") || loc.Contains("persian")) return true;
            if (loc.StartsWith("en") || loc.Contains("latin")) return false;
            return null;
        }

        private void SyncWindowsKeyboardLanguageToAndroid(List<ChildAppWindowInfo> openApps = null)
        {
            if (_isClosed || _kbSyncInFlight || string.Equals(_cfg.KeyboardMode, "SDK", StringComparison.OrdinalIgnoreCase)) return;
            try
            {
                uint fgPid;
                int langId = Win32Native.GetForegroundKeyboardLangId(out fgPid);
                if (langId == 0 || fgPid == 0) return;

                bool isChildScrcpy = false;
                if (openApps == null) openApps = _handoff.GetOpenAppWindows();
                for (int i = 0; i < openApps.Count; i++)
                {
                    if (openApps[i].Session != null && openApps[i].Session.ActiveProcessId == (int)fgPid)
                    {
                        isChildScrcpy = true;
                        break;
                    }
                }
                if (!isChildScrcpy)
                {
                    _wasChildScrcpyFocused = false;
                    return;
                }

                // Windows Primary LANGID for Persian/Farsi is 0x29 (0x0429)
                bool winIsPersian = ((langId & 0x3FF) == 0x29);
                bool justFocused = !_wasChildScrcpyFocused;
                bool langChanged = (_lastFgKbLangId != 0 && _lastFgKbLangId != langId);
                _wasChildScrcpyFocused = true;
                _lastFgKbLangId = langId;

                if (!justFocused && !langChanged) return;
                if ((DateTime.UtcNow - _lastLangSwitchSentUtc).TotalMilliseconds < 420.0) return;

                _kbSyncInFlight = true;
                bool desiredPersian = winIsPersian;
                ThreadPool.QueueUserWorkItem(delegate
                {
                    try
                    {
                        // Query Android's ACTUAL active keyboard subtype first so Windows & Android can NEVER stay inverted!
                        AdbResult r = _adb.Shell(_target, "dumpsys input_method 2>/dev/null | grep -iE 'mCurrent(InputMethod)?Subtype|locale=' | head -n 4", 1200);
                        bool? realAndroidFa = ParseAndroidSubtypeIsPersian(r.Output);
                        if (realAndroidFa.HasValue)
                        {
                            _androidKnownPersian = realAndroidFa.Value;
                        }
                        else if (!_androidKnownPersian.HasValue)
                        {
                            // Default assumption when ROM omits locale: Android UHID starts on English (false)
                            _androidKnownPersian = false;
                        }

                        if (_androidKnownPersian.Value != desiredPersian)
                        {
                            _lastLangSwitchSentUtc = DateTime.UtcNow;
                            _adb.Shell(_target, "input keyevent 204 2>/dev/null || true", 1200);
                            _androidKnownPersian = desiredPersian;
                        }
                    }
                    catch { }
                    finally { _kbSyncInFlight = false; }
                });
            }
            catch { }
        }

        private void UpdateClockVisuals()
        {
            DateTime now = DateTime.Now;
            if (_calLiveClockTxt != null && _openSheetTag == "CalendarClock")
            {
                _calLiveClockTxt.Text = now.ToString("HH:mm:ss");
            }
            string tm = now.ToString("h:mm tt");
            bool persianCal = string.Equals(_cfg.DexCalendarMode, "Persian", StringComparison.OrdinalIgnoreCase);
            string dtStr = DexCalendarHelper.FormatShortDate(now, persianCal);
            string sig = tm + "|" + dtStr;
            if (!string.Equals(_lastClockMin, sig, StringComparison.Ordinal))
            {
                _lastClockMin = sig;
                _tbClockTime.Text = tm;
                _tbClockDate.Text = dtStr;
            }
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
