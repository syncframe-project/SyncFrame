using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Avalonia.Headless.XUnit;
using SyncFrame.Core;
using SyncFrame.Desktop.ViewModels;
using SyncFrame.Desktop.Views;
using SyncFrame.Platform.Linux;
using SyncFrame.Platform.Windows;
using Xunit;

namespace SyncFrame.Tests;

public class SyncFrameV051Tests
{
    [Fact]
    public async Task Stp2ChunkedTransfer_ResumesMidStreamAfterDisconnectAndVerifiesSha256WithAesGcm()
    {
        var ct = TestContext.Current.CancellationToken;
        string tmpRoot = Path.Combine(Path.GetTempPath(), "SyncFrame_STP2_Test_" + Guid.NewGuid().ToString("N")[..8]);
        string srcDir = Path.Combine(tmpRoot, "src");
        string dstDir = Path.Combine(tmpRoot, "dst");
        Directory.CreateDirectory(srcDir);
        Directory.CreateDirectory(dstDir);

        try
        {
            string srcFile = Path.Combine(srcDir, "SampleVideo.bin");
            byte[] payload = RandomNumberGenerator.GetBytes(1_400_000);
            await File.WriteAllBytesAsync(srcFile, payload, ct);
            string expectedSha = await ChunkedTransferEngine.ComputeFileSha256Async(srcFile, ct);

            byte[] sessionKey = RandomNumberGenerator.GetBytes(32);
            TransferReceipt? receipt = null;
            await using var server = new ChunkedTransferEngine(dstDir, port: 0, gcmKey32: sessionKey);
            server.FileReceived += r => receipt = r;
            server.Start();
            Assert.True(server.ListeningPort > 0);

            var attempt1 = await ChunkedTransferEngine.SendFileAsync("127.0.0.1", server.ListeningPort, srcFile, "tx_resume_01", sessionKey, abortAfterBytes: 600_000, ct: ct);
            Assert.False(attempt1.Success);
            Assert.Equal(0, attempt1.ResumedOffset);

            await Task.Delay(120, ct);

            var attempt2 = await ChunkedTransferEngine.SendFileAsync("127.0.0.1", server.ListeningPort, srcFile, "tx_resume_01", sessionKey, ct: ct);
            Assert.True(attempt2.Success);
            Assert.True(attempt2.ResumedOffset >= 512 * 1024);

            for (int i = 0; i < 30 && receipt is null; i++) await Task.Delay(25, ct);
            Assert.NotNull(receipt);
            Assert.True(receipt!.WasResumed);
            Assert.Equal(expectedSha, receipt.Sha256Hex);
            Assert.Equal(payload.Length, new FileInfo(receipt.SavedPath).Length);
        }
        finally
        {
            try { Directory.Delete(tmpRoot, recursive: true); } catch { }
        }
    }

    [Fact]
    public void SecureSessionV2_AesGcmAadRoundTripAndSasTrustPinningRejectTamperAndReplay()
    {
        using var pc = new SecureSessionV2();
        using var phone = new SecureSessionV2();

        Assert.True(pc.EstablishWithPeer(phone.LocalPublicKeyBase64));
        Assert.True(phone.EstablishWithPeer(pc.LocalPublicKeyBase64));
        Assert.Equal(pc.SixDigitSas, phone.SixDigitSas);
        Assert.Equal(6, pc.SixDigitSas.Length);

        var pinStore = new TrustPinStore();
        pinStore.PinPeer("poco_f5", "POCO F5", pc.LocalFingerprint, pc.PeerFingerprint);
        Assert.True(pinStore.IsPinned("poco_f5", pc.PeerFingerprint));
        Assert.True(pinStore.HasConflictingKey("poco_f5", "AA:BB:CC:DD:EE:FF:00:11"));

        string enc = pc.EncryptGcmFrame("""{"type":"privacy_shield_state","active":true}""", "ctrl");
        Assert.True(phone.TryDecryptGcmFrame(enc, out string dec, "ctrl"));
        Assert.Contains("privacy_shield_state", dec);

        Assert.False(phone.TryDecryptGcmFrame(enc, out _, "ctrl"));
        string enc2 = pc.EncryptGcmFrame("hello", "ctrl");
        Assert.False(phone.TryDecryptGcmFrame(enc2, out _, "data"));
    }

    [Fact]
    public void QrCodeEncoderAndHealthDoctor_BuildDirectPairingTicketAndDiagnoseAndroid17HyperOs()
    {
        var ticket = QrCodeEncoder.CreateDirectPairingTicket("192.168.1.15", "AA:BB:CC:DD", 27189, 27190);
        Assert.StartsWith("syncframe://pair?v=2&ip=192.168.1.15", ticket.QrPayload);
        Assert.Equal(6, ticket.SixDigitSas.Length);

        bool[,] qr = QrCodeEncoder.EncodeMatrix29(ticket.QrPayload);
        Assert.Equal(29, qr.GetLength(0));
        Assert.Equal(29, qr.GetLength(1));
        Assert.True(qr[0, 0]);

        byte[] mdnsPkt = MdnsDiscovery.BuildDnsPtrQueryPacket(MdnsDiscovery.SyncFrameServiceType);
        Assert.True(mdnsPkt.Length > 20);

        var diag = ConnectionSupervisor.DiagnoseConnection("POCO F5", androidSdk: 37, isHyperOs: true, adbInputOk: false, localNetworkGranted: false, isKeyguardLocked: true);
        Assert.False(diag.ReadyForDeX);
        Assert.True(diag.NeedsLocalNetworkPermission);
        Assert.True(diag.NeedsHyperOsInputPermission);
        Assert.Equal(3, diag.ActionHints.Count);
    }

    [Fact]
    public void MagicInputHomography_GravityLeveled5PointRollInvarianceClickFreezeAndProfilePersistence()
    {
        var hom = new MagicInputHomography();
        const double deg = Math.PI / 180.0;

        Assert.True(hom.Calibrate5Points(
            QuaternionD.FromYawPitch(0, 0),
            QuaternionD.FromYawPitch(-20 * deg, -12 * deg),
            QuaternionD.FromYawPitch(20 * deg, -12 * deg),
            QuaternionD.FromYawPitch(20 * deg, 12 * deg),
            QuaternionD.FromYawPitch(-20 * deg, 12 * deg),
            "2560x1440"));

        Assert.True(hom.MapToScreenNormalized(QuaternionD.FromYawPitch(60 * deg, 0), 0.016, out double wx, out _, out bool oob, 1000));
        Assert.True(oob);
        Assert.Equal(1.0, wx);

        double rx = 0, ry = 0;
        var qRolled = QuaternionD.FromYawPitchRoll(0, 0, 60 * deg);
        for (int i = 0; i < 120; i++)
            hom.MapToScreenNormalized(qRolled, 0.016, out rx, out ry, out _, 1016 + i * 16);
        Assert.InRange(rx, 0.48, 0.52);
        Assert.InRange(ry, 0.48, 0.52);

        hom.TriggerClickFreeze(5000);
        Assert.True(hom.MapToScreenNormalized(QuaternionD.FromYawPitch(12 * deg, 6 * deg), 0.016, out double fx, out double fy, out _, 5015));
        Assert.Equal(rx, fx);
        Assert.Equal(ry, fy);

        string json = hom.SerializeProfilesJson();
        var hom2 = new MagicInputHomography();
        Assert.Equal(1, hom2.LoadProfilesJson(json));
        Assert.True(hom2.IsCalibrated);
        Assert.Equal("2560x1440", hom2.ActiveMonitorKey);
    }

    [Fact]
    public void AudioStudioEngine_10BandEqEnhancedLrcKaraokeAndOfflineBilingualCacheWork()
    {
        var iem = AudioStudioEngine.GetPreset("iem_harman");
        Assert.Equal(10, iem.BandGainsDb.Length);
        Assert.Equal(10, ParametricEqPreset.FrequenciesHz.Length);

        string lrc = "[00:10.00]<00:10.00>Hello <00:10.50>world\n[00:10.15]سلام دنیا\n";
        var lines = AudioStudioEngine.ParseBilingualAndEnhancedLrc(lrc);
        Assert.Single(lines);
        Assert.Equal("سلام دنیا", lines[0].PrimaryText);
        Assert.Equal("Hello world", lines[0].SecondaryText);
        Assert.NotNull(lines[0].WordSpans);
        Assert.Equal(2, lines[0].WordSpans!.Count);

        string cacheDir = Path.Combine(Path.GetTempPath(), "SyncFrame_LrcCache_" + Guid.NewGuid().ToString("N")[..6]);
        try
        {
            AudioStudioEngine.SaveOfflineLyricsCache(cacheDir, "Homayoun Shajarian", "Koli", lrc);
            string? cached = AudioStudioEngine.LoadOfflineLyricsCache(cacheDir, "Homayoun Shajarian", "Koli");
            Assert.Equal(lrc, cached);
        }
        finally { try { Directory.Delete(cacheDir, true); } catch { } }
    }

    [Fact]
    public void ConfigSyncEngine_WorkspaceProfilesAutoAmoledAndClockSkewCompensationWork()
    {
        var cfg = new ConfigSyncEngine();
        Assert.True(cfg.ApplyWorkspaceProfile("Gaming"));
        Assert.True(cfg.Current.GamingGamepadUhid);
        Assert.True(cfg.Current.PureBlackAmoled);
        Assert.Equal("deep_bass", cfg.Current.ActiveEqPresetId);

        cfg.ApplyLocalChange("PureBlackAmoled", false);
        Assert.True(cfg.ShouldActivateEffectivePureBlack(phoneBatteryPct: 18, localHour0To23: 14));
        Assert.True(cfg.ShouldActivateEffectivePureBlack(phoneBatteryPct: 80, localHour0To23: 23));
        Assert.False(cfg.ShouldActivateEffectivePureBlack(phoneBatteryPct: 80, localHour0To23: 14));

        cfg.ApplyLocalChange("AudioRoute", "PC", utcNowMs: 100_000);
        var inc = new Dictionary<string, (object Value, long TimestampMs)> { ["AudioRoute"] = ("Both", 88_000L) };
        Assert.Equal(1, cfg.IngestRemoteSync(inc, immediateLivePatch: false, remoteNowMs: 90_000L, localNowMs: 105_000L));
        Assert.Equal("Both", cfg.Current.AudioRoute);
    }

    [Fact]
    public void SensitiveClipboardAndActionChips_SuggestContextualActionsAndBlockSecrets()
    {
        Assert.True(SensitiveClipboardFilter.IsSensitiveText("ghp_1234567890abcdef1234567890abcdef1234", out _));
        Assert.Equal("482910", SensitiveClipboardFilter.ExtractOtp("بانک", "کد تایید شما: ۴۸۲۹۱۰"));

        var chips = SensitiveClipboardFilter.SuggestActionChips("https://github.com/syncframe-project/SyncFrame");
        Assert.Contains(chips, c => c.ActionId == "open_url");
        Assert.Contains(chips, c => c.ActionId == "pin_superhub");
    }

    [Fact]
    public async Task SafeUpdateVerifier_RejectsTempExecutionStagingAndVerifiesSha256()
    {
        var ct = TestContext.Current.CancellationToken;
        string safeDir = SafeUpdateVerifier.ResolveSafeUpdatesDirectory();
        Assert.True(SafeUpdateVerifier.IsSafeStagingPath(safeDir));
        Assert.False(SafeUpdateVerifier.IsSafeStagingPath(Path.Combine(Path.GetTempPath(), "SyncFrame_Updater.exe")));

        string tmpFile = Path.Combine(Path.GetTempPath(), "sf_pkg_" + Guid.NewGuid().ToString("N")[..6] + ".zip");
        try
        {
            await File.WriteAllBytesAsync(tmpFile, "SyncFrameReleasePayload"u8.ToArray(), ct);
            string sha = await ChunkedTransferEngine.ComputeFileSha256Async(tmpFile, ct);
            string sums = $"{sha}  {Path.GetFileName(tmpFile)}\n";

            var ok = await SafeUpdateVerifier.VerifyPackageSha256Async(tmpFile, sums, ct);
            Assert.True(ok.Verified);

            var bad = await SafeUpdateVerifier.VerifyPackageSha256Async(tmpFile, new string('0', 64) + "  " + Path.GetFileName(tmpFile), ct);
            Assert.False(bad.Verified);
        }
        finally { try { File.Delete(tmpFile); } catch { } }
    }

    [Fact]
    public async Task CompanionBridgeServer_LoopbackTcpGcmHandshakeAndInstantPrivacyAck()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var server = new CompanionBridgeServer(port: 0);
        var core = new EventDrivenCoreEngine();
        core.AttachBridgeAndTransfer(server);
        server.Start();

        using var cli = new TcpClient { NoDelay = true };
        await cli.ConnectAsync("127.0.0.1", server.ListeningPort, ct);
        await using var ns = cli.GetStream();
        using var writer = new StreamWriter(ns, new UTF8Encoding(false)) { AutoFlush = true };
        using var reader = new StreamReader(ns, Encoding.UTF8);

        using var phoneSession = new SecureSessionV2();
        string hello = JsonSerializer.Serialize(new { type = "hello", device_id = "poco_f5", model = "POCO F5", ecdh_pub = phoneSession.LocalPublicKeyBase64 });
        await writer.WriteLineAsync(hello.AsMemory(), ct);

        string? hsLine = await reader.ReadLineAsync(ct);
        Assert.NotNull(hsLine);
        using (var hsDoc = JsonDocument.Parse(hsLine!))
        {
            Assert.Equal("sec_handshake", hsDoc.RootElement.GetProperty("type").GetString());
            Assert.True(phoneSession.EstablishWithPeer(hsDoc.RootElement.GetProperty("ecdh_pub").GetString()!));
        }

        string encPriv = phoneSession.EncryptGcmFrame("""{"type":"privacy_shield","active":true}""", "ctrl");
        string encLine = JsonSerializer.Serialize(new { type = "enc_gcm", data = encPriv });
        await writer.WriteLineAsync(encLine.AsMemory(), ct);

        // Drain encrypted post-handshake auto-sync commands (get_media, get_apps_icons, get_widgets, get_recent_photos)
        // and verify every single one decrypts with AES-256-GCM until privacy_shield_state arrives!
        bool gotPrivacyAck = false;
        for (int i = 0; i < 12; i++)
        {
            string? rxLine = await reader.ReadLineAsync(ct);
            Assert.NotNull(rxLine);
            using var rxDoc = JsonDocument.Parse(rxLine!);
            Assert.Equal("enc_gcm", rxDoc.RootElement.GetProperty("type").GetString());
            Assert.True(phoneSession.TryDecryptGcmFrame(rxDoc.RootElement.GetProperty("data").GetString()!, out string plain, "ctrl"));
            if (plain.Contains("privacy_shield_state", StringComparison.Ordinal))
            {
                gotPrivacyAck = true;
                break;
            }
        }
        Assert.True(gotPrivacyAck);
        Assert.True(core.Snapshot.PrivacyShieldActive);
    }

    [Fact]
    public void AudioTagReader_ParsesSyntheticFlacStreamInfoAndVorbisLyricsCleanly()
    {
        string tmp = Path.Combine(Path.GetTempPath(), "sf_test_" + Guid.NewGuid().ToString("N")[..6] + ".flac");
        try
        {
            using (var ms = new MemoryStream())
            {
                ms.Write("fLaC"u8);
                byte[] si = new byte[34];
                si[10] = 0x17; si[11] = 0x70; si[12] = 0x03; si[13] = 0x70; si[15] = 0x0E; si[16] = 0xA6; si[17] = 0x00;
                ms.Write([0x00, 0x00, 0x00, 34]);
                ms.Write(si);

                byte[] vendor = Encoding.UTF8.GetBytes("SyncFrame");
                byte[] c1 = Encoding.UTF8.GetBytes("TITLE=Koli");
                byte[] c2 = Encoding.UTF8.GetBytes("ARTIST=Homayoun Shajarian");
                byte[] c3 = Encoding.UTF8.GetBytes("LYRICS=[00:05.00]سلام");
                using var vc = new MemoryStream();
                using (var bw = new BinaryWriter(vc, Encoding.UTF8, leaveOpen: true))
                {
                    bw.Write(vendor.Length); bw.Write(vendor);
                    bw.Write(3);
                    bw.Write(c1.Length); bw.Write(c1);
                    bw.Write(c2.Length); bw.Write(c2);
                    bw.Write(c3.Length); bw.Write(c3);
                }
                byte[] vcBytes = vc.ToArray();
                ms.Write([0x84, (byte)((vcBytes.Length >> 16) & 0xFF), (byte)((vcBytes.Length >> 8) & 0xFF), (byte)(vcBytes.Length & 0xFF)]);
                ms.Write(vcBytes);
                File.WriteAllBytes(tmp, ms.ToArray());
            }

            var meta = AudioTagReader.ReadFlacMetadata(tmp);
            Assert.Equal("Koli", meta.Title);
            Assert.Equal("Homayoun Shajarian", meta.Artist);
            Assert.Equal(96000, meta.SampleRateHz);
            Assert.Equal(24, meta.BitsPerSample);
            Assert.Contains("سلام", meta.EmbeddedLyrics);
        }
        finally { try { File.Delete(tmp); } catch { } }
    }

    [Fact]
    public void OnlineMediaMetaService_CleansTitlesAndParsesDeezerAndLrcLibJson()
    {
        Assert.Equal("La Isla Bonita", OnlineMediaMetaService.CleanTrackTitle("La Isla Bonita (Official Music Video) [4K]"));
        string dz = """{"data":[{"album":{"cover_xl":"https://cdn.example.com/cover_xl.jpg"}}]}""";
        Assert.Equal("https://cdn.example.com/cover_xl.jpg", OnlineMediaMetaService.ParseDeezerCoverXl(dz));
        string lrc = """[{"syncedLyrics":"[00:12.00]Last night I dreamt of San Pedro"}]""";
        Assert.Contains("San Pedro", OnlineMediaMetaService.ParseLrcLibSyncedLyrics(lrc));
    }

    [Fact]
    public void MirrorAndWebcamPlans_BuildsScrcpy52CommandsAndParsesAppsAndVirtualDisplay()
    {
        var sc = new ScrcpyCapabilities();
        var cfg = new SyncSettingsState(ScreenOff: true, UseH265: true, AudioRoute: "PC", GamingGamepadUhid: true);

        var mir = MirrorAndWebcamPlans.BuildMirrorPlan("192.168.1.9:5555", cfg, sc);
        Assert.Contains("--turn-screen-off", mir.PrimaryArgs);
        Assert.Contains("--gamepad=uhid", mir.PrimaryArgs);
        Assert.Contains("--push-target=", mir.PrimaryArgs);

        var cam = MirrorAndWebcamPlans.BuildWebcamPlan("192.168.1.9:5555", "back", "3840x2160", 60, true, "out.mkv");
        Assert.Contains("--video-source=camera", cam.PrimaryArgs);
        Assert.Contains("--camera-facing=back", cam.PrimaryArgs);
        Assert.Contains("--record=\"out.mkv\"", cam.PrimaryArgs);

        var apps = MirrorAndWebcamPlans.ParseScrcpyListApps("- Audioplayer com.maxmpz.audioplayer\n* Settings com.android.settings\n");
        Assert.Equal(2, apps.Count);
        Assert.Contains(apps, a => a.Label == "Poweramp");

        int vd = MirrorAndWebcamPlans.ParseDisplayIdForPackage("Display #0\n  Task{1}\nDisplay #7\n  Task{2 org.telegram.messenger}\n", "org.telegram.messenger");
        Assert.Equal(7, vd);
    }

    [Fact]
    public void PlatformServices_WindowsAndLinuxAbstractionsInitializeCleanly()
    {
        using var winGuard = new WindowsProcessJobGuard();
        Assert.True(winGuard.IsInitialized);
        var linSys = new LinuxSystemService();
        Assert.Equal("Linux", linSys.PlatformName);
    }

    [AvaloniaFact]
    public void AvaloniaHeadless_LuminaLauncherDexWizardAndToolModalsRenderCleanly()
    {
        using var vm = new MainWindowViewModel(startNetworkListeners: false);

        // 1. Compact Floating Lumina Launcher
        var launcher = new MainWindow { DataContext = vm };
        launcher.Show();
        // Verify PureBlackAmoled is strictly device-local (ignored by remote ConfigSync!)
        vm.Core.ConfigSync.ApplyLocalChange("PureBlackAmoled", false);
        var remotePureBlk = new Dictionary<string, (object Value, long TimestampMs)> { ["PureBlackAmoled"] = (true, 9999999999999L) };
        Assert.Equal(0, vm.Core.ConfigSync.IngestRemoteSync(remotePureBlk, immediateLivePatch: true));
        Assert.False(vm.Core.ConfigSync.Current.PureBlackAmoled);

        Assert.True(vm.IsFa);
        vm.ToggleLanguageCommand.Execute(null);
        Assert.False(vm.IsFa);
        vm.SelectSkinCommand.Execute("Material");
        Assert.Equal("Material", vm.ThemeSkin);
        Assert.Equal(21, vm.BuiltInWidgetToggles.Count);
        vm.ToggleDexSheetCommand.Execute("DynamicHub");
        Assert.True(vm.IsSheetDynamicHub);
        vm.ToggleDexSheetCommand.Execute("CalendarClock");
        Assert.True(vm.IsSheetCalendar);
        Assert.Equal(42, vm.CalendarCells.Count);

        // 2. Fullscreen DeX Workspace Window
        var dex = new DexWorkspaceWindow { DataContext = vm };
        dex.Show();
        vm.ToggleDexSheetCommand.Execute("Wallpapers");
        Assert.True(vm.IsSheetWallpapers);
        Assert.Equal(Avalonia.Layout.HorizontalAlignment.Left, vm.DexSheetHorizAlign);
        vm.ToggleDexSheetCommand.Execute("SuperHub");
        Assert.Equal(Avalonia.Layout.HorizontalAlignment.Center, vm.DexSheetHorizAlign);
        vm.ToggleDexSheetCommand.Execute("QuickSettings");
        Assert.Equal(Avalonia.Layout.HorizontalAlignment.Right, vm.DexSheetHorizAlign);
        vm.ToggleDockPositionCommand.Execute(null);
        Assert.True(vm.DockAtTop);
        Assert.Equal(Avalonia.Layout.VerticalAlignment.Top, vm.DexDockVertAlign);
        vm.StartFivePointCalibrationCommand.Execute(null);
        Assert.True(vm.CalibrationOverlayVisible);
        vm.CancelFivePointCalibrationCommand.Execute(null);
        dex.Close();

        // 3. 3-Tab First-Time Connection Guide / Setup Wizard Window
        var wiz = new SetupWizardWindow { DataContext = vm };
        wiz.Show();
        vm.SelectWizardTabCommand.Execute("1");
        Assert.True(vm.IsWizTab1);
        wiz.Close();

        // 4. Floating Tool Modal Window (Audio Studio / Files / Settings / Bug Report)
        var tool = new ToolModalWindow { DataContext = vm };
        tool.Show();
        vm.ActiveToolModal = "Audio";
        vm.SelectEqPresetCommand.Execute("vocal_persian");
        Assert.Equal(2.5, vm.EqBand5);
        tool.Close();

        launcher.Close();
    }


    [Fact]
    public void UpdateCheckService_DetectsDirectSyncFrameZipAndCompanionApkAssetsFromGitHubRelease()
    {
        string sampleJson = """{"tag_name":"v0.5.2","html_url":"https://github.com/syncframe-project/SyncFrame/releases/tag/v0.5.2","body":"Stage 2 release","assets":[{"name":"SyncFrame_v0.5.2.zip","browser_download_url":"https://github.com/syncframe-project/SyncFrame/releases/download/v0.5.2/SyncFrame_v0.5.2.zip","size":4100000},{"name":"SyncFrameLink.apk","browser_download_url":"https://github.com/syncframe-project/SyncFrame/releases/download/v0.5.2/SyncFrameLink.apk","size":6200000},{"name":"SHA256SUMS.txt","browser_download_url":"https://github.com/syncframe-project/SyncFrame/releases/download/v0.5.2/SHA256SUMS.txt","size":128}]}""";
        var res = UpdateCheckService.ParseReleaseJson("v0.5.1", sampleJson);
        Assert.True(res.Checked);
        Assert.True(res.UpdateAvailable);
        Assert.True(res.CanSelfUpdate);
        Assert.Equal("SyncFrame_v0.5.2.zip", res.ZipAssetName);
        Assert.EndsWith("SyncFrameLink.apk", res.ApkDownloadUrl);
        Assert.EndsWith("SHA256SUMS.txt", res.ChecksumUrl);
        Assert.False(UpdateCheckService.IsNewerVersion("v0.5.2", "v0.5.1"));
    }

    [Fact]
    public void BinaryInstallerAndAdbProcessManager_ParseOfficialScrcpyUrlAndPhoneWifiHelpers()
    {
        string scJson = """{"assets":[{"name":"scrcpy-win64-v5.2.zip","browser_download_url":"https://github.com/Genymobile/scrcpy/releases/download/v5.2/scrcpy-win64-v5.2.zip"}]}""";
        Assert.Equal("https://github.com/Genymobile/scrcpy/releases/download/v5.2/scrcpy-win64-v5.2.zip", BinaryInstaller.ParseOfficialWin64ZipUrl(scJson));

        Assert.Equal("192.168.1.42:5555", AdbProcessManager.NormalizeWifiTarget("192.168.1.42"));
        Assert.Equal("192.168.1.42:37891", AdbProcessManager.NormalizeWifiTarget("192.168.1.42:37891"));
        Assert.Equal(42, AdbProcessManager.ParsePackageVersionCode("    versionCode=42 minSdk=24 targetSdk=36"));
        Assert.Equal("192.168.1.105", AdbProcessManager.ExtractPhoneWifiIpv4("192.168.1.0/24 dev wlan0 proto kernel scope link src 192.168.1.105"));
        Assert.False(string.IsNullOrWhiteSpace(AdbProcessManager.GetLocalLanIpv4Address()));
    }


    [Fact]
    public void ConfigStoreAndCacheCleaner_PersistAtomicJsonAndReclaimCacheSafely()
    {
        string tmpDir = Path.Combine(Path.GetTempPath(), "SyncFrame_CfgTest_" + Guid.NewGuid().ToString("N")[..6]);
        Directory.CreateDirectory(tmpDir);
        try
        {
            string cfgPath = Path.Combine(tmpDir, "config.json");
            var cfg = new PersistedAppConfig { Lang = "EN", ThemeSkin = "Material", DexWallpaperDim = 0.45, GlobalMusicColorSync = false, AccentSeedHex = "#A855F7", DownloadsFolder = @"D:\MyPhoneFiles" };
            ConfigStore.SaveAtomic(cfg, cfgPath);
            var loaded = ConfigStore.Load(cfgPath);
            Assert.Equal("EN", loaded.Lang);
            Assert.Equal("Material", loaded.ThemeSkin);
            Assert.Equal(0.45, loaded.DexWallpaperDim);
            Assert.False(loaded.GlobalMusicColorSync);
            Assert.Equal(@"D:\MyPhoneFiles", loaded.DownloadsFolder);

            string fakeCache = Path.Combine(tmpDir, "audio_cache");
            Directory.CreateDirectory(fakeCache);
            File.WriteAllBytes(Path.Combine(fakeCache, "track.flac"), new byte[120_000]);
            var before = CacheCleanerService.MeasureCache(fakeCache);
            Assert.True(before.AudioCacheBytes >= 120_000);
            var (reclaimed, count) = CacheCleanerService.CleanAllCaches(fakeCache);
            Assert.True(reclaimed >= 120_000);
            Assert.True(count >= 1);
        }
        finally { try { Directory.Delete(tmpDir, true); } catch { } }
    }

    [Fact]
    public void PrivacyMaskerAndAppLogger_MaskSensitiveDataInSafeBugReport()
    {
        string masked = PrivacyMasker.Mask(@"Connecting 192.168.1.45:5555 mac AA:BB:CC:11:22:33 from C:\Users\Ehsan.M\Downloads");
        Assert.DoesNotContain("192.168.1.45", masked);
        Assert.DoesNotContain("AA:BB:CC:11:22:33", masked);
        Assert.DoesNotContain("Ehsan.M", masked);
        Assert.Contains("[MASKED_IP]", masked);
        Assert.Contains("[MASKED_MAC]", masked);
        Assert.Contains("[USER]", masked);

        string md = AppLogger.BuildSafeDiagnosticMarkdown("v0.5.1", "Glass", false, "Work", true, 1, "123456", "Tested at 10.0.0.5");
        Assert.DoesNotContain("10.0.0.5", md);
        Assert.Contains("SyncFrame Diagnostic Report", md);
    }

    [Fact]
    public void PhoneAudioLibraryAndJalaliCalendarAndClipboardCoordinator_WorkCleanly()
    {
        string findRaw = "/sdcard/Music/Persian/Homayoun Shajarian - Koli.flac\n/sdcard/Music/Persian/Homayoun Shajarian - Koli.lrc\n/sdcard/Music/Pop/Madonna - La Isla Bonita.mp3\n";
        var tracks = PhoneAudioLibraryService.ParseFindOutput(findRaw, Path.GetTempPath());
        Assert.Equal(2, tracks.Count);
        var koli = tracks.First(t => t.Title == "Koli");
        Assert.Equal("Homayoun Shajarian", koli.Artist);
        Assert.EndsWith(".lrc", koli.RemoteLrcPath);

        string jalali = JalaliCalendarHelper.FormatJalaliShort(new DateTime(2026, 12, 28));
        Assert.StartsWith("1405/", jalali);

        using var clip = new ClipboardSyncCoordinator();
        string? detectedOtp = null;
        clip.OtpDetected += o => detectedOtp = o;
        Assert.True(clip.ProcessIncomingText("کد تایید بانکی: ۷۳۹۱۲۰", filterEnabled: true, otpAutoClearSec: 0, out _));
        Assert.Equal("739120", detectedOtp);
        Assert.False(clip.ProcessIncomingText("ghp_1234567890abcdef1234567890abcdef1234", filterEnabled: true, otpAutoClearSec: 0, out string reason));
        Assert.Equal("ApiToken", reason);
    }


    [Fact]
    public async Task CompanionBridgeServer_ExactAndroidWireAlignmentHandlesAllPayloadSchemas()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var server = new CompanionBridgeServer(port: 0);
        CompanionMediaSnapshot? gotMedia = null;
        IReadOnlyList<CompanionAppIconItem>? gotApps = null;
        IReadOnlyList<CompanionNotificationItem>? gotNotifs = null;
        string? gotMonet = null;
        int gotWidgetId = 0;
        CallStateEvent? gotCall = null;
        IReadOnlyList<CompanionRecentPhoto>? gotRecent = null;

        server.MediaStateReceived += m => gotMedia = m;
        server.AppsIconsBatchReceived += a => gotApps = a;
        server.NotificationsReceived += n => gotNotifs = n;
        server.MonetPaletteReceived += h => gotMonet = h;
        server.WidgetFrameReceived += (id, _) => gotWidgetId = id;
        server.CallStateReceived += c => gotCall = c;
        server.RecentPhotosReceived += r => gotRecent = r;
        server.Start();

        using var cli = new System.Net.Sockets.TcpClient { NoDelay = true };
        await cli.ConnectAsync("127.0.0.1", server.ListeningPort, ct);
        await using var ns = cli.GetStream();
        using var writer = new StreamWriter(ns, new UTF8Encoding(false)) { AutoFlush = true };

        string dummyB64 = Convert.ToBase64String(new byte[80]);
        await writer.WriteLineAsync(JsonSerializer.Serialize(new { type = "media_state", active = true, playing = true, title = "Koli", artist = "Homayoun", art = dummyB64 }).AsMemory(), ct);
        await writer.WriteLineAsync(JsonSerializer.Serialize(new { type = "apps_icons", apps = new[] { new { pkg = "org.telegram.messenger", label = "Telegram", icon = dummyB64 } } }).AsMemory(), ct);
        await writer.WriteLineAsync(JsonSerializer.Serialize(new { type = "notifications_push", items = new[] { new { key = "k1", pkg = "org.telegram.messenger", app = "Telegram", title = "Ali", text = "Salam", can_reply = true } } }).AsMemory(), ct);
        await writer.WriteLineAsync(JsonSerializer.Serialize(new { type = "monet_palette", primary_hex = "#A855F7" }).AsMemory(), ct);
        await writer.WriteLineAsync(JsonSerializer.Serialize(new { type = "widget_frame", widget_id = 101, png = dummyB64 }).AsMemory(), ct);
        await writer.WriteLineAsync(JsonSerializer.Serialize(new { type = "call_state", state = "RINGING", caller = "Dad", number = "+989120000000", bt_hfp = true }).AsMemory(), ct);
        await writer.WriteLineAsync(JsonSerializer.Serialize(new { type = "recent_photos", items = new[] { new { path = "/sdcard/DCIM/1.jpg", name = "1.jpg", size = 12000, thumb = dummyB64 } } }).AsMemory(), ct);

        for (int i = 0; i < 40 && (gotMedia is null || gotApps is null || gotNotifs is null || gotMonet is null || gotWidgetId == 0 || gotCall is null || gotRecent is null); i++)
            await Task.Delay(25, ct);

        Assert.NotNull(gotMedia);
        Assert.NotNull(gotMedia!.ArtBytes);
        Assert.NotNull(gotApps);
        Assert.Single(gotApps!);
        Assert.NotNull(gotApps![0].IconPngBytes);
        Assert.NotNull(gotNotifs);
        Assert.Equal("Salam", gotNotifs![0].Body);
        Assert.Equal("#A855F7", gotMonet);
        Assert.Equal(101, gotWidgetId);
        Assert.Equal("RINGING", gotCall!.State);
        Assert.Single(gotRecent!);

        var dragOut = new WindowsVirtualDragOutBridge();
        Assert.True(dragOut.IsSupported);
    }
}
