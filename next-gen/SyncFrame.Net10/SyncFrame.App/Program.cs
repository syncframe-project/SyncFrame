using System.Drawing;
using System.Text.Json;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using SyncFrame.Core;
using SyncFrame.Win32;

namespace SyncFrame.App;

/// <summary>
/// SyncFrame v0.5.0-p4 (.NET 10 LTS + C# 14 + WebView2 1.0.4443.33).
/// Phase 2 Permanent Host: serves Lumina v3 UI over GPU WebView2 virtual hostnames (`lumina.syncframe` + `assets.syncframe`),
/// bridges real async ADB device discovery, File Explorer directory listings, scrcpy v5.2 process hosting,
/// 5-Point Absolute Air-Mouse quaternion homography, and E2E encrypted Companion Bridge!
/// </summary>
internal static class Program
{
    [STAThread]
    private static void Main()
    {
        ApplicationConfiguration.Initialize();

        using var jobGuard = new ProcessJobGuard();
        using var scrcpyHost = new ScrcpyProcessHost(jobGuard);
        using var bridgeServer = new CompanionBridgeServer(27189);
        var engine = new EventDrivenCoreEngine("#38BDF8");
        var scCaps = new ScrcpyCapabilities();

        engine.AttachBridgeServer(bridgeServer);
        engine.LockPcRequested += () => Win32InputAndSystem.LockPc();
        engine.StopScrcpyRequested += () => scrcpyHost.Stop();
        engine.LaunchModeRequested += (mode, target) =>
        {
            if (string.IsNullOrWhiteSpace(target) || !scrcpyHost.HasBinaries) return;
            var cfg = engine.ConfigSync.Current;
            ScrcpyLaunchPlan plan = mode switch
            {
                "Audio" => ScrcpyPlanBuilder.BuildAudioStreamPlan(target, cfg, "Audio"),
                "Desktop" => ScrcpyPlanBuilder.BuildDesktopPlan(target, cfg, scCaps),
                _ => ScrcpyPlanBuilder.BuildDesktopPlan(target, cfg, scCaps)
            };
            scrcpyHost.Launch(plan);
        };

        bridgeServer.MagicInputReceived += pkt =>
        {
            switch (pkt.Kind)
            {
                case "quat":
                    var q = new QuaternionD(pkt.Qx, pkt.Qy, pkt.Qz, pkt.Qw);
                    engine.UpdatePhoneQuaternion(q);
                    if (engine.MagicHomography.Enabled && engine.MagicHomography.IsCalibrated &&
                        engine.MagicHomography.MapToScreenNormalized(q, 0.016, out double nx, out double ny, out _, pkt.TimestampMs))
                    {
                        Win32InputAndSystem.MoveMouseAbsoluteNormalized(nx, ny);
                    }
                    break;
                case "cal_start":
                    engine.ExecuteFrontendCommandJson("""{"cmd":"cal_start"}""");
                    break;
                case "cal_cancel":
                    engine.ExecuteFrontendCommandJson("""{"cmd":"cal_cancel"}""");
                    break;
                case "cal_recenter":
                    engine.UpdatePhoneQuaternion(new QuaternionD(pkt.Qx, pkt.Qy, pkt.Qz, pkt.Qw));
                    engine.ExecuteFrontendCommandJson("""{"cmd":"cal_recenter"}""");
                    break;
                case "cal_toggle":
                    engine.ExecuteFrontendCommandJson(JsonSerializer.Serialize(new { cmd = "set_magic_absolute", enabled = pkt.Active }));
                    break;
                case "cal_capture":
                    engine.ExecuteFrontendCommandJson(JsonSerializer.Serialize(new
                    {
                        cmd = "cal_capture",
                        qx = pkt.Qx, qy = pkt.Qy, qz = pkt.Qz, qw = pkt.Qw
                    }));
                    break;
                case "move":
                    if (!engine.MagicHomography.Enabled)
                        Win32InputAndSystem.MoveMouseRelative(pkt.Dx, pkt.Dy, engine.ConfigSync.Current.MagicSensitivity);
                    break;
                case "abs_xy":
                    Win32InputAndSystem.MoveMouseAbsoluteNormalized(pkt.NormX, pkt.NormY);
                    break;
                case "click":
                    Win32InputAndSystem.ClickMouse(string.Equals(pkt.Button, "right", StringComparison.OrdinalIgnoreCase));
                    break;
                case "scroll":
                    Win32InputAndSystem.ScrollMouse(pkt.ScrollY);
                    break;
                case "text":
                    Win32InputAndSystem.InjectUnicodeText(pkt.Text);
                    break;
            }
        };
        try { bridgeServer.Start(); } catch { }

        var form = new Form
        {
            Text = "SyncFrame v0.5.0-p2 — Lumina v3 (.NET 10 LTS + WebView2)",
            WindowState = FormWindowState.Maximized,
            FormBorderStyle = FormBorderStyle.None,
            BackColor = Color.FromArgb(5, 6, 8)
        };

        var web = new WebView2
        {
            Dock = DockStyle.Fill,
            DefaultBackgroundColor = Color.FromArgb(5, 6, 8)
        };
        form.Controls.Add(web);

        void PostJsonSafe(string json)
        {
            if (form.IsDisposed || web.CoreWebView2 is null) return;
            form.BeginInvoke(() =>
            {
                try { web.CoreWebView2?.PostWebMessageAsJson(json); } catch { }
            });
        }

        form.Load += async (_, _) =>
        {
            await web.EnsureCoreWebView2Async();
            web.CoreWebView2.Settings.AreDefaultContextMenusEnabled = false;
            web.CoreWebView2.Settings.AreDevToolsEnabled = true;

            // Map clean virtual hosts so WebView2 loads UI & 4 bespoke dark-glass wallpapers with 0ms GPU speed!
            string uiDir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "ui"));
            if (!Directory.Exists(uiDir))
                uiDir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "lumina-webview", "ui"));

            string repoRoot = ScrcpyProcessHost.ResolveRepoOrInstallRoot(AppContext.BaseDirectory);
            string assetsDir = Path.Combine(repoRoot, "app", "assets");

            if (Directory.Exists(uiDir))
                web.CoreWebView2.SetVirtualHostNameToFolderMapping("lumina.syncframe", uiDir, CoreWebView2HostResourceAccessKind.Allow);
            if (Directory.Exists(assetsDir))
                web.CoreWebView2.SetVirtualHostNameToFolderMapping("assets.syncframe", assetsDir, CoreWebView2HostResourceAccessKind.Allow);

            engine.StateJsonPublished += json => PostJsonSafe(JsonSerializer.Serialize(new { type = "state", payload = JsonDocument.Parse(json).RootElement }));

            web.CoreWebView2.WebMessageReceived += async (_, e) =>
            {
                string cmdJson = e.TryGetWebMessageAsString();
                try
                {
                    using var doc = JsonDocument.Parse(cmdJson);
                    string cmd = doc.RootElement.TryGetProperty("cmd", out var cEl) ? (cEl.GetString() ?? "") : "";

                    if (cmd == "discover_devices")
                    {
                        var devs = await engine.Adb.QueryDevicesAsync();
                        var ram = Win32InputAndSystem.GetMemoryStats();
                        PostJsonSafe(JsonSerializer.Serialize(new
                        {
                            type = "devices",
                            devices = devs,
                            hasBinaries = scrcpyHost.HasBinaries,
                            pcRamPct = ram.RamPct
                        }));
                        return;
                    }
                    if (cmd == "list_files")
                    {
                        string target = doc.RootElement.TryGetProperty("target", out var tEl) ? (tEl.GetString() ?? engine.Snapshot.Target) : engine.Snapshot.Target;
                        string dir = doc.RootElement.TryGetProperty("dir", out var dEl) ? (dEl.GetString() ?? "/sdcard") : "/sdcard";
                        var items = string.IsNullOrWhiteSpace(target) ? [] : await engine.Adb.ListDirectoryAsync(target, dir);
                        PostJsonSafe(JsonSerializer.Serialize(new { type = "files_list", dir, items }));
                        return;
                    }
                    if (cmd == "exit_app")
                    {
                        form.Close();
                        return;
                    }
                }
                catch { }

                string reply = engine.ExecuteFrontendCommandJson(cmdJson);
                if (!string.IsNullOrEmpty(reply)) PostJsonSafe(reply);
            };

            web.Source = new Uri("https://lumina.syncframe/index.html");
        };

        form.KeyPreview = true;
        form.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Escape && e.Shift) form.Close();
            if (e.Control && e.Alt && e.KeyCode == Keys.P)
                engine.ExecuteFrontendCommandJson(JsonSerializer.Serialize(new { cmd = "privacy_shield", active = !engine.Snapshot.PrivacyShieldActive }));
        };

        Application.Run(form);
    }
}
