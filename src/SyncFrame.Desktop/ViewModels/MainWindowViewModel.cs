using System.Collections.ObjectModel;
using System.Diagnostics;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SyncFrame.Core;
using SyncFrame.Desktop.Localization;
using SyncFrame.Desktop.Theme;
using SyncFrame.Platform.Abstractions;
using SyncFrame.Platform.Windows;

namespace SyncFrame.Desktop.ViewModels;

public sealed record PhoneAppDisplayItem(string PackageName, string Label, Bitmap? IconBitmap);

public sealed record RecentPhotoDisplayItem(string RemotePath, string FileName, long SizeBytes, Bitmap? ThumbBitmap);

public sealed record PhoneFileDisplayItem(
    string Name,
    string FullPath,
    bool IsDirectory,
    long SizeBytes,
    DateTime ModifiedUtc,
    Bitmap? ThumbBitmap);

public sealed partial class DexWidgetToggleItem : ObservableObject
{
    public string Key { get; }
    public string DisplayName { get; }
    [ObservableProperty] private bool _isEnabled;
    private readonly Action _onChanged;

    public DexWidgetToggleItem(string key, string displayName, bool enabled, Action onChanged)
    {
        Key = key; DisplayName = displayName; _isEnabled = enabled; _onChanged = onChanged;
    }

    partial void OnIsEnabledChanged(bool value) => _onChanged();
}

public sealed partial class MainWindowViewModel : ObservableObject, IDisposable
{
    private readonly IPlatformProcessGuard _jobGuard;
    private readonly IPlatformInputInjector _inputInjector;
    private readonly IPlatformSystemService _systemService;
    private readonly IPlatformAudioPlayer _audioPlayer;
    private readonly IPlatformVirtualDragOut _dragOut;
    private readonly Dictionary<string, Bitmap> _fileThumbsCache = new(StringComparer.OrdinalIgnoreCase);
    private readonly AdbProcessManager _adbMgr;
    private readonly WindowsScrcpyHost _scrcpyHost;
    private readonly WindowsScrcpyHost _dexAudioHost;
    private readonly CompanionBridgeServer _bridgeServer;
    private readonly ChunkedTransferEngine _transferEngine;
    private readonly PhoneAudioLibraryService _audioLib;
    private readonly DisplayPowerService _displayPower;
    private readonly ClipboardSyncCoordinator _clipCoordinator;
    private readonly OnlineMediaMetaService _onlineMeta = new();
    private readonly string _lyricsCacheDir;
    private readonly string _pluginsDir;
    private bool _focusTimerRunning;
    private int _focusRemainingSec = 25 * 60;
    private DateTime _lastFocusTickUtc = DateTime.UtcNow;
    private readonly ScrcpyCapabilities _scrcpyCaps = new();
    private readonly string _assetsDir;
    private readonly bool _enableBackgroundTimers;
    private readonly DispatcherTimer? _uiTimer;
    private readonly Dictionary<string, PhoneAppDisplayItem> _allPhoneAppsMap = new(StringComparer.OrdinalIgnoreCase);

    private UpdateCheckResult? _latestUpdate;
    private DateTime _lastScreenToggleUtc = DateTime.MinValue;
    private DateTime _lastTelemetryPushUtc = DateTime.MinValue;
    private List<PhoneFileEntry> _allDirEntries = [];
    private List<LyricLine> _loadedLyrics = [];
    private int _omniEngineIdx;
    private int _calendarMonthOffset;
    private bool _suppressSave;
    private bool _isPhoneMediaActive;

    public EventDrivenCoreEngine Core { get; }

    public event Action? OpenDexWindowRequested;
    public event Action? OpenSetupWizardRequested;
    public event Action<string>? OpenToolModalRequested;
    public event Action? OpenAudioCoverRequested;
    public event Action? OpenAudioCapsuleRequested;

    // -----------------------------------------------------------------
    // Global State & Connection
    // -----------------------------------------------------------------
    [ObservableProperty] private bool _isFa = true;
    [ObservableProperty] private FlowDirection _uiFlowDirection = FlowDirection.RightToLeft;
    [ObservableProperty] private string _appTitle = "SyncFrame v0.5.1";
    [ObservableProperty] private string _statusBanner = "";
    [ObservableProperty] private string _connectionBadge = "";
    [ObservableProperty] private string _sixDigitSas = "------";
    [ObservableProperty] private string _pairingQrUri = "";
    [ObservableProperty] private string _connectionTargetInput = "";
    [ObservableProperty] private string _selectedDeviceSerial = "";
    [ObservableProperty] private string _localLanIp = "127.0.0.1";
    [ObservableProperty] private string _healthDoctorSummary = "";
    [ObservableProperty] private string _updateStatusLabel = "✓ v0.5.1";
    [ObservableProperty] private bool _updateAvailable;
    [ObservableProperty] private bool _isDownloadingBinaries;
    [ObservableProperty] private int _binaryDownloadPercent;
    [ObservableProperty] private string _binaryDownloadStatus = "";
    [ObservableProperty] private bool _isApplyingUpdate;
    [ObservableProperty] private int _updateDownloadPercent;
    [ObservableProperty] private string _updateDetailStatus = "";
    [ObservableProperty] private bool _hasScrcpyBinaries;

    // Real Bitmaps (Logo + 4 Wallpaper Thumbs + Active Wallpaper + Live Album Cover + Live Phone Widget!)
    [ObservableProperty] private Bitmap? _logoBitmap;
    [ObservableProperty] private Bitmap? _activeWallpaperBitmap;
    [ObservableProperty] private Bitmap? _activeWallpaperMaskBitmap;
    [ObservableProperty] private Bitmap? _wpThumbLogo;
    [ObservableProperty] private Bitmap? _wpThumbRose;
    [ObservableProperty] private Bitmap? _wpThumbFeather;
    [ObservableProperty] private Bitmap? _wpThumbOwl;
    [ObservableProperty] private Bitmap? _nowPlayingCoverBitmap;
    [ObservableProperty] private Bitmap? _livePhoneWidgetBitmap;
    [ObservableProperty] private Bitmap? _quickLookBitmap;
    [ObservableProperty] private string _quickLookTitle = "";
    [ObservableProperty] private bool _quickLookVisible;

    // DeX Wallpaper & Lighting Customization (Restored from v0.5.0-p5!)
    [ObservableProperty] private string _activeWallpaperFile = "dex_wp_logo.png";
    [ObservableProperty] private string _activeWallpaperName = "SyncFrame Glass";
    [ObservableProperty] private double _dexWallpaperDim = 0.22;
    [ObservableProperty] private double _dexGlassLightIntensity = 0.72;
    [ObservableProperty] private bool _dexGlassLightMotion = true;
    [ObservableProperty] private bool _dexGlassFloorReflection = true;
    [ObservableProperty] private bool _globalMusicColorSync = true;
    [ObservableProperty] private IBrush _dexDimOverlayBrush = new SolidColorBrush(Color.FromArgb(56, 0, 0, 0));

    // DeX Taskbar, Sheets, Calendar, Apps Search & Phone Screen State
    [ObservableProperty] private bool _dockAtTop;
    [ObservableProperty] private bool _dexLayoutLocked;
    [ObservableProperty] private bool _dexTaskbarAutoHide;
    [ObservableProperty] private bool _isPhoneScreenBlanked;
    [ObservableProperty] private string _activeDexSheet = "";
    [ObservableProperty] private int _quickSettingsTabIndex;
    [ObservableProperty] private string _appSearchQuery = "";
    [ObservableProperty] private string _dexCalendarMode = "Jalali";
    [ObservableProperty] private string _calendarMonthTitle = "";
    [ObservableProperty] private string _liveClockTime = DateTime.Now.ToString("HH:mm");
    [ObservableProperty] private string _liveClockDate = JalaliCalendarHelper.FormatJalaliShort(DateTime.Now);
    [ObservableProperty] private string _liveJalaliFull = JalaliCalendarHelper.FormatJalaliFull(DateTime.Now);
    [ObservableProperty] private string _liveGregorianFull = JalaliCalendarHelper.FormatGregorianFull(DateTime.Now);
    [ObservableProperty] private string _omniSearchEngineLabel = "G Google";
    [ObservableProperty] private string _omniSearchQuery = "";
    [ObservableProperty] private string _quickReplyDraft = "";

    // All v0.5.0-p5 Core & DeX Settings (Persisted + 2-Way Synced!)
    [ObservableProperty] private string _themeSkin = "Glass";
    [ObservableProperty] private string _glassBackdropStyle = "Acrylic";
    [ObservableProperty] private double _glassOpacity = 0.42;
    [ObservableProperty] private int _glassBlurRadius = 24;
    [ObservableProperty] private string _activeSeedHex = "#38BDF8";
    [ObservableProperty] private string _activeWorkspaceProfile = "Work";
    [ObservableProperty] private string _audioRoute = "PC";
    [ObservableProperty] private string _callAnswerMode = "Phone";
    [ObservableProperty] private string _keyboardMode = "UHID";
    [ObservableProperty] private int _dexAppDpi = 160;
    [ObservableProperty] private bool _deskVdDesktopMode = true;
    [ObservableProperty] private bool _mtkAutoFix = true;
    [ObservableProperty] private bool _thermalGuard = true;
    [ObservableProperty] private bool _useH265 = true;
    [ObservableProperty] private bool _screenOff = true;
    [ObservableProperty] private bool _borderless;
    [ObservableProperty] private bool _winNotifBridge = true;
    [ObservableProperty] private bool _autoClipSync = true;
    [ObservableProperty] private bool _killAdbOnExit = true;
    [ObservableProperty] private bool _magicInputInDex;
    [ObservableProperty] private bool _magicVolumeSlides = true;
    [ObservableProperty] private bool _gamingGamepadUhid;
    [ObservableProperty] private bool _sensitiveClipboardFilter = true;
    [ObservableProperty] private bool _otpAutoClearEnabled = true;
    [ObservableProperty] private string _encryptionMode = "Standard";

    // Wizard, Modals, Bug Reporter, Folders & Cache
    [ObservableProperty] private int _wizardTabIndex;
    [ObservableProperty] private string _manualPairAddr = "";
    [ObservableProperty] private string _manualPairCode = "";
    [ObservableProperty] private string _wizardStatusText = "";
    [ObservableProperty] private string _activeToolModal = "Settings";
    [ObservableProperty] private int _activeSettingsTab;
    [ObservableProperty] private string _bugUserNotes = "";
    [ObservableProperty] private string _bugReportMarkdown = "";
    [ObservableProperty] private string _cacheSummaryText = "";
    [ObservableProperty] private string _sharedFilesSaveFolder = "";
    [ObservableProperty] private string _scansSaveFolder = "";
    [ObservableProperty] private string _audioCacheFolder = "";

    // Privacy Shield & 5-Point Calibration
    [ObservableProperty] private bool _privacyShieldActive;
    [ObservableProperty] private bool _calibrationOverlayVisible;
    [ObservableProperty] private int _calibrationStepIndex = -1;
    [ObservableProperty] private string _calibrationInstruction = "";
    [ObservableProperty] private string _calibrationPositionBadge = "50% , 50%";
    [ObservableProperty] private HorizontalAlignment _calDotHoriz = HorizontalAlignment.Center;
    [ObservableProperty] private VerticalAlignment _calDotVert = VerticalAlignment.Center;
    [ObservableProperty] private bool _magicAbsoluteEnabled;
    [ObservableProperty] private double _magicSensitivity = 1.0;
    [ObservableProperty] private bool _liveInkActive;
    [ObservableProperty] private bool _spotlightDimmerActive;

    // File Explorer & STP/2
    [ObservableProperty] private string _currentRemoteDir = "/sdcard";
    [ObservableProperty] private string _fileSearchQuery = "";
    [ObservableProperty] private PhoneFileDisplayItem? _selectedFile;
    [ObservableProperty] private bool _isCallRinging;
    [ObservableProperty] private string _incomingCallerText = "";
    [ObservableProperty] private bool _isDragHoverActive;
    [ObservableProperty] private int _transferPercent;
    [ObservableProperty] private string _transferStatus = "STP/2 (Port 27190) Ready • Byte-Range Resume + SHA-256";

    // Audio Studio 2.0 (Unified Local NAudio + Live Phone Companion Media!)
    [ObservableProperty] private string _activeEqPresetId = "iem_harman";
    [ObservableProperty] private string _activeEqSummary = "Harman IEM Studio";
    [ObservableProperty] private bool _wasapiExclusiveBitPerfect;
    [ObservableProperty] private bool _isAudioPlaying;
    [ObservableProperty] private bool _isShuffleEnabled;
    [ObservableProperty] private string _repeatMode = "Off";
    [ObservableProperty] private bool _isFocusRunning;
    [ObservableProperty] private string _worldClockText = "";
    [ObservableProperty] private string _dailyQuoteText = "Stay focused, build with clarity.";
    [ObservableProperty] private double _audioPositionSec;
    [ObservableProperty] private double _audioDurationSec = 1.0;
    [ObservableProperty] private string _audioPosLabel = "00:00";
    [ObservableProperty] private string _audioDurLabel = "00:00";
    [ObservableProperty] private double _audioVolumePercent = 85.0;
    [ObservableProperty] private string _audioFormatBadge = "FLAC / WASAPI";
    [ObservableProperty] private double _eqBand0 = 2.0;
    [ObservableProperty] private double _eqBand1 = 2.5;
    [ObservableProperty] private double _eqBand2 = 1.0;
    [ObservableProperty] private double _eqBand3 = -0.5;
    [ObservableProperty] private double _eqBand4 = 0.0;
    [ObservableProperty] private double _eqBand5 = 0.5;
    [ObservableProperty] private double _eqBand6 = 1.5;
    [ObservableProperty] private double _eqBand7 = 2.0;
    [ObservableProperty] private double _eqBand8 = 1.0;
    [ObservableProperty] private double _eqBand9 = 0.5;
    [ObservableProperty] private string _nowPlayingTitle = "SyncFrame Audiophile 2.0";
    [ObservableProperty] private string _nowPlayingArtist = "WASAPI + Live 10-Band EQ";
    [ObservableProperty] private string _activeLyricPrimary = "";
    [ObservableProperty] private string _activeLyricSecondary = "";
    [ObservableProperty] private PhoneAudioTrack? _selectedPhoneTrack;

    // Mirror, Webcam, Dialer & Live Synced Widgets
    [ObservableProperty] private string _cameraFacing = "front";
    [ObservableProperty] private string _cameraResolution = "1920x1080";
    [ObservableProperty] private bool _recordMkvEnabled;
    [ObservableProperty] private string _dialerNumber = "";
    [ObservableProperty] private string _quickNoteText = "";
    [ObservableProperty] private string _todoDraft = "";
    [ObservableProperty] private string _focusTimerLabel = "25:00";
    [ObservableProperty] private string _superHubDraft = "";
    [ObservableProperty] private string _telemetrySummary = "";
    [ObservableProperty] private string _pcRamDisplay = "--%";
    [ObservableProperty] private int _phoneBatteryLevel = 96;
    [ObservableProperty] private string _phoneTempText = "28.0°C";
    [ObservableProperty] private int _phoneVolumeLevel = 10;
    [ObservableProperty] private int _phoneVolumeMax = 15;

    // Observable Collections
    public ObservableCollection<AdbDeviceInfo> Devices { get; } = [];
    public ObservableCollection<PhoneFileDisplayItem> Files { get; } = [];
    public ObservableCollection<RecentPhotoDisplayItem> RecentPhotos { get; } = [];
    public ObservableCollection<PhoneAudioTrack> PhoneTracks { get; } = [];
    public ObservableCollection<PhoneAppDisplayItem> FilteredPhoneApps { get; } = [];
    public ObservableCollection<CompanionNotificationItem> LiveNotifications { get; } = [];
    public ObservableCollection<CompanionWidgetEntry> PhoneWidgetsCatalog { get; } = [];
    public ObservableCollection<DexWidgetToggleItem> BuiltInWidgetToggles { get; } = [];
    public ObservableCollection<JalaliCalendarHelper.CalendarDayCell> CalendarCells { get; } = [];
    public ObservableCollection<SuperHubItem> SuperHubItems { get; } = [];
    public ObservableCollection<ClipboardActionChip> ClipboardChips { get; } = [];
    public ObservableCollection<string> TodoItems { get; } = [];
    public ObservableCollection<WidgetPluginManifest> LoadedWidgetPlugins { get; } = [];

    // Computed States (Active highlights, Sun/Moon, Cover, Play/Pause, Sheet Alignment, Widget Visibility)
    public bool NeedsScrcpyBinaries => !HasScrcpyBinaries;
    public bool IsMaterialSkin => string.Equals(ThemeSkin, "Material", StringComparison.OrdinalIgnoreCase);
    public bool IsGlassSkin => !IsMaterialSkin;
    public bool HasNowPlayingCover => NowPlayingCoverBitmap is not null;
    public bool HasLivePhoneWidget => LivePhoneWidgetBitmap is not null;
    public string PlayPauseIconKey => IsAudioPlaying ? "Pause" : "Play";
    public string ScreenPowerIconKey => IsPhoneScreenBlanked ? "ScreenOn" : "ScreenOff";
    public double WallpaperGlowOpacity => DexGlassLightMotion ? Math.Clamp(DexGlassLightIntensity, 0.0, 1.0) : 0.0;

    public bool IsStyleAcrylic => GlassBackdropStyle == "Acrylic";
    public bool IsStyleMica => GlassBackdropStyle == "Mica";
    public bool IsStyleBlur => GlassBackdropStyle == "Blur";
    public bool IsStyleCrystal => GlassBackdropStyle == "Crystal";

    public bool IsSeedCyan => string.Equals(ActiveSeedHex, "#38BDF8", StringComparison.OrdinalIgnoreCase);
    public bool IsSeedViolet => string.Equals(ActiveSeedHex, "#A855F7", StringComparison.OrdinalIgnoreCase);
    public bool IsSeedEmerald => string.Equals(ActiveSeedHex, "#10B981", StringComparison.OrdinalIgnoreCase);
    public bool IsSeedAmber => string.Equals(ActiveSeedHex, "#F59E0B", StringComparison.OrdinalIgnoreCase);
    public bool IsSeedRose => string.Equals(ActiveSeedHex, "#F43F5E", StringComparison.OrdinalIgnoreCase);

    public bool IsWpLogo => ActiveWallpaperFile.Contains("logo", StringComparison.OrdinalIgnoreCase);
    public bool IsWpRose => ActiveWallpaperFile.Contains("rose", StringComparison.OrdinalIgnoreCase);
    public bool IsWpFeather => ActiveWallpaperFile.Contains("feather", StringComparison.OrdinalIgnoreCase);
    public bool IsWpOwl => ActiveWallpaperFile.Contains("owl", StringComparison.OrdinalIgnoreCase);

    public bool IsEqFlat => ActiveEqPresetId == "flat";
    public bool IsEqIem => ActiveEqPresetId == "iem_harman";
    public bool IsEqVocal => ActiveEqPresetId == "vocal_persian";
    public bool IsEqBass => ActiveEqPresetId == "deep_bass";
    public bool IsEqNight => ActiveEqPresetId == "late_night";

    public bool IsProfWork => ActiveWorkspaceProfile == "Work";
    public bool IsProfGaming => ActiveWorkspaceProfile == "Gaming";
    public bool IsProfMedia => ActiveWorkspaceProfile == "Media";

    public bool IsAudioPc => AudioRoute == "PC";
    public bool IsAudioPhone => AudioRoute == "Phone";
    public bool IsAudioBoth => AudioRoute == "Both";
    public bool IsCallPhone => CallAnswerMode != "PC";
    public bool IsCallPc => CallAnswerMode == "PC";
    public bool IsKbUhid => KeyboardMode != "SDK";
    public bool IsKbSdk => KeyboardMode == "SDK";
    public bool IsCalJalali => DexCalendarMode != "Gregorian";
    public bool IsCalGregorian => DexCalendarMode == "Gregorian";
    public bool IsQsTab0 => QuickSettingsTabIndex == 0;
    public bool IsQsTab1 => QuickSettingsTabIndex == 1;
    public bool IsEncStandard => EncryptionMode != "StrictVault";
    public bool IsEncVault => EncryptionMode == "StrictVault";

    // Widget Visibility Flags (Driven by the 21-Widget Studio!)
    private bool IsWidgetOn(string key) => BuiltInWidgetToggles.FirstOrDefault(w => w.Key == key)?.IsEnabled ?? true;
    public bool ShowWidgetClock => IsWidgetOn("AnalogClock") || IsWidgetOn("DigitalStatus");
    public bool ShowWidgetBattery => IsWidgetOn("BatteryRing") || IsWidgetOn("PcMonitor");
    public bool ShowWidgetMusic => IsWidgetOn("MusicCard") || IsWidgetOn("MusicSquare");
    public bool ShowWidgetTodo => IsWidgetOn("TodoList") || IsWidgetOn("FocusTimer");
    public bool ShowWidgetNotes => IsWidgetOn("QuickNotes");
    public bool ShowWidgetCalendar => IsWidgetOn("Calendar");
    public bool ShowWidgetWorldClock => IsWidgetOn("WorldClock");
    public bool ShowWidgetQuote => IsWidgetOn("DailyQuote");
    public bool HasLoadedPlugins => LoadedWidgetPlugins.Count > 0;

    // DeX Sheets (All 7 Restored!)
    public bool IsSheetApps => ActiveDexSheet == "Apps";
    public bool IsSheetWallpapers => ActiveDexSheet == "Wallpapers";
    public bool IsSheetWidgets => ActiveDexSheet == "Widgets";
    public bool IsSheetDynamicHub => ActiveDexSheet == "DynamicHub";
    public bool IsSheetSuperHub => ActiveDexSheet == "SuperHub";
    public bool IsSheetQuickSettings => ActiveDexSheet == "QuickSettings";
    public bool IsSheetCalendar => ActiveDexSheet == "CalendarClock";
    public bool HasOpenDexSheet => !string.IsNullOrEmpty(ActiveDexSheet);

    public HorizontalAlignment DexSheetHorizAlign => ActiveDexSheet switch
    {
        "Apps" or "Wallpapers" or "Widgets" => HorizontalAlignment.Left,
        "QuickSettings" or "CalendarClock" => HorizontalAlignment.Right,
        _ => HorizontalAlignment.Center
    };
    public VerticalAlignment DexDockVertAlign => DockAtTop ? VerticalAlignment.Top : VerticalAlignment.Bottom;
    public VerticalAlignment DexSheetVertAlign => DockAtTop ? VerticalAlignment.Top : VerticalAlignment.Bottom;
    public Avalonia.Thickness DexDockMargin => DockAtTop ? new(16, 14, 16, 0) : new(16, 0, 16, 14);
    public Avalonia.Thickness DexSheetMargin => DockAtTop ? new(18, 74, 18, 0) : new(18, 0, 18, 74);
    public Avalonia.Thickness DexCanvasMargin => DockAtTop ? new(22, 82, 22, 22) : new(22, 22, 22, 82);

    public bool IsWizTab0 => WizardTabIndex == 0;
    public bool IsWizTab1 => WizardTabIndex == 1;
    public bool IsWizTab2 => WizardTabIndex == 2;
    public bool IsModalAudio => ActiveToolModal == "Audio";
    public bool IsModalFiles => ActiveToolModal == "Files";
    public bool IsModalMirrorWebcam => ActiveToolModal == "MirrorWebcam";
    public bool IsModalMagic => ActiveToolModal == "Magic";
    public bool IsModalSettings => ActiveToolModal == "Settings";
    public bool IsModalBugReport => ActiveToolModal == "BugReport";
    public bool IsModalUpdater => ActiveToolModal == "Updater";
    public bool IsSettingsTab0 => ActiveSettingsTab == 0;
    public bool IsSettingsTab1 => ActiveSettingsTab == 1;
    public bool IsSettingsTab2 => ActiveSettingsTab == 2;
    public bool IsSettingsTab3 => ActiveSettingsTab == 3;
    public bool IsSettingsTab4 => ActiveSettingsTab == 4;

    // 100% Unified Localized Properties
    private string S(string key) => AppStrings.Get(IsFa, key);
    public string TSubtitle => S("Subtitle");
    public string TLangBtn => S("LangBtn");
    public string TIpPlaceholder => S("IpPlaceholder");
    public string TConnectBtn => S("ConnectBtn");
    public string TFirstTimeGuide => S("FirstTimeGuide");
    public string TBinMissing => S("BinMissing");
    public string TDownloadBtn => S("DownloadBtn");
    public string TDexTitle => S("DexTitle");
    public string TDexSub => S("DexSub");
    public string TMirrorTitle => S("MirrorTitle");
    public string TMirrorSub => S("MirrorSub");
    public string TAudioTitle => S("AudioTitle");
    public string TAudioSub => S("AudioSub");
    public string TFilesTitle => S("FilesTitle");
    public string TFilesSub => S("FilesSub");
    public string TWebcamTitle => S("WebcamTitle");
    public string TWebcamSub => S("WebcamSub");
    public string TMagicTitle => S("MagicTitle");
    public string TMagicSub => S("MagicSub");
    public string TWizTitle => S("WizTitle");
    public string TWizSub => S("WizSub");
    public string TWizTab0 => S("WizTab0");
    public string TWizTab1 => S("WizTab1");
    public string TWizTab2 => S("WizTab2");
    public string TWizStep1 => S("WizStep1");
    public string TWizStep2 => S("WizStep2");
    public string TWizStep3 => S("WizStep3");
    public string TWizEnableWifiBtn => S("WizEnableWifiBtn");
    public string TWizQrHint => S("WizQrHint");
    public string TWizPairHint => S("WizPairHint");
    public string TWizPairBtn => S("WizPairBtn");
    public string TWizMdnsBtn => S("WizMdnsBtn");
    public string TWizRunDoctor => S("WizRunDoctor");
    public string TSetTab0 => S("SetTab0");
    public string TSetTab1 => S("SetTab1");
    public string TSetTab2 => S("SetTab2");
    public string TSetTab3 => S("SetTab3");
    public string TSetTab4 => S("SetTab4");
    public string TSetSkinHdr => S("SetSkinHdr");
    public string TSetGlassSkin => S("SetGlassSkin");
    public string TSetMatSkin => S("SetMatSkin");
    public string TSetOpacityLbl => $"{S("SetOpacityLbl")}: {Math.Round(GlassOpacity * 100)}%";
    public string TSetAccentHdr => S("SetAccentHdr");
    public string TSetWallpaperHdr => S("SetWallpaperHdr");
    public string TSetFoldersHdr => S("SetFoldersHdr");
    public string TSetDownloadsLbl => S("SetDownloadsLbl");
    public string TSetScansLbl => S("SetScansLbl");
    public string TSetAudioCacheLbl => S("SetAudioCacheLbl");
    public string TSetBrowseBtn => S("SetBrowseBtn");
    public string TSetResetBtn => S("SetResetBtn");
    public string TSetCacheHdr => S("SetCacheHdr");
    public string TSetCleanCacheBtn => S("SetCleanCacheBtn");
    public string TSetRefreshCacheBtn => S("SetRefreshCacheBtn");
    public string TAudOpenLocal => S("AudOpenLocal");
    public string TAudScanPhone => S("AudScanPhone");
    public string TAudStreamBridge => S("AudStreamBridge");
    public string TAudWasapiEx => S("AudWasapiEx");
    public string TAudEqHdr => S("AudEqHdr");
    public string TAudCoverModeBtn => S("AudCoverModeBtn");
    public string TAudCapsuleModeBtn => S("AudCapsuleModeBtn");
    public string TFileSearchPh => S("FileSearchPh");
    public string TFileDownload => S("FileDownload");
    public string TFileUpload => S("FileUpload");
    public string TFileQuickLook => S("FileQuickLook");
    public string TFileShareApp => S("FileShareApp");
    public string TFileOpenPcDl => S("FileOpenPcDl");
    public string TMirStart => S("MirStart");
    public string TCamStart => S("CamStart");
    public string TStopBtn => S("StopBtn");
    public string TDialPh => S("DialPh");
    public string TDialBtn => S("DialBtn");
    public string TOpenScansBtn => S("OpenScansBtn");
    public string TMagCalBtn => S("MagCalBtn");
    public string TMagInkBtn => S("MagInkBtn");
    public string TMagSpotBtn => S("MagSpotBtn");
    public string TBugTitle => S("BugTitle");
    public string TBugNotesPh => S("BugNotesPh");
    public string TBugCopyBtn => S("BugCopyBtn");
    public string TBugSaveBtn => S("BugSaveBtn");
    public string TBugGitHubBtn => S("BugGitHubBtn");
    public string TUpdTitle => S("UpdTitle");
    public string TUpdAutoBtn => S("UpdAutoBtn");
    public string TUpdBrowseZipBtn => S("UpdBrowseZipBtn");
    public string TUpdCheckBtn => S("UpdCheckBtn");
    public string TDexApps => S("DexApps");
    public string TDexWallpapers => S("DexWallpapers");
    public string TDexWidgetsBtn => S("DexWidgetsBtn");
    public string TDexWidgetsHdr => S("DexWidgetsHdr");
    public string TDexDynamicHubHdr => S("DexDynamicHubHdr");
    public string TDexCalendarHdr => S("DexCalendarHdr");
    public string TDexQuickSettings => S("DexQuickSettings");
    public string TDexSuperHub => S("DexSuperHub");
    public string TDexDockToggle => S("DexDockToggle");
    public string TDexSearchPh => S("DexSearchPh");
    public string TDexAppSearchPh => S("DexAppSearchPh");
    public string TDexPhoneAppsHdr => S("DexPhoneAppsHdr");
    public string TDexLoadAppsBtn => S("DexLoadAppsBtn");
    public string TDexLaunchFullBtn => S("DexLaunchFullBtn");
    public string TDexScreenBlankBtn => S("DexScreenBlankBtn");
    public string TDexClose => S("DexClose");
    public string TDexWpDimLbl => $"{S("DexWpDimLbl")}: {Math.Round(DexWallpaperDim * 100)}%";
    public string TDexWpGlowLbl => $"{S("DexWpGlowLbl")}: {Math.Round(DexGlassLightIntensity * 100)}%";
    public string TDexWpMotionLbl => S("DexWpMotionLbl");
    public string TDexWpReflectLbl => S("DexWpReflectLbl");
    public string TDexMusicSyncLbl => S("DexMusicSyncLbl");
    public string TDexQsTab0 => S("DexQsTab0");
    public string TDexQsTab1 => S("DexQsTab1");
    public string TDexFindPhoneBtn => S("DexFindPhoneBtn");
    public string TDexLayoutLockLbl => S("DexLayoutLockLbl");
    public string TDexAutoHideLbl => S("DexAutoHideLbl");
    public string TDexAudioRouteHdr => S("DexAudioRouteHdr");
    public string TDexCallRouteHdr => S("DexCallRouteHdr");
    public string TDexDpiHdr => $"{S("DexDpiHdr")}: {DexAppDpi} DPI";
    public string TDexKbHdr => S("DexKbHdr");
    public string TNotifReplyPh => S("NotifReplyPh");
    public string TCallIncoming => S("CallIncoming");
    public string TCallAnswer => S("CallAnswer");
    public string TCallDecline => S("CallDecline");
    public string TFileRecentPhotosHdr => S("FileRecentPhotosHdr");
    public string TFileDragOutBtn => S("FileDragOutBtn");
    public string TFileDropHint => S("FileDropHint");
    public string TDexPhoneWidgetsHdr => S("DexPhoneWidgetsHdr");
    public string TAudDropHint => S("AudDropHint");
    public string TAudShuffle => S("AudShuffle");
    public string TAudRepeat => $"{S("AudRepeat")}: {RepeatMode}";
    public string TAudFetchLyrics => S("AudFetchLyrics");
    public string TMirNavHdr => S("MirNavHdr");
    public string TMirBack => S("MirBack");
    public string TMirHome => S("MirHome");
    public string TMirRecents => S("MirRecents");
    public string TMirScreenshot => S("MirScreenshot");
    public string TDexPhoneVolHdr => $"{S("DexPhoneVolHdr")}: {PhoneVolumeLevel}/{PhoneVolumeMax}";
    public string TDexPluginsHdr => S("DexPluginsHdr");
    public bool HasRecentPhotos => RecentPhotos.Count > 0;

    public MainWindowViewModel(bool startNetworkListeners = true)
    {
        _enableBackgroundTimers = startNetworkListeners;
        _suppressSave = true;

        _jobGuard = new WindowsProcessJobGuard();
        _inputInjector = new WindowsInputInjector();
        _systemService = new WindowsSystemService();
        _audioPlayer = new WindowsAudioPlayer();
        _dragOut = new WindowsVirtualDragOutBridge();

        Core = new EventDrivenCoreEngine("#38BDF8");
        _adbMgr = new AdbProcessManager(Core.Adb);
        _scrcpyHost = new WindowsScrcpyHost(_jobGuard);
        _dexAudioHost = new WindowsScrcpyHost(_jobGuard);
        _bridgeServer = new CompanionBridgeServer(27189);
        _audioLib = new PhoneAudioLibraryService(Core.Adb);
        _displayPower = new DisplayPowerService(Core.Adb);
        _clipCoordinator = new ClipboardSyncCoordinator();

        string appRoot = WindowsScrcpyHost.ResolveAppRoot(AppContext.BaseDirectory);
        _assetsDir = Path.Combine(appRoot, "app", "assets");
        _pluginsDir = Path.Combine(appRoot, "app", "plugins", "widgets");
        _lyricsCacheDir = Path.Combine(ConfigStore.GetDataRoot(), "lyrics_cache");

        // Load Persistent User Config (use clean default in headless test mode so tests are 100% deterministic!)
        var saved = startNetworkListeners ? ConfigStore.Load() : new PersistedAppConfig();
        IsFa = !string.Equals(saved.Lang, "EN", StringComparison.OrdinalIgnoreCase);
        UiFlowDirection = IsFa ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        ThemeSkin = saved.ThemeSkin;
        GlassOpacity = Math.Clamp(saved.GlassOpacity, 0.15, 1.0);
        GlassBlurRadius = Math.Clamp(saved.GlassBlurRadius, 0, 36);
        GlassBackdropStyle = saved.GlassBackdropStyle;
        ActiveSeedHex = saved.AccentSeedHex;
        ActiveWallpaperFile = saved.DexWallpaper;
        DexWallpaperDim = Math.Clamp(saved.DexWallpaperDim, 0.0, 0.85);
        DexGlassLightIntensity = Math.Clamp(saved.DexGlassLightIntensity, 0.0, 1.0);
        DexGlassLightMotion = saved.DexGlassLightMotion;
        DexGlassFloorReflection = saved.DexGlassFloorReflection;
        GlobalMusicColorSync = saved.GlobalMusicColorSync;
        DockAtTop = saved.DockAtTop;
        DexLayoutLocked = saved.DexLayoutLocked;
        DexTaskbarAutoHide = saved.DexTaskbarAutoHide;
        DexCalendarMode = saved.DexCalendarMode;
        DexAppDpi = Math.Clamp(saved.DexAppDpi, 120, 240);
        DeskVdDesktopMode = saved.DeskVdDesktopMode;
        MtkAutoFix = saved.MtkAutoFix;
        ThermalGuard = saved.ThermalGuard;
        UseH265 = saved.UseH265;
        ScreenOff = saved.ScreenOff;
        Borderless = saved.Borderless;
        WinNotifBridge = saved.WinNotifBridge;
        AutoClipSync = saved.AutoClipSync;
        KillAdbOnExit = saved.KillAdbOnExit;
        MagicInputInDex = saved.MagicInputInDex;
        MagicVolumeSlides = saved.MagicVolumeSlides;
        GamingGamepadUhid = saved.GamingGamepadUhid;
        SensitiveClipboardFilter = saved.SensitiveClipboardFilter;
        OtpAutoClearEnabled = saved.OtpAutoClearSec > 0;
        EncryptionMode = saved.EncryptionMode;
        AudioRoute = saved.AudioRoute;
        CallAnswerMode = saved.CallAnswerMode;
        KeyboardMode = saved.KeyboardMode;
        ActiveWorkspaceProfile = saved.ActiveWorkspaceProfile;
        ConnectionTargetInput = saved.LastConnectedTarget;
        MagicSensitivity = saved.MagicSensitivity;
        ActiveEqPresetId = saved.ActiveEqPresetId;
        WasapiExclusiveBitPerfect = saved.WasapiExclusiveBitPerfect;
        AudioVolumePercent = Math.Clamp(saved.AudioVolumePercent, 0, 100);
        SharedFilesSaveFolder = string.IsNullOrWhiteSpace(saved.DownloadsFolder) ? _systemService.GetDownloadsDirectory() : saved.DownloadsFolder;
        ScansSaveFolder = string.IsNullOrWhiteSpace(saved.ScansFolder) ? _systemService.GetScansDirectory() : saved.ScansFolder;
        AudioCacheFolder = string.IsNullOrWhiteSpace(saved.AudioCacheFolder) ? ConfigStore.GetDefaultAudioCacheDir() : saved.AudioCacheFolder;

        if (!string.IsNullOrWhiteSpace(saved.MonitorCalibrationProfilesJson))
            Core.MagicHomography.LoadProfilesJson(saved.MonitorCalibrationProfilesJson);

        InitAll21WidgetToggles(saved.EnabledWidgets);

        _audioPlayer.Volume = (float)(AudioVolumePercent / 100.0);
        _audioPlayer.WasapiExclusive = WasapiExclusiveBitPerfect;
        ApplyEqPresetValues(ActiveEqPresetId);

        HasScrcpyBinaries = _adbMgr.HasRequiredBinaries;
        _transferEngine = new ChunkedTransferEngine(SharedFilesSaveFolder, ChunkedTransferEngine.DefaultDataPort);
        Core.AttachBridgeAndTransfer(_bridgeServer, _transferEngine);

        // Wire ALL Full-Parity Companion Events Safely onto UI Thread!
        Core.LockPcRequested += () => _systemService.LockWorkstation();
        Core.StateChanged += s => RunOnUi(() => ApplyCoreStateOnUi(s));
        _bridgeServer.MagicInputReceived += HandleMagicInput;

        _bridgeServer.MediaStateReceived += ms => RunOnUi(() => OnCompanionMediaReceived(ms));
        _bridgeServer.AppsIconsBatchReceived += batch => RunOnUi(() => OnCompanionAppsIconsReceived(batch));
        _bridgeServer.NotificationsReceived += notifs => RunOnUi(() =>
        {
            LiveNotifications.Clear();
            foreach (var n in notifs) LiveNotifications.Add(n);
        });
        _bridgeServer.PhoneClipboardReceived += txt =>
        {
            _clipCoordinator.ProcessIncomingText(txt, SensitiveClipboardFilter, OtpAutoClearEnabled ? 60 : 0, out _);
        };
        _bridgeServer.PhoneVolumeChanged += (lvl, max) => RunOnUi(() => { PhoneVolumeLevel = lvl; PhoneVolumeMax = Math.Max(1, max); });
        _bridgeServer.MonetPaletteReceived += hex => RunOnUi(() => { if (GlobalMusicColorSync) SelectSeedColor(hex); });
        _bridgeServer.SessionKeyEstablished += sessionKey => { _ = _bridgeServer.SendConfigSyncHelloAsync(Core.ConfigSync); };

        _bridgeServer.CallStateReceived += call => RunOnUi(() =>
        {
            bool ringing = string.Equals(call.State, "RINGING", StringComparison.OrdinalIgnoreCase);
            IsCallRinging = ringing;
            IncomingCallerText = string.IsNullOrWhiteSpace(call.Caller) ? call.Number : call.Caller;
            if (ringing) StatusBanner = $"{TCallIncoming}: {IncomingCallerText}";
        });

        _bridgeServer.WidgetsCatalogReceived += (list, append) => RunOnUi(() =>
        {
            if (!append) PhoneWidgetsCatalog.Clear();
            foreach (var w in list)
            {
                if (!PhoneWidgetsCatalog.Any(x => string.Equals(x.Provider, w.Provider, StringComparison.OrdinalIgnoreCase)))
                    PhoneWidgetsCatalog.Add(w);
            }
        });

        _bridgeServer.ThumbsBatchReceived += map => RunOnUi(() =>
        {
            foreach (var (path, png) in map)
            {
                try { using var ms = new MemoryStream(png); _fileThumbsCache[path] = new Bitmap(ms); } catch { }
            }
            ApplyFileFilter();
        });

        _bridgeServer.RecentPhotosReceived += list => RunOnUi(() =>
        {
            RecentPhotos.Clear();
            foreach (var p in list)
            {
                Bitmap? bmp = null;
                if (p.ThumbBytes is { Length: > 32 })
                {
                    try { using var ms = new MemoryStream(p.ThumbBytes); bmp = new Bitmap(ms); } catch { }
                }
                RecentPhotos.Add(new RecentPhotoDisplayItem(p.RemotePath, p.FileName, p.SizeBytes, bmp));
            }
            OnPropertyChanged(nameof(HasRecentPhotos));
        });

        _bridgeServer.ShareToPcReceived += payload => _ = HandleIncomingPhoneShareAsync(payload);
        _bridgeServer.ScrcpyDropFileReceived += fileName => RunOnUi(() =>
        {
            StatusBanner = IsFa ? $"✓ فایل {fileName} به گوشی منتقل شد" : $"✓ Dropped {fileName} onto phone";
        });
        _bridgeServer.WidgetFrameReceived += (wid, png) => RunOnUi(() =>
        {
            try { using var ms = new MemoryStream(png); LivePhoneWidgetBitmap = new Bitmap(ms); OnPropertyChanged(nameof(HasLivePhoneWidget)); } catch { }
        });

        _transferEngine.ProgressChanged += p => RunOnUi(() =>
        {
            TransferPercent = p.Percent;
            TransferStatus = $"STP/2: {p.Percent}% ({p.MegaBytesPerSec:F1} MB/s)";
        });
        _transferEngine.FileReceived += r => RunOnUi(() =>
        {
            TransferPercent = 100;
            TransferStatus = $"✓ {r.FileName} (SHA-256 ✓{(r.WasResumed ? " • Resumed" : "")})";
            Core.SuperHub.Add("file", r.FileName, r.SavedPath, "Phone");
            RefreshSuperHubCollection();
        LoadWidgetPluginsFromDisk();
        UpdateWorldClock();
        });
        _audioPlayer.PlaybackCompleted += () => RunOnUi(() => { IsAudioPlaying = false; PlayNextPhoneTrack(); });
        _clipCoordinator.SafeTextReceived += (txt, chips) => RunOnUi(() =>
        {
            if (AutoClipSync && !_systemService.IsClipboardMarkedPrivate())
                _systemService.SetClipboardText(txt);
            ClipboardChips.Clear();
            foreach (var c in chips) ClipboardChips.Add(c);
        });
        _clipCoordinator.OtpClipboardExpired += () => RunOnUi(() =>
        {
            _systemService.ClearClipboard();
            AppLogger.Info("Clipboard", "Auto-cleared copied OTP from Windows clipboard after 60s");
            StatusBanner = IsFa ? "✓ کد OTP برای امنیت از کلیپ‌بورد پاک شد" : "✓ Copied OTP auto-cleared from clipboard";
        });

        if (startNetworkListeners)
        {
            try { _bridgeServer.Start(); } catch (Exception ex) { AppLogger.Exception("BridgeStart", ex); }
            try { _transferEngine.Start(); } catch (Exception ex) { AppLogger.Exception("STP2Start", ex); }

            _uiTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
            _uiTimer.Tick += (_, _) => OnUiTick();
            _uiTimer.Start();
        }

        LocalLanIp = AdbProcessManager.GetLocalLanIpv4Address();
        var ticket = QrCodeEncoder.CreateDirectPairingTicket(LocalLanIp, _bridgeServer.LocalFingerprint, 27189, 27190);
        PairingQrUri = ticket.QrPayload;
        SixDigitSas = ticket.SixDigitSas;

        ConnectionBadge = S("Standby");
        StatusBanner = IsFa ? "آماده اتصال • USB، Wi-Fi و QR فعال" : "Ready • USB, Wi-Fi & QR active";
        ActiveLyricPrimary = S("AudNoTrack");
        HealthDoctorSummary = IsFa ? "آماده بررسی وضعیت اتصال و مجوزهای گوشی" : "Ready to check ADB, scrcpy 5.2 & phone permissions";

        UpdateDimBrush();
        RebuildCalendarMonthGrid();
        LoadAssetBitmaps();
        ApplyThemeResourcesOnUi();
        RefreshCacheSummary();
        RefreshPcTelemetry();
        RefreshSuperHubCollection();
        _suppressSave = false;

        if (startNetworkListeners)
            _ = StartupAutoTasksAsync();
    }

    private void InitAll21WidgetToggles(List<string>? enabledList)
    {
        var enabledSet = new HashSet<string>(enabledList ?? ["AnalogClock", "Calendar", "BatteryRing", "MusicCard", "TodoList", "FocusTimer"], StringComparer.OrdinalIgnoreCase);
        (string Key, string Label)[] all21 =
        [
            ("AnalogClock", "Analog Clock"), ("DigitalStatus", "Digital Clock & Status"), ("Calendar", "Jalali / Gregorian Calendar"),
            ("BatteryRing", "Phone Battery & Thermal Ring"), ("PcMonitor", "Live PC RAM / CPU Monitor"), ("MusicCard", "Live Music & Lyrics Card"),
            ("MusicSquare", "Compact Album Art Square"), ("TodoList", "To-Do Checklist"), ("FocusTimer", "Pomodoro Focus Timer"),
            ("QuickNotes", "Sticky Quick Notes"), ("ClipboardHistory", "Clipboard & OTP History"), ("QuickLauncher", "Quick App Launcher"),
            ("QuickToggles", "Phone Quick Toggles"), ("SearchGoogle", "Google Search Bar"), ("SearchAI", "AI Assistant Search"),
            ("DeviceStorage", "Phone Storage Gauge"), ("PhotoFrame", "Gallery Photo Frame"), ("QuickCalc", "Quick Calculator"),
            ("WorldClock", "World Clock"), ("DailyQuote", "Daily Inspiration Quote"), ("SmartStack", "Smart Dynamic Stack"),
        ];

        BuiltInWidgetToggles.Clear();
        foreach (var (k, lbl) in all21)
        {
            BuiltInWidgetToggles.Add(new DexWidgetToggleItem(k, lbl, enabledSet.Contains(k), () =>
            {
                OnPropertyChanged(nameof(ShowWidgetClock));
                OnPropertyChanged(nameof(ShowWidgetBattery));
                OnPropertyChanged(nameof(ShowWidgetMusic));
                OnPropertyChanged(nameof(ShowWidgetTodo));
                OnPropertyChanged(nameof(ShowWidgetNotes));
                OnPropertyChanged(nameof(ShowWidgetCalendar));
                OnPropertyChanged(nameof(ShowWidgetWorldClock));
                OnPropertyChanged(nameof(ShowWidgetQuote));
                PersistConfigNow();
            }));
        }
    }

    private static void RunOnUi(Action action)
    {
        if (Dispatcher.UIThread.CheckAccess())
        {
            try { action(); } catch (Exception ex) { AppLogger.Exception("UiAction", ex); }
        }
        else
        {
            Dispatcher.UIThread.Post(() => { try { action(); } catch (Exception ex) { AppLogger.Exception("UiPost", ex); } });
        }
    }

    private void PersistConfigNow()
    {
        if (_suppressSave || !_enableBackgroundTimers) return;
        var cfg = new PersistedAppConfig
        {
            Lang = IsFa ? "FA" : "EN",
            ThemeSkin = ThemeSkin,
            GlassOpacity = Math.Round(GlassOpacity, 2),
            GlassBlurRadius = GlassBlurRadius,
            GlassBackdropStyle = GlassBackdropStyle,
            AccentSeedHex = ActiveSeedHex,
            DexWallpaper = ActiveWallpaperFile,
            DexWallpaperDim = Math.Round(DexWallpaperDim, 2),
            DexGlassLightIntensity = Math.Round(DexGlassLightIntensity, 2),
            DexGlassLightMotion = DexGlassLightMotion,
            DexGlassFloorReflection = DexGlassFloorReflection,
            GlobalMusicColorSync = GlobalMusicColorSync,
            DockAtTop = DockAtTop,
            DexLayoutLocked = DexLayoutLocked,
            DexTaskbarAutoHide = DexTaskbarAutoHide,
            DexCalendarMode = DexCalendarMode,
            DexAppDpi = DexAppDpi,
            DeskVdDesktopMode = DeskVdDesktopMode,
            MtkAutoFix = MtkAutoFix,
            ThermalGuard = ThermalGuard,
            UseH265 = UseH265,
            ScreenOff = ScreenOff,
            Borderless = Borderless,
            WinNotifBridge = WinNotifBridge,
            AutoClipSync = AutoClipSync,
            KillAdbOnExit = KillAdbOnExit,
            MagicInputInDex = MagicInputInDex,
            MagicVolumeSlides = MagicVolumeSlides,
            GamingGamepadUhid = GamingGamepadUhid,
            SensitiveClipboardFilter = SensitiveClipboardFilter,
            OtpAutoClearSec = OtpAutoClearEnabled ? 60 : 0,
            EncryptionMode = EncryptionMode,
            AudioRoute = AudioRoute,
            CallAnswerMode = CallAnswerMode,
            KeyboardMode = KeyboardMode,
            ActiveWorkspaceProfile = ActiveWorkspaceProfile,
            LastConnectedTarget = ConnectionTargetInput,
            MagicSensitivity = MagicSensitivity,
            ActiveEqPresetId = ActiveEqPresetId,
            WasapiExclusiveBitPerfect = WasapiExclusiveBitPerfect,
            AudioVolumePercent = AudioVolumePercent,
            DownloadsFolder = SharedFilesSaveFolder,
            ScansFolder = ScansSaveFolder,
            AudioCacheFolder = AudioCacheFolder,
            MonitorCalibrationProfilesJson = Core.MagicHomography.SerializeProfilesJson(),
            EnabledWidgets = BuiltInWidgetToggles.Where(w => w.IsEnabled).Select(w => w.Key).ToList()
        };
        Task.Run(() => ConfigStore.SaveAtomic(cfg));
    }

    // -----------------------------------------------------------------
    // Property Change Hooks (ZERO CS8826 Warnings — all use `double value`!)
    // -----------------------------------------------------------------
    partial void OnIsFaChanged(bool value) { UiFlowDirection = value ? FlowDirection.RightToLeft : FlowDirection.LeftToRight; OnPropertyChanged(string.Empty); PersistConfigNow(); }
    partial void OnHasScrcpyBinariesChanged(bool value) => OnPropertyChanged(nameof(NeedsScrcpyBinaries));
    partial void OnFileSearchQueryChanged(string value) => ApplyFileFilter();
    partial void OnAppSearchQueryChanged(string value) => ApplyPhoneAppsFilter();
    partial void OnBugUserNotesChanged(string value) => RefreshBugReportMarkdown();
    partial void OnIsAudioPlayingChanged(bool value) => OnPropertyChanged(nameof(PlayPauseIconKey));
    partial void OnIsPhoneScreenBlankedChanged(bool value) => OnPropertyChanged(nameof(ScreenPowerIconKey));
    partial void OnNowPlayingCoverBitmapChanged(Bitmap? value) => OnPropertyChanged(nameof(HasNowPlayingCover));
    partial void OnWizardTabIndexChanged(int value) { OnPropertyChanged(nameof(IsWizTab0)); OnPropertyChanged(nameof(IsWizTab1)); OnPropertyChanged(nameof(IsWizTab2)); }
    partial void OnQuickSettingsTabIndexChanged(int value) { OnPropertyChanged(nameof(IsQsTab0)); OnPropertyChanged(nameof(IsQsTab1)); }
    partial void OnActiveSettingsTabChanged(int value) { OnPropertyChanged(nameof(IsSettingsTab0)); OnPropertyChanged(nameof(IsSettingsTab1)); OnPropertyChanged(nameof(IsSettingsTab2)); OnPropertyChanged(nameof(IsSettingsTab3)); OnPropertyChanged(nameof(IsSettingsTab4)); }
    partial void OnActiveToolModalChanged(string value) { OnPropertyChanged(nameof(IsModalAudio)); OnPropertyChanged(nameof(IsModalFiles)); OnPropertyChanged(nameof(IsModalMirrorWebcam)); OnPropertyChanged(nameof(IsModalMagic)); OnPropertyChanged(nameof(IsModalSettings)); OnPropertyChanged(nameof(IsModalBugReport)); OnPropertyChanged(nameof(IsModalUpdater)); }
    partial void OnActiveDexSheetChanged(string value)
    {
        OnPropertyChanged(nameof(IsSheetApps)); OnPropertyChanged(nameof(IsSheetWallpapers)); OnPropertyChanged(nameof(IsSheetWidgets));
        OnPropertyChanged(nameof(IsSheetDynamicHub)); OnPropertyChanged(nameof(IsSheetSuperHub)); OnPropertyChanged(nameof(IsSheetQuickSettings));
        OnPropertyChanged(nameof(IsSheetCalendar)); OnPropertyChanged(nameof(HasOpenDexSheet)); OnPropertyChanged(nameof(DexSheetHorizAlign));
    }
    partial void OnDockAtTopChanged(bool value)
    {
        OnPropertyChanged(nameof(DexDockVertAlign)); OnPropertyChanged(nameof(DexSheetVertAlign));
        OnPropertyChanged(nameof(DexDockMargin)); OnPropertyChanged(nameof(DexSheetMargin)); OnPropertyChanged(nameof(DexCanvasMargin));
        PersistConfigNow();
    }
    partial void OnThemeSkinChanged(string value) { OnPropertyChanged(nameof(IsMaterialSkin)); OnPropertyChanged(nameof(IsGlassSkin)); ApplyThemeResourcesOnUi(); PersistConfigNow(); }
    partial void OnGlassOpacityChanged(double value) { OnPropertyChanged(nameof(TSetOpacityLbl)); ApplyThemeResourcesOnUi(); PersistConfigNow(); }
    partial void OnGlassBackdropStyleChanged(string value) { OnPropertyChanged(nameof(IsStyleAcrylic)); OnPropertyChanged(nameof(IsStyleMica)); OnPropertyChanged(nameof(IsStyleBlur)); OnPropertyChanged(nameof(IsStyleCrystal)); PersistConfigNow(); }
    partial void OnActiveSeedHexChanged(string value) { OnPropertyChanged(nameof(IsSeedCyan)); OnPropertyChanged(nameof(IsSeedViolet)); OnPropertyChanged(nameof(IsSeedEmerald)); OnPropertyChanged(nameof(IsSeedAmber)); OnPropertyChanged(nameof(IsSeedRose)); ApplyThemeResourcesOnUi(); PersistConfigNow(); }
    partial void OnActiveWallpaperFileChanged(string value) { OnPropertyChanged(nameof(IsWpLogo)); OnPropertyChanged(nameof(IsWpRose)); OnPropertyChanged(nameof(IsWpFeather)); OnPropertyChanged(nameof(IsWpOwl)); LoadWallpaperBitmap(value); PersistConfigNow(); }
    partial void OnDexWallpaperDimChanged(double value) { UpdateDimBrush(); OnPropertyChanged(nameof(TDexWpDimLbl)); PersistConfigNow(); }
    partial void OnDexGlassLightIntensityChanged(double value) { OnPropertyChanged(nameof(WallpaperGlowOpacity)); OnPropertyChanged(nameof(TDexWpGlowLbl)); PersistConfigNow(); }
    partial void OnDexGlassLightMotionChanged(bool value) { OnPropertyChanged(nameof(WallpaperGlowOpacity)); PersistConfigNow(); }
    partial void OnDexGlassFloorReflectionChanged(bool value) => PersistConfigNow();
    partial void OnGlobalMusicColorSyncChanged(bool value) => PersistConfigNow();
    partial void OnDexCalendarModeChanged(string value) { OnPropertyChanged(nameof(IsCalJalali)); OnPropertyChanged(nameof(IsCalGregorian)); RebuildCalendarMonthGrid(); PersistConfigNow(); }
    partial void OnDexAppDpiChanged(int value) { OnPropertyChanged(nameof(TDexDpiHdr)); Core.ConfigSync.ApplyLocalChange("DexAppDpi", value); PersistConfigNow(); }
    partial void OnAudioRouteChanged(string value) { OnPropertyChanged(nameof(IsAudioPc)); OnPropertyChanged(nameof(IsAudioPhone)); OnPropertyChanged(nameof(IsAudioBoth)); Core.ConfigSync.ApplyLocalChange("AudioRoute", value); PersistConfigNow(); }
    partial void OnCallAnswerModeChanged(string value) { OnPropertyChanged(nameof(IsCallPhone)); OnPropertyChanged(nameof(IsCallPc)); Core.ConfigSync.ApplyLocalChange("CallAnswerMode", value); PersistConfigNow(); }
    partial void OnKeyboardModeChanged(string value) { OnPropertyChanged(nameof(IsKbUhid)); OnPropertyChanged(nameof(IsKbSdk)); Core.ConfigSync.ApplyLocalChange("KeyboardMode", value); PersistConfigNow(); }
    partial void OnEncryptionModeChanged(string value) { OnPropertyChanged(nameof(IsEncStandard)); OnPropertyChanged(nameof(IsEncVault)); PersistConfigNow(); }
    partial void OnMagicInputInDexChanged(bool value) { Core.ConfigSync.ApplyLocalChange("MagicInputInDex", value); PersistConfigNow(); }
    partial void OnSensitiveClipboardFilterChanged(bool value) { Core.ConfigSync.ApplyLocalChange("SensitiveClipboardFilter", value); PersistConfigNow(); }
    partial void OnGamingGamepadUhidChanged(bool value) { Core.ConfigSync.ApplyLocalChange("GamingGamepadUhid", value); PersistConfigNow(); }
    partial void OnActiveEqPresetIdChanged(string value) { OnPropertyChanged(nameof(IsEqFlat)); OnPropertyChanged(nameof(IsEqIem)); OnPropertyChanged(nameof(IsEqVocal)); OnPropertyChanged(nameof(IsEqBass)); OnPropertyChanged(nameof(IsEqNight)); PersistConfigNow(); }
    partial void OnActiveWorkspaceProfileChanged(string value) { OnPropertyChanged(nameof(IsProfWork)); OnPropertyChanged(nameof(IsProfGaming)); OnPropertyChanged(nameof(IsProfMedia)); PersistConfigNow(); }
    partial void OnWasapiExclusiveBitPerfectChanged(bool value) { _audioPlayer.WasapiExclusive = value; PersistConfigNow(); }
    partial void OnAudioVolumePercentChanged(double value) { _audioPlayer.Volume = (float)(Math.Clamp(value, 0, 100) / 100.0); PersistConfigNow(); }
    partial void OnRepeatModeChanged(string value) => OnPropertyChanged(nameof(TAudRepeat));
    partial void OnPhoneVolumeLevelChanged(int value) => OnPropertyChanged(nameof(TDexPhoneVolHdr));
    partial void OnEqBand0Changed(double value) => _audioPlayer.SetEqBandGain(0, value);
    partial void OnEqBand1Changed(double value) => _audioPlayer.SetEqBandGain(1, value);
    partial void OnEqBand2Changed(double value) => _audioPlayer.SetEqBandGain(2, value);
    partial void OnEqBand3Changed(double value) => _audioPlayer.SetEqBandGain(3, value);
    partial void OnEqBand4Changed(double value) => _audioPlayer.SetEqBandGain(4, value);
    partial void OnEqBand5Changed(double value) => _audioPlayer.SetEqBandGain(5, value);
    partial void OnEqBand6Changed(double value) => _audioPlayer.SetEqBandGain(6, value);
    partial void OnEqBand7Changed(double value) => _audioPlayer.SetEqBandGain(7, value);
    partial void OnEqBand8Changed(double value) => _audioPlayer.SetEqBandGain(8, value);
    partial void OnEqBand9Changed(double value) => _audioPlayer.SetEqBandGain(9, value);

    private void UpdateDimBrush()
    {
        byte alpha = (byte)Math.Clamp((int)Math.Round(DexWallpaperDim * 255.0), 0, 225);
        DexDimOverlayBrush = new SolidColorBrush(Color.FromArgb(alpha, 0, 0, 0));
    }

    // -----------------------------------------------------------------
    // DeX Lifecycle: Auto-Start Audio Stream (Bug #4!) + Clean Exit Back to Launcher (Bug #17!)
    // -----------------------------------------------------------------
    public void OnEnterDexWorkspace()
    {
        AppLogger.Info("DeX", "Entering Lumina DeX Workspace");
        string tgt = ResolveActiveTarget();
        if (!string.IsNullOrWhiteSpace(tgt) && _adbMgr.HasRequiredBinaries)
        {
            if (AudioRoute != "Phone")
            {
                var audPlan = ScrcpyPlanBuilder.BuildAudioStreamPlan(tgt, Core.ConfigSync.Current, "DesktopAudio");
                bool ok = _dexAudioHost.Launch(audPlan);
                AppLogger.Info("DeXAudio", $"Auto-launched scrcpy DesktopAudio stream (ok={ok}, route={AudioRoute})");
            }
            _ = _bridgeServer.SendRequestMediaAsync();
            _ = _bridgeServer.SendRequestAppsIconsAsync(_allPhoneAppsMap.Keys);
            _ = _bridgeServer.SendRequestWidgetsAsync();
            _ = LoadPhoneAppsAsync();
        }
    }

    public void OnExitDexWorkspace()
    {
        AppLogger.Info("DeX", "Exiting DeX Workspace back to Launcher");
        ActiveDexSheet = "";
        _dexAudioHost.Stop();
        string tgt = ResolveActiveTarget();
        if (!string.IsNullOrWhiteSpace(tgt) && IsPhoneScreenBlanked)
        {
            _ = _displayPower.ToggleScreenBlankAsync(tgt);
            IsPhoneScreenBlanked = false;
        }
    }

    // -----------------------------------------------------------------
    // Incoming Companion Live Sync Handlers (Media, Real App Icons, Telemetry!)
    // -----------------------------------------------------------------
    private void OnCompanionMediaReceived(CompanionMediaSnapshot ms)
    {
        _isPhoneMediaActive = ms.Active;
        if (_audioPlayer.HasLoadedTrack && _audioPlayer.IsPlaying) return; // Don't clobber active local FLAC playback

        IsAudioPlaying = ms.IsPlaying;
        if (!string.IsNullOrWhiteSpace(ms.Title)) NowPlayingTitle = ms.Title;
        if (!string.IsNullOrWhiteSpace(ms.Artist)) NowPlayingArtist = ms.Artist;
        AudioFormatBadge = ms.Active ? "LIVE PHONE AUDIO" : "FLAC / WASAPI";

        if (ms.DurationMs > 0)
        {
            AudioDurationSec = ms.DurationMs / 1000.0;
            AudioPositionSec = ms.PositionMs / 1000.0;
            AudioPosLabel = FormatMmSs(AudioPositionSec);
            AudioDurLabel = FormatMmSs(AudioDurationSec);
        }

        if (ms.ArtBytes is { Length: > 64 })
        {
            try
            {
                using var stream = new MemoryStream(ms.ArtBytes);
                NowPlayingCoverBitmap = new Bitmap(stream);
            }
            catch { }
        }
        if (GlobalMusicColorSync && !string.IsNullOrWhiteSpace(ms.AccentHex) && ms.AccentHex.StartsWith('#'))
        {
            ActiveSeedHex = ms.AccentHex;
        }
    }

    private void OnCompanionAppsIconsReceived(IReadOnlyList<CompanionAppIconItem> batch)
    {
        foreach (var it in batch)
        {
            Bitmap? bmp = null;
            if (it.IconPngBytes is { Length: > 32 })
            {
                try { using var ms = new MemoryStream(it.IconPngBytes); bmp = new Bitmap(ms); } catch { }
            }
            _allPhoneAppsMap[it.PackageName] = new PhoneAppDisplayItem(it.PackageName, string.IsNullOrWhiteSpace(it.Label) ? it.PackageName : it.Label, bmp);
        }
        ApplyPhoneAppsFilter();
        AppLogger.Info("Apps", $"Synced {batch.Count} real phone app icons (total cached={_allPhoneAppsMap.Count})");
    }

    private void ApplyPhoneAppsFilter()
    {
        string q = (AppSearchQuery ?? "").Trim();
        var sorted = _allPhoneAppsMap.Values
            .Where(a => string.IsNullOrEmpty(q) || a.Label.Contains(q, StringComparison.OrdinalIgnoreCase) || a.PackageName.Contains(q, StringComparison.OrdinalIgnoreCase))
            .OrderBy(a => a.Label, StringComparer.OrdinalIgnoreCase)
            .ToList();
        FilteredPhoneApps.Clear();
        foreach (var a in sorted) FilteredPhoneApps.Add(a);
    }

    private void OnUiTick()
    {
        var now = DateTime.Now;
        LiveClockTime = now.ToString("HH:mm");
        LiveClockDate = IsCalJalali ? JalaliCalendarHelper.FormatJalaliShort(now) : now.ToString("yyyy/MM/dd");
        LiveJalaliFull = JalaliCalendarHelper.FormatJalaliFull(now);
        LiveGregorianFull = JalaliCalendarHelper.FormatGregorianFull(now);
        UpdateWorldClock();

        // Real 1-second Focus Timer Countdown!
        if (_focusTimerRunning && (DateTime.UtcNow - _lastFocusTickUtc).TotalSeconds >= 1.0)
        {
            _lastFocusTickUtc = DateTime.UtcNow;
            if (_focusRemainingSec > 0)
            {
                _focusRemainingSec--;
                FocusTimerLabel = $"{_focusRemainingSec / 60:D2}:{_focusRemainingSec % 60:D2}";
            }
            else
            {
                _focusTimerRunning = false;
                IsFocusRunning = false;
                StatusBanner = IsFa ? "✓ زمان تمرکز به پایان رسید!" : "✓ Focus session completed!";
            }
        }

        if (_audioPlayer.HasLoadedTrack)
        {
            IsAudioPlaying = _audioPlayer.IsPlaying;
            double pos = _audioPlayer.Position.TotalSeconds;
            double dur = Math.Max(1.0, _audioPlayer.Duration.TotalSeconds);
            AudioDurationSec = dur;
            AudioPositionSec = pos;
            AudioPosLabel = FormatMmSs(pos);
            AudioDurLabel = FormatMmSs(dur);
            UpdateLiveLyricLine(pos);
        }

        // Push live PC telemetry to Android companion every 8 seconds!
        if (_bridgeServer.IsConnected && (DateTime.UtcNow - _lastTelemetryPushUtc).TotalSeconds >= 8.0)
        {
            _lastTelemetryPushUtc = DateTime.UtcNow;
            var mem = _systemService.GetMemoryStats();
            if (mem.Ok)
            {
                PcRamDisplay = $"{mem.RamPct}%";
                _ = _bridgeServer.SendPcTelemetryAsync(mem.RamPct, 100, true, PrivacyShieldActive);
            }
        }
    }

    private void UpdateLiveLyricLine(double posSec)
    {
        if (_loadedLyrics.Count == 0) return;
        LyricLine? cur = null;
        for (int i = 0; i < _loadedLyrics.Count; i++)
        {
            if (_loadedLyrics[i].TimeSec <= posSec + 0.15) cur = _loadedLyrics[i];
            else break;
        }
        if (cur is not null) { ActiveLyricPrimary = cur.PrimaryText; ActiveLyricSecondary = cur.SecondaryText; }
    }

    private static string FormatMmSs(double sec) { int s = Math.Max(0, (int)sec); return $"{s / 60:D2}:{s % 60:D2}"; }

    private void ApplyCoreStateOnUi(CoreWorkspaceState s)
    {
        if (ThemeSkin != s.ThemeSkin) ThemeSkin = s.ThemeSkin;
        GlassBackdropStyle = s.GlassBackdropStyle;
        ActiveWorkspaceProfile = s.ActiveWorkspaceProfile;
        PrivacyShieldActive = s.PrivacyShieldActive;
        MagicAbsoluteEnabled = s.MagicAbsoluteMode;
        PhoneBatteryLevel = s.Telemetry.BatteryLevel > 0 ? s.Telemetry.BatteryLevel : 96;
        PhoneTempText = $"{s.Telemetry.TempC:F1}°C";
        ConnectionBadge = s.Connected ? (s.IsEncrypted ? S("ConnectedGcm") : S("Connected")) : S("Standby");
        if (!string.IsNullOrEmpty(s.SixDigitSas)) SixDigitSas = s.SixDigitSas;
        TelemetrySummary = $"Phone: {PhoneBatteryLevel}% ({PhoneTempText}) • {s.ActiveWorkspaceProfile}";
        ApplyThemeResourcesOnUi();
    }

    private void LoadAssetBitmaps()
    {
        Bitmap? TryLoad(string fn) { try { string p = Path.Combine(_assetsDir, fn); return File.Exists(p) ? new Bitmap(p) : null; } catch { return null; } }
        LogoBitmap = TryLoad("logo.png");
        WpThumbLogo = TryLoad("dex_wp_logo.png");
        WpThumbRose = TryLoad("dex_wp_rose.jpg");
        WpThumbFeather = TryLoad("dex_wp_feather.jpg");
        WpThumbOwl = TryLoad("dex_wp_owl.jpg");
        LoadWallpaperBitmap(ActiveWallpaperFile);
    }

    private void LoadWallpaperBitmap(string fileName)
    {
        try
        {
            string p = Path.Combine(_assetsDir, fileName);
            if (!File.Exists(p)) p = Path.Combine(_assetsDir, "dex_wallpaper.jpg");
            if (File.Exists(p)) ActiveWallpaperBitmap = new Bitmap(p);
            string maskName = Path.GetFileNameWithoutExtension(fileName) + "_mask.png";
            string mp = Path.Combine(_assetsDir, maskName);
            ActiveWallpaperMaskBitmap = File.Exists(mp) ? new Bitmap(mp) : null;
        }
        catch { }
    }

    public void ApplyThemeResourcesOnUi() => RunOnUi(() => LuminaThemeManager.ApplyLiveResources(ThemeSkin, GlassOpacity, ActiveSeedHex));

    private void HandleMagicInput(MagicInputPacket pkt)
    {
        switch (pkt.Kind)
        {
            case "quat":
                var q = new QuaternionD(pkt.Qx, pkt.Qy, pkt.Qz, pkt.Qw);
                Core.UpdatePhoneQuaternion(q);
                if (Core.MagicHomography.Enabled && Core.MagicHomography.IsCalibrated &&
                    Core.MagicHomography.MapToScreenNormalized(q, 0.016, out double nx, out double ny, out _, pkt.TimestampMs))
                    _inputInjector.MoveMouseAbsoluteNormalized(nx, ny);
                break;
            case "cal_start": RunOnUi(StartFivePointCalibration); break;
            case "cal_capture": RunOnUi(() => CaptureFivePointSample(new QuaternionD(pkt.Qx, pkt.Qy, pkt.Qz, pkt.Qw))); break;
            case "cal_cancel": RunOnUi(CancelFivePointCalibration); break;
            case "cal_recenter": Core.MagicHomography.Recenter(new QuaternionD(pkt.Qx, pkt.Qy, pkt.Qz, pkt.Qw)); PersistConfigNow(); break;
            case "cal_toggle": Core.MagicHomography.Enabled = pkt.Active; RunOnUi(() => MagicAbsoluteEnabled = pkt.Active); break;
            case "move": if (!Core.MagicHomography.Enabled) _inputInjector.MoveMouseRelative(pkt.Dx, pkt.Dy, MagicSensitivity); break;
            case "click": Core.MagicHomography.TriggerClickFreeze(); _inputInjector.ClickMouse(string.Equals(pkt.Button, "right", StringComparison.OrdinalIgnoreCase)); break;
            case "scroll": _inputInjector.ScrollMouse(pkt.ScrollY); break;
            case "text": _inputInjector.InjectUnicodeText(pkt.Text); break;
        }
    }

    private async Task StartupAutoTasksAsync()
    {
        try
        {
            if (!_adbMgr.HasRequiredBinaries) await DownloadOfficialBinariesAsync();
            else await ScanDevicesAsync();
            await CheckGitHubUpdatesAsync();
        }
        catch (Exception ex) { AppLogger.Exception("StartupAuto", ex); }
    }

    // -----------------------------------------------------------------
    // Commands
    // -----------------------------------------------------------------
    [RelayCommand] public void OpenDexWorkspace() => OpenDexWindowRequested?.Invoke();
    [RelayCommand] public void OpenSetupWizard() { WizardTabIndex = 0; OpenSetupWizardRequested?.Invoke(); }
    [RelayCommand] public void OpenAudioCover() => OpenAudioCoverRequested?.Invoke();
    [RelayCommand] public void OpenAudioCapsule() => OpenAudioCapsuleRequested?.Invoke();
    [RelayCommand]
    public void OpenToolModal(string modalName)
    {
        ActiveToolModal = modalName;
        if (modalName == "BugReport") RefreshBugReportMarkdown();
        if (modalName == "Settings") RefreshCacheSummary();
        OpenToolModalRequested?.Invoke(modalName);
    }

    [RelayCommand] public void ToggleLanguage() => IsFa = !IsFa;
    [RelayCommand] public void CycleSkinQuick() => SelectSkin(IsMaterialSkin ? "Glass" : "Material");
    [RelayCommand] public void SelectSkin(string skin) { ThemeSkin = skin; Core.ConfigSync.ApplyLocalChange("ThemeSkin", skin); AppLogger.Info("Theme", $"Switched skin to {skin}"); }
    [RelayCommand] public void SelectGlassBackdropStyle(string style) { GlassBackdropStyle = style; Core.ConfigSync.ApplyLocalChange("GlassBackdropStyle", style); }
    [RelayCommand] public void SelectSeedColor(string hex) { ActiveSeedHex = hex; Core.ApplyCoverSeed(hex); }
    [RelayCommand] public void SelectAudioRoute(string route) => AudioRoute = route;
    [RelayCommand] public void SelectCallAnswerMode(string mode) => CallAnswerMode = mode;
    [RelayCommand] public void SelectKeyboardMode(string mode) => KeyboardMode = mode;
    [RelayCommand] public void SelectEncryptionMode(string mode) => EncryptionMode = mode;
    [RelayCommand] public void SelectCalendarMode(string mode) => DexCalendarMode = mode;
    [RelayCommand] public void SetDexAppDpi(string dpiStr) { if (int.TryParse(dpiStr, out int d)) DexAppDpi = Math.Clamp(d, 120, 240); }
    [RelayCommand] public void SelectQuickSettingsTab(string idxStr) { if (int.TryParse(idxStr, out int i)) QuickSettingsTabIndex = Math.Clamp(i, 0, 1); }
    [RelayCommand] public void SelectWizardTab(string idxStr) { if (int.TryParse(idxStr, out int i)) WizardTabIndex = Math.Clamp(i, 0, 2); }
    [RelayCommand] public void SelectSettingsTab(string idxStr) { if (int.TryParse(idxStr, out int i)) ActiveSettingsTab = Math.Clamp(i, 0, 4); }
    [RelayCommand] public void ToggleDexSheet(string sheet) { ActiveDexSheet = ActiveDexSheet == sheet ? "" : sheet; if (ActiveDexSheet == "CalendarClock") RebuildCalendarMonthGrid(); }
    [RelayCommand] public void CloseDexSheet() => ActiveDexSheet = "";
    [RelayCommand] public void ToggleDockPosition() => DockAtTop = !DockAtTop;
    [RelayCommand] public void TogglePrivacyShield() => Core.SetPrivacyShield(!PrivacyShieldActive, notifyRemote: true);
    [RelayCommand] public void CloseQuickLook() => QuickLookVisible = false;
    [RelayCommand] public void FindMyPhoneRing() => _ = _bridgeServer.SendFindMyPhoneAsync(true);
    [RelayCommand] public void AnswerIncomingCall() { _ = _bridgeServer.SendCallActionAsync("answer", CallAnswerMode); IsCallRinging = false; }
    [RelayCommand] public void DeclineIncomingCall() { _ = _bridgeServer.SendCallActionAsync("decline", "Phone"); IsCallRinging = false; }
    [RelayCommand] public void RequestRecentPhotos() => _ = _bridgeServer.SendRequestRecentPhotosAsync(18);

    public void BindPhoneWidget(CompanionWidgetEntry? entry)
    {
        if (entry is null || string.IsNullOrWhiteSpace(entry.Provider)) return;
        _ = _bridgeServer.SendBindWidgetAsync(101, entry.Provider, Math.Max(260, entry.MinW * 2), Math.Max(160, entry.MinH * 2));
        StatusBanner = IsFa ? $"✓ ویجت {entry.Label} درخواست اتصال شد" : $"✓ Pinning phone widget: {entry.Label}";
    }

    private async Task HandleIncomingPhoneShareAsync(CompanionSharePayload payload)
    {
        try
        {
            if (payload.Kind == "text")
            {
                RunOnUi(() =>
                {
                    Core.SuperHub.Add("text", payload.NameOrText.Length > 34 ? payload.NameOrText[..34] : payload.NameOrText, payload.NameOrText, "Phone");
                    _clipCoordinator.ProcessIncomingText(payload.NameOrText, SensitiveClipboardFilter, OtpAutoClearEnabled ? 60 : 0, out _);
                    RefreshSuperHubCollection();
                    StatusBanner = IsFa ? "✓ متن اشتراکی از گوشی در SuperHub ذخیره شد" : "✓ Shared text pinned to SuperHub";
                });
                return;
            }

            if (payload.Kind == "file" && payload.InlineFileBytes is { Length: > 0 })
            {
                string safeName = Path.GetFileName(string.IsNullOrWhiteSpace(payload.NameOrText) ? $"SyncFrame_{DateTime.Now:HHmmss}.bin" : payload.NameOrText);
                bool isScan = safeName.StartsWith("SyncFrame_Scan_", StringComparison.OrdinalIgnoreCase);
                string dstDir = isScan ? ScansSaveFolder : SharedFilesSaveFolder;
                Directory.CreateDirectory(dstDir);
                string dst = Path.Combine(dstDir, safeName);
                await File.WriteAllBytesAsync(dst, payload.InlineFileBytes);
                AppLogger.Info("ShareToPc", $"Saved incoming {(isScan ? "document scan" : "file")} ({payload.InlineFileBytes.Length} B) -> {safeName}");
                RunOnUi(() =>
                {
                    Core.SuperHub.Add("file", safeName, dst, "Phone");
                    RefreshSuperHubCollection();
                    StatusBanner = isScan
                        ? (IsFa ? $"✓ اسکن سند ذخیره شد: {safeName}" : $"✓ Document Scan saved: {safeName}")
                        : (IsFa ? $"✓ فایل از گوشی ذخیره شد: {safeName}" : $"✓ Shared file saved: {safeName}");
                });
                return;
            }

            if (payload.Kind == "file_pull" && !string.IsNullOrWhiteSpace(payload.RemotePath))
            {
                string tgt = ResolveActiveTarget();
                if (string.IsNullOrWhiteSpace(tgt)) return;
                string safeName = Path.GetFileName(string.IsNullOrWhiteSpace(payload.NameOrText) ? payload.RemotePath : payload.NameOrText);
                Directory.CreateDirectory(SharedFilesSaveFolder);
                string dst = Path.Combine(SharedFilesSaveFolder, safeName);
                var prog = new Progress<TransferProgressInfo>(p => RunOnUi(() =>
                {
                    TransferPercent = p.Percent;
                    TransferStatus = $"Phone → PC: {safeName} ({p.Percent}%)";
                }));
                var (ok, err) = await Core.Adb.DownloadFileAsync(tgt, payload.RemotePath, dst, payload.SizeBytes, prog);
                RunOnUi(() =>
                {
                    if (ok) { Core.SuperHub.Add("file", safeName, dst, "Phone"); RefreshSuperHubCollection(); StatusBanner = $"✓ Received {safeName}"; }
                    else StatusBanner = $"Share pull error: {err}";
                });
            }
        }
        catch (Exception ex) { AppLogger.Exception("ShareToPc", ex); }
    }

    public async Task HandleDroppedLocalFilesAsync(IReadOnlyList<string> localPaths, string targetFolder, bool alsoPinToSuperHub = false)
    {
        if (localPaths is null || localPaths.Count == 0) return;
        string tgt = ResolveActiveTarget();
        int uploaded = 0;
        foreach (string p in localPaths)
        {
            if (!File.Exists(p)) continue;
            if (alsoPinToSuperHub)
            {
                RunOnUi(() =>
                {
                    Core.SuperHub.Add("file", Path.GetFileName(p), p, "PC");
                    RefreshSuperHubCollection();
                });
            }
            if (!string.IsNullOrWhiteSpace(tgt))
            {
                var (ok, _) = await _adbMgr.PushFileToPhoneAsync(tgt, p, targetFolder);
                if (ok) uploaded++;
            }
        }
        RunOnUi(() =>
        {
            StatusBanner = uploaded > 0
                ? (IsFa ? $"✓ {uploaded} فایل به گوشی ({targetFolder}) ارسال شد!" : $"✓ Uploaded {uploaded} file(s) to {targetFolder}!")
                : (IsFa ? "✓ فایل(ها) به SuperHub اضافه شدند (برای ارسال به گوشی ابتدا متصل شو)." : "✓ Pinned to SuperHub (connect phone to upload).");
        });
        if (uploaded > 0 && ActiveToolModal == "Files")
            await BrowseRemoteFolderAsync(CurrentRemoteDir);
    }

    [RelayCommand]
    public async Task DragOutSelectedFileToWindowsAsync()
    {
        if (SelectedFile is null || SelectedFile.IsDirectory) return;
        await DragOutRemoteFileAsync(SelectedFile.FullPath, SelectedFile.Name, SelectedFile.SizeBytes);
    }

    public async Task DragOutRemoteFileAsync(string remotePath, string fileName, long sizeBytes)
    {
        string tgt = ResolveActiveTarget();
        if (string.IsNullOrWhiteSpace(tgt) || string.IsNullOrWhiteSpace(remotePath)) return;

        string stageDir = Path.Combine(ConfigStore.GetDataRoot(), "drag_stage");
        Directory.CreateDirectory(stageDir);
        string localPath = Path.Combine(stageDir, Path.GetFileName(fileName));

        if (!File.Exists(localPath) || (sizeBytes > 0 && new FileInfo(localPath).Length != sizeBytes))
        {
            RunOnUi(() => StatusBanner = IsFa ? $"در حال آماده‌سازی {fileName} برای درگ به دسکتاپ..." : $"Staging {fileName} for Drag-Out...");
            var prog = new Progress<TransferProgressInfo>(p => RunOnUi(() => { TransferPercent = p.Percent; TransferStatus = $"Staging: {fileName} ({p.Percent}%)"; }));
            var (ok, err) = await Core.Adb.DownloadFileAsync(tgt, remotePath, localPath, sizeBytes, prog);
            if (!ok) { RunOnUi(() => StatusBanner = err); return; }
        }

        RunOnUi(() =>
        {
            StatusBanner = IsFa ? $"فایل {fileName} آماده رها کردن روی دسکتاپ/پوشه است!" : $"Dragging {fileName} — drop on Desktop or Explorer!";
            _dragOut.DoNativeFileDragOut([localPath]);
        });
    }

    public async Task QuickLookRemotePhotoAsync(RecentPhotoDisplayItem? item)
    {
        if (item is null) return;
        string tgt = ResolveActiveTarget();
        if (string.IsNullOrWhiteSpace(tgt)) return;
        string thumbDir = ConfigStore.GetDefaultThumbsDir();
        Directory.CreateDirectory(thumbDir);
        string tmp = Path.Combine(thumbDir, item.FileName);
        var (ok, _) = await Core.Adb.DownloadFileAsync(tgt, item.RemotePath, tmp, item.SizeBytes);
        if (ok && File.Exists(tmp))
            RunOnUi(() => { try { QuickLookBitmap = new Bitmap(tmp); QuickLookTitle = item.FileName; QuickLookVisible = true; } catch { } });
    }

    // Interactive Calendar Navigation (Jalali & Gregorian!)
    [RelayCommand] public void CalendarPrevMonth() { _calendarMonthOffset--; RebuildCalendarMonthGrid(); }
    [RelayCommand] public void CalendarNextMonth() { _calendarMonthOffset++; RebuildCalendarMonthGrid(); }
    [RelayCommand] public void CalendarToday() { _calendarMonthOffset = 0; RebuildCalendarMonthGrid(); }

    private void RebuildCalendarMonthGrid()
    {
        var (title, cells) = JalaliCalendarHelper.BuildMonthGrid(_calendarMonthOffset, IsCalJalali);
        CalendarMonthTitle = title;
        CalendarCells.Clear();
        foreach (var c in cells) CalendarCells.Add(c);
    }

    // Unified Media Controls (Seamlessly drives local NAudio OR remote Phone Companion Media!)
    [RelayCommand]
    public void UnifiedMediaPlayPause()
    {
        if (_audioPlayer.HasLoadedTrack) { _audioPlayer.TogglePlayPause(); IsAudioPlaying = _audioPlayer.IsPlaying; }
        else { _ = _bridgeServer.SendMediaControlAsync("play_pause"); }
    }
    [RelayCommand]
    public void UnifiedMediaNext()
    {
        if (_audioPlayer.HasLoadedTrack && PhoneTracks.Count > 0) PlayNextPhoneTrack();
        else { _ = _bridgeServer.SendMediaControlAsync("next"); }
    }
    [RelayCommand]
    public void UnifiedMediaPrev()
    {
        if (_audioPlayer.HasLoadedTrack && PhoneTracks.Count > 0) PlayPrevPhoneTrack();
        else { _ = _bridgeServer.SendMediaControlAsync("prev"); }
    }
    public void UnifiedMediaSeek(double sec)
    {
        if (_audioPlayer.HasLoadedTrack) _audioPlayer.Seek(TimeSpan.FromSeconds(sec));
        else _ = _bridgeServer.SendMediaSeekAsync((long)(sec * 1000.0));
    }

    [RelayCommand]
    public void DismissNotification(CompanionNotificationItem? item)
    {
        if (item is null) return;
        _ = _bridgeServer.SendDismissNotificationAsync(item.Key);
        LiveNotifications.Remove(item);
    }

    [RelayCommand]
    public void ReplyNotification(CompanionNotificationItem? item)
    {
        if (item is null || string.IsNullOrWhiteSpace(QuickReplyDraft)) return;
        _ = _bridgeServer.SendReplyNotificationAsync(item.Key, QuickReplyDraft.Trim());
        QuickReplyDraft = "";
        StatusBanner = IsFa ? "✓ پاسخ ارسال شد" : "✓ Reply sent to phone";
    }

    [RelayCommand]
    public async Task DownloadOfficialBinariesAsync()
    {
        if (IsDownloadingBinaries) return;
        RunOnUi(() => { IsDownloadingBinaries = true; BinaryDownloadPercent = 5; });
        try
        {
            var prog = new Progress<(int Percent, string Status)>(p => RunOnUi(() => { BinaryDownloadPercent = p.Percent; BinaryDownloadStatus = p.Status; StatusBanner = p.Status; }));
            var (ok, msg) = await BinaryInstaller.DownloadAndInstallOfficialScrcpyAsync(_adbMgr.BinDir, prog);
            _adbMgr.RefreshBinaryPaths();
            AppLogger.Info("Installer", $"Official scrcpy+adb install result: ok={ok}, msg={msg}");
            RunOnUi(() => { HasScrcpyBinaries = _adbMgr.HasRequiredBinaries; BinaryDownloadStatus = msg; StatusBanner = msg; });
            if (ok) await ScanDevicesAsync();
        }
        finally { RunOnUi(() => IsDownloadingBinaries = false); }
    }

    [RelayCommand]
    public async Task ScanDevicesAsync()
    {
        if (!_adbMgr.HasRequiredBinaries) { RunOnUi(() => StatusBanner = S("BinMissing")); return; }
        RunOnUi(() => StatusBanner = IsFa ? "در حال راه‌اندازی ADB و اتصال (USB / Wi-Fi / mDNS)..." : "Starting ADB & scanning USB / Wi-Fi / mDNS...");
        AppLogger.Info("ADB", "Starting device scan & connection sequence");

        var conn = await _adbMgr.ConnectTargetAsync(ConnectionTargetInput.Trim());
        if (!conn.Success)
        {
            var mdnsEps = await _adbMgr.DiscoverWirelessEndpointsAsync();
            foreach (string ep in mdnsEps)
            {
                var tryW = await _adbMgr.ConnectTargetAsync(ep);
                if (tryW.Success) { conn = tryW; break; }
            }
        }

        var found = await _adbMgr.ScanOnlineDevicesAsync();
        RunOnUi(() => { Devices.Clear(); foreach (var d in found) Devices.Add(d); });

        if (conn.Success && !string.IsNullOrWhiteSpace(conn.ResolvedTarget))
        {
            string tgt = conn.ResolvedTarget;
            string model = found.FirstOrDefault(d => d.Serial == tgt)?.Model ?? tgt;
            AppLogger.Info("ADB", $"Connected to {model} ({tgt})");
            await _displayPower.CaptureSnapshotAsync(tgt);
            var wake = await _adbMgr.SetupReverseTunnelsAndWakeCompanionAsync(tgt, allowAutoUpdateApk: true);
            AppLogger.Info("Companion", $"Reverse tunnels={wake.TunnelsReady}, {wake.StatusMessage}");

            RunOnUi(() =>
            {
                SelectedDeviceSerial = tgt;
                ConnectionTargetInput = tgt;
                Core.SetTargetDevice(tgt);
                Core.ConfigSync.RegisterOrUpdateMeshDevice(tgt, model, tgt);
                StatusBanner = $"✓ {model} • {wake.StatusMessage}";
                HealthDoctorSummary = $"✓ {model} ({tgt}) • Tunnels={(wake.TunnelsReady ? "OK" : "Retry")} • {wake.StatusMessage}";
                PersistConfigNow();
            });
            _ = LoadPhoneAppsAsync();
        }
        else
        {
            AppLogger.Warn("ADB", $"Connection not established: {conn.Message}");
            RunOnUi(() => StatusBanner = IsFa ? $"اتصال برقرار نشد: {conn.Message}" : conn.Message);
        }
        RefreshPcTelemetry();
    }

    [RelayCommand]
    public async Task DiscoverWirelessMdnsAsync()
    {
        RunOnUi(() => WizardStatusText = IsFa ? "در حال جستجوی خودکار گوشی‌های بی‌سیم (mDNS)..." : "Probing local Wi-Fi via mDNS...");
        var eps = await _adbMgr.DiscoverWirelessEndpointsAsync();
        if (eps.Count == 0) { RunOnUi(() => WizardStatusText = IsFa ? "گوشی بی‌سیمی پیدا نشد." : "No wireless phone found."); return; }
        RunOnUi(() => ConnectionTargetInput = eps[0]);
        await ScanDevicesAsync();
        RunOnUi(() => WizardStatusText = $"✓ Discovered: {string.Join(", ", eps)}");
    }

    [RelayCommand]
    public async Task PairWirelessDeviceAsync()
    {
        RunOnUi(() => WizardStatusText = IsFa ? "در حال جفت‌سازی دیباگ بی‌سیم..." : "Pairing Wireless Debugging...");
        var (ok, msg) = await _adbMgr.PairWirelessAsync(ManualPairAddr, ManualPairCode);
        AppLogger.Info("ADB", $"Wireless pair result: ok={ok}");
        RunOnUi(() => WizardStatusText = ok ? $"✓ {msg}" : $"⚠ {msg}");
        if (ok) await DiscoverWirelessMdnsAsync();
    }

    [RelayCommand]
    public async Task RunUsbToWifiEnableAsync()
    {
        RunOnUi(() => WizardStatusText = IsFa ? "در حال فعال‌سازی اتصال بی‌سیم (پورت 5555)..." : "Enabling Wi-Fi ADB (port 5555)...");
        var devs = await _adbMgr.ScanOnlineDevicesAsync();
        var usb = devs.FirstOrDefault(d => !d.IsTcpIp && d.State == "device");
        if (usb is null) { RunOnUi(() => WizardStatusText = IsFa ? "ابتدا گوشی را با کابل USB وصل کن." : "Plug your phone via USB cable first."); return; }
        var (ok, ep, msg) = await _adbMgr.EnableUsbToWifiAsync(usb.Serial, 5555);
        if (ok && !string.IsNullOrEmpty(ep))
        {
            await _adbMgr.SetupReverseTunnelsAndWakeCompanionAsync(ep, allowAutoUpdateApk: true);
            RunOnUi(() => { ConnectionTargetInput = ep; SelectedDeviceSerial = ep; PersistConfigNow(); });
        }
        RunOnUi(() => { WizardStatusText = msg; StatusBanner = msg; });
    }

    [RelayCommand]
    public async Task RunHealthDoctorCheckAsync()
    {
        await ScanDevicesAsync();
        string scStr = HasScrcpyBinaries ? "✓ scrcpy.exe & adb.exe Ready" : "⚠ scrcpy/adb missing";
        RunOnUi(() => { HealthDoctorSummary = $"{scStr}\n• PC LAN IP: {LocalLanIp}\n• ADB Devices: {Devices.Count}\n• Secure v2 SAS: {SixDigitSas}"; WizardStatusText = HealthDoctorSummary; });
    }

    // Audio Studio Local & Phone Playback
    public void PlayLocalAudioFile(string localPath)
    {
        if (string.IsNullOrWhiteSpace(localPath) || !File.Exists(localPath)) return;
        var meta = AudioTagReader.ReadFlacMetadata(localPath);
        _loadedLyrics = AudioStudioEngine.ParseBilingualAndEnhancedLrc(meta.EmbeddedLyrics);
        if (_loadedLyrics.Count == 0)
        {
            string sideLrc = Path.ChangeExtension(localPath, ".lrc");
            if (File.Exists(sideLrc)) _loadedLyrics = AudioStudioEngine.ParseBilingualAndEnhancedLrc(File.ReadAllText(sideLrc));
        }
        if (_loadedLyrics.Count == 0)
        {
            string? cachedLrc = AudioStudioEngine.LoadOfflineLyricsCache(_lyricsCacheDir, meta.Artist, meta.Title);
            if (!string.IsNullOrWhiteSpace(cachedLrc))
                _loadedLyrics = AudioStudioEngine.ParseBilingualAndEnhancedLrc(cachedLrc);
        }

        bool ok = _audioPlayer.LoadAndPlay(localPath);
        RunOnUi(() =>
        {
            IsAudioPlaying = ok;
            NowPlayingTitle = string.IsNullOrWhiteSpace(meta.Title) ? Path.GetFileNameWithoutExtension(localPath) : meta.Title;
            NowPlayingArtist = string.IsNullOrWhiteSpace(meta.Artist) ? meta.FolderName : meta.Artist;
            AudioFormatBadge = $"{meta.FormatLabel}{(meta.BitrateKbps > 0 ? $" • {meta.BitrateKbps} kbps" : "")}";
            if (meta.CoverBytes is { Length: > 64 })
            {
                try { using var ms = new MemoryStream(meta.CoverBytes); NowPlayingCoverBitmap = new Bitmap(ms); } catch { }
            }
            ActiveLyricPrimary = _loadedLyrics.Count > 0 ? _loadedLyrics[0].PrimaryText : (IsFa ? "در حال پخش با اکولایزر ۱۰ بانده زنده" : "Playing with live 10-Band EQ");
            ActiveLyricSecondary = _loadedLyrics.Count > 0 ? _loadedLyrics[0].SecondaryText : AudioFormatBadge;
            StatusBanner = ok ? $"♪ {NowPlayingTitle}" : "Audio playback failed (check codec/device)";
        });
    }

    [RelayCommand]
    public async Task ScanPhoneMusicLibraryAsync()
    {
        string tgt = ResolveActiveTarget();
        if (string.IsNullOrWhiteSpace(tgt)) { RunOnUi(() => StatusBanner = IsFa ? "ابتدا گوشی را وصل کن." : "Connect your phone first."); return; }
        RunOnUi(() => StatusBanner = IsFa ? "در حال اسکن پوشه موزیک گوشی..." : "Scanning phone music library...");
        var tracks = await _audioLib.ScanPhoneMusicAsync(tgt, AudioCacheFolder, "/sdcard/Music");
        AppLogger.Info("Audio", $"Scanned {tracks.Count} tracks from phone /sdcard/Music");
        RunOnUi(() => { PhoneTracks.Clear(); foreach (var t in tracks) PhoneTracks.Add(t); StatusBanner = IsFa ? $"✓ {tracks.Count} آهنگ پیدا شد" : $"✓ Found {tracks.Count} tracks"; });
    }

    [RelayCommand]
    public async Task PlaySelectedPhoneTrackAsync()
    {
        if (SelectedPhoneTrack is null) return;
        string tgt = ResolveActiveTarget();
        if (string.IsNullOrWhiteSpace(tgt)) return;
        var trk = SelectedPhoneTrack;
        RunOnUi(() => StatusBanner = IsFa ? $"در حال کش کردن {trk.Title}..." : $"Caching {trk.Title}...");
        var (ok, localPath, err) = await _audioLib.EnsureTrackCachedAsync(tgt, trk);
        if (!ok) { RunOnUi(() => StatusBanner = err); return; }
        string? sideLrc = await _audioLib.LoadRemoteSidecarLyricsAsync(tgt, trk);
        PlayLocalAudioFile(localPath);
        if (!string.IsNullOrWhiteSpace(sideLrc))
        {
            _loadedLyrics = AudioStudioEngine.ParseBilingualAndEnhancedLrc(sideLrc);
            if (_loadedLyrics.Count > 0) RunOnUi(() => { ActiveLyricPrimary = _loadedLyrics[0].PrimaryText; ActiveLyricSecondary = _loadedLyrics[0].SecondaryText; });
        }
    }

    [RelayCommand] public void ToggleAudioPlayPause() => UnifiedMediaPlayPause();
    [RelayCommand] public void StopAudioPlayer() { _audioPlayer.Stop(); IsAudioPlaying = false; AudioPositionSec = 0; AudioPosLabel = "00:00"; }
    [RelayCommand] public void ToggleShuffle() => IsShuffleEnabled = !IsShuffleEnabled;
    [RelayCommand] public void CycleRepeatMode() => RepeatMode = RepeatMode switch { "Off" => "All", "All" => "One", _ => "Off" };

    [RelayCommand]
    public async Task FetchOnlineLyricsForCurrentTrackAsync()
    {
        string title = NowPlayingTitle;
        string artist = NowPlayingArtist;
        if (string.IsNullOrWhiteSpace(title)) return;
        RunOnUi(() => StatusBanner = IsFa ? "در حال جستجوی لایریکس هماهنگ از LRCLIB..." : "Searching synced lyrics from LRCLIB...");
        string? raw = await _onlineMeta.FetchSyncedLyricsOnlineAsync(artist, title);
        if (!string.IsNullOrWhiteSpace(raw))
        {
            AudioStudioEngine.SaveOfflineLyricsCache(_lyricsCacheDir, artist, title, raw);
            _loadedLyrics = AudioStudioEngine.ParseBilingualAndEnhancedLrc(raw);
            RunOnUi(() =>
            {
                if (_loadedLyrics.Count > 0)
                {
                    ActiveLyricPrimary = _loadedLyrics[0].PrimaryText;
                    ActiveLyricSecondary = _loadedLyrics[0].SecondaryText;
                }
                StatusBanner = IsFa ? "✓ لایریکس دانلود و در کش آفلاین ذخیره شد" : "✓ Synced lyrics fetched & cached offline";
            });
        }
        else
        {
            RunOnUi(() => StatusBanner = IsFa ? "لایریکس هماهنگ برای این آهنگ پیدا نشد." : "No synced lyrics found online.");
        }
    }

    [RelayCommand]
    public void PlayNextPhoneTrack()
    {
        if (RepeatMode == "One" && _audioPlayer.HasLoadedTrack)
        {
            _audioPlayer.Seek(TimeSpan.Zero);
            _audioPlayer.Resume();
            IsAudioPlaying = true;
            return;
        }
        if (PhoneTracks.Count == 0) return;
        int nextIdx;
        if (IsShuffleEnabled && PhoneTracks.Count > 1)
            nextIdx = Random.Shared.Next(PhoneTracks.Count);
        else
        {
            int idx = SelectedPhoneTrack is null ? -1 : PhoneTracks.IndexOf(SelectedPhoneTrack);
            nextIdx = (idx + 1) % PhoneTracks.Count;
        }
        SelectedPhoneTrack = PhoneTracks[nextIdx];
        _ = PlaySelectedPhoneTrackAsync();
    }
    [RelayCommand] public void PlayPrevPhoneTrack() { if (PhoneTracks.Count == 0) return; int idx = SelectedPhoneTrack is null ? 0 : PhoneTracks.IndexOf(SelectedPhoneTrack); SelectedPhoneTrack = PhoneTracks[(idx - 1 + PhoneTracks.Count) % PhoneTracks.Count]; _ = PlaySelectedPhoneTrackAsync(); }
    public void SeekAudioToSeconds(double sec) => UnifiedMediaSeek(sec);

    [RelayCommand] public void SelectEqPreset(string presetId) { ApplyEqPresetValues(presetId); Core.ConfigSync.ApplyLocalChange("ActiveEqPresetId", ActiveEqPresetId); }
    private void ApplyEqPresetValues(string presetId)
    {
        var p = AudioStudioEngine.GetPreset(presetId);
        ActiveEqPresetId = p.Id; ActiveEqSummary = $"{p.Name} • {p.TargetProfile}";
        EqBand0 = p.BandGainsDb[0]; EqBand1 = p.BandGainsDb[1]; EqBand2 = p.BandGainsDb[2]; EqBand3 = p.BandGainsDb[3]; EqBand4 = p.BandGainsDb[4];
        EqBand5 = p.BandGainsDb[5]; EqBand6 = p.BandGainsDb[6]; EqBand7 = p.BandGainsDb[7]; EqBand8 = p.BandGainsDb[8]; EqBand9 = p.BandGainsDb[9];
        _audioPlayer.ApplyEqBands(p.BandGainsDb);
    }
    [RelayCommand] public void ToggleWasapiExclusive() => WasapiExclusiveBitPerfect = !WasapiExclusiveBitPerfect;

    // Phone Apps Drawer with Real Icons (from Companion) + ADB Fallback
    [RelayCommand]
    public async Task LoadPhoneAppsAsync()
    {
        _ = _bridgeServer.SendRequestAppsIconsAsync(_allPhoneAppsMap.Keys);
        string tgt = ResolveActiveTarget();
        if (string.IsNullOrWhiteSpace(tgt)) return;
        var apps = await _adbMgr.ListInstalledPhoneAppsAsync(tgt);
        RunOnUi(() =>
        {
            foreach (var a in apps)
                if (!_allPhoneAppsMap.ContainsKey(a.PackageName))
                    _allPhoneAppsMap[a.PackageName] = new PhoneAppDisplayItem(a.PackageName, a.Label, null);
            ApplyPhoneAppsFilter();
        });
    }

    public void LaunchPhoneAppWindow(PhoneAppDisplayItem? app)
    {
        string tgt = ResolveActiveTarget();
        if (app is null || string.IsNullOrWhiteSpace(tgt)) return;
        var plan = ScrcpyPlanBuilder.BuildAppWindowPlan(tgt, app.PackageName, app.Label, Core.ConfigSync.Current, _scrcpyCaps);
        _scrcpyHost.Launch(plan);
        AppLogger.Info("AppHandoff", $"Launched virtual app window for {app.Label} ({app.PackageName})");
        ActiveDexSheet = "";
        StatusBanner = $"✓ {app.Label}";
    }

    [RelayCommand]
    public async Task TogglePhoneScreenBlankAsync()
    {
        string tgt = ResolveActiveTarget();
        if (string.IsNullOrWhiteSpace(tgt)) return;
        bool blanked = await _displayPower.ToggleScreenBlankAsync(tgt);
        RunOnUi(() =>
        {
            IsPhoneScreenBlanked = blanked;
            StatusBanner = blanked ? (IsFa ? "صفحه گوشی خاموش شد" : "Phone screen powered off") : (IsFa ? "صفحه گوشی روشن شد" : "Phone screen restored");
        });
    }

    [RelayCommand]
    public async Task BrowseRemoteFolderAsync(string dir)
    {
        string targetDir = string.IsNullOrWhiteSpace(dir) ? "/sdcard" : dir;
        CurrentRemoteDir = targetDir;
        string tgt = ResolveActiveTarget();
        if (string.IsNullOrWhiteSpace(tgt)) return;
        _allDirEntries = await Core.Adb.ListDirectoryAsync(tgt, targetDir);
        RunOnUi(ApplyFileFilter);
        var imgPaths = _allDirEntries
            .Where(f => !f.IsDirectory && Path.GetExtension(f.Name).ToLowerInvariant() is ".jpg" or ".jpeg" or ".png" or ".webp")
            .Select(f => f.FullPath)
            .Where(p => !_fileThumbsCache.ContainsKey(p))
            .Take(24)
            .ToList();
        if (imgPaths.Count > 0 && _bridgeServer.IsConnected)
            _ = _bridgeServer.SendRequestThumbsBatchAsync(imgPaths);
        if (RecentPhotos.Count == 0 && _bridgeServer.IsConnected)
            _ = _bridgeServer.SendRequestRecentPhotosAsync(18);
    }

    [RelayCommand]
    public async Task DownloadSelectedFileAsync()
    {
        string tgt = ResolveActiveTarget();
        if (SelectedFile is null || SelectedFile.IsDirectory || string.IsNullOrWhiteSpace(tgt)) return;
        string dst = Path.Combine(SharedFilesSaveFolder, SelectedFile.Name);
        var prog = new Progress<TransferProgressInfo>(p => RunOnUi(() => { TransferPercent = p.Percent; TransferStatus = $"{SelectedFile.Name}: {p.Percent}% ({p.MegaBytesPerSec:F1} MB/s)"; }));
        var (ok, err) = await Core.Adb.DownloadFileAsync(tgt, SelectedFile.FullPath, dst, SelectedFile.SizeBytes, prog);
        AppLogger.Info("FileSync", $"Download {SelectedFile.Name}: ok={ok}");
        RunOnUi(() => StatusBanner = ok ? $"✓ Saved: {dst}" : $"Error: {err}");
    }

    public async Task UploadLocalFileAsync(string localPath)
    {
        string tgt = ResolveActiveTarget();
        if (string.IsNullOrWhiteSpace(tgt) || !File.Exists(localPath)) return;
        RunOnUi(() => StatusBanner = IsFa ? "در حال آپلود فایل..." : "Uploading file...");
        var (ok, msg) = await _adbMgr.PushFileToPhoneAsync(tgt, localPath, CurrentRemoteDir);
        RunOnUi(() => StatusBanner = ok ? $"✓ {msg}" : msg);
        if (ok) await BrowseRemoteFolderAsync(CurrentRemoteDir);
    }

    [RelayCommand]
    public async Task QuickLookSelectedImageAsync()
    {
        string tgt = ResolveActiveTarget();
        if (SelectedFile is null || SelectedFile.IsDirectory || string.IsNullOrWhiteSpace(tgt)) return;
        string ext = Path.GetExtension(SelectedFile.Name).ToLowerInvariant();
        if (ext is not (".jpg" or ".jpeg" or ".png" or ".webp" or ".bmp")) return;
        string thumbDir = ConfigStore.GetDefaultThumbsDir();
        Directory.CreateDirectory(thumbDir);
        string tmp = Path.Combine(thumbDir, SelectedFile.Name);
        var (ok, _) = await Core.Adb.DownloadFileAsync(tgt, SelectedFile.FullPath, tmp, SelectedFile.SizeBytes);
        if (ok && File.Exists(tmp))
            RunOnUi(() => { try { QuickLookBitmap = new Bitmap(tmp); QuickLookTitle = SelectedFile.Name; QuickLookVisible = true; } catch { } });
    }

    [RelayCommand]
    public async Task ShareSelectedFileToPhoneAppAsync()
    {
        if (SelectedFile is null || SelectedFile.IsDirectory) return;
        bool sent = false;
        if (_bridgeServer.IsConnected)
            sent = await _bridgeServer.SendShareFileToAppAsync(SelectedFile.FullPath, "");
        if (!sent)
        {
            string tgt = ResolveActiveTarget();
            if (!string.IsNullOrWhiteSpace(tgt))
                await Core.Adb.ShellAsync(tgt, $"am start -a android.intent.action.SEND -t '*/*' --es path \"{SelectedFile.FullPath}\" -n com.syncframe.link/.ShareDispatchActivity 2>/dev/null || true");
        }
        RunOnUi(() => StatusBanner = $"✓ Dispatched {SelectedFile.Name} to Phone Share Sheet");
    }

    // Real Mirror / Phone Navigation Controls (Back / Home / Recents / Screenshot to PC / Phone Volume!)
    [RelayCommand] public async Task SendPhoneKeyBackAsync() { string t = ResolveActiveTarget(); if (!string.IsNullOrWhiteSpace(t)) await Core.Adb.ShellAsync(t, "input keyevent 4"); }
    [RelayCommand] public async Task SendPhoneKeyHomeAsync() { string t = ResolveActiveTarget(); if (!string.IsNullOrWhiteSpace(t)) await Core.Adb.ShellAsync(t, "input keyevent 3"); }
    [RelayCommand] public async Task SendPhoneKeyRecentsAsync() { string t = ResolveActiveTarget(); if (!string.IsNullOrWhiteSpace(t)) await Core.Adb.ShellAsync(t, "input keyevent 187"); }
    [RelayCommand]
    public async Task CapturePhoneScreenshotToPcAsync()
    {
        string t = ResolveActiveTarget();
        if (string.IsNullOrWhiteSpace(t)) return;
        string remote = "/sdcard/Download/syncframe_shot_tmp.png";
        string local = Path.Combine(SharedFilesSaveFolder, $"SyncFrame_Shot_{DateTime.Now:yyyyMMdd_HHmmss}.png");
        await Core.Adb.ShellAsync(t, $"screencap -p \"{remote}\"");
        var (ok, err) = await Core.Adb.DownloadFileAsync(t, remote, local);
        await Core.Adb.ShellAsync(t, $"rm -f \"{remote}\"");
        RunOnUi(() => StatusBanner = ok ? $"✓ Screenshot saved: {Path.GetFileName(local)}" : $"Screenshot error: {err}");
    }

    public void PushPhoneVolumeToCompanion(int level)
    {
        PhoneVolumeLevel = Math.Clamp(level, 0, Math.Max(1, PhoneVolumeMax));
        if (_bridgeServer.IsConnected) _ = _bridgeServer.SendSetPhoneVolumeAsync(PhoneVolumeLevel);
    }

    public void OpenPluginWebUrl(string? url)
    {
        if (WidgetPluginLoader.IsSafeWebUrl(url))
            try { Process.Start(new ProcessStartInfo(url!) { UseShellExecute = true }); } catch { }
    }

    private void LoadWidgetPluginsFromDisk()
    {
        LoadedWidgetPlugins.Clear();
        if (!Directory.Exists(_pluginsDir)) return;
        foreach (string fp in Directory.GetFiles(_pluginsDir, "*.json"))
        {
            try
            {
                var p = WidgetPluginLoader.TryParseJson(File.ReadAllText(fp));
                if (p is not null) LoadedWidgetPlugins.Add(p);
            }
            catch { }
        }
        OnPropertyChanged(nameof(HasLoadedPlugins));
    }

    private void UpdateWorldClock()
    {
        DateTime utc = DateTime.UtcNow;
        WorldClockText = $"UTC {utc:HH:mm}  •  Tehran {utc.AddHours(3.5):HH:mm}  •  CET {utc.AddHours(1):HH:mm}";
    }

    public void SetCustomFolder(string kind, string folderPath)
    {
        if (string.IsNullOrWhiteSpace(folderPath)) return;
        switch (kind) { case "Downloads": SharedFilesSaveFolder = folderPath; break; case "Scans": ScansSaveFolder = folderPath; break; case "AudioCache": AudioCacheFolder = folderPath; break; }
        PersistConfigNow(); RefreshCacheSummary(); StatusBanner = $"✓ Folder updated: {folderPath}";
    }

    [RelayCommand]
    public void ResetFolderToDefault(string kind)
    {
        switch (kind) { case "Downloads": SharedFilesSaveFolder = _systemService.GetDownloadsDirectory(); break; case "Scans": ScansSaveFolder = _systemService.GetScansDirectory(); break; case "AudioCache": AudioCacheFolder = ConfigStore.GetDefaultAudioCacheDir(); break; }
        PersistConfigNow(); RefreshCacheSummary();
    }

    [RelayCommand]
    public void RefreshCacheSummary()
    {
        var b = CacheCleanerService.MeasureCache(AudioCacheFolder);
        CacheSummaryText = IsFa
            ? $"کل کش SyncFrame: {b.TotalMegaBytes:F1} MB (آپدیت‌ها: {b.UpdatesBytes / 1048576.0:F1} MB • صوتی: {b.AudioCacheBytes / 1048576.0:F1} MB • تامبنیل/وب‌ویو: {b.ThumbsAndLogsBytes / 1048576.0:F1} MB • Temp قدیم: {b.LegacyTempBytes / 1048576.0:F1} MB)"
            : $"Total SyncFrame Cache: {b.TotalMegaBytes:F1} MB (Updates: {b.UpdatesBytes / 1048576.0:F1} MB • Audio: {b.AudioCacheBytes / 1048576.0:F1} MB • Thumbs/Logs: {b.ThumbsAndLogsBytes / 1048576.0:F1} MB • Legacy Temp: {b.LegacyTempBytes / 1048576.0:F1} MB)";
    }

    [RelayCommand]
    public void CleanAllCachesNow()
    {
        _audioPlayer.Stop();
        var (reclaimed, count) = CacheCleanerService.CleanAllCaches(AudioCacheFolder);
        RefreshCacheSummary();
        StatusBanner = IsFa ? $"✓ {reclaimed / 1048576.0:F1} مگابایت فضا ({count} مورد) آزاد شد!" : $"✓ Reclaimed {reclaimed / 1048576.0:F1} MB ({count} items)!";
    }

    [RelayCommand] public void LaunchDexScrcpy() { string t = ResolveActiveTarget(); if (!string.IsNullOrWhiteSpace(t)) { _scrcpyHost.Launch(ScrcpyPlanBuilder.BuildDesktopPlan(t, Core.ConfigSync.Current, _scrcpyCaps)); AppLogger.Info("scrcpy", "Launched Desktop mode"); } }
    [RelayCommand] public void LaunchMirror() { string t = ResolveActiveTarget(); if (!string.IsNullOrWhiteSpace(t)) { _scrcpyHost.Launch(MirrorAndWebcamPlans.BuildMirrorPlan(t, Core.ConfigSync.Current, _scrcpyCaps)); AppLogger.Info("scrcpy", "Launched Mirror mode"); } }
    [RelayCommand] public void LaunchWebcam() { string t = ResolveActiveTarget(); if (!string.IsNullOrWhiteSpace(t)) { string rec = Path.Combine(SharedFilesSaveFolder, $"SyncFrame_Cam_{DateTime.Now:yyyyMMdd_HHmmss}.mkv"); _scrcpyHost.Launch(MirrorAndWebcamPlans.BuildWebcamPlan(t, CameraFacing, CameraResolution, 30, RecordMkvEnabled, rec)); AppLogger.Info("scrcpy", "Launched Webcam mode"); } }
    [RelayCommand] public void LaunchAudioBridge() { string t = ResolveActiveTarget(); if (!string.IsNullOrWhiteSpace(t)) { _dexAudioHost.Launch(ScrcpyPlanBuilder.BuildAudioStreamPlan(t, Core.ConfigSync.Current, "Audio")); AppLogger.Info("scrcpy", "Launched Audio Bridge"); } }
    [RelayCommand] public void StopScrcpy() { _scrcpyHost.Stop(); _dexAudioHost.Stop(); AppLogger.Info("scrcpy", "Stopped active scrcpy sessions"); StatusBanner = IsFa ? "استریم متوقف شد." : "Stopped scrcpy."; }
    [RelayCommand] public void SetCameraFacing(string facing) => CameraFacing = facing;
    [RelayCommand] public void SetCameraResolution(string res) => CameraResolution = res;
    [RelayCommand] public void OpenDownloadsFolder() => _systemService.OpenPathInFileManager(SharedFilesSaveFolder, false);
    [RelayCommand] public void OpenScansFolder() => _systemService.OpenPathInFileManager(ScansSaveFolder, false);
    [RelayCommand] public void OpenGitHubRepo() { try { Process.Start(new ProcessStartInfo("https://github.com/syncframe-project/SyncFrame") { UseShellExecute = true }); } catch { } }
    [RelayCommand] public void OpenGitHubIssues() { try { Process.Start(new ProcessStartInfo("https://github.com/syncframe-project/SyncFrame/issues/new?template=bug_report.yml") { UseShellExecute = true }); } catch { } }
    [RelayCommand] public async Task DialPhoneNumberAsync() { string c = new(DialerNumber.Where(ch => char.IsAsciiDigit(ch) || ch is '+' or '*' or '#').ToArray()); string t = ResolveActiveTarget(); if (!string.IsNullOrEmpty(c) && !string.IsNullOrWhiteSpace(t)) await Core.Adb.ShellAsync(t, $"am start -a android.intent.action.DIAL -d 'tel:{c}'"); }
    [RelayCommand] public void ApplyWorkspaceProfile(string profileId) { if (Core.ConfigSync.ApplyWorkspaceProfile(profileId)) { ActiveWorkspaceProfile = profileId; SelectEqPreset(Core.ConfigSync.Current.ActiveEqPresetId); var preset = ConfigSyncEngine.BuiltInProfiles.FirstOrDefault(p => p.Id == profileId); if (preset is not null) SelectWallpaper(preset.WallpaperFile); ApplyThemeResourcesOnUi(); } }
    [RelayCommand] public void SelectWallpaper(string fileName) { ActiveWallpaperFile = fileName; ActiveWallpaperName = fileName switch { "dex_wp_rose.jpg" => "Crystal Rose", "dex_wp_feather.jpg" => "Crystal Wings", "dex_wp_owl.jpg" => "Crystal Owl", _ => "SyncFrame Glass" }; Core.ConfigSync.ApplyLocalChange("DexWallpaper", fileName); }
    [RelayCommand]
    public void SetFocusMinutes(string mins)
    {
        if (int.TryParse(mins, out int m))
        {
            _focusRemainingSec = Math.Clamp(m, 1, 180) * 60;
            _focusTimerRunning = false;
            IsFocusRunning = false;
            FocusTimerLabel = $"{m:D2}:00";
        }
    }

    [RelayCommand]
    public void ToggleFocusTimer()
    {
        _focusTimerRunning = !_focusTimerRunning;
        IsFocusRunning = _focusTimerRunning;
        _lastFocusTickUtc = DateTime.UtcNow;
    }
    [RelayCommand] public void AddTodoItem() { if (!string.IsNullOrWhiteSpace(TodoDraft)) { TodoItems.Insert(0, TodoDraft.Trim()); TodoDraft = ""; } }
    [RelayCommand] public void CycleOmniEngine() { string[] labels = ["G Google", "✦ Gemini", "◉ Perplexity", "◈ ChatGPT"]; _omniEngineIdx = (_omniEngineIdx + 1) % labels.Length; OmniSearchEngineLabel = labels[_omniEngineIdx]; }
    [RelayCommand] public void RunOmniSearch() { string q = (OmniSearchQuery ?? "").Trim(); if (string.IsNullOrEmpty(q)) return; string[] bases = ["https://www.google.com/search?q=", "https://gemini.google.com/app?q=", "https://www.perplexity.ai/search?q=", "https://chatgpt.com/?q="]; try { Process.Start(new ProcessStartInfo(bases[_omniEngineIdx] + Uri.EscapeDataString(q)) { UseShellExecute = true }); } catch { } OmniSearchQuery = ""; }
    [RelayCommand] public void StartFivePointCalibration() { Core.MagicHomography.StartCalibrationWizard("1920x1080"); CalibrationStepIndex = 0; CalibrationOverlayVisible = true; UpdateCalibrationTargetUi(); }
    [RelayCommand] public void CaptureCurrentCalibrationPoint() => CaptureFivePointSample(Core.LastPhoneQuaternion);
    public void CaptureFivePointSample(QuaternionD q) { bool done = Core.MagicHomography.CaptureWizardPoint(q); CalibrationStepIndex = Core.MagicHomography.WizardStep; if (done || CalibrationStepIndex < 0) { CalibrationOverlayVisible = false; MagicAbsoluteEnabled = Core.MagicHomography.Enabled; PersistConfigNow(); StatusBanner = IsFa ? "✓ کالیبراسیون ۵ نقطه‌ای فعال شد!" : "✓ 5-Point Calibration Active!"; } else UpdateCalibrationTargetUi(); }
    [RelayCommand] public void CancelFivePointCalibration() { Core.MagicHomography.CancelCalibrationWizard(); CalibrationStepIndex = -1; CalibrationOverlayVisible = false; }
    [RelayCommand] public void ToggleLiveInk() { LiveInkActive = !LiveInkActive; Core.MagicHomography.LiveInkActive = LiveInkActive; }
    [RelayCommand] public void ToggleSpotlightDimmer() { SpotlightDimmerActive = !SpotlightDimmerActive; Core.MagicHomography.SpotlightDimmerActive = SpotlightDimmerActive; }
    [RelayCommand] public void AddSuperHubItem() { if (string.IsNullOrWhiteSpace(SuperHubDraft)) return; string txt = SuperHubDraft.Trim(); Core.SuperHub.Add("text", txt.Length > 34 ? txt[..34] : txt, txt, "PC"); _clipCoordinator.ProcessIncomingText(txt, false, 60, out _); SuperHubDraft = ""; RefreshSuperHubCollection(); }

    [RelayCommand]
    public async Task CheckGitHubUpdatesAsync()
    {
        RunOnUi(() => UpdateStatusLabel = IsFa ? "بررسی آپدیت..." : "Checking...");
        var res = await UpdateCheckService.CheckLatestAsync("v0.5.1");
        _latestUpdate = res;
        RunOnUi(() =>
        {
            if (res.Checked && res.UpdateAvailable) { UpdateAvailable = true; UpdateStatusLabel = (IsFa ? "⬇ آپدیت: " : "⬇ Update: ") + res.LatestVersion; UpdateDetailStatus = $"{res.LatestVersion} ({res.ZipAssetName})"; }
            else if (res.Checked) { UpdateAvailable = false; UpdateStatusLabel = IsFa ? "✓ به‌روز (v0.5.1)" : "✓ Up to date (v0.5.1)"; UpdateDetailStatus = IsFa ? "آخرین نسخه (v0.5.1) نصب است." : "You are on v0.5.1."; }
            else UpdateStatusLabel = "v0.5.1";
        });
    }

    [RelayCommand]
    public async Task ApplyOnlineGitHubUpdateAsync()
    {
        if (IsApplyingUpdate) return;
        if (_latestUpdate is null || !_latestUpdate.CanSelfUpdate) await CheckGitHubUpdatesAsync();
        if (_latestUpdate is null || !_latestUpdate.CanSelfUpdate) { OpenGitHubRepo(); return; }
        RunOnUi(() => IsApplyingUpdate = true);
        try
        {
            string safeDir = SafeUpdateVerifier.ResolveSafeUpdatesDirectory();
            Directory.CreateDirectory(safeDir);
            if (!string.IsNullOrWhiteSpace(_latestUpdate.ApkDownloadUrl))
                await UpdateCheckService.DownloadFileWithProgressAsync(_latestUpdate.ApkDownloadUrl, Path.Combine(_adbMgr.BinDir, "SyncFrameLink.apk"));
            string localZip = Path.Combine(safeDir, string.IsNullOrWhiteSpace(_latestUpdate.ZipAssetName) ? $"SyncFrame_{_latestUpdate.LatestVersion}.zip" : _latestUpdate.ZipAssetName);
            var prog = new Progress<(int Percent, string Status)>(p => RunOnUi(() => { UpdateDownloadPercent = p.Percent; UpdateDetailStatus = p.Status; }));
            if (await UpdateCheckService.DownloadFileWithProgressAsync(_latestUpdate.ZipDownloadUrl, localZip, prog))
                await ApplyLocalZipUpdateAsync(localZip);
        }
        finally { RunOnUi(() => IsApplyingUpdate = false); }
    }

    public async Task ApplyLocalZipUpdateAsync(string localZipPath)
    {
        if (string.IsNullOrWhiteSpace(localZipPath) || !File.Exists(localZipPath)) return;
        var plan = await Task.Run(() => SafeUpdateVerifier.StageAndInspectZip(localZipPath));
        if (!plan.Valid) { RunOnUi(() => { UpdateDetailStatus = plan.Error; StatusBanner = plan.Error; }); return; }
        string installRoot = WindowsScrcpyHost.ResolveAppRoot(AppContext.BaseDirectory);
        string curExe = Environment.ProcessPath ?? Path.Combine(installRoot, "SyncFrame.exe");
        string safeHelperExe = Path.Combine(plan.StagingDir, "SyncFrame.exe");
        if (File.Exists(curExe))
        {
            File.Copy(curExe, safeHelperExe, overwrite: true);
            foreach (string dll in Directory.GetFiles(Path.GetDirectoryName(curExe) ?? installRoot, "*.dll"))
            {
                string dName = Path.GetFileName(dll);
                if (dName.StartsWith("SyncFrame", StringComparison.OrdinalIgnoreCase) || dName.StartsWith("lib", StringComparison.OrdinalIgnoreCase) || dName.StartsWith("av_", StringComparison.OrdinalIgnoreCase))
                    File.Copy(dll, Path.Combine(plan.StagingDir, dName), overwrite: true);
            }
            Process.Start(new ProcessStartInfo { FileName = safeHelperExe, Arguments = $"--apply-update {Environment.ProcessId} \"{plan.PayloadRoot}\" \"{installRoot}\" \"{plan.Kind}\"", WorkingDirectory = plan.StagingDir, UseShellExecute = false });
            await Task.Delay(300);
            Environment.Exit(0);
        }
    }

    public void RefreshBugReportMarkdown()
    {
        BugReportMarkdown = AppLogger.BuildSafeDiagnosticMarkdown("v0.5.1", ThemeSkin, false, ActiveWorkspaceProfile, HasScrcpyBinaries, Devices.Count, SixDigitSas, BugUserNotes);
    }

    public bool HandleSpaceHotkeySafe()
    {
        DateTime now = DateTime.UtcNow;
        if ((now - _lastScreenToggleUtc).TotalMilliseconds < 550.0) return false;
        _lastScreenToggleUtc = now;
        _ = TogglePhoneScreenBlankAsync();
        return true;
    }

    private string ResolveActiveTarget() => !string.IsNullOrWhiteSpace(ConnectionTargetInput) ? ConnectionTargetInput.Trim() : SelectedDeviceSerial;
    private void ApplyFileFilter()
    {
        Files.Clear();
        string q = (FileSearchQuery ?? "").Trim();
        foreach (var f in _allDirEntries)
        {
            if (string.IsNullOrEmpty(q) || f.Name.Contains(q, StringComparison.OrdinalIgnoreCase))
            {
                _fileThumbsCache.TryGetValue(f.FullPath, out var thumb);
                Files.Add(new PhoneFileDisplayItem(f.Name, f.FullPath, f.IsDirectory, f.SizeBytes, f.ModifiedUtc, thumb));
            }
        }
    }
    private void UpdateCalibrationTargetUi()
    {
        (CalibrationInstruction, CalibrationPositionBadge, CalDotHoriz, CalDotVert) = CalibrationStepIndex switch
        {
            0 => (IsFa ? "نقطه ۱ از ۵ — لبه بالای گوشی را سمت مرکز صفحه بگیر" : "Target 1/5 — Aim at Screen Center", "50% , 50%", HorizontalAlignment.Center, VerticalAlignment.Center),
            1 => (IsFa ? "نقطه ۲ از ۵ — گوشه بالا-چپ صفحه" : "Target 2/5 — Top-Left Corner", "4% , 6%", HorizontalAlignment.Left, VerticalAlignment.Top),
            2 => (IsFa ? "نقطه ۳ از ۵ — گوشه بالا-راست صفحه" : "Target 3/5 — Top-Right Corner", "96% , 6%", HorizontalAlignment.Right, VerticalAlignment.Top),
            3 => (IsFa ? "نقطه ۴ از ۵ — گوشه پایین-راست صفحه" : "Target 4/5 — Bottom-Right Corner", "96% , 92%", HorizontalAlignment.Right, VerticalAlignment.Bottom),
            _ => (IsFa ? "نقطه ۵ از ۵ — گوشه پایین-چپ صفحه" : "Target 5/5 — Bottom-Left Corner", "4% , 92%", HorizontalAlignment.Left, VerticalAlignment.Bottom)
        };
    }
    private void RefreshSuperHubCollection() { SuperHubItems.Clear(); foreach (var it in Core.SuperHub.GetAll()) SuperHubItems.Add(it); }
    private void RefreshPcTelemetry() { var mem = _systemService.GetMemoryStats(); if (mem.Ok) RunOnUi(() => { PcRamDisplay = $"{mem.RamPct}%"; TelemetrySummary = $"PC RAM: {mem.RamPct}% ({mem.UsedGb:F1}/{mem.TotalGb:F0} GB) • {ActiveWorkspaceProfile}"; }); }

    public void Dispose()
    {
        AppLogger.Info("Shutdown", "SyncFrame v0.5.1 shutting down cleanly (sending pc_disconnect)");
        _uiTimer?.Stop();
        // CRITICAL FIX (Bug #19): Explicitly notify Android companion to close cleanly with 0% battery drain!
        _bridgeServer.SendPcDisconnectSync();
        string t = ResolveActiveTarget();
        if (!string.IsNullOrWhiteSpace(t))
        {
            try { _displayPower.RestoreDriftedOnDisconnectAsync(t).Wait(1200); } catch { }
        }
        _clipCoordinator.Dispose();
        _audioPlayer.Dispose();
        _dexAudioHost.Dispose();
        _scrcpyHost.Dispose();
        _transferEngine.Dispose();
        _bridgeServer.Dispose();
        if (KillAdbOnExit && _adbMgr.HasRequiredBinaries)
        {
            try { _adbMgr.RunAdbAsync("kill-server", 2000).Wait(1500); } catch { }
        }
        _jobGuard.Dispose();
    }
}
