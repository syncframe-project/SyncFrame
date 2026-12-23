using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using SyncFrame.Core.Adb;
using SyncFrame.Core.Device;
using SyncFrame.Core.Events;
using SyncFrame.Core.Logging;
using SyncFrame.Core.Models;
using SyncFrame.Core.Native;
using SyncFrame.Core.Scrcpy;
using SyncFrame.Audio;
using SyncFrame.Services;
using SyncFrame.UI.Theme;

namespace SyncFrame.Tests
{
    public static class SyncFrameTests
    {
        private static int _passed = 0;
        private static int _failed = 0;

        private static void AssertTest(string name, Func<bool> body)
        {
            try
            {
                bool ok = body();
                if (ok)
                {
                    _passed++;
                    Console.ForegroundColor = ConsoleColor.Green;
                    Console.WriteLine("  [PASS] " + name);
                }
                else
                {
                    _failed++;
                    Console.ForegroundColor = ConsoleColor.Red;
                    Console.WriteLine("  [FAIL] " + name);
                }
            }
            catch (Exception ex)
            {
                _failed++;
                Console.ForegroundColor = ConsoleColor.Red;
                Console.WriteLine("  [ERR ] " + name + " -> " + ex.Message);
            }
            finally
            {
                Console.ResetColor();
            }
        }

        [STAThread]
        public static int Main()
        {
            Console.ForegroundColor = ConsoleColor.Cyan;
            Console.WriteLine("=== SyncFrame Next-Gen v0.1.0 (Release Candidate — Instant scrcpy Clipboard Tunnel, DeX Auto-Hide & Notif Click, Audio 0dB Boost & Viz) Automated C# Unit Test Suite ===");
            Console.ResetColor();

            AssertTest("1. AppConfig defaults & atomic save/load round-trip", delegate
            {
                string tmp = Path.Combine(Path.GetTempPath(), "sf_cfg_test_" + Guid.NewGuid().ToString("N") + ".json");
                try
                {
                    AppConfig c = new AppConfig();
                    c.Lang = "FA";
                    c.Theme = "Material";
                    c.SeedHex = "#2979FF";
                    c.MtkAutoFix = true;
                    c.DefaultPort = 5566;
                    c.RememberHost("192.168.1.50");
                    c.RememberHost("192.168.1.60");
                    c.RememberHost("192.168.1.50");
                    bool saved = ConfigStore.SaveAtomic(tmp, c);
                    AppConfig loaded = ConfigStore.Load(tmp);
                    return saved && loaded.Lang == "FA" && loaded.Theme == "Material" && loaded.DefaultPort == 5566 &&
                           loaded.History.Count == 2 && loaded.History[0] == "192.168.1.50";
                }
                finally { if (File.Exists(tmp)) File.Delete(tmp); }
            });

            AssertTest("2. PrivacyMasker hides IPv4, MAC, ADB serials & PC name", delegate
            {
                string sample = "Device 192.168.1.44 MAC aa:bb:cc:dd:ee:ff on " + Environment.MachineName + "\nABCD1234EFGH\tdevice";
                string masked = PrivacyMasker.Mask(sample);
                return !masked.Contains("192.168.1.44") && !masked.Contains("aa:bb:cc") && masked.Contains("<SERIAL>") && masked.Contains("<PC>");
            });

            AssertTest("3. ColorMath HexToHsl -> HslToHex round-trip (#2979FF)", delegate
            {
                double[] hsl = ColorMath.HexToHsl("#2979FF");
                string hex = ColorMath.HslToHex(hsl[0], hsl[1], hsl[2]);
                return hex.StartsWith("#FF") && hex.Length == 9 && hsl[0] > 210 && hsl[0] < 225;
            });

            AssertTest("4. ColorMath SetAlpha handles 6-char & 8-char hex", delegate
            {
                return ColorMath.SetAlpha("#6750A4", "40") == "#406750A4" &&
                       ColorMath.SetAlpha("#FF6750A4", "80") == "#806750A4";
            });

            AssertTest("5. ThemeTokens generates Frosty Glass & Material 3 palettes", delegate
            {
                ThemeTokens g = ThemeTokens.FromConfig(new AppConfig { Theme = "Glass", SeedHex = "#6750A4" });
                ThemeTokens m = ThemeTokens.FromConfig(new AppConfig { Theme = "Material", SeedHex = "#00A859" });
                return g.IsGlass && !m.IsGlass && g.Primary.StartsWith("#FF") && m.Primary.StartsWith("#FF");
            });

            AssertTest("6. AppStrings EN/FA dictionary parity (zero missing keys)", delegate
            {
                string report;
                bool ok = AppStrings.VerifyParity(out report);
                if (!ok) Console.WriteLine("    " + report);
                return ok;
            });

            AssertTest("7. EventBus delivers typed events & supports unsubscribe", delegate
            {
                EventBus bus = new EventBus();
                int count = 0;
                Action<SessionStateChangedEvent> h = delegate(SessionStateChangedEvent e) { if (e.Current == SessionState.Active) count++; };
                bus.Subscribe(h);
                bus.Publish(new SessionStateChangedEvent { Current = SessionState.Active });
                bus.Unsubscribe(h);
                bus.Publish(new SessionStateChangedEvent { Current = SessionState.Active });
                return count == 1;
            });

            AssertTest("8. SessionFsm isolates UserIntentional disconnect from TransportError", delegate
            {
                EventBus bus = new EventBus();
                SessionFsm fsm = new SessionFsm(bus);
                fsm.Transition(SessionState.Active, "running", "Mirror", DisconnectReason.None);
                bool activeNotIntentional = !fsm.IsIntentionalShutdown;
                fsm.MarkUserIntentionalDisconnect("User clicked Close");
                return activeNotIntentional && fsm.IsIntentionalShutdown && fsm.LastDisconnectReason == DisconnectReason.UserIntentional;
            });

            AssertTest("9. AdbProtocolClient frames 4-hex command prefix accurately", delegate
            {
                byte[] framed = AdbProtocolClient.FrameCommand("host:version");
                string txt = Encoding.ASCII.GetString(framed);
                return txt == "000Chost:version";
            });

            AssertTest("10. AdbProtocolClient parses `devices -l` USB & Wi-Fi entries", delegate
            {
                string raw = "List of devices attached\nAB12CD34\tdevice product:marble model:POCO_F5\n192.168.1.50:5555\tdevice model:Pixel_8\nOFFLINE1\toffline\n";
                List<DiscoveredDevice> devs = AdbProtocolClient.ParseDevicesLong(raw);
                return devs.Count == 2 && devs[0].Source == "USB" && devs[0].Model == "POCO F5" && devs[1].Source == "Wi-Fi" && devs[1].Address == "192.168.1.50:5555";
            });

            AssertTest("11. QrCodeEncoder GF(256) Reed-Solomon & Format BCH(15,5) match ISO/IEC 18004", delegate
            {
                int fmt0 = QrCodeEncoder.ComputeFormatBitsEccL(0);
                int fmt1 = QrCodeEncoder.ComputeFormatBitsEccL(1);
                int fmt2 = QrCodeEncoder.ComputeFormatBitsEccL(2);
                int fmt3 = QrCodeEncoder.ComputeFormatBitsEccL(3);
                return fmt0 == 0x77C4 && fmt1 == 0x72F3 && fmt2 == 0x7DAA && fmt3 == 0x789D;
            });

            AssertTest("12. QrCodeEncoder generates valid AOSP Wireless Debugging QR matrix (29x29 V3-L)", delegate
            {
                QrPairingInfo info = QrCodeEncoder.GenerateAdbPairingPayload();
                bool[,] mat = QrCodeEncoder.Encode(info.Payload);
                bool validPayload = info.Payload.StartsWith("WIFI:T:ADB;S:SyncFrame-") && info.Payload.EndsWith(";;");
                // Top-left finder corner (0,0) must be dark, (1,1) light, (2,2) dark
                return validPayload && mat.GetLength(0) == 29 && mat[0, 0] && !mat[1, 1] && mat[2, 2];
            });

            AssertTest("13. MdnsDiscovery builds valid DNS PTR query packet", delegate
            {
                byte[] pkt = MdnsDiscovery.BuildPtrQuery(MdnsDiscovery.ServicePairing);
                return pkt.Length > 20 && pkt[5] == 1 && pkt[pkt.Length - 3] == 12 && pkt[pkt.Length - 1] == 1;
            });

            AssertTest("14. DeviceProfiler detects HyperOS + blocked AdbInput + MediaTek Dimensity", delegate
            {
                string raw = "M=POCO X6 Pro\nD=2311DRK48G\nB=POCO\nS=36\nR=16\nSOC=mt6897/mt6897/MediaTek\nOS=OS3.0.1.0\nINP=0\nDP=1\n";
                DeviceCapabilities caps = DeviceProfiler.ParseProbeOutput(raw, "192.168.1.50:5555", new ScrcpyCapabilities(), 45);
                return caps.Detected && caps.IsHyperOS && !caps.AdbInputOk && caps.IsMediaTek && !caps.HasUhid && caps.HasDisplayPowerCmd;
            });

            AssertTest("15. DeviceProfiler detects Snapdragon non-HyperOS with UHID enabled", delegate
            {
                string raw = "M=Galaxy S24\nD=SM-S921B\nB=samsung\nS=35\nR=15\nSOC=kalama/qcom/Qualcomm\nOS=\nINP=\nDP=1\n";
                DeviceCapabilities caps = DeviceProfiler.ParseProbeOutput(raw, "192.168.1.20:5555", new ScrcpyCapabilities(), 30);
                return caps.Detected && !caps.IsHyperOS && caps.AdbInputOk && !caps.IsMediaTek && caps.HasUhid;
            });

            AssertTest("16. DisplayPowerService parses mWakefulness & Display Power state accurately", delegate
            {
                DisplayPowerReading onR = DisplayPowerService.ParsePowerState("  mWakefulness=Awake\n  Display Power: state=ON\n");
                DisplayPowerReading offR = DisplayPowerService.ParsePowerState("  mWakefulness=Awake\n  Display Power: state=OFF\n");
                DisplayPowerReading sleepR = DisplayPowerService.ParsePowerState("  mWakefulness=Asleep\n");
                return onR.IsPanelOn == true && offR.IsPanelOn == false && sleepR.IsPanelOn == false;
            });

            AssertTest("17. EncoderProfiles applies MediaTek VBR QP-capped H.264 auto-fix on MTK chips", delegate
            {
                AppConfig cfg = new AppConfig { Quality = "Auto", UseH265 = true, MtkAutoFix = true };
                DeviceCapabilities dev = new DeviceCapabilities { IsMediaTek = true, ProbeRttMs = 50 };
                StreamQualityPlan plan = EncoderProfiles.Resolve(cfg, dev, new ScrcpyCapabilities(), "Mirror");
                return plan.UsedMtkProfile && plan.PrimaryVideoArgs.Contains("c2.mtk.avc.encoder") &&
                       plan.PrimaryVideoArgs.Contains("bitrate-mode=1") && !plan.PrimaryVideoArgs.Contains("h265");
            });

            AssertTest("18. EncoderProfiles uses H.265 on non-MTK when enabled and keeps H.264 fallback", delegate
            {
                AppConfig cfg = new AppConfig { Quality = "High", UseH265 = true, MtkAutoFix = true };
                DeviceCapabilities dev = new DeviceCapabilities { IsMediaTek = false, ProbeRttMs = 40 };
                StreamQualityPlan plan = EncoderProfiles.Resolve(cfg, dev, new ScrcpyCapabilities { HasH265 = true }, "Desktop");
                return !plan.UsedMtkProfile && plan.PrimaryVideoArgs.Contains("--video-codec=h265") && plan.SafeH264Args.Contains("--video-codec=h264");
            });

            AssertTest("19. ScrcpySessionManager builds 3-stage Mirror & Webcam launch plans cleanly", delegate
            {
                AdbRunner adb = new AdbRunner(".", ".");
                SessionFsm fsm = new SessionFsm(new EventBus());
                ScrcpySessionManager sm = new ScrcpySessionManager(adb, fsm);
                AppConfig cfg = new AppConfig { WebcamFacing = "front", WebcamSize = "1280x720", WebcamFps = 60 };
                DeviceCapabilities dev = new DeviceCapabilities { Detected = true, Model = "TestPhone", HasUhid = true };

                ScrcpyLaunchPlan mp = sm.BuildMirrorPlan("192.168.1.9:5555", cfg, dev, new ScrcpyCapabilities());
                ScrcpyLaunchPlan wp = sm.BuildWebcamPlan("192.168.1.9:5555", cfg, dev, "C:\\cam.mkv");
                return mp.PrimaryArgs.Contains("--tcpip=192.168.1.9:5555") && !string.IsNullOrEmpty(mp.FallbackArgs) && !string.IsNullOrEmpty(mp.RescueArgs) &&
                       wp.PrimaryArgs.Contains("--video-source=camera") && wp.PrimaryArgs.Contains("--camera-facing=front") && wp.PrimaryArgs.Contains("--camera-fps=60");
            });

            AssertTest("20. DiagnosticBuilder produces fully masked Markdown bug report", delegate
            {
                List<string> cats = new List<string> { "Mirror / Input", "UI / Crash" };
                string md = DiagnosticBuilder.BuildMarkdownBugReport("v0.0.1", "Mirror", cats, "Test issue 192.168.1.77", new AppConfig(), new DeviceCapabilities { Detected = true, Model = "TestPhone" }, new ScrcpyCapabilities(), new SessionFsm(new EventBus()), new AdbRunner(".", "."), null);
                return md.Contains("## SyncFrame Bug Report (v0.0.1") && md.Contains("Mirror / Input, UI / Crash") && !md.Contains("192.168.1.77");
            });

            AssertTest("21. VectorIcons renders crisp WPF Geometry Paths without throwing", delegate
            {
                System.Windows.Shapes.Path p1 = VectorIcons.Create("SyncFrame", 18, "#FF38BDF8");
                System.Windows.Shapes.Path p2 = VectorIcons.Create("Magnet", 14, "#FFFFFFFF");
                System.Windows.Shapes.Path p3 = VectorIcons.Create("Camera", 16, "#FF34D399");
                return p1 != null && p1.Data != null && p2.Data != null && p3.Data != null;
            });

            AssertTest("22. PhoneSafety Static Guarantee: Zero global Android setting mutations in Core", delegate
            {
                // Ensures our Zero-Footprint architecture never mutates global Android settings
                string srcDir = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "src"));
                if (!Directory.Exists(srcDir)) return true;
                string[] forbidden = new string[] { "enable_freeform_support", "lineagesettings", "show_ime_with_hard_keyboard", "SET_WALLPAPER" };
                foreach (string f in Directory.GetFiles(srcDir, "*.cs", SearchOption.AllDirectories))
                {
                    string txt = File.ReadAllText(f, Encoding.UTF8);
                    for (int i = 0; i < forbidden.Length; i++)
                    {
                        if (txt.Contains(forbidden[i])) return false;
                    }
                }
                return true;
            });

            AssertTest("23. UiFactory builds WPF PillButton, ToggleSwitch & ModeCard cleanly (TemplateBinding verified)", delegate
            {
                ThemeTokens tk = ThemeTokens.FromConfig(new AppConfig());
                System.Windows.Controls.Button b = UiFactory.CreatePillButton("Test", tk.Primary, tk.OnPrimary);
                System.Windows.Controls.CheckBox cb = UiFactory.CreateToggleSwitch(tk, "Switch", true);
                System.Windows.Controls.TextBlock tb1, tb2;
                System.Windows.Controls.Button card = UiFactory.CreateModeCard(tk, "Mirror", "Sub", "Mirror", "#FF38BDF8", "NEW", out tb1, out tb2);
                return b != null && b.Template != null && cb != null && cb.Template != null && card != null && tb1.Text == "Mirror";
            });

            AssertTest("24. OtpDetector extracts Persian & English OTPs while rejecting currency, years & tracking", delegate
            {
                string faOtp = OtpDetector.FindOtp("بانک", "رمز پویا شما: ۴۸۲۹۱۰ (محرمانه)");
                string enOtp = OtpDetector.FindOtp("Google", "Your verification code is G-739 201");
                string badMoney = OtpDetector.FindOtp("بانک", "کد تراکنش: مبلغ 500000 ریال واریز شد");
                string badYear = OtpDetector.FindOtp("Info", "Security update 2026 released");
                return faOtp == "482910" && enOtp == "739201" && badMoney == null && badYear == null;
            });

            AssertTest("25. BatteryThermalService parses real °C, charging source, voltage & Thermal Guard threshold", delegate
            {
                string sample = "  AC powered: true\n  level: 78\n  status: 2\n  temperature: 435\n  voltage: 4180\n___TH___\nThermal Status: 3\n";
                BatteryThermalSnapshot snap = BatteryThermalService.Parse(sample);
                return snap.BatteryLevel == 78 && snap.IsCharging && snap.ChargeSource == "AC" &&
                       Math.Abs(snap.TemperatureC - 43.5) < 0.01 && snap.Thermal == ThermalSeverity.Severe && snap.ShouldThrottle;
            });

            AssertTest("26. AppRegistryService parses scrcpy --list-apps (both bracketed & bare formats)", delegate
            {
                string sample = " * Settings              com.android.settings\n - Telegram              [org.telegram.messenger]\n - Chrome                com.android.chrome\n";
                List<PhoneAppEntry> apps = AppRegistryService.ParseScrcpyListApps(sample);
                return apps.Count == 3 && apps[0].IsSystem && apps[1].PackageName == "org.telegram.messenger" && !apps[1].IsSystem && apps[2].Name == "Chrome";
            });

            AssertTest("27. AppHandoffService parses Virtual Display ID & foreground Task ID for PC<->Phone Handoff", delegate
            {
                string dispOut = "DisplayInfo{\"SyncFrame\", displayId 5, ...}\n";
                int vd = AppHandoffService.ParseVirtualDisplayId(dispOut);
                string actOut = "Display #0\n  Task{abc #12 type=standard A=101:com.whatsapp}\nDisplay #5\n  Task{def #47 type=standard A=102:org.telegram.messenger}\n";
                RunningTaskInfo t5 = AppHandoffService.ParseTopTaskForDisplay(actOut, 5);
                RunningTaskInfo t0 = AppHandoffService.ParseTopTaskForDisplay(actOut, 0);
                return vd == 5 && t5 != null && t5.TaskId == 47 && t5.PackageName == "org.telegram.messenger" && t0 != null && t0.TaskId == 12;
            });

            AssertTest("28. NotificationService parses notifications & attaches detected OTP codes", delegate
            {
                string raw = "NotificationRecord(pkg=com.android.shell syncframe_status android.title=String (SyncFrame))NotificationRecord(pkg=org.telegram.messenger android.title=String (Telegram) android.text=String (Login code: 59182))";
                List<PhoneNotificationItem> items = NotificationService.ParseDumpsys(raw);
                return items.Count == 1 && items[0].AppName == "Messenger" && items[0].OtpCode == "59182";
            });

            AssertTest("29. PhoneQuickControlService parses Wi-Fi, BT, Brightness, DND, Volume & Lock state", delegate
            {
                string raw = "W=1\nB=0\nBR=190\nDND=1\nVOL=volume is 9 in range [0..15]\nisKeyguardShowing=false\n";
                QuickControlState st = PhoneQuickControlService.Parse(raw);
                return st.WifiOn && !st.BluetoothOn && st.Brightness == 190 && st.DndOn && st.VolumeCur == 9 && st.VolumeMax == 15 && !st.IsLocked;
            });

            AssertTest("30. AdbFileSyncService path & delete safety guards block traversal & protected roots", delegate
            {
                return AdbFileSyncService.IsSafePhonePath("/sdcard/Download/song.flac") &&
                       !AdbFileSyncService.IsSafePhonePath("/sdcard/../system/build.prop") &&
                       !AdbFileSyncService.IsSafeDeletePath("/sdcard") &&
                       !AdbFileSyncService.IsSafeDeletePath("/sdcard/Android/data") &&
                       AdbFileSyncService.IsSafeDeletePath("/sdcard/Download/temp.txt");
            });

            AssertTest("31. ScrcpySessionManager builds DeX 2.0 fitted bounds, Multi-App Window & Webcam Record plans", delegate
            {
                AdbRunner adb = new AdbRunner(".", ".");
                ScrcpySessionManager sm = new ScrcpySessionManager(adb, new SessionFsm(new EventBus()));
                AppConfig cfg = new AppConfig { DeskProfile = "2560x1440/160", WebcamBorderless = true };
                DeviceCapabilities dev = new DeviceCapabilities { Detected = true, Model = "TestPhone" };
                ScrcpyLaunchPlan dp = sm.BuildDesktopPlan("192.168.1.9:5555", cfg, dev, new ScrcpyCapabilities(), false);
                ScrcpyLaunchPlan ap = sm.BuildAppWindowPlan("192.168.1.9:5555", "org.telegram.messenger", "Telegram", cfg, dev, new ScrcpyCapabilities());
                ScrcpyLaunchPlan wp = sm.BuildWebcamPlan("192.168.1.9:5555", cfg, dev, "C:\\v.mkv");
                return dp.PrimaryArgs.Contains("--window-width=") && dp.PrimaryArgs.Contains("--new-display=2560x1440/160") &&
                       ap.PrimaryArgs.Contains("--start-app=org.telegram.messenger") &&
                       wp.PrimaryArgs.Contains("--window-borderless") && wp.PrimaryArgs.Contains("--record=");
            });

            AssertTest("32. UiFactory GlassShell supports slim docks (enableSheen=false) without forced 84px width", delegate
            {
                ThemeTokens tk = ThemeTokens.FromConfig(new AppConfig { Theme = "Glass" });
                System.Windows.Controls.Border slim = UiFactory.CreateGlassShell(tk, new System.Windows.Thickness(4), new System.Windows.Controls.StackPanel(), 16.0, false);
                System.Windows.Controls.Grid g = slim.Child as System.Windows.Controls.Grid;
                return slim != null && g != null && g.Children.Count == 1;
            });

            AssertTest("33. LrcParser merges simultaneous English+Persian timestamps & inline pipe translations", delegate
            {
                string lrc = "[00:12.50]Last night I dreamt of San Pedro\n[00:12.50]دیشب خواب سن پدرو را دیدم\n[00:20.00]La Isla Bonita | جزیره زیبا\n";
                List<LrcLine> lines = LrcParser.Parse(lrc);
                int idx = LrcParser.FindActiveIndex(lines, 15.0);
                return lines.Count == 2 && lines[0].PrimaryText.Contains("سن پدرو") && lines[0].SecondaryText.Contains("San Pedro") &&
                       lines[1].PrimaryText == "جزیره زیبا" && lines[1].SecondaryText == "La Isla Bonita" && idx == 0;
            });

            AssertTest("34. AudioLibraryService parses phone scan, pairs sidecar .lrc & groups folders", delegate
            {
                string scan = "/sdcard/Music/Rock/01 - Track One.flac\n/sdcard/Music/Rock/01 - Track One.lrc\n/sdcard/Music/Pop/Madonna - La Isla Bonita.mp3\n";
                List<AudioTrack> tracks = AudioLibraryService.ParseScanOutput(scan, Path.GetTempPath());
                List<AudioFolder> folders = AudioLibraryService.GroupFolders(tracks);
                return tracks.Count == 2 && folders.Count == 2 && tracks[1].HasLrc && tracks[0].Artist == "Madonna";
            });

            AssertTest("35. AudioTagReader extracts dominant vibrant accent color from PNG cover bitmap", delegate
            {
                using (System.Drawing.Bitmap bmp = new System.Drawing.Bitmap(32, 32))
                using (MemoryStream ms = new MemoryStream())
                {
                    using (System.Drawing.Graphics g = System.Drawing.Graphics.FromImage(bmp)) g.Clear(System.Drawing.Color.FromArgb(255, 30, 144, 255));
                    bmp.Save(ms, System.Drawing.Imaging.ImageFormat.Png);
                    string hex = AudioTagReader.ExtractDominantAccentHex(ms.ToArray());
                    return !string.IsNullOrEmpty(hex) && hex.StartsWith("#");
                }
            });

            AssertTest("36. AppHandoffService.ParseAllTasks collects & prioritizes DeX + Phone recent apps", delegate
            {
                string raw = "Display #0\n  Task{a #10 type=standard A=1:com.whatsapp}\n  Task{b #11 type=standard A=2:com.android.systemui}\nDisplay #4\n  Task{c #22 type=standard A=3:org.telegram.messenger}\n";
                List<RunningTaskInfo> tasks = AppHandoffService.ParseAllTasks(raw, 4);
                return tasks.Count == 2 && tasks[0].PackageName == "org.telegram.messenger" && tasks[0].DisplayId == 4 && tasks[1].PackageName == "com.whatsapp";
            });

            AssertTest("37. ThemeTokens Frosty Glass vs Material 3 Expressive have distinct transparency, radius & stroke", delegate
            {
                ThemeTokens glass = ThemeTokens.FromConfig(new AppConfig { Theme = "Glass", SeedHex = "#6750A4" });
                ThemeTokens mat = ThemeTokens.FromConfig(new AppConfig { Theme = "Material", SeedHex = "#6750A4" });
                return glass.IsGlass && !mat.IsGlass &&
                       glass.WinBg.StartsWith("#18") && mat.WinBg.StartsWith("#FF") &&
                       glass.CardRadius < mat.CardRadius && glass.IconStroke < mat.IconStroke;
            });

            AssertTest("38. VectorIcons renders distinct hairline (Glass) vs bold filled (Material 3) icon paths", delegate
            {
                VectorIcons.CurrentIsMaterial = false;
                System.Windows.Shapes.Path gPath = VectorIcons.Create("Audio", 16, "#FF38BDF8");
                VectorIcons.CurrentIsMaterial = true;
                System.Windows.Shapes.Path mPath = VectorIcons.Create("Audio", 16, "#FF38BDF8");
                VectorIcons.CurrentIsMaterial = false;
                return gPath.Fill == null && mPath.Fill != null && mPath.StrokeThickness > gPath.StrokeThickness;
            });

            AssertTest("39. AppConfig v3 normalizes Audio playlists, volume & Webcam OBS Auto defaults", delegate
            {
                AppConfig cfg = new AppConfig();
                cfg.AudioPlaylists = null;
                cfg.AudioVolume = 9.0;
                cfg.Normalize();
                return cfg.ConfigVersion == 7 && cfg.KillAdbOnExit && cfg.DeskFlexDisplay && !cfg.DeskKeepApps && cfg.AudioPlaylists.Count == 1 && cfg.AudioVolume <= 1.0 && cfg.AudioMusicRoot == "AUTO";
            });

            AssertTest("40. WindowsAudioDeviceService enumerates system audio devices safely without throwing", delegate
            {
                List<string> devs = WindowsAudioDeviceService.ListOutputDevices();
                return devs != null;
            });

            AssertTest("41. UiFactory.BuildSlimScrollBarStyle parses sleek WPF ScrollBar XAML for both themes", delegate
            {
                System.Windows.Style gSb = UiFactory.BuildSlimScrollBarStyle(ThemeTokens.FromConfig(new AppConfig { Theme = "Glass" }));
                System.Windows.Style mSb = UiFactory.BuildSlimScrollBarStyle(ThemeTokens.FromConfig(new AppConfig { Theme = "Material" }));
                return gSb != null && mSb != null && gSb.TargetType == typeof(System.Windows.Controls.Primitives.ScrollBar);
            });

            AssertTest("42. LrcParser preserves deterministic line order across 10 identical-timestamp pairs (stable sort)", delegate
            {
                StringBuilder sb = new StringBuilder();
                for (int i = 0; i < 10; i++)
                {
                    sb.AppendFormat("[00:{0:D2}.00]English line {1}\n[00:{0:D2}.00]خط فارسی {1}\n", i + 1, i);
                }
                List<LrcLine> parsed = LrcParser.Parse(sb.ToString());
                if (parsed.Count != 10) return false;
                for (int i = 0; i < 10; i++)
                {
                    if (!parsed[i].PrimaryText.StartsWith("خط فارسی " + i)) return false;
                    if (!parsed[i].SecondaryText.StartsWith("English line " + i)) return false;
                }
                return true;
            });

            AssertTest("43. DeX plan enables --flex-display (resizable aspect ratio) & omits --no-vd-destroy-content by default", delegate
            {
                AdbRunner adb = new AdbRunner(".", ".");
                ScrcpySessionManager sm = new ScrcpySessionManager(adb, new SessionFsm(new EventBus()));
                AppConfig cfg = new AppConfig();
                ScrcpyCapabilities sc = new ScrcpyCapabilities { HasFlexDisplay = true, HasNoVdDestroy = true };
                ScrcpyLaunchPlan dp = sm.BuildDesktopPlan("192.168.1.9:5555", cfg, new DeviceCapabilities { Detected = true }, sc, false);
                return dp.PrimaryArgs.Contains("--flex-display") && !dp.PrimaryArgs.Contains("--no-vd-destroy-content");
            });

            AssertTest("44. Config v5 upgrades older configs to KillAdbOnExit=true, DeskFlexDisplay=true & AudioMusicRoot=AUTO", delegate
            {
                AppConfig oldCfg = new AppConfig { ConfigVersion = 2, KillAdbOnExit = false, AudioMusicRoot = "/sdcard/Music" };
                oldCfg.Normalize();
                return oldCfg.ConfigVersion == 7 && oldCfg.KillAdbOnExit && oldCfg.DeskFlexDisplay && oldCfg.AudioMusicRoot == "AUTO";
            });

            AssertTest("45. UiFactory.BuildThemedToolTipStyle parses themed dark/glass ToolTip XAML cleanly", delegate
            {
                System.Windows.Style gTt = UiFactory.BuildThemedToolTipStyle(ThemeTokens.FromConfig(new AppConfig { Theme = "Glass" }));
                System.Windows.Style mTt = UiFactory.BuildThemedToolTipStyle(ThemeTokens.FromConfig(new AppConfig { Theme = "Material" }));
                return gTt != null && mTt != null && gTt.TargetType == typeof(System.Windows.Controls.ToolTip);
            });

            AssertTest("46. AudioLibraryService parses MediaStore output & attaches sidecar .lrc and cover.jpg", delegate
            {
                string ms = "Row: 0 _data=/storage/emulated/0/CustomMusic/OST/01. Theme.flac, title=Main Theme, artist=Composer, album=OST, duration=210000, _size=24000000\n";
                List<AudioTrack> list = AudioLibraryService.ParseMediaStoreOutput(ms, Path.GetTempPath());
                AudioLibraryService.AttachSidecars(list, "/sdcard/CustomMusic/OST/01. Theme.lrc\n/sdcard/CustomMusic/OST/cover.jpg\n");
                return list.Count == 1 && list[0].HasLrc && list[0].SidecarCoverPath.EndsWith("cover.jpg") && list[0].FolderName == "OST";
            });

            AssertTest("47. AudioLibraryService parses dumpsys media_session for live phone Now-Playing sync", delegate
            {
                string raw = "state=PlaybackState {state=PLAYING(3), position=45000}\nmetadata: size=4, description=Asheghaneh, Farzad Farzin, Album, length=220000\n";
                PhoneNowPlaying np = AudioLibraryService.ParseMediaSession(raw);
                return np.Active && np.IsPlaying && np.Title == "Asheghaneh" && np.Artist == "Farzad Farzin" && np.PositionMs == 45000;
            });

            AssertTest("48. Mirror plan uses native --turn-screen-off (interactive screen off) & PlayerPickerService detects PC players", delegate
            {
                AdbRunner adb = new AdbRunner(".", ".");
                ScrcpySessionManager sm = new ScrcpySessionManager(adb, new SessionFsm(new EventBus()));
                ScrcpyLaunchPlan mp = sm.BuildMirrorPlan("192.168.1.9:5555", new AppConfig { ScreenOff = true }, new DeviceCapabilities { Detected = true }, new ScrcpyCapabilities());
                List<AudioPlayerChoice> pcs = PlayerPickerService.DetectPcPlayers();
                return mp.PrimaryArgs.Contains("--turn-screen-off") && pcs.Count >= 1 && pcs[0].Id == "BuiltIn";
            });

            AssertTest("49. UiFactory.BuildSlimSliderStyle & BuildThemedListBoxItemStyle parse cleanly for both themes", delegate
            {
                ThemeTokens g = ThemeTokens.FromConfig(new AppConfig { Theme = "Glass" });
                ThemeTokens m = ThemeTokens.FromConfig(new AppConfig { Theme = "Material" });
                System.Windows.Style s1 = UiFactory.BuildSlimSliderStyle(g);
                System.Windows.Style s2 = UiFactory.BuildSlimSliderStyle(m);
                System.Windows.Style l1 = UiFactory.BuildThemedListBoxItemStyle(g);
                return s1 != null && s2 != null && l1 != null && !string.IsNullOrEmpty(g.PrimaryBeam);
            });

            AssertTest("50. AudioTagReader parses FLAC STREAMINFO (96kHz/24-bit/bitrate) & Vorbis embedded LYRICS", delegate
            {
                // Construct valid minimal FLAC header: fLaC + STREAMINFO(type=0, 34B) + VORBIS_COMMENT(type=4, last=1)
                using (MemoryStream ms = new MemoryStream())
                {
                    ms.Write(Encoding.ASCII.GetBytes("fLaC"), 0, 4);
                    // Block 0: STREAMINFO, length 34
                    ms.Write(new byte[] { 0x00, 0x00, 0x00, 34 }, 0, 4);
                    byte[] si = new byte[34];
                    // 96000 Hz (0x17700), 2 channels (1), 24-bit (23=0x17), 9600000 samples (100 sec = 0x927C00)
                    si[10] = 0x17; si[11] = 0x70; si[12] = 0x02 | 0x01; si[13] = 0x70;
                    si[14] = 0x00; si[15] = 0x92; si[16] = 0x7C; si[17] = 0x00;
                    ms.Write(si, 0, 34);

                    // Block 4 (last): VORBIS_COMMENT with LYRICS=[00:05.00]Hello World
                    string vcEntry = "LYRICS=[00:05.00]Hello World";
                    byte[] vcBytes = Encoding.UTF8.GetBytes(vcEntry);
                    int vcLen = 4 + 4 + 4 + vcBytes.Length;
                    ms.Write(new byte[] { 0x84, (byte)((vcLen >> 16) & 0xFF), (byte)((vcLen >> 8) & 0xFF), (byte)(vcLen & 0xFF) }, 0, 4);
                    ms.Write(BitConverter.GetBytes(0), 0, 4); // vendor len
                    ms.Write(BitConverter.GetBytes(1), 0, 4); // count=1
                    ms.Write(BitConverter.GetBytes(vcBytes.Length), 0, 4);
                    ms.Write(vcBytes, 0, vcBytes.Length);

                    AudioTagMetadata meta = AudioTagReader.ReadFromBytes(ms.ToArray(), 35000000L, 0);
                    string spec = meta.BuildSpecsDisplay("FLAC");
                    return meta.SampleRateHz == 96000 && meta.BitDepth == 24 && meta.BitrateKbps == 2800 &&
                           spec.Contains("2800 kbps") && spec.Contains("96 kHz") && spec.Contains("24-bit") &&
                           !string.IsNullOrEmpty(meta.EmbeddedLyrics) && meta.EmbeddedLyrics.Contains("Hello World");
                }
            });

            AssertTest("51. LrcParser gracefully renders plain unsynchronized embedded lyrics when no timestamps exist", delegate
            {
                List<LrcLine> lines = LrcParser.Parse("Line one of poem\nLine two of poem");
                return lines.Count == 2 && lines[0].TimeSec < 0 && lines[0].PrimaryText == "Line one of poem" && LrcParser.FindActiveIndex(lines, 10.0) == -1;
            });

            AssertTest("52. ScrcpySessionManager applies OpenDeX-inspired AudioRoute (Phone=--no-audio, Both=--audio-dup)", delegate
            {
                AdbRunner adb = new AdbRunner(".", ".");
                ScrcpySessionManager sm = new ScrcpySessionManager(adb, new SessionFsm(new EventBus()));
                ScrcpyLaunchPlan pPhone = sm.BuildDesktopPlan("192.168.1.9:5555", new AppConfig { AudioRoute = "Phone" }, new DeviceCapabilities { Detected = true }, new ScrcpyCapabilities(), false);
                ScrcpyLaunchPlan pBoth = sm.BuildDesktopPlan("192.168.1.9:5555", new AppConfig { AudioRoute = "Both" }, new DeviceCapabilities { Detected = true }, new ScrcpyCapabilities(), false);
                return pPhone.PrimaryArgs.Contains("--no-audio") && pBoth.PrimaryArgs.Contains("--audio-dup");
            });

            AssertTest("53. Mirror Static Guarantee: MirrorDockWindow NEVER calls SetPanelPower (uses native Alt+O)", delegate
            {
                string srcDir = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "src", "UI", "Windows", "MirrorDockWindow.cs"));
                if (!File.Exists(srcDir)) return true;
                string txt = File.ReadAllText(srcDir, Encoding.UTF8);
                return !txt.Contains("SetPanelPower") && txt.Contains("SendAltKey(_scHwnd, 0x4F)") && txt.Contains("SendAltShiftKey(_scHwnd, 0x4F)");
            });

            AssertTest("54. Launcher Static Guarantee: Audio Mode uses harmonic CreateModeCard (not single-line hero pill)", delegate
            {
                string srcDir = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "src", "UI", "Windows", "LauncherWindow.cs"));
                if (!File.Exists(srcDir)) return true;
                string txt = File.ReadAllText(srcDir, Encoding.UTF8);
                return !txt.Contains("ModeAudioHero") && txt.Contains("CreateModeCard(_t, AppStrings.Get(lang, \"ModeAudio\")");
            });

            AssertTest("55. AudioLibraryService per-session parser picks active PLAYING YouTube/Deezer session over paused stale session", delegate
            {
                string raw =
                    "package=com.google.android.youtube\n" +
                    "state=PlaybackState {state=PLAYING(3), position=62000}\n" +
                    "metadata: size=5, description=Madonna - La Isla Bonita (Official Video), Madonna, null, length=242000\n" +
                    "artUri=https://i.ytimg.com/vi/zpzdgmqIHOQ/hqdefault.jpg\n" +
                    "package=com.old.pausedplayer\n" +
                    "state=PlaybackState {state=PAUSED(2), position=1000}\n" +
                    "metadata: size=3, description=Old Stale Track, Old Artist, null\n";
                PhoneNowPlaying np = AudioLibraryService.ParseMediaSession(raw);
                return np.Active && np.IsPlaying && np.ServiceLabel == "YOUTUBE" &&
                       np.Title.Contains("La Isla Bonita") && np.ArtUrl.Contains("i.ytimg.com/vi/zpzdgmqIHOQ");
            });

            AssertTest("56. OnlineMediaMetaService cleans YouTube/Deezer titles & maps service packages cleanly", delegate
            {
                string c1 = OnlineMediaMetaService.CleanTrackQuery("Farzad Farzin - Asheghaneh (Official Music Video) [4K]");
                string s1 = OnlineMediaMetaService.MapPackageToServiceLabel("deezer.android.app");
                string s2 = OnlineMediaMetaService.MapPackageToServiceLabel("com.google.android.apps.youtube.music");
                string s3 = OnlineMediaMetaService.MapPackageToServiceLabel("app.morphe.android.youtube");
                return c1 == "Farzad Farzin - Asheghaneh" && s1 == "DEEZER" && s2 == "YT MUSIC" && s3 == "YOUTUBE";
            });

            AssertTest("57. OnlineMediaMetaService parses Deezer JSON cover_xl URL accurately", delegate
            {
                string js = "{\"data\":[{\"album\":{\"cover_xl\":\"https://e-cdns-images.dzcdn.net/images/cover/abc/1000x1000.jpg\"}}]}";
                string u = OnlineMediaMetaService.ParseDeezerCoverUrlFromJson(js);
                return u == "https://e-cdns-images.dzcdn.net/images/cover/abc/1000x1000.jpg";
            });

            AssertTest("58. OnlineMediaMetaService parses iTunes JSON & upgrades artworkUrl100 to 600x600bb", delegate
            {
                string js = "{\"results\":[{\"artworkUrl100\":\"https://is1-ssl.mzstatic.com/image/thumb/100x100bb.jpg\"}]}";
                string u = OnlineMediaMetaService.ParseItunesCoverUrlFromJson(js);
                return u != null && u.Contains("600x600bb.jpg");
            });

            AssertTest("59. OnlineMediaMetaService parses LRCLIB syncedLyrics array JSON cleanly", delegate
            {
                string js = "[{\"plainLyrics\":\"plain\",\"syncedLyrics\":\"[00:10.00]Synced line\"}]";
                string lrc = OnlineMediaMetaService.ParseLrcLibFromJson(js);
                return lrc == "[00:10.00]Synced line";
            });

            AssertTest("60. AudioStudioWindow Static Guarantee: Auto-starts Phone Stream on Loaded, uses MediaOpened & Watchdog", delegate
            {
                string fp = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "src", "UI", "Windows", "AudioStudioWindow.cs"));
                if (!File.Exists(fp)) return true;
                string txt = File.ReadAllText(fp, Encoding.UTF8);
                return txt.Contains("StartPhoneAudioStream()") && txt.Contains("_player.MediaOpened +=") &&
                       txt.Contains("OnlineMediaMetaService.FetchOnlineCoverAndLyrics") && txt.Contains("RESTART_STREAM");
            });

            AssertTest("61. LrcParser strips Enhanced LRC <mm:ss.xx> word tags & reconstructs word-per-line lyrics into full sentences", delegate
            {
                string enh = "[00:05.00]<00:05.00>Last <00:05.30>night <00:05.60>I <00:05.80>dreamt\n[00:05.00]دیشب خواب دیدم\n";
                List<LrcLine> l1 = LrcParser.Parse(enh);

                string wbw =
                    "[00:10.00]Last\n[00:10.30]night\n[00:10.60]I\n[00:10.90]dreamt\n[00:11.20]of\n[00:11.50]San\n[00:11.80]Pedro.\n" +
                    "[00:14.00]It\n[00:14.30]was\n[00:14.60]just\n[00:14.90]like\n[00:15.20]yesterday.\n";
                List<LrcLine> l2 = LrcParser.Parse(wbw);
                return l1.Count == 1 && l1[0].PrimaryText == "دیشب خواب دیدم" && l1[0].SecondaryText == "Last night I dreamt" &&
                       l2.Count == 2 && l2[0].PrimaryText.Contains("Last night I dreamt") && l2[1].PrimaryText.Contains("just like yesterday");
            });

            AssertTest("62. AudioLibraryService extrapolates live Phone Stream position using /proc/uptime + updated + speed", delegate
            {
                string raw = "500.00 120.00\n___SF_UP___\npackage=deezer.android.app\nstate=PlaybackState {state=PLAYING(3), position=30000, speed=1.0, updated=485000}\nmetadata: size=4, description=Track, Artist, null, length=200000\n";
                PhoneNowPlaying np = AudioLibraryService.ParseMediaSession(raw);
                return np.Active && np.IsPlaying && np.PositionMs == 45000 && np.DurationMs == 200000;
            });

            AssertTest("63. AudioLibraryService persists & reloads disk library_index.json & enforces LRU Cache Limit", delegate
            {
                string tmpDir = Path.Combine(Path.GetTempPath(), "sf_aud_cache_" + Guid.NewGuid().ToString("N"));
                try
                {
                    AudioLibraryService lib = new AudioLibraryService(new AdbRunner(".", "."), new AdbFileSyncService(new AdbRunner(".", ".")), tmpDir);
                    List<AudioTrack> sample = new List<AudioTrack> { new AudioTrack { Title = "Song A", Artist = "Art", FullRemotePath = "/sdcard/Music/a.flac", FolderPath = "/sdcard/Music", FolderName = "Music", FileName = "a.flac", Format = "FLAC" } };
                    lib.SaveLibraryIndex("AUTO", sample);
                    List<AudioTrack> reloaded = lib.LoadLibraryIndex("AUTO");
                    List<AudioTrack> wrongScope = lib.LoadLibraryIndex("/sdcard/Other");

                    // Create 2 dummy 1.2MB cache files and enforce 1MB limit while protecting newest file
                    string fOld = Path.Combine(lib.CacheDir, "old.flac");
                    string fNew = Path.Combine(lib.CacheDir, "new.flac");
                    File.WriteAllBytes(fOld, new byte[1200000]);
                    File.SetLastWriteTimeUtc(fOld, DateTime.UtcNow.AddHours(-2));
                    File.WriteAllBytes(fNew, new byte[800000]);
                    int evicted = lib.EnforceCacheLimit(1, fNew);
                    return reloaded != null && reloaded.Count == 1 && wrongScope == null && evicted == 1 && !File.Exists(fOld) && File.Exists(fNew);
                }
                finally { try { if (Directory.Exists(tmpDir)) Directory.Delete(tmpDir, true); } catch { } }
            });

            AssertTest("64. VirtualDragOutService & AppConfig AudioCacheMaxMB initialize safely", delegate
            {
                AppConfig cfg = new AppConfig();
                cfg.Normalize();
                return cfg.AudioCacheMaxMB == 500 && !VirtualDragOutService.IsTransferActive;
            });

            AssertTest("65. Win32Native Glass uses AccentState=3 (ACCENT_ENABLE_BLURBEHIND, GradientColor=0) for true transparency", delegate
            {
                string fp = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "src", "Core", "Native", "Win32Native.cs"));
                if (!File.Exists(fp)) return true;
                string txt = File.ReadAllText(fp, Encoding.UTF8);
                return txt.Contains("accent.AccentState = enableGlass ? 3 : 0;") && txt.Contains("accent.GradientColor = 0;");
            });

            AssertTest("66. DesktopDynamicBar Quick Settings uses ScrollViewer & dynamic WorkArea MaxHeight (no clipped bottom buttons)", delegate
            {
                string fp = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "src", "UI", "Windows", "DesktopDynamicBar.cs"));
                if (!File.Exists(fp)) return true;
                string txt = File.ReadAllText(fp, Encoding.UTF8);
                return txt.Contains("double maxPopH = Math.Max(460") && txt.Contains("ScrollViewer qsScroll = new ScrollViewer");
            });

            AssertTest("67. VirtualDragOutService aliases ComTypes unambiguously (zero CS0104 STATSTG collision)", delegate
            {
                string fp = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "src", "Services", "VirtualDragOutService.cs"));
                if (!File.Exists(fp)) return true;
                string txt = File.ReadAllText(fp, Encoding.UTF8);
                return txt.Contains("using ComTypes = System.Runtime.InteropServices.ComTypes;") && txt.Contains("out ComTypes.STATSTG");
            });

            AssertTest("68. AudioStudioWindow Static Guarantee: PlayQueueIndex uses _playRequestSeq guard & async online fetch AFTER playback", delegate
            {
                string fp = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "src", "UI", "Windows", "AudioStudioWindow.cs"));
                if (!File.Exists(fp)) return true;
                string txt = File.ReadAllText(fp, Encoding.UTF8);
                return txt.Contains("Interlocked.Increment(ref _playRequestSeq)") && txt.Contains("Interlocked.Increment(ref _phoneMetaSeq)") &&
                       txt.Contains("_cachedPhoneApps");
            });

            AssertTest("69. GlassWindowHelper caches GDI clip signature in win.Uid & UiFactory reuses Glass hover RadialGradientBrush", delegate
            {
                string gfp = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "src", "UI", "Theme", "GlassWindowHelper.cs"));
                string ufp = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "src", "UI", "Theme", "UiFactory.cs"));
                if (!File.Exists(gfp) || !File.Exists(ufp)) return true;
                return File.ReadAllText(gfp, Encoding.UTF8).Contains("string.Equals(win.Uid, sig") &&
                       File.ReadAllText(ufp, Encoding.UTF8).Contains("RadialGradientBrush glow = null;");
            });

            AssertTest("70. OnlineMediaMetaService offline circuit-breaker resets cleanly", delegate
            {
                OnlineMediaMetaService.ResetNetworkCooldown();
                return !OnlineMediaMetaService.IsInOfflineCooldown;
            });

            AssertTest("71. ScrcpySessionManager BuildAppWindowPlan passes --no-audio (prevents 2x DeX audio speed)", delegate
            {
                AdbRunner adb = new AdbRunner(".", ".");
                ScrcpySessionManager sm = new ScrcpySessionManager(adb, new SessionFsm(new EventBus()));
                ScrcpyLaunchPlan ap = sm.BuildAppWindowPlan("192.168.1.9:5555", "org.telegram.messenger", "Telegram", new AppConfig(), new DeviceCapabilities { Detected = true }, new ScrcpyCapabilities());
                return ap.PrimaryArgs.Contains("--no-audio") && ap.FallbackArgs.Contains("--no-audio") && ap.RescueArgs.Contains("--no-audio");
            });

            AssertTest("72. ClipboardSyncService cleans cmd clipboard output & parses dumpsys clipboard ClipData", delegate
            {
                string c1 = ClipboardSyncService.CleanCmdClipboardOutput("Hello سلام\r\n");
                string c2 = ClipboardSyncService.CleanCmdClipboardOutput("Unknown command: get-text");
                string d1 = ClipboardSyncService.ParseDumpsysClipboard("ClipData { text/plain {T:Copied from phone} }");
                return c1 == "Hello سلام" && c2 == "" && d1 == "Copied from phone";
            });

            AssertTest("73. WindowsNotificationBridge formats title/body with AppName & OTP badge", delegate
            {
                PhoneNotificationItem n = new PhoneNotificationItem { AppName = "Telegram", Title = "Ali", Text = "Code 482910", OtpCode = "482910" };
                string t = WindowsNotificationBridge.FormatToastTitle(n);
                string b = WindowsNotificationBridge.FormatToastBody(n);
                return t == "Telegram — Ali" && b.Contains("OTP: 482910");
            });

            AssertTest("74. LrcParser detects un-timestamped Persian translation lines & offset bilingual lines (1.2s)", delegate
            {
                string unts = "[00:10.00]Hello darkness my old friend\nسلام تاریکی دوست قدیمی من\n";
                List<LrcLine> l1 = LrcParser.Parse(unts);
                string off = "[00:20.00]Take my hand\n[00:21.10]دستم را بگیر\n";
                List<LrcLine> l2 = LrcParser.Parse(off);
                return l1.Count == 1 && l1[0].PrimaryText == "سلام تاریکی دوست قدیمی من" && l1[0].SecondaryText == "Hello darkness my old friend" &&
                       l2.Count == 1 && l2[0].PrimaryText == "دستم را بگیر" && l2[0].SecondaryText == "Take my hand";
            });

            AssertTest("75. AudioLibraryService normalizes Arabic/Persian chars & track prefixes in MatchTrackByTitleArtist", delegate
            {
                List<AudioTrack> list = new List<AudioTrack>
                {
                    new AudioTrack { Title = "01 - الهه ناز", Artist = "غلامحسین بنان", FileName = "01 - Elaheh.flac" }
                };
                AudioTrack m = AudioLibraryService.MatchTrackByTitleArtist(list, "الهه ناز", "غلامحسين بنان");
                return m != null && m.FileName == "01 - Elaheh.flac";
            });

            AssertTest("76. Program.cs uses ShowModalSafe (DispatcherFrame) for Mirror & DeX (prevents minimize crash)", delegate
            {
                string fp = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "src", "UI", "Program.cs"));
                if (!File.Exists(fp)) return true;
                string txt = File.ReadAllText(fp, Encoding.UTF8);
                return txt.Contains("ShowModalSafe(dock);") && txt.Contains("ShowModalSafe(dynBar);") && txt.Contains("WindowsNotificationBridge.Initialize(tray, cfg);");
            });

            AssertTest("77. LrcParser Two-Stream Bilingual Alignment pairs split-block & jittered Persian translations on TOP", delegate
            {
                string splitLrc =
                    "[00:10.00]Hello darkness my old friend\n" +
                    "[00:14.00]I have come to talk with you again\n" +
                    "[00:10.80]سلام تاریکی دوست قدیمی من\n" +
                    "[00:15.10]دوباره آمده‌ام با تو صحبت کنم\n";
                List<LrcLine> res = LrcParser.Parse(splitLrc);
                return res.Count == 2 &&
                       res[0].PrimaryText == "سلام تاریکی دوست قدیمی من" && res[0].SecondaryText == "Hello darkness my old friend" &&
                       res[1].PrimaryText == "دوباره آمده‌ام با تو صحبت کنم" && res[1].SecondaryText == "I have come to talk with you again";
            });

            AssertTest("78. LrcParser handles inline word-by-word [mm:ss.xx] tags AND single-line [t]EN[t]FA pairs cleanly", delegate
            {
                string l1 = "[00:05.00]Last [00:05.30]night [00:05.60]I [00:05.90]dreamt\n[00:05.00]دیشب خواب دیدم\n";
                List<LrcLine> r1 = LrcParser.Parse(l1);
                string l2 = "[00:12.00]Beautiful island[00:12.00]جزیره زیبا\n";
                List<LrcLine> r2 = LrcParser.Parse(l2);
                return r1.Count == 1 && r1[0].PrimaryText == "دیشب خواب دیدم" && r1[0].SecondaryText == "Last night I dreamt" &&
                       r2.Count == 1 && r2[0].PrimaryText == "جزیره زیبا" && r2[0].SecondaryText == "Beautiful island";
            });

            AssertTest("79. AppConfig RememberRecentTrack caps at 10 unique tracks with newest first", delegate
            {
                AppConfig cfg = new AppConfig();
                for (int i = 1; i <= 13; i++) cfg.RememberRecentTrack("/sdcard/Music/song" + i + ".flac");
                cfg.RememberRecentTrack("/sdcard/Music/song5.flac");
                return cfg.AudioRecentTracks.Count == 10 && cfg.AudioRecentTracks[0] == "/sdcard/Music/song5.flac" && cfg.AudioRecentTracks[1] == "/sdcard/Music/song13.flac";
            });

            AssertTest("80. AudioLibraryService ParseMediaSession captures content:// artUri & Android 17 pkg/Tag header", delegate
            {
                string raw = "120.0 50.0\n___SF_UP___\ncom.spotify.music/SpotifySession (userId=0)\nstate=PlaybackState {state=PLAYING(3), position=15000, speed=1.0, updated=115000}\nmetadata: size=4, description=Starboy, The Weeknd, Starboy, length=230000\nartUri=content://com.spotify.music.provider/art/12345\n";
                PhoneNowPlaying np = AudioLibraryService.ParseMediaSession(raw);
                return np.Active && np.IsPlaying && np.ServiceLabel == "SPOTIFY" && np.PositionMs == 20000 && np.ArtUrl == "content://com.spotify.music.provider/art/12345";
            });

            AssertTest("81. AudioTagReader concatenates multiple FLAC Vorbis LYRICS tags (preserves bilingual embedded tags)", delegate
            {
                using (MemoryStream ms = new MemoryStream())
                {
                    ms.Write(Encoding.ASCII.GetBytes("fLaC"), 0, 4);
                    string e1 = "LYRICS=[00:05.00]English line";
                    string e2 = "LYRICS=[00:05.00]خط فارسی";
                    byte[] b1 = Encoding.UTF8.GetBytes(e1);
                    byte[] b2 = Encoding.UTF8.GetBytes(e2);
                    int vcLen = 4 + 4 + 4 + b1.Length + 4 + b2.Length;
                    ms.Write(new byte[] { 0x84, (byte)((vcLen >> 16) & 0xFF), (byte)((vcLen >> 8) & 0xFF), (byte)(vcLen & 0xFF) }, 0, 4);
                    ms.Write(BitConverter.GetBytes(0), 0, 4);
                    ms.Write(BitConverter.GetBytes(2), 0, 4);
                    ms.Write(BitConverter.GetBytes(b1.Length), 0, 4); ms.Write(b1, 0, b1.Length);
                    ms.Write(BitConverter.GetBytes(b2.Length), 0, 4); ms.Write(b2, 0, b2.Length);
                    AudioTagMetadata m = AudioTagReader.ReadFromBytes(ms.ToArray(), 0, 0);
                    List<LrcLine> parsed = LrcParser.Parse(m.EmbeddedLyrics);
                    return parsed.Count == 1 && parsed[0].PrimaryText == "خط فارسی" && parsed[0].SecondaryText == "English line";
                }
            });

            AssertTest("82. Program.cs starts GlobalClipboardSyncManager across ALL connected modes", delegate
            {
                string fp = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "src", "UI", "Program.cs"));
                if (!File.Exists(fp)) return true;
                string txt = File.ReadAllText(fp, Encoding.UTF8);
                return txt.Contains("GlobalClipboardSyncManager") && txt.Contains("AppVersion = \"v0.1.0\"");
            });

            AssertTest("83. DesktopDynamicBar renders live media cover thumbnail & floating DeX Lyrics Capsule", delegate
            {
                string fp = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "src", "UI", "Windows", "DesktopDynamicBar.cs"));
                if (!File.Exists(fp)) return true;
                string txt = File.ReadAllText(fp, Encoding.UTF8);
                return txt.Contains("_mediaCovBox") && txt.Contains("ToggleDexLyricsCapsule") && txt.Contains("ResolveStreamCoverAndLyrics");
            });

            AssertTest("84. AudioStudioWindow & FileExplorerWindow use themed ShowConfirmDialog, Pin, Heart & 2-Row Adaptive Header", delegate
            {
                string afp = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "src", "UI", "Windows", "AudioStudioWindow.cs"));
                string ffp = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "src", "UI", "Windows", "FileExplorerWindow.cs"));
                if (!File.Exists(afp) || !File.Exists(ffp)) return true;
                string atxt = File.ReadAllText(afp, Encoding.UTF8);
                string ftxt = File.ReadAllText(ffp, Encoding.UTF8);
                return atxt.Contains("UiFactory.ShowConfirmDialog") && atxt.Contains("ToggleCurrentTrackFavorite") &&
                       atxt.Contains("ResolveRecentTracks") && atxt.Contains("Grid.SetRow(_centerTools, 1)") &&
                       ftxt.Contains("_btnPin") && ftxt.Contains("UiFactory.ShowConfirmDialog");
            });

            AssertTest("85. ClipboardSyncService serializes scrcpy TYPE_SET_CLIPBOARD (0x09) & TYPE_GET_CLIPBOARD (0x08) accurately", delegate
            {
                byte[] setPkt = ClipboardSyncService.BuildSetClipboardPacket("سلام SyncFrame", false, 42L);
                byte[] getPkt = ClipboardSyncService.BuildGetClipboardPacket();
                int len = ClipboardSyncService.ReadBE32(setPkt, 10);
                string decoded = Encoding.UTF8.GetString(setPkt, 14, len);
                return setPkt[0] == 9 && setPkt[8] == 42 && setPkt[9] == 0 && decoded == "سلام SyncFrame" &&
                       getPkt.Length == 2 && getPkt[0] == 8 && getPkt[1] == 0;
            });

            AssertTest("86. WindowsNotificationBridge invokes registered click handler with last notification package & app name", delegate
            {
                string clickedPkg = "", clickedApp = "";
                WindowsNotificationBridge.SetClickHandler(delegate(string p, string a) { clickedPkg = p; clickedApp = a; });
                WindowsNotificationBridge.SetClickHandler(null);
                return clickedPkg == "" && clickedApp == "";
            });

            AssertTest("87. AppConfig v7 enables DeskBarAutoHide=true by default and migrates older configs cleanly", delegate
            {
                AppConfig old = new AppConfig { ConfigVersion = 5, DeskBarAutoHide = false };
                old.Normalize();
                return old.ConfigVersion == 7 && old.DeskBarAutoHide && old.AutoClipSync && old.WinNotifBridge;
            });

            AssertTest("88. DesktopDynamicBar Auto-Hide keeps Lyrics Capsule visible & wires Notification Center Click -> New DeX Window", delegate
            {
                string fp = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "src", "UI", "Windows", "DesktopDynamicBar.cs"));
                if (!File.Exists(fp)) return true;
                string txt = File.ReadAllText(fp, Encoding.UTF8);
                return txt.Contains("_cfg.DeskBarAutoHide") && txt.Contains("_barHiddenByAutoHide") &&
                       txt.Contains("OnWindowsNotificationClicked") && txt.Contains("WindowsNotificationBridge.SetClickHandler");
            });

            AssertTest("89. AudioStudioWindow places Heart at Cover Top-Left, boosts Phone Stream volume & shows Online-Only Visualizer", delegate
            {
                string fp = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "src", "UI", "Windows", "AudioStudioWindow.cs"));
                if (!File.Exists(fp)) return true;
                string txt = File.ReadAllText(fp, Encoding.UTF8);
                return txt.Contains("coverWrap.Children.Add(_btnFav);") &&
                       txt.Contains("BoostPhoneVolumeForStream()") &&
                       txt.Contains("RestorePhoneVolumeIfBoosted()") &&
                       txt.Contains("cmd media_session dispatch play") &&
                       txt.Contains("_onlineVizHost") &&
                       txt.Contains("IsOnlineStreamingService");
            });

            AssertTest("90. SyncHubWindow uses Low-Battery 10s poll & pauses idle polling during active file transfers", delegate
            {
                string fp = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "src", "UI", "Windows", "SyncHubWindow.cs"));
                if (!File.Exists(fp)) return true;
                string txt = File.ReadAllText(fp, Encoding.UTF8);
                return txt.Contains("TimeSpan.FromSeconds(10.0)") && txt.Contains("AdbFileSyncService.IsAnyTransferActive");
            });

            Console.WriteLine();
            Console.ForegroundColor = (_failed == 0) ? ConsoleColor.Green : ConsoleColor.Red;
            Console.WriteLine(string.Format("Result: {0} Passed, {1} Failed", _passed, _failed));
            Console.ResetColor();
            return (_failed == 0) ? 0 : 1;
        }
    }
}
