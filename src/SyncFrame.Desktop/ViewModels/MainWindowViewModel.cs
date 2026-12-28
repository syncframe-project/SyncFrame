using System.Collections.ObjectModel;
using System.Diagnostics;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SyncFrame.Core;
using SyncFrame.Platform.Abstractions;
using SyncFrame.Desktop.Theme;
using SyncFrame.Platform.Windows;

namespace SyncFrame.Desktop.ViewModels;

public sealed partial class MainWindowViewModel : ObservableObject, IDisposable
{
    private readonly IPlatformProcessGuard _jobGuard;
    private readonly IPlatformInputInjector _inputInjector;
    private readonly IPlatformSystemService _systemService;
    private readonly IPlatformAudioMixer _audioMixer;
    private readonly AdbProcessManager _adbMgr;
    private readonly WindowsScrcpyHost _scrcpyHost;
    private UpdateCheckResult? _latestUpdate;
    private readonly CompanionBridgeServer _bridgeServer;
    private readonly ChunkedTransferEngine _transferEngine;
    private readonly ScrcpyCapabilities _scrcpyCaps = new();
    private readonly string _assetsDir;
    private readonly DispatcherTimer? _clockTimer;
    private DateTime _lastScreenToggleUtc = DateTime.MinValue;
    private List<PhoneFileEntry> _allDirEntries = [];
    private int _omniEngineIdx;

    public EventDrivenCoreEngine Core { get; }

    public event Action? OpenDexWindowRequested;
    public event Action? OpenSetupWizardRequested;
    public event Action<string>? OpenToolModalRequested;

    [ObservableProperty] private bool _isFa = true;
    [ObservableProperty] private FlowDirection _uiFlowDirection = FlowDirection.RightToLeft;
    [ObservableProperty] private string _appTitle = "SyncFrame v0.5.1";
    [ObservableProperty] private string _statusBanner = "آماده اتصال • جفت‌سازی فوری QR، انتقال STP/2 و رمزنگاری AES-256-GCM فعال است";
    [ObservableProperty] private string _connectionBadge = "آماده‌باش";
    [ObservableProperty] private string _sixDigitSas = "------";
    [ObservableProperty] private string _pairingQrUri = "";
    [ObservableProperty] private string _connectionTargetInput = "";
    [ObservableProperty] private string _selectedDeviceSerial = "";
    [ObservableProperty] private string _healthDoctorSummary = "پزشک اتصال: گوشی را با کابل وصل کن یا QR کد را اسکن کن تا وضعیت اندروید ۱۷ و HyperOS بررسی شود.";
    [ObservableProperty] private string _updateStatusLabel = "در حال بررسی آپدیت...";
    [ObservableProperty] private bool _updateAvailable;
    [ObservableProperty] private bool _isDownloadingBinaries;
    [ObservableProperty] private int _binaryDownloadPercent;
    [ObservableProperty] private string _binaryDownloadStatus = "";
    [ObservableProperty] private bool _isApplyingUpdate;
    [ObservableProperty] private int _updateDownloadPercent;
    [ObservableProperty] private string _updateDetailStatus = "می‌توانی فایل SyncFrame_vX.Y.Z.zip را مستقیم روی پنجره لانچر بیندازی یا از گیت‌هاب آپدیت کنی.";
    [ObservableProperty] private string _localLanIp = "127.0.0.1";
    public bool NeedsScrcpyBinaries => !HasScrcpyBinaries;

    partial void OnHasScrcpyBinariesChanged(bool value) => OnPropertyChanged(nameof(NeedsScrcpyBinaries));

    // Real Asset Bitmaps (Logo + 4 Bespoke Dark-Glass Wallpapers!)
    [ObservableProperty] private Bitmap? _logoBitmap;
    [ObservableProperty] private Bitmap? _activeWallpaperBitmap;
    [ObservableProperty] private Bitmap? _activeWallpaperMaskBitmap;
    [ObservableProperty] private string _activeWallpaperFile = "dex_wp_logo.png";
    [ObservableProperty] private string _activeWallpaperName = "SyncFrame Glass";
    [ObservableProperty] private bool _dockAtTop;
    [ObservableProperty] private string _activeDexSheet = "";
    [ObservableProperty] private string _liveClockTime = DateTime.Now.ToString("HH:mm");
    [ObservableProperty] private string _liveClockDate = DateTime.Now.ToString("yyyy/MM/dd");
    [ObservableProperty] private string _omniSearchEngineLabel = "G Google";
    [ObservableProperty] private string _omniSearchQuery = "";

    // Setup Wizard & Tool Modal State
    [ObservableProperty] private int _wizardTabIndex;
    [ObservableProperty] private string _manualPairAddr = "";
    [ObservableProperty] private string _manualPairCode = "";
    [ObservableProperty] private string _wizardStatusText = "";
    [ObservableProperty] private string _activeToolModal = "Settings";
    [ObservableProperty] private int _activeSettingsTab;
    [ObservableProperty] private string _bugReportMarkdown = "";

    // Theme & Dual-Skin + Pure Black AMOLED + Auto-AMOLED
    [ObservableProperty] private string _themeSkin = "Glass";
    [ObservableProperty] private string _activeSeedHex = "#38BDF8";
    public bool IsMaterialSkin => string.Equals(ThemeSkin, "Material", StringComparison.OrdinalIgnoreCase);
    public bool IsGlassSkin => !IsMaterialSkin;
    [ObservableProperty] private bool _pureBlackAmoled;
    [ObservableProperty] private bool _autoAmoledEnabled = true;
    [ObservableProperty] private string _glassBackdropStyle = "Acrylic";
    [ObservableProperty] private double _glassOpacity = 0.42;
    [ObservableProperty] private int _glassBlurRadius = 24;
    [ObservableProperty] private string _activeWorkspaceProfile = "Work";
    [ObservableProperty] private IBrush _rootSurfaceBrush = new SolidColorBrush(Color.Parse("#88070B14"));
    [ObservableProperty] private IBrush _cardSurfaceBrush = new SolidColorBrush(Color.Parse("#22FFFFFF"));
    [ObservableProperty] private IBrush _cardBorderBrush = new SolidColorBrush(Color.Parse("#44FFFFFF"));
    [ObservableProperty] private IBrush _capsuleSurfaceBrush = new SolidColorBrush(Color.Parse("#CC0B101D"));
    [ObservableProperty] private IBrush _accentBrush = new SolidColorBrush(Color.Parse("#FF38BDF8"));

    // Privacy Shield & 5-Point Calibration Overlay
    [ObservableProperty] private bool _privacyShieldActive;
    [ObservableProperty] private bool _calibrationOverlayVisible;
    [ObservableProperty] private int _calibrationStepIndex = -1;
    [ObservableProperty] private string _calibrationInstruction = "";
    [ObservableProperty] private string _calibrationPositionBadge = "مرکز صفحه (50%, 50%)";
    [ObservableProperty] private bool _magicAbsoluteEnabled;
    [ObservableProperty] private double _magicSensitivity = 1.0;
    [ObservableProperty] private bool _liveInkActive;
    [ObservableProperty] private bool _spotlightDimmerActive;

    // File Explorer & STP/2 Resumable Transfer
    [ObservableProperty] private string _currentRemoteDir = "/sdcard";
    [ObservableProperty] private string _fileSearchQuery = "";
    [ObservableProperty] private PhoneFileEntry? _selectedFile;
    [ObservableProperty] private int _transferPercent;
    [ObservableProperty] private string _transferStatus = "کانال باینری STP/2 (پورت 27190) آماده • ادامه خودکار + SHA-256";
    [ObservableProperty] private string _sharedFilesSaveFolder = "";

    // Audio Studio 2.0 (10-Band Parametric EQ + Bilingual Lyrics + WASAPI Exclusive)
    [ObservableProperty] private string _activeEqPresetId = "iem_harman";
    [ObservableProperty] private string _activeEqSummary = "Harman IEM Studio • اکولایزر پارامتریک ۱۰ بانده";
    [ObservableProperty] private bool _wasapiExclusiveBitPerfect;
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
    [ObservableProperty] private string _nowPlayingArtist = "Lossless FLAC • لایریکس دوزبانه هم‌زمان";
    [ObservableProperty] private string _activeLyricPrimary = "♪ آماده نمایش هم‌زمان متن و ترجمه فارسی...";
    [ObservableProperty] private string _activeLyricSecondary = "Ready for Enhanced LRC karaoke & offline cache";

    // Mirror, Webcam, Dialer & DeX Widgets
    [ObservableProperty] private string _cameraFacing = "front";
    [ObservableProperty] private string _cameraResolution = "1920x1080";
    [ObservableProperty] private bool _recordMkvEnabled;
    [ObservableProperty] private string _dialerNumber = "";
    [ObservableProperty] private string _quickNoteText = "یادداشت سریع میزکار SyncFrame Lumina v0.5.1";
    [ObservableProperty] private string _todoDraft = "";
    [ObservableProperty] private string _focusTimerLabel = "25:00";
    [ObservableProperty] private string _superHubDraft = "";
    [ObservableProperty] private string _telemetrySummary = "باتری گوشی: --% • رم سیستم: --%";
    [ObservableProperty] private int _phoneBatteryLevel = 96;
    [ObservableProperty] private string _phoneTempText = "28.0°C";
    [ObservableProperty] private bool _hasScrcpyBinaries;

    public ObservableCollection<AdbDeviceInfo> Devices { get; } = [];
    public ObservableCollection<PhoneFileEntry> Files { get; } = [];
    public ObservableCollection<SuperHubItem> SuperHubItems { get; } = [];
    public ObservableCollection<ClipboardActionChip> ClipboardChips { get; } = [];
    public ObservableCollection<string> TodoItems { get; } = ["تست کالیبراسیون ۵ نقطه‌ای موس", "تست اکولایزر Harman IEM", "ارسال فایل با STP/2"];

    // Localized UI Labels (Instant FA <-> EN switching across the entire app!)
    public string LblSubtitle => IsFa ? "میزکار هوشمند و استودیوی اتصال محلی اندروید ↔ ویندوز" : "Local-First Android ↔ Windows Workspace & Studio";
    public string LblLangToggle => IsFa ? "EN" : "فا";
    public string LblIpPlaceholder => IsFa ? "آدرس IP گوشی (مثال 192.168.1.5:5555) یا خالی برای USB..." : "Phone IP (e.g. 192.168.1.5:5555) or empty for USB...";
    public string LblFirstTimeGuide => IsFa ? "اولین بار است؟ راهنمای گام‌به‌گام اتصال گوشی و QR کد" : "First time here? Step-by-Step Connection Guide & QR";
    public string LblDexTitle => IsFa ? "میزکار حرفه‌ای Lumina DeX" : "Lumina DeX Workspace";
    public string LblDexSub => IsFa ? "میزکار تمام‌صفحه شیشه‌ای با داینامیک آیلند، ویجت‌ها و چندپنجره scrcpy 5.2" : "Fullscreen glass desktop with Dynamic Island, widgets & scrcpy 5.2";
    public string LblMirrorTitle => IsFa ? "آینه هوشمند (Mirror)" : "Interactive Mirror";
    public string LblMirrorSub => IsFa ? "نمایش زنده با خاموشی صفحه گوشی" : "Low-latency screen-off mirror";
    public string LblAudioTitle => IsFa ? "استودیوی صوتی ۲.۰" : "Audio Studio 2.0";
    public string LblAudioSub => IsFa ? "FLAC، اکولایزر ۱۰ بانده و لایریکس" : "Lossless FLAC, 10-Band EQ & Lyrics";
    public string LblFilesTitle => IsFa ? "فایل‌منیجر و STP/2" : "Files & STP/2 Sync";
    public string LblFilesSub => IsFa ? "انتقال مقاوم با Resume و SuperHub" : "Resumable multi-GB & SuperHub";
    public string LblWebcamTitle => IsFa ? "وب‌کم حرفه‌ای (4K)" : "Pro Webcam (4K)";
    public string LblWebcamSub => IsFa ? "دوربین گوشی برای OBS و ضبط MKV" : "Phone camera for OBS & MKV rec";
    public string LblMagicTitle => IsFa ? "موس جادویی، کالیبره ۵ نقطه‌ای، پرزنتر و کیبورد مجازی" : "Magic Mouse, 5-Point Air-Mouse, Presenter & Keyboard";
    public string LblMagicSub => IsFa ? "قفل جاذبه +Y بدون لرزش • Click-Freeze 30ms • لیزر و تایپ فارسی" : "Gravity-leveled +Y • 30ms Click-Freeze • Laser & Persian typing";

    public bool IsSheetApps => ActiveDexSheet == "Apps";
    public bool IsSheetWallpapers => ActiveDexSheet == "Wallpapers";
    public bool IsSheetQuickSettings => ActiveDexSheet == "QuickSettings";
    public bool IsSheetSuperHub => ActiveDexSheet == "SuperHub";
    public bool HasOpenDexSheet => !string.IsNullOrEmpty(ActiveDexSheet);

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

    partial void OnIsFaChanged(bool value)
    {
        UiFlowDirection = value ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        foreach (string p in new[]
        {
            nameof(LblSubtitle), nameof(LblLangToggle), nameof(LblIpPlaceholder), nameof(LblFirstTimeGuide),
            nameof(LblDexTitle), nameof(LblDexSub), nameof(LblMirrorTitle), nameof(LblMirrorSub),
            nameof(LblAudioTitle), nameof(LblAudioSub), nameof(LblFilesTitle), nameof(LblFilesSub),
            nameof(LblWebcamTitle), nameof(LblWebcamSub), nameof(LblMagicTitle), nameof(LblMagicSub)
        }) OnPropertyChanged(p);
    }

    partial void OnActiveDexSheetChanged(string value)
    {
        OnPropertyChanged(nameof(IsSheetApps));
        OnPropertyChanged(nameof(IsSheetWallpapers));
        OnPropertyChanged(nameof(IsSheetQuickSettings));
        OnPropertyChanged(nameof(IsSheetSuperHub));
        OnPropertyChanged(nameof(HasOpenDexSheet));
    }

    partial void OnWizardTabIndexChanged(int value)
    {
        OnPropertyChanged(nameof(IsWizTab0));
        OnPropertyChanged(nameof(IsWizTab1));
        OnPropertyChanged(nameof(IsWizTab2));
    }

    partial void OnActiveToolModalChanged(string value)
    {
        OnPropertyChanged(nameof(IsModalAudio));
        OnPropertyChanged(nameof(IsModalFiles));
        OnPropertyChanged(nameof(IsModalMirrorWebcam));
        OnPropertyChanged(nameof(IsModalMagic));
        OnPropertyChanged(nameof(IsModalSettings));
        OnPropertyChanged(nameof(IsModalBugReport));
        OnPropertyChanged(nameof(IsModalUpdater));
    }

    partial void OnActiveSettingsTabChanged(int value)
    {
        OnPropertyChanged(nameof(IsSettingsTab0));
        OnPropertyChanged(nameof(IsSettingsTab1));
        OnPropertyChanged(nameof(IsSettingsTab2));
        OnPropertyChanged(nameof(IsSettingsTab3));
        OnPropertyChanged(nameof(IsSettingsTab4));
    }

    partial void OnFileSearchQueryChanged(string value) => ApplyFileFilter();
    partial void OnThemeSkinChanged(string value)
    {
        OnPropertyChanged(nameof(IsMaterialSkin));
        OnPropertyChanged(nameof(IsGlassSkin));
    }
    partial void OnGlassOpacityChanged(double value)
    {
        Core?.ConfigSync.ApplyLocalChange("DexGlassOpacity", Math.Round(value, 2));
        ApplyThemeBrushes();
    }
    partial void OnPureBlackAmoledChanged(bool value) => ApplyThemeBrushes();

    public MainWindowViewModel(bool startNetworkListeners = true)
    {
        _jobGuard = new WindowsProcessJobGuard();
        _inputInjector = new WindowsInputInjector();
        _systemService = new WindowsSystemService();
        _audioMixer = new WindowsWasapiMixer();
        Core = new EventDrivenCoreEngine("#38BDF8");
        _adbMgr = new AdbProcessManager(Core.Adb);
        _scrcpyHost = new WindowsScrcpyHost(_jobGuard);
        _bridgeServer = new CompanionBridgeServer(27189);

        string appRoot = WindowsScrcpyHost.ResolveAppRoot(AppContext.BaseDirectory);
        _assetsDir = Path.Combine(appRoot, "app", "assets");
        SharedFilesSaveFolder = _systemService.GetDownloadsDirectory();
        HasScrcpyBinaries = _adbMgr.HasRequiredBinaries;
        _transferEngine = new ChunkedTransferEngine(SharedFilesSaveFolder, ChunkedTransferEngine.DefaultDataPort);
        Core.AttachBridgeAndTransfer(_bridgeServer, _transferEngine);
        Core.LockPcRequested += () => _systemService.LockWorkstation();
        Core.StateChanged += OnCoreStateChanged;

        _transferEngine.ProgressChanged += p =>
        {
            TransferPercent = p.Percent;
            TransferStatus = $"STP/2: {p.Percent}% ({p.MegaBytesPerSec:F1} MB/s)";
        };
        _transferEngine.FileReceived += r =>
        {
            TransferPercent = 100;
            TransferStatus = $"✓ {r.FileName} (SHA-256 ✓{(r.WasResumed ? " • Resumed" : "")})";
            Core.SuperHub.Add("file", r.FileName, r.SavedPath, "Phone");
            RefreshSuperHubCollection();
        };

        _bridgeServer.MagicInputReceived += HandleMagicInput;

        if (startNetworkListeners)
        {
            try { _bridgeServer.Start(); } catch { }
            try { _transferEngine.Start(); } catch { }
            _clockTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            _clockTimer.Tick += (_, _) =>
            {
                LiveClockTime = DateTime.Now.ToString("HH:mm");
                LiveClockDate = DateTime.Now.ToString("yyyy/MM/dd");
            };
            _clockTimer.Start();
        }

        LocalLanIp = AdbProcessManager.GetLocalLanIpv4Address();
        var ticket = QrCodeEncoder.CreateDirectPairingTicket(LocalLanIp, _bridgeServer.LocalFingerprint, 27189, 27190);
        PairingQrUri = ticket.QrPayload;
        SixDigitSas = ticket.SixDigitSas;

        if (startNetworkListeners)
        {
            _ = StartupAutoTasksAsync();
        }

        LoadAssetBitmaps();
        ApplyThemeBrushes();
        RefreshPcTelemetry();
        RefreshSuperHubCollection();
    }

    private void LoadAssetBitmaps()
    {
        try
        {
            string logoPath = Path.Combine(_assetsDir, "logo.png");
            if (File.Exists(logoPath)) LogoBitmap = new Bitmap(logoPath);
        }
        catch { }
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

    private void OnCoreStateChanged(CoreWorkspaceState s)
    {
        ThemeSkin = s.ThemeSkin;
        PureBlackAmoled = s.PureBlackAmoled;
        GlassBackdropStyle = s.GlassBackdropStyle;
        GlassOpacity = s.GlassOpacity;
        GlassBlurRadius = s.GlassBlurRadius;
        ActiveWorkspaceProfile = s.ActiveWorkspaceProfile;
        PrivacyShieldActive = s.PrivacyShieldActive;
        MagicAbsoluteEnabled = s.MagicAbsoluteMode;
        ActiveEqPresetId = s.ActiveEqPresetId;
        WasapiExclusiveBitPerfect = s.WasapiExclusiveBitPerfect;
        PhoneBatteryLevel = s.Telemetry.BatteryLevel > 0 ? s.Telemetry.BatteryLevel : 96;
        PhoneTempText = $"{s.Telemetry.TempC:F1}°C";
        ConnectionBadge = s.Connected
            ? (IsFa ? (s.IsEncrypted ? "متصل • AES-256-GCM" : "متصل") : (s.IsEncrypted ? "Connected • AES-256-GCM" : "Connected"))
            : (IsFa ? "آماده‌باش" : "Standby");
        if (!string.IsNullOrEmpty(s.SixDigitSas)) SixDigitSas = s.SixDigitSas;
        TelemetrySummary = $"Phone: {PhoneBatteryLevel}% ({PhoneTempText}) • Profile: {s.ActiveWorkspaceProfile}";
        ApplyThemeBrushes();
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
            case "cal_start": StartFivePointCalibration(); break;
            case "cal_capture": CaptureFivePointSample(new QuaternionD(pkt.Qx, pkt.Qy, pkt.Qz, pkt.Qw)); break;
            case "cal_cancel": CancelFivePointCalibration(); break;
            case "cal_recenter": Core.MagicHomography.Recenter(new QuaternionD(pkt.Qx, pkt.Qy, pkt.Qz, pkt.Qw)); break;
            case "cal_toggle": Core.MagicHomography.Enabled = pkt.Active; MagicAbsoluteEnabled = pkt.Active; break;
            case "move": if (!Core.MagicHomography.Enabled) _inputInjector.MoveMouseRelative(pkt.Dx, pkt.Dy, MagicSensitivity); break;
            case "click": Core.MagicHomography.TriggerClickFreeze(); _inputInjector.ClickMouse(string.Equals(pkt.Button, "right", StringComparison.OrdinalIgnoreCase)); break;
            case "scroll": _inputInjector.ScrollMouse(pkt.ScrollY); break;
            case "text": _inputInjector.InjectUnicodeText(pkt.Text); break;
        }
    }

    // Window & Mode Launch Commands (Familiar SyncFrame Workflow!)
    [RelayCommand] public void OpenDexWorkspace() => OpenDexWindowRequested?.Invoke();
    [RelayCommand] public void OpenSetupWizard() { WizardTabIndex = 0; OpenSetupWizardRequested?.Invoke(); }
    [RelayCommand] public void OpenToolModal(string modalName)
    {
        ActiveToolModal = modalName;
        if (modalName == "BugReport") RefreshBugReportMarkdown();
        OpenToolModalRequested?.Invoke(modalName);
    }

    [RelayCommand] public void ToggleLanguage() => IsFa = !IsFa;
    [RelayCommand]
    public void CycleSkinQuick()
    {
        // Strictly 2 visual skins: Frosty Glass <-> Material 3 (Pure Black is an independent local checkbox!)
        SelectSkin(IsMaterialSkin ? "Glass" : "Material");
    }

    [RelayCommand]
    public void SelectGlassBackdropStyle(string style)
    {
        GlassBackdropStyle = style;
        Core.ConfigSync.ApplyLocalChange("GlassBackdropStyle", style);
        StatusBanner = IsFa ? $"متریال شیشه: {style}" : $"Glass Material: {style}";
        ApplyThemeBrushes();
    }

    [RelayCommand]
    public void SelectSeedColor(string hex)
    {
        ActiveSeedHex = hex;
        Core.ApplyCoverSeed(hex);
        ApplyThemeBrushes();
    }
    [RelayCommand] public void SelectWizardTab(string idxStr) { if (int.TryParse(idxStr, out int i)) WizardTabIndex = Math.Clamp(i, 0, 2); }
    [RelayCommand] public void SelectSettingsTab(string idxStr) { if (int.TryParse(idxStr, out int i)) ActiveSettingsTab = Math.Clamp(i, 0, 4); }
    [RelayCommand] public void ToggleDexSheet(string sheet) => ActiveDexSheet = ActiveDexSheet == sheet ? "" : sheet;
    [RelayCommand] public void CloseDexSheet() => ActiveDexSheet = "";
    [RelayCommand] public void ToggleDockPosition() => DockAtTop = !DockAtTop;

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
    public void OpenGitHubRepo()
    {
        try { Process.Start(new ProcessStartInfo("https://github.com/syncframe-project/SyncFrame") { UseShellExecute = true }); } catch { }
    }

    private async Task StartupAutoTasksAsync()
    {
        try
        {
            // 1. Auto-download official scrcpy + adb silently if missing!
            if (!_adbMgr.HasRequiredBinaries)
            {
                await DownloadOfficialBinariesAsync();
            }
            else
            {
                await ScanDevicesAsync();
            }

            // 2. Non-blocking GitHub Releases check for SyncFrame_vX.Y.Z.zip & SyncFrameLink.apk
            await CheckGitHubUpdatesAsync();
        }
        catch { }
    }

    [RelayCommand]
    public async Task DownloadOfficialBinariesAsync()
    {
        if (IsDownloadingBinaries) return;
        IsDownloadingBinaries = true;
        BinaryDownloadPercent = 5;
        BinaryDownloadStatus = IsFa ? "در حال دانلود خودکار آخرین نسخه رسمی scrcpy + adb..." : "Downloading official scrcpy + adb...";
        StatusBanner = BinaryDownloadStatus;
        try
        {
            var prog = new Progress<(int Percent, string Status)>(p =>
            {
                BinaryDownloadPercent = p.Percent;
                BinaryDownloadStatus = p.Status;
                StatusBanner = p.Status;
            });
            var (ok, msg) = await BinaryInstaller.DownloadAndInstallOfficialScrcpyAsync(_adbMgr.BinDir, prog);
            _adbMgr.RefreshBinaryPaths();
            HasScrcpyBinaries = _adbMgr.HasRequiredBinaries;
            BinaryDownloadStatus = msg;
            StatusBanner = ok ? (IsFa ? "✓ scrcpy و adb با موفقیت نصب شدند! در حال اسکن گوشی..." : "✓ scrcpy & adb installed! Scanning devices...") : msg;
            if (ok) await ScanDevicesAsync();
        }
        finally
        {
            IsDownloadingBinaries = false;
        }
    }

    [RelayCommand]
    public async Task CheckGitHubUpdatesAsync()
    {
        UpdateStatusLabel = IsFa ? "بررسی آپدیت..." : "Checking...";
        var res = await UpdateCheckService.CheckLatestAsync("v0.5.1");
        _latestUpdate = res;
        if (res.Checked && res.UpdateAvailable)
        {
            UpdateAvailable = true;
            UpdateStatusLabel = (IsFa ? "⬇ آپدیت جدید: " : "⬇ Update: ") + res.LatestVersion;
            UpdateDetailStatus = $"{res.LatestVersion} ({res.ZipAssetName}) آماده دانلود و نصب خودکار است!";
        }
        else if (res.Checked)
        {
            UpdateAvailable = false;
            UpdateStatusLabel = IsFa ? "✓ به‌روز (v0.5.1)" : "✓ Up to date (v0.5.1)";
            UpdateDetailStatus = IsFa ? "شما آخرین نسخه (v0.5.1) را دارید. می‌توانید فایل ZIP محلی را روی لانچر بیندازید." : "You are on the latest release (v0.5.1). Drop any local ZIP onto Launcher to update.";
        }
        else
        {
            UpdateStatusLabel = IsFa ? "GitHub Releases ↗" : "Releases ↗";
        }
    }

    [RelayCommand]
    public async Task ApplyOnlineGitHubUpdateAsync()
    {
        if (IsApplyingUpdate) return;
        if (_latestUpdate is null || !_latestUpdate.CanSelfUpdate)
        {
            await CheckGitHubUpdatesAsync();
            if (_latestUpdate is null || !_latestUpdate.CanSelfUpdate)
            {
                OpenGitHubRepo();
                return;
            }
        }

        IsApplyingUpdate = true;
        try
        {
            string safeDir = SafeUpdateVerifier.ResolveSafeUpdatesDirectory();
            Directory.CreateDirectory(safeDir);

            // Auto-download SyncFrameLink.apk into app\bin\ if attached to the GitHub release!
            if (!string.IsNullOrWhiteSpace(_latestUpdate.ApkDownloadUrl))
            {
                UpdateDetailStatus = IsFa ? "در حال دریافت SyncFrameLink.apk جدید برای گوشی..." : "Downloading updated SyncFrameLink.apk...";
                await UpdateCheckService.DownloadFileWithProgressAsync(_latestUpdate.ApkDownloadUrl, Path.Combine(_adbMgr.BinDir, "SyncFrameLink.apk"));
            }

            string localZip = Path.Combine(safeDir, string.IsNullOrWhiteSpace(_latestUpdate.ZipAssetName) ? $"SyncFrame_{_latestUpdate.LatestVersion}.zip" : _latestUpdate.ZipAssetName);
            var prog = new Progress<(int Percent, string Status)>(p =>
            {
                UpdateDownloadPercent = p.Percent;
                UpdateDetailStatus = p.Status;
                StatusBanner = p.Status;
            });
            bool dlOk = await UpdateCheckService.DownloadFileWithProgressAsync(_latestUpdate.ZipDownloadUrl, localZip, prog);
            if (!dlOk)
            {
                UpdateDetailStatus = IsFa ? "خطا در دانلود بسته آپدیت از گیت‌هاب." : "Failed to download release ZIP from GitHub.";
                return;
            }
            await ApplyLocalZipUpdateAsync(localZip);
        }
        finally
        {
            IsApplyingUpdate = false;
        }
    }

    public async Task ApplyLocalZipUpdateAsync(string localZipPath)
    {
        if (string.IsNullOrWhiteSpace(localZipPath) || !File.Exists(localZipPath)) return;
        UpdateDetailStatus = IsFa ? "در حال بررسی و آماده‌سازی فایل ZIP در مسیر ایمن..." : "Inspecting & staging ZIP safely...";
        StatusBanner = UpdateDetailStatus;
        try
        {
            var plan = await Task.Run(() => SafeUpdateVerifier.StageAndInspectZip(localZipPath));
            if (!plan.Valid)
            {
                UpdateDetailStatus = plan.Error;
                StatusBanner = plan.Error;
                return;
            }

            string installRoot = WindowsScrcpyHost.ResolveAppRoot(AppContext.BaseDirectory);
            string curExe = Environment.ProcessPath ?? Path.Combine(installRoot, "SyncFrame.exe");
            string safeHelperExe = Path.Combine(plan.StagingDir, "SyncFrame.exe");

            // Copy current runtime strictly inside LocalAppData SyncFrame updates (NEVER TEMP!)
            if (File.Exists(curExe))
            {
                File.Copy(curExe, safeHelperExe, overwrite: true);
                foreach (string dll in Directory.GetFiles(Path.GetDirectoryName(curExe) ?? installRoot, "*.dll"))
                {
                    string dName = Path.GetFileName(dll);
                    if (dName.StartsWith("SyncFrame", StringComparison.OrdinalIgnoreCase) || dName.StartsWith("lib", StringComparison.OrdinalIgnoreCase) || dName.StartsWith("av_", StringComparison.OrdinalIgnoreCase))
                        File.Copy(dll, Path.Combine(plan.StagingDir, dName), overwrite: true);
                }
                int pid = Environment.ProcessId;
                Process.Start(new ProcessStartInfo
                {
                    FileName = safeHelperExe,
                    Arguments = $"--apply-update {pid} \"{plan.PayloadRoot}\" \"{installRoot}\" \"{plan.Kind}\"",
                    WorkingDirectory = plan.StagingDir,
                    UseShellExecute = false
                });
                UpdateDetailStatus = IsFa ? "✓ در حال اعمال آپدیت و راه‌اندازی مجدد SyncFrame..." : "✓ Applying update & restarting SyncFrame...";
                StatusBanner = UpdateDetailStatus;
                await Task.Delay(350);
                Environment.Exit(0);
            }
        }
        catch (Exception ex)
        {
            UpdateDetailStatus = ex.Message;
            StatusBanner = ex.Message;
        }
    }

    [RelayCommand]
    public async Task ScanDevicesAsync()
    {
        if (!_adbMgr.HasRequiredBinaries)
        {
            StatusBanner = IsFa ? "باینری‌های scrcpy/adb نصب نیستند — روی دکمه دانلود خودکار بزن." : "scrcpy/adb missing — click Auto-Download.";
            return;
        }

        StatusBanner = IsFa ? "در حال راه‌اندازی ADB و اتصال به گوشی..." : "Starting ADB server & connecting to phone...";
        var conn = await _adbMgr.ConnectTargetAsync(ConnectionTargetInput);
        var found = await _adbMgr.ScanOnlineDevicesAsync();
        Devices.Clear();
        foreach (var d in found) Devices.Add(d);

        if (conn.Success && !string.IsNullOrWhiteSpace(conn.ResolvedTarget))
        {
            SelectedDeviceSerial = conn.ResolvedTarget;
            ConnectionTargetInput = conn.ResolvedTarget;
            Core.SetTargetDevice(conn.ResolvedTarget);
            string model = found.FirstOrDefault(d => d.Serial == conn.ResolvedTarget)?.Model ?? conn.ResolvedTarget;
            Core.ConfigSync.RegisterOrUpdateMeshDevice(conn.ResolvedTarget, model, conn.ResolvedTarget);

            // Establish adb reverse (27189 & 27190), auto-update SyncFrameLink.apk if outdated & wake phone companion!
            var wake = await _adbMgr.SetupReverseTunnelsAndWakeCompanionAsync(conn.ResolvedTarget, allowAutoUpdateApk: true);
            StatusBanner = $"✓ {model} • {wake.StatusMessage}";
            HealthDoctorSummary = $"✓ {model} ({conn.ResolvedTarget}) • Tunnels={(wake.TunnelsReady ? "OK" : "Retry")} • {wake.StatusMessage}";
        }
        else
        {
            StatusBanner = IsFa ? $"اتصال برقرار نشد: {conn.Message}" : conn.Message;
        }
        RefreshPcTelemetry();
    }

    [RelayCommand]
    public async Task PairWirelessDeviceAsync()
    {
        WizardStatusText = IsFa ? "در حال جفت‌سازی بی‌سیم Android 11–17..." : "Pairing via Android Wireless Debugging...";
        var (ok, msg) = await _adbMgr.PairWirelessAsync(ManualPairAddr, ManualPairCode);
        WizardStatusText = ok ? $"✓ {msg}" : $"⚠ {msg}";
        if (ok) await ScanDevicesAsync();
    }

    [RelayCommand]
    public async Task RunUsbToWifiEnableAsync()
    {
        WizardStatusText = IsFa ? "در حال فعال‌سازی حالت بی‌سیم روی پورت 5555..." : "Enabling ADB TCP/IP on port 5555...";
        var devs = await _adbMgr.ScanOnlineDevicesAsync();
        var usb = devs.FirstOrDefault(d => !d.IsTcpIp && d.State == "device");
        if (usb is null)
        {
            WizardStatusText = IsFa ? "ابتدا گوشی را با کابل USB وصل کن و پیام USB Debugging را تایید کن." : "Connect your phone via USB cable and approve USB Debugging first.";
            return;
        }
        var (ok, ep, msg) = await _adbMgr.EnableUsbToWifiAsync(usb.Serial, 5555);
        if (ok && !string.IsNullOrEmpty(ep))
        {
            ConnectionTargetInput = ep;
            SelectedDeviceSerial = ep;
            await _adbMgr.SetupReverseTunnelsAndWakeCompanionAsync(ep, allowAutoUpdateApk: true);
        }
        WizardStatusText = msg;
        StatusBanner = msg;
    }

    [RelayCommand]
    public async Task RunHealthDoctorCheckAsync()
    {
        await ScanDevicesAsync();
        string scStr = HasScrcpyBinaries ? "✓ scrcpy.exe & adb.exe found in app\\bin\\" : "⚠ Place scrcpy.exe & adb.exe inside app\\bin\\";
        var diag = ConnectionSupervisor.DiagnoseConnection(string.IsNullOrEmpty(SelectedDeviceSerial) ? "No Device" : SelectedDeviceSerial, 37, false, true, true, false);
        HealthDoctorSummary = $"{scStr}\n• ADB Devices: {Devices.Count}\n• Secure v2 SAS: {SixDigitSas}\n• Status: {(diag.ReadyForDeX ? "Ready" : string.Join(" | ", diag.ActionHints))}";
        WizardStatusText = HealthDoctorSummary;
    }

    [RelayCommand]
    public void LaunchDexScrcpy()
    {
        string tgt = ResolveActiveTarget();
        if (string.IsNullOrWhiteSpace(tgt)) { StatusBanner = IsFa ? "ابتدا گوشی را متصل کن." : "Connect a device first."; return; }
        var plan = ScrcpyPlanBuilder.BuildDesktopPlan(tgt, Core.ConfigSync.Current, _scrcpyCaps);
        bool ok = _scrcpyHost.Launch(plan);
        StatusBanner = ok ? $"✓ scrcpy v5.2 DeX ({tgt})" : (IsFa ? "فایل scrcpy.exe در app\\bin\\ یافت نشد." : "scrcpy.exe not found in app\\bin\\.");
    }

    [RelayCommand]
    public void LaunchMirror()
    {
        string tgt = ResolveActiveTarget();
        if (string.IsNullOrWhiteSpace(tgt)) { StatusBanner = IsFa ? "ابتدا گوشی را متصل کن." : "Connect a device first."; return; }
        var plan = MirrorAndWebcamPlans.BuildMirrorPlan(tgt, Core.ConfigSync.Current, _scrcpyCaps);
        bool ok = _scrcpyHost.Launch(plan);
        StatusBanner = ok ? (IsFa ? "✓ آینه هوشمند با خاموشی صفحه اجرا شد" : "✓ Mirror launched (Screen-Off + UHID)") : "scrcpy.exe not found in app\\bin\\.";
    }

    [RelayCommand]
    public void LaunchWebcam()
    {
        string tgt = ResolveActiveTarget();
        if (string.IsNullOrWhiteSpace(tgt)) { StatusBanner = IsFa ? "ابتدا گوشی را متصل کن." : "Connect a device first."; return; }
        string recOut = Path.Combine(_systemService.GetDownloadsDirectory(), $"SyncFrame_Cam_{DateTime.Now:yyyyMMdd_HHmmss}.mkv");
        var plan = MirrorAndWebcamPlans.BuildWebcamPlan(tgt, CameraFacing, CameraResolution, 30, RecordMkvEnabled, recOut);
        bool ok = _scrcpyHost.Launch(plan);
        StatusBanner = ok ? $"✓ Pro Webcam ({CameraFacing}, {CameraResolution})" : "scrcpy.exe not found in app\\bin\\.";
    }

    [RelayCommand]
    public void LaunchAudioBridge()
    {
        string tgt = ResolveActiveTarget();
        if (string.IsNullOrWhiteSpace(tgt)) { StatusBanner = IsFa ? "ابتدا گوشی را متصل کن." : "Connect a device first."; return; }
        var plan = ScrcpyPlanBuilder.BuildAudioStreamPlan(tgt, Core.ConfigSync.Current, "Audio");
        bool ok = _scrcpyHost.Launch(plan);
        StatusBanner = ok ? "✓ Wi-Fi Lossless Audio Bridge (200/30ms)" : "scrcpy.exe not found in app\\bin\\.";
    }

    [RelayCommand] public void StopScrcpy() { _scrcpyHost.Stop(); StatusBanner = IsFa ? "استریم متوقف شد." : "Stopped active scrcpy session."; }
    [RelayCommand] public void SetCameraFacing(string facing) => CameraFacing = facing;
    [RelayCommand] public void SetCameraResolution(string res) => CameraResolution = res;
    [RelayCommand] public void OpenDownloadsFolder() => _systemService.OpenPathInFileManager(SharedFilesSaveFolder, false);
    [RelayCommand] public void OpenScansFolder() => _systemService.OpenPathInFileManager(_systemService.GetScansDirectory(), false);

    [RelayCommand]
    public async Task DialPhoneNumberAsync()
    {
        string clean = new(DialerNumber.Where(c => char.IsAsciiDigit(c) || c is '+' or '*' or '#').ToArray());
        string tgt = ResolveActiveTarget();
        if (string.IsNullOrEmpty(clean) || string.IsNullOrWhiteSpace(tgt)) return;
        await Core.Adb.ShellAsync(tgt, $"am start -a android.intent.action.DIAL -d 'tel:{clean}'");
        StatusBanner = $"✓ Dialing {clean}";
    }

    [RelayCommand]
    public async Task BrowseRemoteFolderAsync(string dir)
    {
        string targetDir = string.IsNullOrWhiteSpace(dir) ? "/sdcard" : dir;
        CurrentRemoteDir = targetDir;
        string tgt = ResolveActiveTarget();
        if (string.IsNullOrWhiteSpace(tgt)) return;
        _allDirEntries = await Core.Adb.ListDirectoryAsync(tgt, targetDir);
        ApplyFileFilter();
    }

    [RelayCommand]
    public async Task DownloadSelectedFileAsync()
    {
        string tgt = ResolveActiveTarget();
        if (SelectedFile is null || SelectedFile.IsDirectory || string.IsNullOrWhiteSpace(tgt)) return;
        string dst = Path.Combine(SharedFilesSaveFolder, SelectedFile.Name);
        var prog = new Progress<TransferProgressInfo>(p => { TransferPercent = p.Percent; TransferStatus = $"{SelectedFile.Name}: {p.Percent}% ({p.MegaBytesPerSec:F1} MB/s)"; });
        var (ok, err) = await Core.Adb.DownloadFileAsync(tgt, SelectedFile.FullPath, dst, SelectedFile.SizeBytes, prog);
        StatusBanner = ok ? $"✓ Saved: {dst}" : $"Error: {err}";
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
            ApplyThemeBrushes();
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
        LoadWallpaperBitmap(fileName);
    }

    [RelayCommand] public void SelectSkin(string skin) { Core.ConfigSync.ApplyLocalChange("ThemeSkin", skin); ApplyThemeBrushes(); }
    [RelayCommand] public void TogglePureBlackAmoled() { Core.ConfigSync.ApplyLocalChange("PureBlackAmoled", !PureBlackAmoled); ApplyThemeBrushes(); }
    [RelayCommand] public void ToggleAutoAmoled() { AutoAmoledEnabled = !AutoAmoledEnabled; Core.ConfigSync.ApplyLocalChange("AutoAmoledNightOrLowBattery", AutoAmoledEnabled); }
    [RelayCommand] public void TogglePrivacyShield() => Core.SetPrivacyShield(!PrivacyShieldActive, notifyRemote: true);

    [RelayCommand]
    public void SelectEqPreset(string presetId)
    {
        var p = AudioStudioEngine.GetPreset(presetId);
        Core.ConfigSync.ApplyLocalChange("ActiveEqPresetId", p.Id);
        ActiveEqPresetId = p.Id;
        ActiveEqSummary = $"{p.Name} • {p.TargetProfile}";
        EqBand0 = p.BandGainsDb[0]; EqBand1 = p.BandGainsDb[1]; EqBand2 = p.BandGainsDb[2];
        EqBand3 = p.BandGainsDb[3]; EqBand4 = p.BandGainsDb[4]; EqBand5 = p.BandGainsDb[5];
        EqBand6 = p.BandGainsDb[6]; EqBand7 = p.BandGainsDb[7]; EqBand8 = p.BandGainsDb[8];
        EqBand9 = p.BandGainsDb[9];
    }

    [RelayCommand] public void ToggleWasapiExclusive() => Core.ConfigSync.ApplyLocalChange("WasapiExclusiveBitPerfect", !WasapiExclusiveBitPerfect);
    [RelayCommand] public void SetFocusMinutes(string mins) => FocusTimerLabel = $"{mins}:00";
    [RelayCommand] public void AddTodoItem() { if (!string.IsNullOrWhiteSpace(TodoDraft)) { TodoItems.Insert(0, TodoDraft.Trim()); TodoDraft = ""; } }

    [RelayCommand]
    public void StartFivePointCalibration()
    {
        Core.MagicHomography.StartCalibrationWizard("1920x1080");
        CalibrationStepIndex = 0;
        CalibrationOverlayVisible = true;
        UpdateCalibrationInstructionText();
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
            StatusBanner = IsFa ? "✓ کالیبراسیون ۵ نقطه‌ای موس ذخیره و فعال شد!" : "✓ 5-Point Calibration Saved & Active!";
        }
        else UpdateCalibrationInstructionText();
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
        ClipboardChips.Clear();
        foreach (var chip in SensitiveClipboardFilter.SuggestActionChips(txt)) ClipboardChips.Add(chip);
        SuperHubDraft = "";
        RefreshSuperHubCollection();
    }

    public void RefreshBugReportMarkdown()
    {
        BugReportMarkdown =
            $"## SyncFrame Diagnostic Report (v0.5.1 — .NET 10 LTS + Avalonia 12.2)\n" +
            $"- **OS:** {Environment.OSVersion}\n" +
            $"- **Runtime:** .NET {Environment.Version}\n" +
            $"- **Skin:** {ThemeSkin} (PureBlack={PureBlackAmoled}) | **Profile:** {ActiveWorkspaceProfile}\n" +
            $"- **Binaries in app/bin:** {HasScrcpyBinaries} | **Devices:** {Devices.Count}\n" +
            $"- **Security:** {SecureSessionV2.SuiteLabel} | **SAS:** {SixDigitSas}\n";
    }

    public bool HandleSpaceHotkeySafe()
    {
        DateTime now = DateTime.UtcNow;
        if ((now - _lastScreenToggleUtc).TotalMilliseconds < 550.0) return false;
        _lastScreenToggleUtc = now;
        StatusBanner = IsFa ? "وضعیت صفحه گوشی تغییر کرد (Space)" : "Phone Screen Power toggled (Space)";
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

    private void UpdateCalibrationInstructionText()
    {
        (CalibrationInstruction, CalibrationPositionBadge) = CalibrationStepIndex switch
        {
            0 => (IsFa ? "نقطه ۱ از ۵ — لبه بالای گوشی را سمت مرکز مانیتور بگیر و ثبت بزن" : "Target 1/5 — Aim phone top edge at Screen Center", "50% , 50%"),
            1 => (IsFa ? "نقطه ۲ از ۵ — گوشه بالا-چپ صفحه" : "Target 2/5 — Top-Left Corner", "4% , 6%"),
            2 => (IsFa ? "نقطه ۳ از ۵ — گوشه بالا-راست صفحه" : "Target 3/5 — Top-Right Corner", "96% , 6%"),
            3 => (IsFa ? "نقطه ۴ از ۵ — گوشه پایین-راست صفحه" : "Target 4/5 — Bottom-Right Corner", "96% , 92%"),
            _ => (IsFa ? "نقطه ۵ از ۵ — گوشه پایین-چپ صفحه" : "Target 5/5 — Bottom-Left Corner", "4% , 92%")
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
        if (mem.Ok) TelemetrySummary = $"PC RAM: {mem.RamPct}% ({mem.UsedGb:F1}/{mem.TotalGb:F0} GB) • {ActiveWorkspaceProfile}";
    }

    public void ApplyThemeBrushes()
    {
        LuminaThemeManager.ApplyLiveResources(ThemeSkin, PureBlackAmoled, GlassOpacity, ActiveSeedHex);
        var pal = DynamicGlassPalette.FromSeedHex(ActiveSeedHex);
        AccentBrush = new SolidColorBrush(Color.Parse(pal.PrimaryHex));
        bool isMat = IsMaterialSkin;
        if (PureBlackAmoled)
        {
            RootSurfaceBrush = new SolidColorBrush(Color.Parse(isMat ? "#FF000000" : "#F0000000"));
            CardSurfaceBrush = new SolidColorBrush(Color.Parse(isMat ? "#FF0B0D13" : "#18FFFFFF"));
            CardBorderBrush = new SolidColorBrush(Color.Parse(isMat ? "#4838BDF8" : "#4EFFFFFF"));
            CapsuleSurfaceBrush = new SolidColorBrush(Color.Parse("#E6040508"));
        }
        else if (isMat)
        {
            RootSurfaceBrush = new SolidColorBrush(Color.Parse("#FF10131C"));
            CardSurfaceBrush = new SolidColorBrush(Color.Parse("#FF1A1F2E"));
            CardBorderBrush = new SolidColorBrush(Color.Parse("#3838BDF8"));
            CapsuleSurfaceBrush = new SolidColorBrush(Color.Parse("#F8171B28"));
        }
        else
        {
            byte aRoot = (byte)Math.Clamp((int)Math.Round(38 + GlassOpacity * 112), 34, 175);
            RootSurfaceBrush = new SolidColorBrush(Color.FromArgb(aRoot, 7, 11, 20));
            CardSurfaceBrush = new SolidColorBrush(Color.FromArgb((byte)Math.Clamp((int)Math.Round(18 + GlassOpacity * 36), 18, 64), 255, 255, 255));
            CardBorderBrush = new SolidColorBrush(Color.Parse("#5CFFFFFF"));
            CapsuleSurfaceBrush = new SolidColorBrush(Color.Parse("#A50A0F1C"));
        }
    }

    public void Dispose()
    {
        _clockTimer?.Stop();
        _scrcpyHost.Dispose();
        _transferEngine.Dispose();
        _bridgeServer.Dispose();
        _jobGuard.Dispose();
    }
}
