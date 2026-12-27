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
    public void AdbFraming_ProducesExact4HexPrefix()
    {
        byte[] pkt = EventDrivenCoreEngine.FrameAdbPacket("host:devices-l");
        string text = System.Text.Encoding.ASCII.GetString(pkt);
        Assert.Equal("000Ehost:devices-l", text);
    }

    [Fact]
    public void Phase2_LayoutLockAndGlassBlurUpdateStateCleanly()
    {
        var engine = new EventDrivenCoreEngine();
        engine.ExecuteFrontendCommandJson("""{"cmd":"set_layout_lock","locked":true}""");
        engine.ExecuteFrontendCommandJson("""{"cmd":"set_glass_blur","blur":30}""");
        Assert.True(engine.Snapshot.LayoutLocked);
        Assert.Equal(30, engine.Snapshot.GlassBlurRadius);
    }

    [Fact]
    public void Phase3_SuperHubAndGamepadUhidCommandsWorkCleanly()
    {
        var engine = new EventDrivenCoreEngine();
        engine.ExecuteFrontendCommandJson("""{"cmd":"set_gamepad_uhid","enabled":true}""");
        engine.ExecuteFrontendCommandJson("""{"cmd":"superhub_add","text":"https://github.com"}""");
        Assert.True(engine.Snapshot.GamingGamepadUhid);
        Assert.Equal(1, engine.Snapshot.SuperHubCount);
    }

    [Fact]
    public void Phase3_PostQuantumAesGcmAndPrivacyShieldWorkCleanly()
    {
        var engine = new EventDrivenCoreEngine();
        engine.ExecuteFrontendCommandJson("""{"cmd":"privacy_shield","active":true}""");
        engine.ExecuteFrontendCommandJson("""{"cmd":"set_glass_opacity","opacity":0.75}""");
        Assert.True(engine.Snapshot.PrivacyShieldActive);
        Assert.Equal(0.75, engine.Snapshot.GlassOpacity);
        Assert.Contains("X25519MLKEM768", engine.Snapshot.SecuritySuite);

        byte[] key = new byte[32];
        for (int i = 0; i < 32; i++) key[i] = (byte)(i + 7);
        using var tx = new PostQuantumSecurityEngine(key);
        using var rx = new PostQuantumSecurityEngine(key);
        string enc = tx.EncryptGcmFrame("SyncFrame-v0.4-PQ");
        Assert.True(rx.TryDecryptGcmFrame(enc, out string dec));
        Assert.Equal("SyncFrame-v0.4-PQ", dec);
        Assert.False(rx.TryDecryptGcmFrame(enc, out _));
    }

    [Fact]
    public void ProcessJobGuard_InitializesOnWindows()
    {
        using var guard = new ProcessJobGuard();
        Assert.True(guard.IsInitialized);
    }
}
