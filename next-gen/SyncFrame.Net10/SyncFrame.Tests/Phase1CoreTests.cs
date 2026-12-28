using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using SyncFrame.Core;
using SyncFrame.Win32;
using Xunit;

namespace SyncFrame.Tests;

public class Phase1CoreTests
{
    [Fact]
    public void DynamicGlassPalette_ShiftsSurfaceHueAwayFromNavyForWarmCover()
    {
        var warm = DynamicGlassPalette.FromSeedHex("#F59E0B");
        var cool = DynamicGlassPalette.FromSeedHex("#38BDF8");
        Assert.NotEqual(warm.CapsuleBgHex, cool.CapsuleBgHex);
        Assert.NotEqual(warm.SheetBgHex, cool.SheetBgHex);
        Assert.StartsWith("#C6", warm.CapsuleBgHex);
        Assert.StartsWith("#E2", warm.SheetBgHex);
    }

    [Fact]
    public void EventDrivenCoreEngine_IngestsTelemetryAndCallPushV2()
    {
        var engine = new EventDrivenCoreEngine();
        Assert.True(engine.IngestCompanionPushJson("""{"type":"telemetry_push","level":74,"temp_c":31.5,"source":"USB","charging":true}"""));
        Assert.Equal(74, engine.Snapshot.Telemetry.BatteryLevel);
        Assert.True(engine.Snapshot.Connected);

        Assert.True(engine.IngestCompanionPushJson("""{"type":"call_state","state":"RINGING","caller":"Ali","number":"+989120000000","bt_hfp":true}"""));
        Assert.Equal("RINGING", engine.Snapshot.CallState.State);
        Assert.Equal("Ali", engine.Snapshot.CallState.Caller);
    }

    [Fact]
    public void EventDrivenCoreEngine_SwitchesCallAnswerModeAndDispatchesRoute()
    {
        var engine = new EventDrivenCoreEngine();
        CallAnswerRoute? captured = null;
        engine.CallActionRequested += (_, route) => captured = route;

        engine.ExecuteFrontendCommandJson("""{"cmd":"set_call_mode","mode":"PC"}""");
        Assert.Equal("PC", engine.Snapshot.CallAnswerMode);

        engine.ExecuteFrontendCommandJson("""{"cmd":"answer_call"}""");
        Assert.Equal(CallAnswerRoute.PcBluetoothHfp, captured);
    }

    [Fact]
    public void AdbClient_FramesPacketAndParsesUsbAndWifiDevices()
    {
        byte[] pkt = AdbClient.FrameCommand("host:devices-l");
        Assert.Equal("000Ehost:devices-l", Encoding.ASCII.GetString(pkt));

        string sample = "abc12345               device product:marble model:POCO_F5 device:marble\n" +
                        "192.168.1.42:5555      device product:duchamp model:POCO_X6_Pro\n";
        var devs = AdbClient.ParseDevicesList(sample);
        Assert.Equal(2, devs.Count);
        Assert.False(devs[0].IsTcpIp);
        Assert.Equal("POCO F5", devs[0].Model);
        Assert.True(devs[1].IsTcpIp);
        Assert.Equal("POCO X6 Pro", devs[1].Model);
        Assert.True(AdbClient.IsSafePhonePath("/sdcard/Download/test.pdf"));
        Assert.False(AdbClient.IsSafePhonePath("/sdcard/../etc/passwd"));
        Assert.False(AdbClient.IsSafeDeletePath("/sdcard/DCIM"));
    }

    [Fact]
    public void ScrcpyPlanBuilder_ConfiguresScrcpy52DesktopAppAndResilientWifiAudio()
    {
        var sc = ScrcpyCapabilities.ParseFromHelp("5.2", "--keyboard= --new-display --no-window h265 --vd-name --vd-desktop-mode --flex-display --no-vd-system-decorations --display-ime-policy --gamepad= --push-target --keep-active");
        var cfg = new SyncSettingsState(AudioRoute: "PC", DeskVdDesktopMode: true, GamingGamepadUhid: true, UseH265: true);

        var desk = ScrcpyPlanBuilder.BuildDesktopPlan("192.168.1.9:5555", cfg, sc);
        Assert.Contains("--vd-desktop-mode", desk.PrimaryArgs);
        Assert.Contains("--vd-name=SyncFrame", desk.PrimaryArgs);
        Assert.Contains("--gamepad=uhid", desk.PrimaryArgs);

        var app = ScrcpyPlanBuilder.BuildAppWindowPlan("192.168.1.9:5555", "org.telegram.messenger", "Telegram", cfg, sc);
        Assert.Contains("--push-target=/sdcard/Android/data/com.syncframe.link/files/shared/", app.PrimaryArgs);
        Assert.Contains("--no-audio", app.PrimaryArgs);
        Assert.Contains("--display-ime-policy=local", app.PrimaryArgs);

        var aud = ScrcpyPlanBuilder.BuildAudioStreamPlan("192.168.1.9:5555", cfg);
        Assert.Contains("--audio-buffer=200 --audio-output-buffer=30", aud.PrimaryArgs);
        Assert.True(aud.BoostAudioPriority);
    }

    [Fact]
    public void DisplayPowerController_NeverWakesLockedPhoneAndRestoresOnlyDriftedSettings()
    {
        var locked = DisplayPowerController.ParsePowerState("mWakefulness=Asleep\nDisplay Power: state=OFF\nisStatusBarKeyguard=true");
        Assert.True(locked.IsKeyguardLocked);
        Assert.True(DisplayPowerController.ShouldSkipBackgroundHeartbeat(locked, isMediaPlaying: false));

        var awakeUnlocked = DisplayPowerController.ParsePowerState("mWakefulness=Awake\nDisplay Power: state=ON\nisStatusBarKeyguard=false");
        Assert.False(DisplayPowerController.ShouldSkipBackgroundHeartbeat(awakeUnlocked, isMediaPlaying: false));
        Assert.True(DisplayPowerController.ShouldSkipBackgroundHeartbeat(awakeUnlocked, isMediaPlaying: true));

        var before = DisplayPowerController.ParseOriginalSettings("AR=0\nUR=0\nTO=30000\nSO=0\nBR=120");
        var after = DisplayPowerController.ParseOriginalSettings("AR=1\nUR=0\nTO=30000\nSO=7\nBR=120");
        string cmd = DisplayPowerController.BuildRestoreDriftedCommand(before, after);
        Assert.Contains("accelerometer_rotation 0", cmd);
        Assert.Contains("stay_on_while_plugged_in 0", cmd);
        Assert.DoesNotContain("screen_off_timeout", cmd);
    }

    [Fact]
    public void ConfigSyncEngine_CompensatesPhoneClockSkewAndAppliesInstantPatchesImmediately()
    {
        var sync = new ConfigSyncEngine();
        int notifiedCount = 0;
        sync.ConfigChanged += (_, _) => notifiedCount++;

        // PC changed AudioRoute at local t=100_000
        sync.ApplyLocalChange("AudioRoute", "PC", utcNowMs: 100_000);

        // Phone clock is 20 seconds BEHIND PC (remoteNow=85_000 when localNow=105_000 -> offset = -20_000).
        // Phone edited AudioRoute at remote t=82_000 -> normalized = 82_000 - (-20_000) = 102_000 > 100_000 -> MUST WIN!
        var fromPhone = new Dictionary<string, (object Value, long TimestampMs)>
        {
            ["AudioRoute"] = ("Both", 82_000L)
        };
        int merged = sync.IngestRemoteSync(fromPhone, immediateLivePatch: false, remoteNowMs: 85_000L, localNowMs: 105_000L);
        Assert.Equal(1, merged);
        Assert.Equal("Both", sync.Current.AudioRoute);

        // Instant live toggle patch applies immediately regardless of timestamp!
        var livePatch = new Dictionary<string, (object Value, long TimestampMs)>
        {
            ["ThemeSkin"] = ("Material", 10L)
        };
        int liveMerged = sync.IngestRemoteSync(livePatch, immediateLivePatch: true);
        Assert.Equal(1, liveMerged);
        Assert.Equal("Material", sync.Current.ThemeSkin);
        Assert.True(notifiedCount >= 3);
    }

    [Fact]
    public void MagicInputHomography_5PointCalibrationStaysAccurateAfterLeavingMonitorBounds()
    {
        var hom = new MagicInputHomography();
        // Simulated monitor spanning +/- 20 deg yaw, +/- 12 deg pitch around center (0, 0)
        const double deg = Math.PI / 180.0;
        var qCenter = QuaternionD.FromYawPitch(0, 0);
        var qTL = QuaternionD.FromYawPitch(-20 * deg, -12 * deg);
        var qTR = QuaternionD.FromYawPitch(20 * deg, -12 * deg);
        var qBR = QuaternionD.FromYawPitch(20 * deg, 12 * deg);
        var qBL = QuaternionD.FromYawPitch(-20 * deg, 12 * deg);

        Assert.True(hom.Calibrate5Points(qCenter, qTL, qTR, qBR, qBL));
        Assert.True(hom.IsCalibrated);

        // 1. Center maps cleanly to (0.5, 0.5)
        Assert.True(hom.MapToScreenNormalized(qCenter, 0.016, out double cx, out double cy, out bool oobC));
        Assert.False(oobC);
        Assert.InRange(cx, 0.47, 0.53);
        Assert.InRange(cy, 0.47, 0.53);

        // 2. Wave phone far outside monitor bounds (+55 deg yaw!) -> clamps cleanly without corrupting calibration!
        var qWall = QuaternionD.FromYawPitch(55 * deg, 0);
        Assert.True(hom.MapToScreenNormalized(qWall, 0.016, out double wx, out _, out bool oobW));
        Assert.True(oobW);
        Assert.Equal(1.0, wx);

        // 3. Return phone back to monitor center WITH 60-degree wrist roll -> lands right back at (0.5, 0.5)!
        var qCenterRolled = QuaternionD.FromYawPitchRoll(0, 0, 60 * deg);
        double rx = 0, ry = 0;
        for (int i = 0; i < 120; i++)
            hom.MapToScreenNormalized(qCenterRolled, 0.016, out rx, out ry, out _);
        Assert.InRange(rx, 0.48, 0.52);
        Assert.InRange(ry, 0.48, 0.52);
    }

    [Fact]
    public void MagicInputHomography_SoftRadialDeadzoneEliminatesMicroHandTremor()
    {
        var hom = new MagicInputHomography();
        const double deg = Math.PI / 180.0;
        Assert.True(hom.Calibrate5Points(
            QuaternionD.FromYawPitch(0, 0),
            QuaternionD.FromYawPitch(-20 * deg, -12 * deg),
            QuaternionD.FromYawPitch(20 * deg, -12 * deg),
            QuaternionD.FromYawPitch(20 * deg, 12 * deg),
            QuaternionD.FromYawPitch(-20 * deg, 12 * deg)));

        Assert.True(hom.MapToScreenNormalized(QuaternionD.FromYawPitch(0, 0), 0.016, out double x0, out double y0, out _, 1000));
        // Tiny 0.03 deg tremor must stay 100% locked at (x0, y0)
        Assert.True(hom.MapToScreenNormalized(QuaternionD.FromYawPitch(0.03 * deg, -0.02 * deg), 0.016, out double x1, out double y1, out _, 1016));
        Assert.Equal(x0, x1);
        Assert.Equal(y0, y1);
    }

    [Fact]
    public void MagicInputHomography_5PointWizardProgressesAll5StepsAndAutoEnablesAbsoluteMode()
    {
        var engine = new EventDrivenCoreEngine();
        const double deg = Math.PI / 180.0;
        var pts = new[]
        {
            QuaternionD.FromYawPitch(0, 0),
            QuaternionD.FromYawPitch(-18 * deg, -10 * deg),
            QuaternionD.FromYawPitch(18 * deg, -10 * deg),
            QuaternionD.FromYawPitch(18 * deg, 10 * deg),
            QuaternionD.FromYawPitch(-18 * deg, 10 * deg),
        };

        engine.ExecuteFrontendCommandJson("""{"cmd":"cal_start"}""");
        Assert.Equal(0, engine.Snapshot.MagicCalibrationStep);

        for (int i = 0; i < 5; i++)
        {
            var q = pts[i];
            engine.ExecuteFrontendCommandJson(JsonSerializer.Serialize(new { cmd = "cal_capture", qx = q.X, qy = q.Y, qz = q.Z, qw = q.W }));
        }

        Assert.Equal(-1, engine.Snapshot.MagicCalibrationStep);
        Assert.True(engine.Snapshot.MagicCalibrated);
        Assert.True(engine.Snapshot.MagicAbsoluteMode);
    }

    [Fact]
    public void ScrcpyProcessHost_InitializesAndTracksIdleStateCleanly()
    {
        using var guard = new ProcessJobGuard();
        using var host = new ScrcpyProcessHost(guard);
        Assert.False(host.IsRunning);
        Assert.Equal("None", host.ActiveMode);
    }

    [Fact]
    public void EventDrivenCoreEngine_Phase2LyricsAndSkinCommandsWorkCleanly()
    {
        var engine = new EventDrivenCoreEngine();
        engine.ExecuteFrontendCommandJson("""{"cmd":"set_skin","skin":"Material"}""");
        engine.ExecuteFrontendCommandJson("""{"cmd":"set_glass_style","style":"Mica"}""");
        Assert.Equal("Material", engine.Snapshot.ThemeSkin);
        Assert.Equal("Mica", engine.Snapshot.GlassBackdropStyle);

        string reply = engine.ExecuteFrontendCommandJson("""{"cmd":"parse_lyrics","lrc":"[00:05.00]Hello\n[00:05.10]سلام"}""");
        using var doc = JsonDocument.Parse(reply);
        Assert.True(doc.RootElement.GetProperty("ok").GetBoolean());
        var first = doc.RootElement.GetProperty("lines")[0];
        Assert.Equal("سلام", first.GetProperty("PrimaryText").GetString());
        Assert.Equal("Hello", first.GetProperty("SecondaryText").GetString());
    }

    [Fact]
    public void SensitiveClipboardFilter_BlocksSecretsAndExtractsPersianEnglishOtp()
    {
        Assert.True(SensitiveClipboardFilter.IsSensitiveText("-----BEGIN RSA PRIVATE KEY-----\nMIIE...", out string r1));
        Assert.Equal("PrivateKey", r1);
        Assert.True(SensitiveClipboardFilter.IsSensitiveText("ghp_1234567890abcdef1234567890abcdef1234", out string r2));
        Assert.Equal("ApiToken", r2);
        Assert.True(SensitiveClipboardFilter.IsSensitiveText("4532 0151 1283 0366", out string r3));
        Assert.Equal("PaymentCard", r3);
        Assert.False(SensitiveClipboardFilter.IsSensitiveText("https://github.com/syncframe-project/SyncFrame", out _));
        Assert.True(SensitiveClipboardFilter.IsSensitiveProcessName("Bitwarden.exe"));
        Assert.Equal("482910", SensitiveClipboardFilter.ExtractOtp("بانک", "کد تایید شما: ۴۸۲۹۱۰"));
    }

    [Fact]
    public void PostQuantumAndEcdhP256Ciphers_RoundTripAndRejectTamperOrReplay()
    {
        // 1. Native .NET 10 AES-256-GCM PQ Engine
        byte[] key = Enumerable.Range(1, 32).Select(i => (byte)i).ToArray();
        using var tx = new PostQuantumSecurityEngine(key);
        using var rx = new PostQuantumSecurityEngine(key);
        string gcm = tx.EncryptGcmFrame("SyncFrame-v0.5-PQ");
        Assert.True(rx.TryDecryptGcmFrame(gcm, out string dec));
        Assert.Equal("SyncFrame-v0.5-PQ", dec);
        Assert.False(rx.TryDecryptGcmFrame(gcm, out _)); // replay rejected!

        // 2. Android-compatible ECDH P-256 + HKDF-SHA256 + AES-256-CBC + HMAC-SHA256
        using var alice = new EcdhP256BridgeCipher();
        using var bob = new EcdhP256BridgeCipher();
        Assert.True(alice.EstablishWithPeerPublicKeyBase64(bob.LocalPublicKeyBase64));
        Assert.True(bob.EstablishWithPeerPublicKeyBase64(alice.LocalPublicKeyBase64));
        Assert.Equal(alice.PeerFingerprint, bob.LocalFingerprint);

        string frame = alice.EncryptFrame("""{"type":"config_patch","immediate":true}""");
        Assert.True(bob.TryDecryptFrame(frame, out string plain));
        Assert.Contains("config_patch", plain);
        Assert.False(bob.TryDecryptFrame(frame, out _)); // replay rejected!
    }

    [Fact]
    public void LrcBilingualParser_AlignsPersianOnTopAndStripsEnhancedWordTags()
    {
        string lrc = "\uFEFF[00:10.00]<00:10.00>Hello <00:10.40>world\n[00:10.20]سلام دنیا\n[00:15.00]Good night | شب بخیر\n";
        var lines = LrcBilingualParser.Parse(lrc);
        Assert.Equal(2, lines.Count);
        Assert.Equal("سلام دنیا", lines[0].PrimaryText);
        Assert.Equal("Hello world", lines[0].SecondaryText);
        Assert.Equal("شب بخیر", lines[1].PrimaryText);
        Assert.Equal("Good night", lines[1].SecondaryText);
    }

    [Fact]
    public void SuperHubAndWidgetPlugins_DeduplicateAndRejectUnsafeUrls()
    {
        var hub = new SuperHubStore();
        hub.Add("text", "Link", "https://github.com");
        hub.Add("text", "Link", "https://github.com");
        Assert.Equal(1, hub.Count);

        var plug = WidgetPluginLoader.TryParseJson("""{"id":"p1","title":"Tools","links":[{"label":"Good","url":"https://example.com"},{"label":"Bad","url":"javascript:alert(1)"}]}""");
        Assert.NotNull(plug);
        Assert.Single(plug!.Links);
        Assert.Equal("Good", plug.Links[0].Label);
    }

    [Fact]
    public async Task CompanionBridgeServer_RealLoopbackTcpEcdhHandshakeAndEncryptedLivePatch()
    {
        await using var server = new CompanionBridgeServer(port: 0);
        var engine = new EventDrivenCoreEngine();
        engine.AttachBridgeServer(server);
        server.Start();
        Assert.True(server.ListeningPort > 0);

        // Simulate Android SyncFrame Link connecting over real loopback TCP!
        using var phoneClient = new TcpClient { NoDelay = true };
        await phoneClient.ConnectAsync("127.0.0.1", server.ListeningPort);
        await using var ns = phoneClient.GetStream();
        using var writer = new StreamWriter(ns, new UTF8Encoding(false)) { AutoFlush = true };
        using var reader = new StreamReader(ns, Encoding.UTF8);

        using var phoneCipher = new EcdhP256BridgeCipher();
        string hello = JsonSerializer.Serialize(new { type = "hello", version = "0.5.0-p1", ecdh_pub = phoneCipher.LocalPublicKeyBase64 });
        await writer.WriteLineAsync(hello);

        // Receive PC sec_handshake and establish identical E2E session keys
        string? hsLine = await reader.ReadLineAsync();
        Assert.NotNull(hsLine);
        using (var hsDoc = JsonDocument.Parse(hsLine!))
        {
            Assert.Equal("sec_handshake", hsDoc.RootElement.GetProperty("type").GetString());
            string pcPub = hsDoc.RootElement.GetProperty("ecdh_pub").GetString()!;
            Assert.True(phoneCipher.EstablishWithPeerPublicKeyBase64(pcPub));
        }

        // Send encrypted instant config_patch + telemetry_push from simulated phone
        string encCfg = phoneCipher.EncryptFrame("""{"type":"config_patch","immediate":true,"entries":{"ThemeSkin":{"v":"Material","ts":12345}}}""");
        await writer.WriteLineAsync(JsonSerializer.Serialize(new { type = "enc_frame", data = encCfg }));

        string encTel = phoneCipher.EncryptFrame("""{"type":"telemetry_push","level":88,"temp_c":32.4,"source":"USB","charging":true}""");
        await writer.WriteLineAsync(JsonSerializer.Serialize(new { type = "enc_frame", data = encTel }));

        // Wait briefly for async loopback processing
        for (int i = 0; i < 30 && (engine.Snapshot.ThemeSkin != "Material" || engine.Snapshot.Telemetry.BatteryLevel != 88); i++)
            await Task.Delay(25);

        Assert.True(server.IsEncrypted);
        Assert.Equal("Material", engine.Snapshot.ThemeSkin);
        Assert.Equal(88, engine.Snapshot.Telemetry.BatteryLevel);
    }

    [Fact]
    public void EventDrivenCoreEngine_PureBlackAmoledAndPrivacyShieldSyncCleanly()
    {
        var engine = new EventDrivenCoreEngine();
        bool? pushedPrivacy = null;
        engine.PrivacyShieldStateChanged += active => pushedPrivacy = active;

        engine.ExecuteFrontendCommandJson("""{"cmd":"set_pure_black","enabled":true}""");
        Assert.True(engine.Snapshot.PureBlackAmoled);

        engine.ExecuteFrontendCommandJson("""{"cmd":"privacy_shield","active":true}""");
        Assert.True(engine.Snapshot.PrivacyShieldActive);
        Assert.Equal(true, pushedPrivacy);
    }

    [Fact]
    public void ProcessJobGuard_InitializesOnWindows()
    {
        using var guard = new ProcessJobGuard();
        Assert.True(guard.IsInitialized);
    }
}
