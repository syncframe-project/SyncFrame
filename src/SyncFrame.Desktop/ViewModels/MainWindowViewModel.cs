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

public sealed partial class MainWindowViewModel : ObservableObject, IDisposable
{
    private readonly IPlatformProcessGuard _jobGuard;
    private readonly IPlatformInputInjector _inputInjector;
    private readonly IPlatformSystemService _systemService;
    private readonly IPlatformAudioPlayer _audioPlayer;
    private readonly AdbProcessManager _adbMgr;
    private readonly WindowsScrcpyHost _scrcpyHost;
    private readonly CompanionBridgeServer _bridgeServer;
    private readonly ChunkedTransferEngine _transferEngine;
    private readonly PhoneAudioLibraryService _audioLib;
    private readonly DisplayPowerService _displayPower;
    private readonly ClipboardSyncCoordinator _clipCoordinator;
    private readonly ScrcpyCapabilities _scrcpyCaps = new();
    private readonly string _assetsDir;
    private readonly bool _enableBackgroundTimers;
    private readonly DispatcherTimer? _uiTimer;
    private UpdateCheckResult? _latestUpdate;
    private DateTime _lastScreenToggleUtc = DateTime.MinValue;
    private List<PhoneFileEntry> _allDirEntries = [];
    private List<LyricLine> _loadedLyrics = [];
    private int _omniEngineIdx;
    private bool _suppressSave;

    public EventDrivenCoreEngine Core { get; }

    public event Action? OpenDexWindowRequested;
    public event Action? OpenSetupWizardRequested;
    public event Action<string>? OpenToolModalRequested;

    // -----------------------------------------------------------------
    // Language, Layout & Global State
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

    // Real Asset Bitmaps (Logo + 4 Wallpaper Thumbnails + Active DeX Wallpaper!)
    [ObservableProperty] private Bitmap? _logoBitmap;
    [ObservableProperty] private Bitmap? _activeWallpaperBitmap;
    [ObservableProperty] private Bitmap? _wpThumbLogo;
    [ObservableProperty] private Bitmap? _wpThumbRose;
    [ObservableProperty] private Bitmap? _wpThumbFeather;
    [ObservableProperty] private Bitmap? _wpThumbOwl;
    [ObservableProperty] private Bitmap? _quickLookBitmap;
    [ObservableProperty] private string _quickLookTitle = "";
    [ObservableProperty] private bool _quickLookVisible;

    [ObservableProperty] private string _activeWallpaperFile = "dex_wp_logo.png";
    [ObservableProperty] private string _activeWallpaperName = "SyncFrame Glass";
    [ObservableProperty] private bool _dockAtTop;
    [ObservableProperty] private string _activeDexSheet = "";
    [ObservableProperty] private string _liveClockTime = DateTime.Now.ToString("HH:mm");
    [ObservableProperty] private string _liveClockDate = JalaliCalendarHelper.FormatJalaliShort(DateTime.Now);
    [ObservableProperty] private string _liveJalaliFull = JalaliCalendarHelper.FormatJalaliFull(DateTime.Now);
    [ObservableProperty] private string _liveGregorianFull = JalaliCalendarHelper.FormatGregorianFull(DateTime.Now);
    [ObservableProperty] private string _omniSearchEngineLabel = "G Google";
    [ObservableProperty] private string _omniSearchQuery = "";

    // Setup Wizard, Modals, Bug Reporter & Cache Cleaner
    [ObservableProperty] private int _wizardTabIndex;
    [ObservableProperty] private string _manualPairAddr = "";
    [ObservableProperty] private string _manualPairCode = "";
    [ObservableProperty] private string _wizardStatusText = "";
    [ObservableProperty] private string _activeToolModal = "Settings";
    [ObservableProperty] private int _activeSettingsTab;
    [ObservableProperty] private string _bugUserNotes = "";
    [ObservableProperty] private string _bugReportMarkdown = "";
    [ObservableProperty] private string _cacheSummaryText = "";

    // Dual-Skin + Independent Local Pure Black + Glass Controls + Color Swatches
    [ObservableProperty] private string _themeSkin = "Glass";
    [ObservableProperty] private bool _pureBlackAmoled; // STRICTLY local PC setting!
    [ObservableProperty] private string _glassBackdropStyle = "Acrylic";
    [ObservableProperty] private double _glassOpacity = 0.42;
    [ObservableProperty] private string _activeSeedHex = "#38BDF8";
    [ObservableProperty] private string _activeWorkspaceProfile = "Work";

    // Customizable Persistent Folders
    [ObservableProperty] private string _sharedFilesSaveFolder = "";
    [ObservableProperty] private string _scansSaveFolder = "";
    [ObservableProperty] private string _audioCacheFolder = "";

    // Privacy Shield & 5-Point Calibration Overlay (Real Target Coordinates!)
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
    [ObservableProperty] private PhoneFileEntry? _selectedFile;
    [ObservableProperty] private int _transferPercent;
    [ObservableProperty] private string _transferStatus = "STP/2 (Port 27190) Ready • Byte-Range Resume + SHA-256";

    // REAL NAudio Audio Studio 2.0 (Live Playback + 10-Band BiQuad EQ + SeekBar + Lyrics!)
    [ObservableProperty] private string _activeEqPresetId = "iem_harman";
    [ObservableProperty] private string _activeEqSummary = "Harman IEM Studio";
    [ObservableProperty] private bool _wasapiExclusiveBitPerfect;
    [ObservableProperty] private bool _isAudioPlaying;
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

    // Mirror, Webcam, Dialer & DeX Widgets
    [ObservableProperty] private string _cameraFacing = "front";
    [ObservableProperty] private string _cameraResolution = "1920x1080";
    [ObservableProperty] private bool _recordMkvEnabled;
    [ObservableProperty] private string _dialerNumber = "";
    [ObservableProperty] private string _quickNoteText = "";
    [ObservableProperty] private string _todoDraft = "";
    [ObservableProperty] private string _focusTimerLabel = "25:00";
    [ObservableProperty] private string _superHubDraft = "";
    [ObservableProperty] private string _telemetrySummary = "";
    [ObservableProperty] private int _phoneBatteryLevel = 96;
    [ObservableProperty] private string _phoneTempText = "28.0°C";

    public ObservableCollection<AdbDeviceInfo> Devices { get; } = [];
    public ObservableCollection<PhoneFileEntry> Files { get; } = [];
    public ObservableCollection<PhoneAudioTrack> PhoneTracks { get; } = [];
    public ObservableCollection<AndroidAppEntry> PhoneApps { get; } = [];
    public ObservableCollection<SuperHubItem> SuperHubItems { get; } = [];
    public ObservableCollection<ClipboardActionChip> ClipboardChips { get; } = [];
    public ObservableCollection<string> TodoItems { get; } = [];

    // -----------------------------------------------------------------
    // Computed Active-State & Alignment Properties (Zero Mixing, Accurate DeX Positioning!)
    // -----------------------------------------------------------------
    public bool NeedsScrcpyBinaries => !HasScrcpyBinaries;
    public bool IsMaterialSkin => string.Equals(ThemeSkin, "Material", StringComparison.OrdinalIgnoreCase);
    public bool IsGlassSkin => !IsMaterialSkin;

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

    public bool IsSheetApps => ActiveDexSheet == "Apps";
    public bool IsSheetWallpapers => ActiveDexSheet == "Wallpapers";
    public bool IsSheetQuickSettings => ActiveDexSheet == "QuickSettings";
    public bool IsSheetSuperHub => ActiveDexSheet == "SuperHub";
    public bool HasOpenDexSheet => !string.IsNullOrEmpty(ActiveDexSheet);

    // Accurate DeX Sheet Alignment: Apps/Wallpapers=Left, SuperHub=Center, QuickSettings=Right!
    public HorizontalAlignment DexSheetHorizAlign => ActiveDexSheet switch
    {
        "Apps" or "Wallpapers" => HorizontalAlignment.Left,
        "QuickSettings" => HorizontalAlignment.Right,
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

    // -----------------------------------------------------------------
    // 100% Unified Localized Strings (Zero Hardcoded Language Mixing!)
    // -----------------------------------------------------------------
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
    public string TSetLocalPureBlack => S("SetLocalPureBlack");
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
    public string TDexQuickSettings => S("DexQuickSettings");
    public string TDexSuperHub => S("DexSuperHub");
    public string TDexDockToggle => S("DexDockToggle");
    public string TDexSearchPh => S("DexSearchPh");
    public string TDexPhoneAppsHdr => S("DexPhoneAppsHdr");
    public string TDexLoadAppsBtn => S("DexLoadAppsBtn");
    public string TDexLaunchFullBtn => S("DexLaunchFullBtn");
    public string TDexScreenBlankBtn => S("DexScreenBlankBtn");
    public string TDexClose => S("DexClose");

    public MainWindowViewModel(bool startNetworkListeners = true)
    {
        _enableBackgroundTimers = startNetworkListeners;
        _suppressSave = true;

        _jobGuard = new WindowsProcessJobGuard();
        _inputInjector = new WindowsInputInjector();
        _systemService = new WindowsSystemService();
        _audioPlayer = new WindowsAudioPlayer();

        Core = new EventDrivenCoreEngine("#38BDF8");
        _adbMgr = new AdbProcessManager(Core.Adb);
        _scrcpyHost = new WindowsScrcpyHost(_jobGuard);
        _bridgeServer = new CompanionBridgeServer(27189);
        _audioLib = new PhoneAudioLibraryService(Core.Adb);
        _displayPower = new DisplayPowerService(Core.Adb);
        _clipCoordinator = new ClipboardSyncCoordinator();

        string appRoot = WindowsScrcpyHost.ResolveAppRoot(AppContext.BaseDirectory);
        _assetsDir = Path.Combine(appRoot, "app", "assets");

        // Load Persistent User Config from %LocalAppData%\SyncFrame\config.json!
        var saved = ConfigStore.Load();
        IsFa = !string.Equals(saved.Lang, "EN", StringComparison.OrdinalIgnoreCase);
        UiFlowDirection = IsFa ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        ThemeSkin = saved.ThemeSkin;
        PureBlackAmoled = saved.LocalPureBlack;
        GlassOpacity = Math.Clamp(saved.GlassOpacity, 0.15, 1.0);
        GlassBackdropStyle = saved.GlassBackdropStyle;
        ActiveSeedHex = saved.AccentSeedHex;
        ActiveWallpaperFile = saved.DexWallpaper;
        DockAtTop = saved.DockAtTop;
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

        _audioPlayer.Volume = (float)(AudioVolumePercent / 100.0);
        _audioPlayer.WasapiExclusive = WasapiExclusiveBitPerfect;
        ApplyEqPresetValues(ActiveEqPresetId);

        HasScrcpyBinaries = _adbMgr.HasRequiredBinaries;
        _transferEngine = new ChunkedTransferEngine(SharedFilesSaveFolder, ChunkedTransferEngine.DefaultDataPort);
        Core.AttachBridgeAndTransfer(_bridgeServer, _transferEngine);

        // ALL Background Events Safely Marshaled to UI Thread (ZERO Cross-Thread Crashes!)
        Core.LockPcRequested += () => _systemService.LockWorkstation();
        Core.StateChanged += s => RunOnUi(() => ApplyCoreStateOnUi(s));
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
        });
        _audioPlayer.PlaybackCompleted += () => RunOnUi(() =>
        {
            IsAudioPlaying = false;
            PlayNextPhoneTrack();
        });
        _clipCoordinator.SafeTextReceived += (txt, chips) => RunOnUi(() =>
        {
            ClipboardChips.Clear();
            foreach (var c in chips) ClipboardChips.Add(c);
        });
        _bridgeServer.MagicInputReceived += HandleMagicInput;

        if (startNetworkListeners)
        {
            try { _bridgeServer.Start(); } catch (Exception ex) { AppLogger.Exception("BridgeStart", ex); }
            try { _transferEngine.Start(); } catch (Exception ex) { AppLogger.Exception("STP2Start", ex); }

            _uiTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(350) };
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

        LoadAssetBitmaps();
        ApplyThemeResourcesOnUi();
        RefreshCacheSummary();
        RefreshPcTelemetry();
        RefreshSuperHubCollection();
        _suppressSave = false;

        if (startNetworkListeners)
            _ = StartupAutoTasksAsync();
    }

    /// <summary>
    /// Guarantees any mutation of ObservableProperty, ObservableCollection or Avalonia Resources executes strictly on the UI Thread!
    /// </summary>
    private static void RunOnUi(Action action)
    {
        if (Dispatcher.UIThread.CheckAccess())
        {
            try { action(); } catch (Exception ex) { AppLogger.Exception("UiAction", ex); }
        }
        else
        {
            Dispatcher.UIThread.Post(() =>
            {
                try { action(); } catch (Exception ex) { AppLogger.Exception("UiPostedAction", ex); }
            });
        }
    }

    private void PersistConfigNow()
    {
        if (_suppressSave || !_enableBackgroundTimers) return;
        var cfg = new PersistedAppConfig
        {
            Lang = IsFa ? "FA" : "EN",
            ThemeSkin = ThemeSkin,
            LocalPureBlack = PureBlackAmoled,
            GlassOpacity = Math.Round(GlassOpacity, 2),
            GlassBackdropStyle = GlassBackdropStyle,
            AccentSeedHex = ActiveSeedHex,
            DexWallpaper = ActiveWallpaperFile,
            DockAtTop = DockAtTop,
            ActiveWorkspaceProfile = ActiveWorkspaceProfile,
            LastConnectedTarget = ConnectionTargetInput,
            MagicSensitivity = MagicSensitivity,
            ActiveEqPresetId = ActiveEqPresetId,
            WasapiExclusiveBitPerfect = WasapiExclusiveBitPerfect,
            AudioVolumePercent = AudioVolumePercent,
            DownloadsFolder = SharedFilesSaveFolder,
            ScansFolder = ScansSaveFolder,
            AudioCacheFolder = AudioCacheFolder,
            MonitorCalibrationProfilesJson = Core.MagicHomography.SerializeProfilesJson()
        };
        Task.Run(() => ConfigStore.SaveAtomic(cfg));
    }

    // -----------------------------------------------------------------
    // Property Change Hooks (Thread-Safe + Persistent)
    // -----------------------------------------------------------------
    partial void OnIsFaChanged(bool value)
    {
        UiFlowDirection = value ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        ConnectionBadge = Core.Snapshot.Connected ? (Core.Snapshot.IsEncrypted ? S("ConnectedGcm") : S("Connected")) : S("Standby");
        OnPropertyChanged(string.Empty); // Cleanly refreshes all T* localized bindings across every open window!
        PersistConfigNow();
    }

    partial void OnHasScrcpyBinariesChanged(bool value) => OnPropertyChanged(nameof(NeedsScrcpyBinaries));
    partial void OnFileSearchQueryChanged(string value) => ApplyFileFilter();
    partial void OnBugUserNotesChanged(string value) => RefreshBugReportMarkdown();
    partial void OnWizardTabIndexChanged(int value) { OnPropertyChanged(nameof(IsWizTab0)); OnPropertyChanged(nameof(IsWizTab1)); OnPropertyChanged(nameof(IsWizTab2)); }
    partial void OnActiveSettingsTabChanged(int value)
    {
        OnPropertyChanged(nameof(IsSettingsTab0)); OnPropertyChanged(nameof(IsSettingsTab1));
        OnPropertyChanged(nameof(IsSettingsTab2)); OnPropertyChanged(nameof(IsSettingsTab3)); OnPropertyChanged(nameof(IsSettingsTab4));
    }
    partial void OnActiveToolModalChanged(string value)
    {
        OnPropertyChanged(nameof(IsModalAudio)); OnPropertyChanged(nameof(IsModalFiles)); OnPropertyChanged(nameof(IsModalMirrorWebcam));
        OnPropertyChanged(nameof(IsModalMagic)); OnPropertyChanged(nameof(IsModalSettings)); OnPropertyChanged(nameof(IsModalBugReport)); OnPropertyChanged(nameof(IsModalUpdater));
    }
    partial void OnActiveDexSheetChanged(string value)
    {
        OnPropertyChanged(nameof(IsSheetApps)); OnPropertyChanged(nameof(IsSheetWallpapers)); OnPropertyChanged(nameof(IsSheetQuickSettings));
        OnPropertyChanged(nameof(IsSheetSuperHub)); OnPropertyChanged(nameof(HasOpenDexSheet)); OnPropertyChanged(nameof(DexSheetHorizAlign));
    }
    partial void OnDockAtTopChanged(bool value)
    {
        OnPropertyChanged(nameof(DexDockVertAlign)); OnPropertyChanged(nameof(DexSheetVertAlign));
        OnPropertyChanged(nameof(DexDockMargin)); OnPropertyChanged(nameof(DexSheetMargin)); OnPropertyChanged(nameof(DexCanvasMargin));
        PersistConfigNow();
    }
    partial void OnThemeSkinChanged(string value) { OnPropertyChanged(nameof(IsMaterialSkin)); OnPropertyChanged(nameof(IsGlassSkin)); ApplyThemeResourcesOnUi(); PersistConfigNow(); }
    partial void OnPureBlackAmoledChanged(bool value) { ApplyThemeResourcesOnUi(); PersistConfigNow(); }
    partial void OnGlassOpacityChanged(double value) { OnPropertyChanged(nameof(TSetOpacityLbl)); ApplyThemeResourcesOnUi(); PersistConfigNow(); }
    partial void OnGlassBackdropStyleChanged(string value)
    {
        OnPropertyChanged(nameof(IsStyleAcrylic)); OnPropertyChanged(nameof(IsStyleMica)); OnPropertyChanged(nameof(IsStyleBlur)); OnPropertyChanged(nameof(IsStyleCrystal));
        PersistConfigNow();
    }
    partial void OnActiveSeedHexChanged(string value)
    {
        OnPropertyChanged(nameof(IsSeedCyan)); OnPropertyChanged(nameof(IsSeedViolet)); OnPropertyChanged(nameof(IsSeedEmerald));
        OnPropertyChanged(nameof(IsSeedAmber)); OnPropertyChanged(nameof(IsSeedRose));
        ApplyThemeResourcesOnUi(); PersistConfigNow();
    }
    partial void OnActiveWallpaperFileChanged(string value)
    {
        OnPropertyChanged(nameof(IsWpLogo)); OnPropertyChanged(nameof(IsWpRose)); OnPropertyChanged(nameof(IsWpFeather)); OnPropertyChanged(nameof(IsWpOwl));
        LoadWallpaperBitmap(value); PersistConfigNow();
    }
    partial void OnActiveEqPresetIdChanged(string value)
    {
        OnPropertyChanged(nameof(IsEqFlat)); OnPropertyChanged(nameof(IsEqIem)); OnPropertyChanged(nameof(IsEqVocal));
        OnPropertyChanged(nameof(IsEqBass)); OnPropertyChanged(nameof(IsEqNight));
        PersistConfigNow();
    }
    partial void OnActiveWorkspaceProfileChanged(string value)
    {
        OnPropertyChanged(nameof(IsProfWork)); OnPropertyChanged(nameof(IsProfGaming)); OnPropertyChanged(nameof(IsProfMedia));
        PersistConfigNow();
    }
    partial void OnWasapiExclusiveBitPerfectChanged(bool value) { _audioPlayer.WasapiExclusive = value; PersistConfigNow(); }
    partial void OnAudioVolumePercentChanged(double value) { _audioPlayer.Volume = (float)(Math.Clamp(value, 0, 100) / 100.0); PersistConfigNow(); }
    partial void OnEqBand0Changed(double v) => _audioPlayer.SetEqBandGain(0, v);
    partial void OnEqBand1Changed(double v) => _audioPlayer.SetEqBandGain(1, v);
    partial void OnEqBand2Changed(double v) => _audioPlayer.SetEqBandGain(2, v);
    partial void OnEqBand3Changed(double v) => _audioPlayer.SetEqBandGain(3, v);
    partial void OnEqBand4Changed(double v) => _audioPlayer.SetEqBandGain(4, v);
    partial void OnEqBand5Changed(double v) => _audioPlayer.SetEqBandGain(5, v);
    partial void OnEqBand6Changed(double v) => _audioPlayer.SetEqBandGain(6, v);
    partial void OnEqBand7Changed(double v) => _audioPlayer.SetEqBandGain(7, v);
    partial void OnEqBand8Changed(double v) => _audioPlayer.SetEqBandGain(8, v);
    partial void OnEqBand9Changed(double v) => _audioPlayer.SetEqBandGain(9, v);

    private void OnUiTick()
    {
        var now = DateTime.Now;
        LiveClockTime = now.ToString("HH:mm");
        LiveClockDate = IsFa ? JalaliCalendarHelper.FormatJalaliShort(now) : now.ToString("yyyy/MM/dd");
        LiveJalaliFull = JalaliCalendarHelper.FormatJalaliFull(now);
        LiveGregorianFull = JalaliCalendarHelper.FormatGregorianFull(now);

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
        if (cur is not null)
        {
            ActiveLyricPrimary = cur.PrimaryText;
            ActiveLyricSecondary = cur.SecondaryText;
        }
    }

    private static string FormatMmSs(double sec)
    {
        int s = Math.Max(0, (int)sec);
        return $"{s / 60:D2}:{s % 60:D2}";
    }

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
        Bitmap? TryLoad(string fn)
        {
            try
            {
                string p = Path.Combine(_assetsDir, fn);
                return File.Exists(p) ? new Bitmap(p) : null;
            }
            catch { return null; }
        }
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
        }
        catch { }
    }

    public void ApplyThemeResourcesOnUi()
    {
        RunOnUi(() => LuminaThemeManager.ApplyLiveResources(ThemeSkin, PureBlackAmoled, GlassOpacity, ActiveSeedHex));
    }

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

    // -----------------------------------------------------------------
    // Startup, Real Wireless + USB Connection, Auto-Download & Auto-Update
    // -----------------------------------------------------------------
    private async Task StartupAutoTasksAsync()
    {
        try
        {
            if (!_adbMgr.HasRequiredBinaries)
                await DownloadOfficialBinariesAsync();
            else
                await ScanDevicesAsync();

            await CheckGitHubUpdatesAsync();
        }
        catch (Exception ex) { AppLogger.Exception("StartupAuto", ex); }
    }

    [RelayCommand] public void OpenDexWorkspace() => OpenDexWindowRequested?.Invoke();
    [RelayCommand] public void OpenSetupWizard() { WizardTabIndex = 0; OpenSetupWizardRequested?.Invoke(); }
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
    [RelayCommand] public void SelectSkin(string skin) { ThemeSkin = skin; Core.ConfigSync.ApplyLocalChange("ThemeSkin", skin); }
    [RelayCommand] public void TogglePureBlackAmoled() => PureBlackAmoled = !PureBlackAmoled;
    [RelayCommand] public void SelectGlassBackdropStyle(string style) { GlassBackdropStyle = style; Core.ConfigSync.ApplyLocalChange("GlassBackdropStyle", style); }
    [RelayCommand] public void SelectSeedColor(string hex) { ActiveSeedHex = hex; Core.ApplyCoverSeed(hex); }
    [RelayCommand] public void SelectWizardTab(string idxStr) { if (int.TryParse(idxStr, out int i)) WizardTabIndex = Math.Clamp(i, 0, 2); }
    [RelayCommand] public void SelectSettingsTab(string idxStr) { if (int.TryParse(idxStr, out int i)) ActiveSettingsTab = Math.Clamp(i, 0, 4); }
    [RelayCommand] public void ToggleDexSheet(string sheet) => ActiveDexSheet = ActiveDexSheet == sheet ? "" : sheet;
    [RelayCommand] public void CloseDexSheet() => ActiveDexSheet = "";
    [RelayCommand] public void ToggleDockPosition() => DockAtTop = !DockAtTop;
    [RelayCommand] public void TogglePrivacyShield() => Core.SetPrivacyShield(!PrivacyShieldActive, notifyRemote: true);
    [RelayCommand] public void CloseQuickLook() => QuickLookVisible = false;

    [RelayCommand]
    public async Task DownloadOfficialBinariesAsync()
    {
        if (IsDownloadingBinaries) return;
        RunOnUi(() => { IsDownloadingBinaries = true; BinaryDownloadPercent = 5; });
        try
        {
            var prog = new Progress<(int Percent, string Status)>(p => RunOnUi(() =>
            {
                BinaryDownloadPercent = p.Percent;
                BinaryDownloadStatus = p.Status;
                StatusBanner = p.Status;
            }));
            var (ok, msg) = await BinaryInstaller.DownloadAndInstallOfficialScrcpyAsync(_adbMgr.BinDir, prog);
            _adbMgr.RefreshBinaryPaths();
            RunOnUi(() =>
            {
                HasScrcpyBinaries = _adbMgr.HasRequiredBinaries;
                BinaryDownloadStatus = msg;
                StatusBanner = msg;
            });
            if (ok) await ScanDevicesAsync();
        }
        finally { RunOnUi(() => IsDownloadingBinaries = false); }
    }

    [RelayCommand]
    public async Task ScanDevicesAsync()
    {
        if (!_adbMgr.HasRequiredBinaries)
        {
            RunOnUi(() => StatusBanner = S("BinMissing"));
            return;
        }

        RunOnUi(() => StatusBanner = IsFa ? "در حال راه‌اندازی ADB و اتصال (USB / Wi-Fi / mDNS)..." : "Starting ADB & scanning USB / Wi-Fi / mDNS...");
        string reqTarget = ConnectionTargetInput.Trim();
        var conn = await _adbMgr.ConnectTargetAsync(reqTarget);

        // If no USB or manual IP succeeded, auto-discover Android 11-17 Wireless Debugging via mDNS!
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
        RunOnUi(() =>
        {
            Devices.Clear();
            foreach (var d in found) Devices.Add(d);
        });

        if (conn.Success && !string.IsNullOrWhiteSpace(conn.ResolvedTarget))
        {
            string tgt = conn.ResolvedTarget;
            string model = found.FirstOrDefault(d => d.Serial == tgt)?.Model ?? tgt;
            await _displayPower.CaptureSnapshotAsync(tgt);
            var wake = await _adbMgr.SetupReverseTunnelsAndWakeCompanionAsync(tgt, allowAutoUpdateApk: true);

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
            RunOnUi(() => StatusBanner = IsFa ? $"اتصال برقرار نشد: {conn.Message}" : conn.Message);
        }
        RefreshPcTelemetry();
    }

    [RelayCommand]
    public async Task DiscoverWirelessMdnsAsync()
    {
        RunOnUi(() => WizardStatusText = IsFa ? "در حال جستجوی خودکار گوشی‌های بی‌سیم (mDNS)..." : "Probing local Wi-Fi via mDNS...");
        var eps = await _adbMgr.DiscoverWirelessEndpointsAsync();
        if (eps.Count == 0)
        {
            RunOnUi(() => WizardStatusText = IsFa ? "گوشی بی‌سیمی پیدا نشد. مطمئن شو Wireless Debugging روشن است یا با کابل یک‌بار USB→WiFi را بزن." : "No wireless phone found. Enable Wireless Debugging or run USB→WiFi once.");
            return;
        }
        RunOnUi(() => ConnectionTargetInput = eps[0]);
        await ScanDevicesAsync();
        RunOnUi(() => WizardStatusText = $"✓ Discovered: {string.Join(", ", eps)}");
    }

    [RelayCommand]
    public async Task PairWirelessDeviceAsync()
    {
        RunOnUi(() => WizardStatusText = IsFa ? "در حال جفت‌سازی دیباگ بی‌سیم..." : "Pairing Wireless Debugging...");
        var (ok, msg) = await _adbMgr.PairWirelessAsync(ManualPairAddr, ManualPairCode);
        RunOnUi(() => WizardStatusText = ok ? $"✓ {msg}" : $"⚠ {msg}");
        if (ok) await DiscoverWirelessMdnsAsync();
    }

    [RelayCommand]
    public async Task RunUsbToWifiEnableAsync()
    {
        RunOnUi(() => WizardStatusText = IsFa ? "در حال فعال‌سازی اتصال بی‌سیم (پورت 5555)..." : "Enabling Wi-Fi ADB (port 5555)...");
        var devs = await _adbMgr.ScanOnlineDevicesAsync();
        var usb = devs.FirstOrDefault(d => !d.IsTcpIp && d.State == "device");
        if (usb is null)
        {
            RunOnUi(() => WizardStatusText = IsFa ? "ابتدا گوشی را با کابل USB وصل کن و پیام USB Debugging را تایید کن." : "Plug your phone via USB cable and accept USB Debugging first.");
            return;
        }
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
        RunOnUi(() =>
        {
            HealthDoctorSummary = $"{scStr}\n• PC LAN IP: {LocalLanIp}\n• ADB Devices: {Devices.Count}\n• Secure v2 SAS: {SixDigitSas}";
            WizardStatusText = HealthDoctorSummary;
        });
    }

    // -----------------------------------------------------------------
    // REAL Audio Studio 2.0 (Local FLAC/MP3 + Phone Music Scanner + Live 10-Band EQ!)
    // -----------------------------------------------------------------
    public void PlayLocalAudioFile(string localPath)
    {
        if (string.IsNullOrWhiteSpace(localPath) || !File.Exists(localPath)) return;
        var meta = AudioTagReader.ReadFlacMetadata(localPath);
        _loadedLyrics = AudioStudioEngine.ParseBilingualAndEnhancedLrc(meta.EmbeddedLyrics);
        if (_loadedLyrics.Count == 0)
        {
            string sideLrc = Path.ChangeExtension(localPath, ".lrc");
            if (File.Exists(sideLrc))
                _loadedLyrics = AudioStudioEngine.ParseBilingualAndEnhancedLrc(File.ReadAllText(sideLrc));
        }

        bool ok = _audioPlayer.LoadAndPlay(localPath);
        RunOnUi(() =>
        {
            IsAudioPlaying = ok;
            NowPlayingTitle = string.IsNullOrWhiteSpace(meta.Title) ? Path.GetFileNameWithoutExtension(localPath) : meta.Title;
            NowPlayingArtist = string.IsNullOrWhiteSpace(meta.Artist) ? meta.FolderName : meta.Artist;
            AudioFormatBadge = $"{meta.FormatLabel}{(meta.BitrateKbps > 0 ? $" • {meta.BitrateKbps} kbps" : "")}";
            ActiveLyricPrimary = _loadedLyrics.Count > 0 ? _loadedLyrics[0].PrimaryText : (IsFa ? "در حال پخش با اکولایزر ۱۰ بانده زنده" : "Playing with live 10-Band Parametric EQ");
            ActiveLyricSecondary = _loadedLyrics.Count > 0 ? _loadedLyrics[0].SecondaryText : AudioFormatBadge;
            StatusBanner = ok ? $"♪ {NowPlayingTitle}" : "Audio playback failed";
        });
    }

    [RelayCommand]
    public async Task ScanPhoneMusicLibraryAsync()
    {
        string tgt = ResolveActiveTarget();
        if (string.IsNullOrWhiteSpace(tgt))
        {
            RunOnUi(() => StatusBanner = IsFa ? "ابتدا گوشی را وصل کن." : "Connect your phone first.");
            return;
        }
        RunOnUi(() => StatusBanner = IsFa ? "در حال اسکن پوشه موزیک گوشی..." : "Scanning phone music library...");
        var tracks = await _audioLib.ScanPhoneMusicAsync(tgt, AudioCacheFolder, "/sdcard/Music");
        RunOnUi(() =>
        {
            PhoneTracks.Clear();
            foreach (var t in tracks) PhoneTracks.Add(t);
            StatusBanner = IsFa ? $"✓ {tracks.Count} آهنگ در گوشی پیدا شد" : $"✓ Found {tracks.Count} tracks on phone";
        });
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
            if (_loadedLyrics.Count > 0)
                RunOnUi(() => { ActiveLyricPrimary = _loadedLyrics[0].PrimaryText; ActiveLyricSecondary = _loadedLyrics[0].SecondaryText; });
        }
    }

    [RelayCommand] public void ToggleAudioPlayPause() { _audioPlayer.TogglePlayPause(); IsAudioPlaying = _audioPlayer.IsPlaying; }
    [RelayCommand] public void StopAudioPlayer() { _audioPlayer.Stop(); IsAudioPlaying = false; AudioPositionSec = 0; AudioPosLabel = "00:00"; }

    [RelayCommand]
    public void PlayNextPhoneTrack()
    {
        if (PhoneTracks.Count == 0) return;
        int idx = SelectedPhoneTrack is null ? -1 : PhoneTracks.IndexOf(SelectedPhoneTrack);
        SelectedPhoneTrack = PhoneTracks[(idx + 1) % PhoneTracks.Count];
        _ = PlaySelectedPhoneTrackAsync();
    }

    [RelayCommand]
    public void PlayPrevPhoneTrack()
    {
        if (PhoneTracks.Count == 0) return;
        int idx = SelectedPhoneTrack is null ? 0 : PhoneTracks.IndexOf(SelectedPhoneTrack);
        SelectedPhoneTrack = PhoneTracks[(idx - 1 + PhoneTracks.Count) % PhoneTracks.Count];
        _ = PlaySelectedPhoneTrackAsync();
    }

    public void SeekAudioToSeconds(double sec) => _audioPlayer.Seek(TimeSpan.FromSeconds(sec));

    [RelayCommand]
    public void SelectEqPreset(string presetId)
    {
        ApplyEqPresetValues(presetId);
        Core.ConfigSync.ApplyLocalChange("ActiveEqPresetId", ActiveEqPresetId);
    }

    private void ApplyEqPresetValues(string presetId)
    {
        var p = AudioStudioEngine.GetPreset(presetId);
        ActiveEqPresetId = p.Id;
        ActiveEqSummary = $"{p.Name} • {p.TargetProfile}";
        EqBand0 = p.BandGainsDb[0]; EqBand1 = p.BandGainsDb[1]; EqBand2 = p.BandGainsDb[2];
        EqBand3 = p.BandGainsDb[3]; EqBand4 = p.BandGainsDb[4]; EqBand5 = p.BandGainsDb[5];
        EqBand6 = p.BandGainsDb[6]; EqBand7 = p.BandGainsDb[7]; EqBand8 = p.BandGainsDb[8];
        EqBand9 = p.BandGainsDb[9];
        _audioPlayer.ApplyEqBands(p.BandGainsDb);
    }

    [RelayCommand] public void ToggleWasapiExclusive() => WasapiExclusiveBitPerfect = !WasapiExclusiveBitPerfect;

    // -----------------------------------------------------------------
    // Phone Apps Drawer, Multi-Window Handoff, DeX Screen Blank & Files Quick Look
    // -----------------------------------------------------------------
    [RelayCommand]
    public async Task LoadPhoneAppsAsync()
    {
        string tgt = ResolveActiveTarget();
        if (string.IsNullOrWhiteSpace(tgt)) return;
        var apps = await _adbMgr.ListInstalledPhoneAppsAsync(tgt);
        RunOnUi(() =>
        {
            PhoneApps.Clear();
            foreach (var a in apps) PhoneApps.Add(a);
        });
    }

    [RelayCommand]
    public void LaunchPhoneAppWindow(AndroidAppEntry? app)
    {
        string tgt = ResolveActiveTarget();
        if (app is null || string.IsNullOrWhiteSpace(tgt)) return;
        var plan = ScrcpyPlanBuilder.BuildAppWindowPlan(tgt, app.PackageName, app.Label, Core.ConfigSync.Current, _scrcpyCaps);
        _scrcpyHost.Launch(plan);
        ActiveDexSheet = "";
        StatusBanner = $"✓ Launched {app.Label} (scrcpy 5.2 Virtual Window)";
    }

    [RelayCommand]
    public async Task TogglePhoneScreenBlankAsync()
    {
        string tgt = ResolveActiveTarget();
        if (string.IsNullOrWhiteSpace(tgt)) return;
        bool blanked = await _displayPower.ToggleScreenBlankAsync(tgt);
        RunOnUi(() => StatusBanner = blanked ? (IsFa ? "صفحه گوشی خاموش شد (صرفه‌جویی باتری)" : "Phone screen powered off") : (IsFa ? "صفحه گوشی روشن شد" : "Phone screen restored"));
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
    }

    [RelayCommand]
    public async Task DownloadSelectedFileAsync()
    {
        string tgt = ResolveActiveTarget();
        if (SelectedFile is null || SelectedFile.IsDirectory || string.IsNullOrWhiteSpace(tgt)) return;
        string dst = Path.Combine(SharedFilesSaveFolder, SelectedFile.Name);
        var prog = new Progress<TransferProgressInfo>(p => RunOnUi(() =>
        {
            TransferPercent = p.Percent;
            TransferStatus = $"{SelectedFile.Name}: {p.Percent}% ({p.MegaBytesPerSec:F1} MB/s)";
        }));
        var (ok, err) = await Core.Adb.DownloadFileAsync(tgt, SelectedFile.FullPath, dst, SelectedFile.SizeBytes, prog);
        RunOnUi(() => StatusBanner = ok ? $"✓ Saved: {dst}" : $"Error: {err}");
    }

    public async Task UploadLocalFileAsync(string localPath)
    {
        string tgt = ResolveActiveTarget();
        if (string.IsNullOrWhiteSpace(tgt) || !File.Exists(localPath)) return;
        RunOnUi(() => StatusBanner = IsFa ? "در حال آپلود فایل به گوشی..." : "Uploading file to phone...");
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
        if (ext is not (".jpg" or ".jpeg" or ".png" or ".webp" or ".bmp"))
        {
            StatusBanner = IsFa ? "پیش‌نمایش برای فایل‌های تصویری فعال است." : "Quick Look supports image files (JPG/PNG/WEBP).";
            return;
        }
        string thumbDir = ConfigStore.GetDefaultThumbsDir();
        Directory.CreateDirectory(thumbDir);
        string tmp = Path.Combine(thumbDir, SelectedFile.Name);
        var (ok, _) = await Core.Adb.DownloadFileAsync(tgt, SelectedFile.FullPath, tmp, SelectedFile.SizeBytes);
        if (ok && File.Exists(tmp))
        {
            RunOnUi(() =>
            {
                try
                {
                    QuickLookBitmap = new Bitmap(tmp);
                    QuickLookTitle = SelectedFile.Name;
                    QuickLookVisible = true;
                }
                catch { }
            });
        }
    }

    [RelayCommand]
    public async Task ShareSelectedFileToPhoneAppAsync()
    {
        string tgt = ResolveActiveTarget();
        if (SelectedFile is null || SelectedFile.IsDirectory || string.IsNullOrWhiteSpace(tgt)) return;
        await Core.Adb.ShellAsync(tgt,
            $"am start -a android.intent.action.SEND -t '*/*' --es path \"{SelectedFile.FullPath}\" -n com.syncframe.link/.ShareDispatchActivity 2>/dev/null || true");
        RunOnUi(() => StatusBanner = $"✓ Dispatched {SelectedFile.Name} to Phone Share Sheet");
    }

    // -----------------------------------------------------------------
    // Folder Customization & Drive C: Cache Cleaner
    // -----------------------------------------------------------------
    public void SetCustomFolder(string kind, string folderPath)
    {
        if (string.IsNullOrWhiteSpace(folderPath)) return;
        switch (kind)
        {
            case "Downloads": SharedFilesSaveFolder = folderPath; break;
            case "Scans": ScansSaveFolder = folderPath; break;
            case "AudioCache": AudioCacheFolder = folderPath; break;
        }
        PersistConfigNow();
        RefreshCacheSummary();
        StatusBanner = $"✓ Folder updated: {folderPath}";
    }

    [RelayCommand]
    public void ResetFolderToDefault(string kind)
    {
        switch (kind)
        {
            case "Downloads": SharedFilesSaveFolder = _systemService.GetDownloadsDirectory(); break;
            case "Scans": ScansSaveFolder = _systemService.GetScansDirectory(); break;
            case "AudioCache": AudioCacheFolder = ConfigStore.GetDefaultAudioCacheDir(); break;
        }
        PersistConfigNow();
        RefreshCacheSummary();
    }

    [RelayCommand]
    public void RefreshCacheSummary()
    {
        var b = CacheCleanerService.MeasureCache(AudioCacheFolder);
        CacheSummaryText = IsFa
            ? $"کل کش SyncFrame: {b.TotalMegaBytes:F1} MB  (آپدیت‌ها: {b.UpdatesBytes / 1048576.0:F1} MB • صوتی: {b.AudioCacheBytes / 1048576.0:F1} MB • تامبنیل/وب‌ویو: {b.ThumbsAndLogsBytes / 1048576.0:F1} MB • Temp قدیم: {b.LegacyTempBytes / 1048576.0:F1} MB)"
            : $"Total SyncFrame Cache: {b.TotalMegaBytes:F1} MB  (Updates: {b.UpdatesBytes / 1048576.0:F1} MB • Audio: {b.AudioCacheBytes / 1048576.0:F1} MB • Thumbs/Logs: {b.ThumbsAndLogsBytes / 1048576.0:F1} MB • Legacy Temp: {b.LegacyTempBytes / 1048576.0:F1} MB)";
    }

    [RelayCommand]
    public void CleanAllCachesNow()
    {
        _audioPlayer.Stop();
        var (reclaimed, count) = CacheCleanerService.CleanAllCaches(AudioCacheFolder);
        RefreshCacheSummary();
        StatusBanner = IsFa
            ? $"✓ {reclaimed / 1048576.0:F1} مگابایت فضا ({count} مورد) با ایمنی کامل آزاد شد!"
            : $"✓ Reclaimed {reclaimed / 1048576.0:F1} MB ({count} items) safely!";
    }

    // -----------------------------------------------------------------
    // scrcpy Launches, Dialer, Profiles, Calibration, Updater & Bug Reporter
    // -----------------------------------------------------------------
    [RelayCommand] public void LaunchDexScrcpy() { string t = ResolveActiveTarget(); if (!string.IsNullOrWhiteSpace(t)) _scrcpyHost.Launch(ScrcpyPlanBuilder.BuildDesktopPlan(t, Core.ConfigSync.Current, _scrcpyCaps)); }
    [RelayCommand] public void LaunchMirror() { string t = ResolveActiveTarget(); if (!string.IsNullOrWhiteSpace(t)) _scrcpyHost.Launch(MirrorAndWebcamPlans.BuildMirrorPlan(t, Core.ConfigSync.Current, _scrcpyCaps)); }
    [RelayCommand]
    public void LaunchWebcam()
    {
        string t = ResolveActiveTarget();
        if (string.IsNullOrWhiteSpace(t)) return;
        string rec = Path.Combine(SharedFilesSaveFolder, $"SyncFrame_Cam_{DateTime.Now:yyyyMMdd_HHmmss}.mkv");
        _scrcpyHost.Launch(MirrorAndWebcamPlans.BuildWebcamPlan(t, CameraFacing, CameraResolution, 30, RecordMkvEnabled, rec));
    }
    [RelayCommand] public void LaunchAudioBridge() { string t = ResolveActiveTarget(); if (!string.IsNullOrWhiteSpace(t)) _scrcpyHost.Launch(ScrcpyPlanBuilder.BuildAudioStreamPlan(t, Core.ConfigSync.Current, "Audio")); }
    [RelayCommand] public void StopScrcpy() { _scrcpyHost.Stop(); StatusBanner = IsFa ? "استریم متوقف شد." : "Stopped scrcpy."; }
    [RelayCommand] public void SetCameraFacing(string facing) => CameraFacing = facing;
    [RelayCommand] public void SetCameraResolution(string res) => CameraResolution = res;
    [RelayCommand] public void OpenDownloadsFolder() => _systemService.OpenPathInFileManager(SharedFilesSaveFolder, false);
    [RelayCommand] public void OpenScansFolder() => _systemService.OpenPathInFileManager(ScansSaveFolder, false);
    [RelayCommand] public void OpenGitHubRepo() { try { Process.Start(new ProcessStartInfo("https://github.com/syncframe-project/SyncFrame") { UseShellExecute = true }); } catch { } }
    [RelayCommand] public void OpenGitHubIssues() { try { Process.Start(new ProcessStartInfo("https://github.com/syncframe-project/SyncFrame/issues/new?template=bug_report.yml") { UseShellExecute = true }); } catch { } }

    [RelayCommand]
    public async Task DialPhoneNumberAsync()
    {
        string clean = new(DialerNumber.Where(c => char.IsAsciiDigit(c) || c is '+' or '*' or '#').ToArray());
        string t = ResolveActiveTarget();
        if (string.IsNullOrEmpty(clean) || string.IsNullOrWhiteSpace(t)) return;
        await Core.Adb.ShellAsync(t, $"am start -a android.intent.action.DIAL -d 'tel:{clean}'");
    }

    [RelayCommand]
    public void ApplyWorkspaceProfile(string profileId)
    {
        if (Core.ConfigSync.ApplyWorkspaceProfile(profileId))
        {
            ActiveWorkspaceProfile = profileId;
            SelectEqPreset(Core.ConfigSync.Current.ActiveEqPresetId);
            var preset = ConfigSyncEngine.BuiltInProfiles.FirstOrDefault(p => p.Id == profileId);
            if (preset is not null) SelectWallpaper(preset.WallpaperFile);
            ApplyThemeResourcesOnUi();
        }
    }

    [RelayCommand]
    public void SelectWallpaper(string fileName)
    {
        ActiveWallpaperFile = fileName;
        ActiveWallpaperName = fileName switch
        {
            "dex_wp_rose.jpg" => "Crystal Rose",
            "dex_wp_feather.jpg" => "Crystal Wings",
            "dex_wp_owl.jpg" => "Crystal Owl",
            _ => "SyncFrame Glass"
        };
        Core.ConfigSync.ApplyLocalChange("DexWallpaper", fileName);
    }

    [RelayCommand] public void SetFocusMinutes(string mins) => FocusTimerLabel = $"{mins}:00";
    [RelayCommand] public void AddTodoItem() { if (!string.IsNullOrWhiteSpace(TodoDraft)) { TodoItems.Insert(0, TodoDraft.Trim()); TodoDraft = ""; } }

    [RelayCommand]
    public void CycleOmniEngine()
    {
        string[] labels = ["G Google", "✦ Gemini", "◉ Perplexity", "◈ ChatGPT"];
        _omniEngineIdx = (_omniEngineIdx + 1) % labels.Length;
        OmniSearchEngineLabel = labels[_omniEngineIdx];
    }

    [RelayCommand]
    public void RunOmniSearch()
    {
        string q = (OmniSearchQuery ?? "").Trim();
        if (string.IsNullOrEmpty(q)) return;
        string[] bases = ["https://www.google.com/search?q=", "https://gemini.google.com/app?q=", "https://www.perplexity.ai/search?q=", "https://chatgpt.com/?q="];
        try { Process.Start(new ProcessStartInfo(bases[_omniEngineIdx] + Uri.EscapeDataString(q)) { UseShellExecute = true }); } catch { }
        OmniSearchQuery = "";
    }

    [RelayCommand]
    public void StartFivePointCalibration()
    {
        Core.MagicHomography.StartCalibrationWizard("1920x1080");
        CalibrationStepIndex = 0;
        CalibrationOverlayVisible = true;
        UpdateCalibrationTargetUi();
    }

    [RelayCommand] public void CaptureCurrentCalibrationPoint() => CaptureFivePointSample(Core.LastPhoneQuaternion);
    public void CaptureFivePointSample(QuaternionD q)
    {
        bool done = Core.MagicHomography.CaptureWizardPoint(q);
        CalibrationStepIndex = Core.MagicHomography.WizardStep;
        if (done || CalibrationStepIndex < 0)
        {
            CalibrationOverlayVisible = false;
            MagicAbsoluteEnabled = Core.MagicHomography.Enabled;
            PersistConfigNow();
            StatusBanner = IsFa ? "✓ کالیبراسیون ۵ نقطه‌ای ذخیره و فعال شد!" : "✓ 5-Point Calibration Saved & Active!";
        }
        else UpdateCalibrationTargetUi();
    }

    [RelayCommand] public void CancelFivePointCalibration() { Core.MagicHomography.CancelCalibrationWizard(); CalibrationStepIndex = -1; CalibrationOverlayVisible = false; }
    [RelayCommand] public void ToggleLiveInk() { LiveInkActive = !LiveInkActive; Core.MagicHomography.LiveInkActive = LiveInkActive; }
    [RelayCommand] public void ToggleSpotlightDimmer() { SpotlightDimmerActive = !SpotlightDimmerActive; Core.MagicHomography.SpotlightDimmerActive = SpotlightDimmerActive; }

    [RelayCommand]
    public void AddSuperHubItem()
    {
        if (string.IsNullOrWhiteSpace(SuperHubDraft)) return;
        string txt = SuperHubDraft.Trim();
        Core.SuperHub.Add("text", txt.Length > 34 ? txt[..34] : txt, txt, "PC");
        _clipCoordinator.ProcessIncomingText(txt, false, 60, out _);
        SuperHubDraft = "";
        RefreshSuperHubCollection();
    }

    [RelayCommand]
    public async Task CheckGitHubUpdatesAsync()
    {
        RunOnUi(() => UpdateStatusLabel = IsFa ? "بررسی آپدیت..." : "Checking...");
        var res = await UpdateCheckService.CheckLatestAsync("v0.5.1");
        _latestUpdate = res;
        RunOnUi(() =>
        {
            if (res.Checked && res.UpdateAvailable)
            {
                UpdateAvailable = true;
                UpdateStatusLabel = (IsFa ? "⬇ آپدیت: " : "⬇ Update: ") + res.LatestVersion;
                UpdateDetailStatus = $"{res.LatestVersion} ({res.ZipAssetName})";
            }
            else if (res.Checked)
            {
                UpdateAvailable = false;
                UpdateStatusLabel = IsFa ? "✓ به‌روز (v0.5.1)" : "✓ Up to date (v0.5.1)";
                UpdateDetailStatus = IsFa ? "آخرین نسخه (v0.5.1) نصب است." : "You are on the latest release (v0.5.1).";
            }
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
            Process.Start(new ProcessStartInfo
            {
                FileName = safeHelperExe,
                Arguments = $"--apply-update {Environment.ProcessId} \"{plan.PayloadRoot}\" \"{installRoot}\" \"{plan.Kind}\"",
                WorkingDirectory = plan.StagingDir,
                UseShellExecute = false
            });
            await Task.Delay(300);
            Environment.Exit(0);
        }
    }

    public void RefreshBugReportMarkdown()
    {
        BugReportMarkdown = AppLogger.BuildSafeDiagnosticMarkdown(
            "v0.5.1", ThemeSkin, PureBlackAmoled, ActiveWorkspaceProfile, HasScrcpyBinaries, Devices.Count, SixDigitSas, BugUserNotes);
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
            if (string.IsNullOrEmpty(q) || f.Name.Contains(q, StringComparison.OrdinalIgnoreCase)) Files.Add(f);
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

    private void RefreshSuperHubCollection()
    {
        SuperHubItems.Clear();
        foreach (var it in Core.SuperHub.GetAll()) SuperHubItems.Add(it);
    }

    private void RefreshPcTelemetry()
    {
        var mem = _systemService.GetMemoryStats();
        if (mem.Ok) RunOnUi(() => TelemetrySummary = $"PC RAM: {mem.RamPct}% ({mem.UsedGb:F1}/{mem.TotalGb:F0} GB) • {ActiveWorkspaceProfile}");
    }

    public void Dispose()
    {
        _uiTimer?.Stop();
        string t = ResolveActiveTarget();
        if (!string.IsNullOrWhiteSpace(t))
            try { _displayPower.RestoreDriftedOnDisconnectAsync(t).Wait(1200); } catch { }
        _clipCoordinator.Dispose();
        _audioPlayer.Dispose();
        _scrcpyHost.Dispose();
        _transferEngine.Dispose();
        _bridgeServer.Dispose();
        _jobGuard.Dispose();
    }
}
