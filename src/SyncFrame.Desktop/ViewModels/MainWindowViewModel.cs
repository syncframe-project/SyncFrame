using System.Collections.ObjectModel;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SyncFrame.Core;
using SyncFrame.Platform.Abstractions;
using SyncFrame.Platform.Windows;

namespace SyncFrame.Desktop.ViewModels;

public sealed partial class MainWindowViewModel : ObservableObject, IDisposable
{
    private readonly IPlatformProcessGuard _jobGuard;
    private readonly IPlatformInputInjector _inputInjector;
    private readonly IPlatformSystemService _systemService;
    private readonly IPlatformAudioMixer _audioMixer;
    private readonly WindowsScrcpyHost _scrcpyHost;
    private readonly CompanionBridgeServer _bridgeServer;
    private readonly ChunkedTransferEngine _transferEngine;
    private readonly ScrcpyCapabilities _scrcpyCaps = new();
    private DateTime _lastScreenToggleUtc = DateTime.MinValue;
    private List<PhoneFileEntry> _allDirEntries = [];

    public EventDrivenCoreEngine Core { get; }

    [ObservableProperty] private string _appTitle = "SyncFrame v0.5.1 — Lumina Avalonia (.NET 10 LTS)";
    [ObservableProperty] private string _activePage = "Launcher";
    [ObservableProperty] private int _activeSettingsTab;
    [ObservableProperty] private string _statusBanner = "Ready • Zero-Friction QR Pairing, STP/2 Transfer & Secure v2 Active";
    [ObservableProperty] private string _connectionBadge = "Standby";
    [ObservableProperty] private string _securityBadge = "Secure v2 (AES-256-GCM)";
    [ObservableProperty] private string _sixDigitSas = "------";
    [ObservableProperty] private string _pairingQrUri = "";
    [ObservableProperty] private string _selectedDeviceSerial = "";
    [ObservableProperty] private string _healthDoctorSummary = "Health Doctor: Connect USB or scan QR to verify Android 17 / HyperOS readiness.";

    // Page Visibility Computed Helpers
    public bool IsLauncherPage => ActivePage == "Launcher";
    public bool IsDexPage => ActivePage == "DeX";
    public bool IsFilesPage => ActivePage == "Files";
    public bool IsAudioPage => ActivePage == "Audio";
    public bool IsMirrorWebcamPage => ActivePage == "MirrorWebcam";
    public bool IsMagicPage => ActivePage == "Magic";
    public bool IsSettingsPage => ActivePage == "Settings";

    public bool IsSettingsTab0 => ActiveSettingsTab == 0;
    public bool IsSettingsTab1 => ActiveSettingsTab == 1;
    public bool IsSettingsTab2 => ActiveSettingsTab == 2;
    public bool IsSettingsTab3 => ActiveSettingsTab == 3;
    public bool IsSettingsTab4 => ActiveSettingsTab == 4;

    partial void OnActivePageChanged(string value)
    {
        OnPropertyChanged(nameof(IsLauncherPage));
        OnPropertyChanged(nameof(IsDexPage));
        OnPropertyChanged(nameof(IsFilesPage));
        OnPropertyChanged(nameof(IsAudioPage));
        OnPropertyChanged(nameof(IsMirrorWebcamPage));
        OnPropertyChanged(nameof(IsMagicPage));
        OnPropertyChanged(nameof(IsSettingsPage));
    }

    partial void OnActiveSettingsTabChanged(int value)
    {
        OnPropertyChanged(nameof(IsSettingsTab0));
        OnPropertyChanged(nameof(IsSettingsTab1));
        OnPropertyChanged(nameof(IsSettingsTab2));
        OnPropertyChanged(nameof(IsSettingsTab3));
        OnPropertyChanged(nameof(IsSettingsTab4));
    }

    // Theme & Dual-Skin + Pure Black AMOLED + Auto-AMOLED
    [ObservableProperty] private string _themeSkin = "Glass";
    [ObservableProperty] private bool _pureBlackAmoled;
    [ObservableProperty] private bool _autoAmoledEnabled = true;
    [ObservableProperty] private string _glassBackdropStyle = "Acrylic";
    [ObservableProperty] private double _glassOpacity = 0.42;
    [ObservableProperty] private int _glassBlurRadius = 24;
    [ObservableProperty] private string _activeWorkspaceProfile = "Work";
    [ObservableProperty] private string _activeWallpaperName = "SyncFrame Glass (Logo)";
    [ObservableProperty] private IBrush _rootSurfaceBrush = new SolidColorBrush(Color.Parse("#66080B14"));
    [ObservableProperty] private IBrush _cardSurfaceBrush = new SolidColorBrush(Color.Parse("#2BFFFFFF"));
    [ObservableProperty] private IBrush _cardBorderBrush = new SolidColorBrush(Color.Parse("#60FFFFFF"));
    [ObservableProperty] private IBrush _accentBrush = new SolidColorBrush(Color.Parse("#FF38BDF8"));

    // Privacy Shield & 5-Point Calibration Overlay
    [ObservableProperty] private bool _privacyShieldActive;
    [ObservableProperty] private bool _calibrationOverlayVisible;
    [ObservableProperty] private int _calibrationStepIndex = -1;
    [ObservableProperty] private string _calibrationInstruction = "";
    [ObservableProperty] private string _calibrationPositionBadge = "Center (50%, 50%)";
    [ObservableProperty] private bool _magicAbsoluteEnabled;
    [ObservableProperty] private double _magicSensitivity = 1.0;
    [ObservableProperty] private bool _liveInkActive;
    [ObservableProperty] private bool _spotlightDimmerActive;

    // File Explorer & STP/2 Resumable Transfer
    [ObservableProperty] private string _currentRemoteDir = "/sdcard";
    [ObservableProperty] private string _fileSearchQuery = "";
    [ObservableProperty] private PhoneFileEntry? _selectedFile;
    [ObservableProperty] private int _transferPercent;
    [ObservableProperty] private string _transferStatus = "STP/2 Data Plane (Port 27190) Ready • Byte-Range Resume + SHA-256";
    [ObservableProperty] private string _sharedFilesSaveFolder = "";

    partial void OnFileSearchQueryChanged(string value) => ApplyFileFilter();

    // Audio Studio 2.0 (10-Band Parametric EQ + Bilingual Lyrics + WASAPI Exclusive)
    [ObservableProperty] private string _activeEqPresetId = "iem_harman";
    [ObservableProperty] private string _activeEqSummary = "Harman IEM Studio • 10-Band Parametric EQ";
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
    [ObservableProperty] private double _audioVolumePercent = 85.0;
    [ObservableProperty] private string _nowPlayingTitle = "SyncFrame Audiophile 2.0";
    [ObservableProperty] private string _nowPlayingArtist = "Lossless FLAC • Bilingual EN+FA Lyrics";
    [ObservableProperty] private string _activeLyricPrimary = "♪ آماده نمایش هم‌زمان متن و ترجمه فارسی...";
    [ObservableProperty] private string _activeLyricSecondary = "Ready for Enhanced LRC karaoke & offline cache";

    // Mirror, Webcam, Dialer & DeX Widgets
    [ObservableProperty] private string _cameraFacing = "front";
    [ObservableProperty] private string _cameraResolution = "1920x1080";
    [ObservableProperty] private bool _recordMkvEnabled;
    [ObservableProperty] private string _dialerNumber = "";
    [ObservableProperty] private string _quickNoteText = "Welcome to SyncFrame v0.5.1 (.NET 10 + Avalonia 12.2)!";
    [ObservableProperty] private string _todoDraft = "";
    [ObservableProperty] private string _focusTimerLabel = "25:00";

    // SuperHub 2.0 + Telemetry
    [ObservableProperty] private string _superHubDraft = "";
    [ObservableProperty] private string _telemetrySummary = "Phone: Standby • PC RAM: --%";
    [ObservableProperty] private bool _hasScrcpyBinaries;

    public ObservableCollection<AdbDeviceInfo> Devices { get; } = [];
    public ObservableCollection<PhoneFileEntry> Files { get; } = [];
    public ObservableCollection<SuperHubItem> SuperHubItems { get; } = [];
    public ObservableCollection<ClipboardActionChip> ClipboardChips { get; } = [];
    public ObservableCollection<string> TodoItems { get; } = ["Test 5-Point Air-Mouse", "Try Harman IEM 10-Band EQ", "Share a file via STP/2"];

    public MainWindowViewModel(bool startNetworkListeners = true)
    {
        _jobGuard = new WindowsProcessJobGuard();
        _inputInjector = new WindowsInputInjector();
        _systemService = new WindowsSystemService();
        _audioMixer = new WindowsWasapiMixer();
        _scrcpyHost = new WindowsScrcpyHost(_jobGuard);
        _bridgeServer = new CompanionBridgeServer(27189);

        SharedFilesSaveFolder = _systemService.GetDownloadsDirectory();
        HasScrcpyBinaries = _scrcpyHost.HasBinaries;
        _transferEngine = new ChunkedTransferEngine(SharedFilesSaveFolder, ChunkedTransferEngine.DefaultDataPort);

        Core = new EventDrivenCoreEngine("#38BDF8");
        Core.AttachBridgeAndTransfer(_bridgeServer, _transferEngine);
        Core.LockPcRequested += () => _systemService.LockWorkstation();

        Core.StateChanged += OnCoreStateChanged;
        _transferEngine.ProgressChanged += p =>
        {
            TransferPercent = p.Percent;
            TransferStatus = $"STP/2 Receiving: {p.Percent}% ({p.MegaBytesPerSec:F1} MB/s)";
        };
        _transferEngine.FileReceived += r =>
        {
            TransferPercent = 100;
            TransferStatus = $"✓ Saved {r.FileName} (SHA-256 verified{(r.WasResumed ? ", Resumed!" : "")})";
            Core.SuperHub.Add("file", r.FileName, r.SavedPath, "Phone");
            RefreshSuperHubCollection();
        };

        _bridgeServer.MagicInputReceived += HandleMagicInput;

        if (startNetworkListeners)
        {
            try { _bridgeServer.Start(); } catch { }
            try { _transferEngine.Start(); } catch { }
        }

        var ticket = QrCodeEncoder.CreateDirectPairingTicket("127.0.0.1", _bridgeServer.LocalFingerprint, 27189, 27190);
        PairingQrUri = ticket.QrPayload;
        SixDigitSas = ticket.SixDigitSas;

        ApplyThemeBrushes();
        RefreshPcTelemetry();
        RefreshSuperHubCollection();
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
        ConnectionBadge = s.Connected ? (s.IsEncrypted ? "Connected • AES-256-GCM" : "Connected") : "Standby";
        if (!string.IsNullOrEmpty(s.SixDigitSas)) SixDigitSas = s.SixDigitSas;
        TelemetrySummary = $"Phone: {s.Telemetry.BatteryLevel}% ({s.Telemetry.TempC:F1}°C) • Profile: {s.ActiveWorkspaceProfile}";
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
                {
                    _inputInjector.MoveMouseAbsoluteNormalized(nx, ny);
                }
                break;
            case "cal_start": StartFivePointCalibration(); break;
            case "cal_capture": CaptureFivePointSample(new QuaternionD(pkt.Qx, pkt.Qy, pkt.Qz, pkt.Qw)); break;
            case "cal_cancel": CancelFivePointCalibration(); break;
            case "cal_recenter":
                Core.MagicHomography.Recenter(new QuaternionD(pkt.Qx, pkt.Qy, pkt.Qz, pkt.Qw));
                StatusBanner = "✓ Air-Mouse Center Re-Aligned";
                break;
            case "cal_toggle":
                Core.MagicHomography.Enabled = pkt.Active;
                MagicAbsoluteEnabled = pkt.Active;
                break;
            case "move":
                if (!Core.MagicHomography.Enabled)
                    _inputInjector.MoveMouseRelative(pkt.Dx, pkt.Dy, MagicSensitivity);
                break;
            case "click":
                Core.MagicHomography.TriggerClickFreeze();
                _inputInjector.ClickMouse(string.Equals(pkt.Button, "right", StringComparison.OrdinalIgnoreCase));
                break;
            case "scroll": _inputInjector.ScrollMouse(pkt.ScrollY); break;
            case "text": _inputInjector.InjectUnicodeText(pkt.Text); break;
        }
    }

    [RelayCommand] public void NavigatePage(string page) => ActivePage = string.IsNullOrWhiteSpace(page) ? "Launcher" : page;
    [RelayCommand] public void SelectSettingsTab(string idxStr) { if (int.TryParse(idxStr, out int i)) ActiveSettingsTab = Math.Clamp(i, 0, 4); }

    [RelayCommand]
    public async Task ScanDevicesAsync()
    {
        StatusBanner = "Scanning Direct ADB (5037) & mDNS (_syncframe._tcp)...";
        var found = await Core.Adb.QueryDevicesAsync();
        Devices.Clear();
        foreach (var d in found) Devices.Add(d);

        var best = ConnectionSupervisor.SelectBestDevice(found, SelectedDeviceSerial);
        if (best is not null)
        {
            SelectedDeviceSerial = best.Serial;
            Core.SetTargetDevice(best.Serial);
            Core.ConfigSync.RegisterOrUpdateMeshDevice(best.Serial, best.Model, best.Serial);
            StatusBanner = $"Selected {(best.IsTcpIp ? "Wi-Fi" : "USB")}: {best.Model} ({best.Serial})";
            var diag = ConnectionSupervisor.DiagnoseConnection(best.Model, 37, false, true, true, false);
            HealthDoctorSummary = diag.ReadyForDeX ? $"✓ Ready: {best.Model} (Direct ADB OK)" : string.Join(" | ", diag.ActionHints);
        }
        else
        {
            StatusBanner = "No ADB device found — scan the QR code in SyncFrame Link for instant Wi-Fi pairing!";
        }
        RefreshPcTelemetry();
    }

    [RelayCommand]
    public void LaunchDexDesktop()
    {
        if (string.IsNullOrWhiteSpace(SelectedDeviceSerial)) { StatusBanner = "Select or connect a device first."; return; }
        var plan = ScrcpyPlanBuilder.BuildDesktopPlan(SelectedDeviceSerial, Core.ConfigSync.Current, _scrcpyCaps);
        bool ok = _scrcpyHost.Launch(plan);
        StatusBanner = ok ? $"✓ Launched scrcpy v5.2 Desktop Workspace ({SelectedDeviceSerial})" : "Place scrcpy.exe & adb.exe in app\\bin\\.";
    }

    [RelayCommand]
    public void LaunchMirror()
    {
        if (string.IsNullOrWhiteSpace(SelectedDeviceSerial)) { StatusBanner = "Connect a device first to start Mirror."; return; }
        var plan = MirrorAndWebcamPlans.BuildMirrorPlan(SelectedDeviceSerial, Core.ConfigSync.Current, _scrcpyCaps);
        bool ok = _scrcpyHost.Launch(plan);
        StatusBanner = ok ? "✓ Launched Interactive Mirror (Screen-Off + UHID)" : "scrcpy.exe not found in app\\bin\\.";
    }

    [RelayCommand]
    public void LaunchWebcam()
    {
        if (string.IsNullOrWhiteSpace(SelectedDeviceSerial)) { StatusBanner = "Connect a device first to start Pro Webcam."; return; }
        string recOut = Path.Combine(_systemService.GetDownloadsDirectory(), $"SyncFrame_Cam_{DateTime.Now:yyyyMMdd_HHmmss}.mkv");
        var plan = MirrorAndWebcamPlans.BuildWebcamPlan(SelectedDeviceSerial, CameraFacing, CameraResolution, 30, RecordMkvEnabled, recOut);
        bool ok = _scrcpyHost.Launch(plan);
        StatusBanner = ok ? $"✓ Launched Pro Webcam ({CameraFacing}, {CameraResolution})" : "scrcpy.exe not found in app\\bin\\.";
    }

    [RelayCommand]
    public void LaunchAudioBridge()
    {
        if (string.IsNullOrWhiteSpace(SelectedDeviceSerial)) { StatusBanner = "Connect a device first to stream Audio."; return; }
        var plan = ScrcpyPlanBuilder.BuildAudioStreamPlan(SelectedDeviceSerial, Core.ConfigSync.Current, "Audio");
        bool ok = _scrcpyHost.Launch(plan);
        StatusBanner = ok ? "✓ Wi-Fi Lossless Audio Bridge Active (AboveNormal, 200/30ms)" : "scrcpy.exe not found in app\\bin\\.";
    }

    [RelayCommand] public void StopScrcpy() { _scrcpyHost.Stop(); StatusBanner = "Stopped active scrcpy session cleanly."; }
    [RelayCommand] public void SetCameraFacing(string facing) { CameraFacing = facing; StatusBanner = $"Webcam lens: {facing}"; }
    [RelayCommand] public void SetCameraResolution(string res) { CameraResolution = res; StatusBanner = $"Webcam resolution: {res}"; }
    [RelayCommand] public void OpenDownloadsFolder() => _systemService.OpenPathInFileManager(SharedFilesSaveFolder, false);
    [RelayCommand] public void OpenScansFolder() => _systemService.OpenPathInFileManager(_systemService.GetScansDirectory(), false);

    [RelayCommand]
    public async Task DialPhoneNumberAsync()
    {
        string clean = new(DialerNumber.Where(c => char.IsAsciiDigit(c) || c is '+' or '*' or '#').ToArray());
        if (string.IsNullOrEmpty(clean) || string.IsNullOrWhiteSpace(SelectedDeviceSerial)) return;
        await Core.Adb.ShellAsync(SelectedDeviceSerial, $"am start -a android.intent.action.DIAL -d 'tel:{clean}'");
        StatusBanner = $"✓ Opened local phone dialer for {clean}";
    }

    [RelayCommand]
    public async Task BrowseRemoteFolderAsync(string dir)
    {
        string targetDir = string.IsNullOrWhiteSpace(dir) ? "/sdcard" : dir;
        CurrentRemoteDir = targetDir;
        if (string.IsNullOrWhiteSpace(SelectedDeviceSerial)) return;
        _allDirEntries = await Core.Adb.ListDirectoryAsync(SelectedDeviceSerial, targetDir);
        ApplyFileFilter();
        StatusBanner = $"Loaded {_allDirEntries.Count} items in {targetDir}";
    }

    [RelayCommand]
    public async Task DownloadSelectedFileAsync()
    {
        if (SelectedFile is null || SelectedFile.IsDirectory || string.IsNullOrWhiteSpace(SelectedDeviceSerial)) return;
        string dst = Path.Combine(SharedFilesSaveFolder, SelectedFile.Name);
        var prog = new Progress<TransferProgressInfo>(p => { TransferPercent = p.Percent; TransferStatus = $"Downloading {SelectedFile.Name}: {p.Percent}% ({p.MegaBytesPerSec:F1} MB/s)"; });
        var (ok, err) = await Core.Adb.DownloadFileAsync(SelectedDeviceSerial, SelectedFile.FullPath, dst, SelectedFile.SizeBytes, prog);
        StatusBanner = ok ? $"✓ Downloaded to {dst}" : $"Download failed: {err}";
    }

    [RelayCommand]
    public void ApplyWorkspaceProfile(string profileId)
    {
        if (Core.ConfigSync.ApplyWorkspaceProfile(profileId))
        {
            ActiveWorkspaceProfile = profileId;
            SelectEqPreset(Core.ConfigSync.Current.ActiveEqPresetId);
            StatusBanner = $"✓ Workspace Profile switched to {profileId}";
            ApplyThemeBrushes();
        }
    }

    [RelayCommand] public void SelectWallpaper(string label) { ActiveWallpaperName = label; StatusBanner = $"Wallpaper selected: {label}"; }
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
        StatusBanner = $"✓ 10-Band Parametric EQ: {p.Name}";
    }

    [RelayCommand]
    public void ToggleWasapiExclusive()
    {
        Core.ConfigSync.ApplyLocalChange("WasapiExclusiveBitPerfect", !WasapiExclusiveBitPerfect);
        StatusBanner = WasapiExclusiveBitPerfect ? "✓ WASAPI Exclusive Bit-Perfect Mode Enabled" : "WASAPI Shared Mode Active";
    }

    [RelayCommand] public void SetFocusMinutes(string mins) { FocusTimerLabel = $"{mins}:00"; StatusBanner = $"Focus timer set to {mins} minutes"; }

    [RelayCommand]
    public void AddTodoItem()
    {
        if (string.IsNullOrWhiteSpace(TodoDraft)) return;
        TodoItems.Insert(0, TodoDraft.Trim());
        TodoDraft = "";
    }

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
            StatusBanner = "✓ 5-Point Gravity-Leveled Air-Mouse Calibrated & Saved for Monitor!";
        }
        else UpdateCalibrationInstructionText();
    }

    [RelayCommand] public void CancelFivePointCalibration() { Core.MagicHomography.CancelCalibrationWizard(); CalibrationStepIndex = -1; CalibrationOverlayVisible = false; }
    [RelayCommand] public void ToggleLiveInk() { LiveInkActive = !LiveInkActive; Core.MagicHomography.LiveInkActive = LiveInkActive; StatusBanner = LiveInkActive ? "✓ Presenter Live Screen Ink ON" : "Presenter Live Ink OFF"; }
    [RelayCommand] public void ToggleSpotlightDimmer() { SpotlightDimmerActive = !SpotlightDimmerActive; Core.MagicHomography.SpotlightDimmerActive = SpotlightDimmerActive; StatusBanner = SpotlightDimmerActive ? "✓ Presenter Spotlight Dimmer ON" : "Presenter Spotlight OFF"; }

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

    public bool HandleSpaceHotkeySafe()
    {
        DateTime now = DateTime.UtcNow;
        if ((now - _lastScreenToggleUtc).TotalMilliseconds < 550.0) return false;
        _lastScreenToggleUtc = now;
        StatusBanner = ActivePage == "Audio" ? "Audio Play / Pause toggled (Space)" : "Phone Screen Power toggled (Space, 550ms guard)";
        return true;
    }

    private void ApplyFileFilter()
    {
        Files.Clear();
        string q = (FileSearchQuery ?? "").Trim();
        foreach (var f in _allDirEntries)
        {
            if (string.IsNullOrEmpty(q) || f.Name.Contains(q, StringComparison.OrdinalIgnoreCase))
                Files.Add(f);
        }
    }

    private void UpdateCalibrationInstructionText()
    {
        (CalibrationInstruction, CalibrationPositionBadge) = CalibrationStepIndex switch
        {
            0 => ("Target 1/5 — Aim phone top edge (+Y) at Screen Center & tap Capture (or Volume Down)", "Center (50%, 50%)"),
            1 => ("Target 2/5 — Aim at Top-Left Corner & tap Capture", "Top-Left (4%, 6%)"),
            2 => ("Target 3/5 — Aim at Top-Right Corner & tap Capture", "Top-Right (96%, 6%)"),
            3 => ("Target 4/5 — Aim at Bottom-Right Corner & tap Capture", "Bottom-Right (96%, 92%)"),
            _ => ("Target 5/5 — Aim at Bottom-Left Corner & tap Capture", "Bottom-Left (4%, 92%)")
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
        if (mem.Ok) TelemetrySummary = $"PC RAM: {mem.RamPct}% ({mem.UsedGb:F1}/{mem.TotalGb:F0} GB) • Profile: {ActiveWorkspaceProfile}";
    }

    public void ApplyThemeBrushes()
    {
        bool isMat = string.Equals(ThemeSkin, "Material", StringComparison.OrdinalIgnoreCase);
        if (PureBlackAmoled)
        {
            RootSurfaceBrush = new SolidColorBrush(Color.Parse("#FF000000"));
            CardSurfaceBrush = new SolidColorBrush(Color.Parse(isMat ? "#FF0B0C10" : "#22FFFFFF"));
            CardBorderBrush = new SolidColorBrush(Color.Parse(isMat ? "#4438BDF8" : "#55FFFFFF"));
        }
        else if (isMat)
        {
            RootSurfaceBrush = new SolidColorBrush(Color.Parse("#FF12141C"));
            CardSurfaceBrush = new SolidColorBrush(Color.Parse("#FF1B1E2B"));
            CardBorderBrush = new SolidColorBrush(Color.Parse("#3D38BDF8"));
        }
        else
        {
            byte aRoot = (byte)Math.Clamp((int)Math.Round(34 + GlassOpacity * 96), 28, 165);
            RootSurfaceBrush = new SolidColorBrush(Color.FromArgb(aRoot, 8, 12, 22));
            CardSurfaceBrush = new SolidColorBrush(Color.Parse("#2BFFFFFF"));
            CardBorderBrush = new SolidColorBrush(Color.Parse("#66FFFFFF"));
        }
    }

    public void Dispose()
    {
        _scrcpyHost.Dispose();
        _transferEngine.Dispose();
        _bridgeServer.Dispose();
        _jobGuard.Dispose();
    }
}
