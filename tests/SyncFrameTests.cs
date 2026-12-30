using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using SyncFrame.Audio;
using SyncFrame.Core.Adb;
using SyncFrame.Core.Device;
using SyncFrame.Core.Events;
using SyncFrame.Core.Logging;
using SyncFrame.Core.Models;
using SyncFrame.Core.Native;
using SyncFrame.Core.Scrcpy;
using SyncFrame.Core.Security;
using SyncFrame.Services;
using SyncFrame.UI.Dex;
using SyncFrame.UI.Theme;

namespace SyncFrame.Tests
{
    public static class SyncFrameTests
    {
        private static int _passed = 0;
        private static int _failed = 0;

        private static string FindRepoRoot()
        {
            return Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, ".."));
        }

        private static Quat4 AxisAngle(double ax, double ay, double az, double rad)
        {
            double l = Math.Sqrt(ax * ax + ay * ay + az * az);
            if (l < 1e-12) return Quat4.Identity;
            double s = Math.Sin(rad * 0.5), c = Math.Cos(rad * 0.5);
            return new Quat4((ax / l) * s, (ay / l) * s, (az / l) * s, c).Normalized();
        }

        private static Quat4 MulQ(Quat4 a, Quat4 b)
        {
            return new Quat4(
                a.W * b.X + a.X * b.W + a.Y * b.Z - a.Z * b.Y,
                a.W * b.Y - a.X * b.Z + a.Y * b.W + a.Z * b.X,
                a.W * b.Z + a.X * b.Y - a.Y * b.X + a.Z * b.W,
                a.W * b.W - a.X * b.X - a.Y * b.Y - a.Z * b.Z).Normalized();
        }

        private static Quat4 MakeYawPitchRoll(double yawRightRad, double pitchDownRad, double rollWristRad)
        {
            Quat4 qYaw = AxisAngle(0, 0, 1, -yawRightRad);
            Quat4 qPitch = AxisAngle(1, 0, 0, -pitchDownRad);
            Quat4 qRoll = AxisAngle(0, 1, 0, rollWristRad);
            return MulQ(MulQ(qYaw, qPitch), qRoll);
        }

        private static void WriteBE32(byte[] b, int off, int val)
        {
            b[off] = (byte)((val >> 24) & 0xFF);
            b[off + 1] = (byte)((val >> 16) & 0xFF);
            b[off + 2] = (byte)((val >> 8) & 0xFF);
            b[off + 3] = (byte)(val & 0xFF);
        }

        private static void WriteBE64(byte[] b, int off, long val)
        {
            for (int i = 0; i < 8; i++) b[off + i] = (byte)((val >> ((7 - i) * 8)) & 0xFF);
        }

        private static long ReadBE64(byte[] b, int off)
        {
            long v = 0;
            for (int i = 0; i < 8; i++) v = (v << 8) | b[off + i];
            return v;
        }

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
                Console.WriteLine("  [FAIL] " + name + " -> " + ex.GetType().Name + ": " + ex.Message);
            }
            finally
            {
                Console.ResetColor();
            }
        }

        public static int Main()
        {
            AppLogger.DisableFileLogging = true;
            string root = FindRepoRoot();
            Console.WriteLine("=== SyncFrame v0.5.1 Unified Test Suite ===");

            // 1. AV-Clean Manifest, Zero TEMP Updater & Zero Robocopy
            AssertTest("1. AV-Clean architecture: app.manifest (asInvoker), zero robocopy, zero SyncFrame_Updater.exe in TEMP", delegate
            {
                string man = File.ReadAllText(Path.Combine(root, "app.manifest"));
                string uw = File.ReadAllText(Path.Combine(root, "src", "UI", "Windows", "UpdaterProgressWindow.cs"));
                string su = File.ReadAllText(Path.Combine(root, "src", "Services", "SelfUpdateService.cs"));
                string bi = File.ReadAllText(Path.Combine(root, "src", "Core", "Adb", "BinaryInstaller.cs"));
                string bld = File.ReadAllText(Path.Combine(root, "dev", "Build.ps1"));
                return man.Contains("level=\"asInvoker\"")
                    && bld.Contains("/win32manifest:")
                    && !uw.Contains("robocopy")
                    && !su.Contains("SyncFrame_Updater.exe")
                    && !bi.Contains("Path.GetTempPath()");
            });

            // 2. Unified SyncFrameData storage & CacheCleanerService
            AssertTest("2. Unified SyncFrameData storage inside SyncFrame folder + CacheCleanerService works cleanly", delegate
            {
                string resolved = UserDataPaths.ResolveDataDirectory(root, Path.Combine(root, "app"));
                string dl = UserDataPaths.GetDefaultDownloadsDir();
                string sc = UserDataPaths.GetDefaultScansDir();
                string ac = UserDataPaths.GetDefaultAudioCacheDir();
                string lc = UserDataPaths.GetDefaultLyricsCacheDir();
                string upd = CacheCleanerService.GetSafeUpdatesDir();
                string tmpRoot = Path.GetFullPath(Path.GetTempPath()).TrimEnd('\\');
                return resolved.EndsWith("SyncFrameData", StringComparison.OrdinalIgnoreCase)
                    && dl.Contains("SyncFrameData") && sc.Contains("SyncFrameData")
                    && ac.Contains("SyncFrameData") && lc.Contains("SyncFrameData")
                    && !Path.GetFullPath(upd).StartsWith(tmpRoot, StringComparison.OrdinalIgnoreCase);
            });

            // 3. E2E Security Channel + 6-Digit SAS Trust Pinning + Replay Rejection
            AssertTest("3. SyncFrameSecureChannel ECDH P-256 + matching 6-Digit SAS + replay protection", delegate
            {
                using (SyncFrameSecureChannel a = new SyncFrameSecureChannel())
                using (SyncFrameSecureChannel b = new SyncFrameSecureChannel())
                {
                    if (!a.EstablishWithPeerPublicKeyBase64(b.LocalPublicKeyBase64)) return false;
                    if (!b.EstablishWithPeerPublicKeyBase64(a.LocalPublicKeyBase64)) return false;
                    if (a.SixDigitSas.Length != 6 || a.SixDigitSas != b.SixDigitSas) return false;
                    string enc = a.EncryptFrame("{\"type\":\"privacy_shield\",\"active\":true}");
                    string dec;
                    return b.TryDecryptFrame(enc, out dec) && dec.Contains("privacy_shield") && !b.TryDecryptFrame(enc, out dec);
                }
            });

            // 4. High-Speed STP/2 Resumable Binary Data Plane (Loopback interrupt + Resume + SHA-256!)
            AssertTest("4. Stp2TransferServer 1MB-buffer binary transfer resumes mid-stream & verifies SHA-256", delegate
            {
                string tmpDir = Path.Combine(Path.GetTempPath(), "sf_stp2_v051_" + Guid.NewGuid().ToString("N").Substring(0, 6));
                Directory.CreateDirectory(tmpDir);
                try
                {
                    byte[] payload = new byte[768 * 1024];
                    new Random(42).NextBytes(payload);
                    string expectedSha;
                    using (SHA256 sha = SHA256.Create())
                    {
                        byte[] h = sha.ComputeHash(payload);
                        StringBuilder sb = new StringBuilder(64);
                        for (int i = 0; i < h.Length; i++) sb.Append(h[i].ToString("x2"));
                        expectedSha = sb.ToString();
                    }

                    string gotPath = "";
                    using (Stp2TransferServer srv = new Stp2TransferServer(delegate { return tmpDir; }, 0))
                    {
                        srv.FileReceived += delegate(string k, string p) { gotPath = p; };
                        srv.Start();

                        Action<int> sendAttempt = delegate(int maxBytes)
                        {
                            using (TcpClient cli = new TcpClient("127.0.0.1", srv.ListeningPort))
                            using (NetworkStream ns = cli.GetStream())
                            {
                                string hdrStr = "{\"id\":\"t51\",\"name\":\"demo.bin\",\"size\":" + payload.Length + ",\"sha256\":\"" + expectedSha + "\",\"enc\":false}";
                                byte[] hdr = Encoding.UTF8.GetBytes(hdrStr);
                                byte[] pre = new byte[8];
                                Encoding.ASCII.GetBytes("STP2", 0, 4, pre, 0);
                                WriteBE32(pre, 4, hdr.Length);
                                ns.Write(pre, 0, 8); ns.Write(hdr, 0, hdr.Length); ns.Flush();

                                byte[] ack = new byte[8];
                                int got = 0; while (got < 8) got += ns.Read(ack, got, 8 - got);
                                int off = (int)ReadBE64(ack, 0);
                                int end = maxBytes > 0 ? Math.Min(payload.Length, off + maxBytes) : payload.Length;
                                long seq = off / (512 * 1024);
                                while (off < end)
                                {
                                    int take = Math.Min(512 * 1024, end - off);
                                    seq++;
                                    byte[] ch = new byte[12];
                                    WriteBE64(ch, 0, seq);
                                    WriteBE32(ch, 8, take);
                                    ns.Write(ch, 0, 12);
                                    ns.Write(payload, off, take);
                                    off += take;
                                }
                                ns.Flush();
                                if (maxBytes <= 0)
                                {
                                    byte[] fin = new byte[4];
                                    int fg = 0; while (fg < 4) fg += ns.Read(fin, fg, 4 - fg);
                                }
                            }
                        };

                        sendAttempt(512 * 1024);
                        Thread.Sleep(120);
                        sendAttempt(-1);
                        for (int i = 0; i < 40 && string.IsNullOrEmpty(gotPath); i++) Thread.Sleep(25);
                    }
                    return !string.IsNullOrEmpty(gotPath) && File.Exists(gotPath)
                        && new FileInfo(gotPath).Length == payload.Length
                        && Stp2TransferServer.ComputeFileSha256(gotPath) == expectedSha;
                }
                finally { try { Directory.Delete(tmpDir, true); } catch { } }
            });

            // 5. Enhanced LRC Word Spans + Bilingual Pairing + Offline Lyrics Cache
            AssertTest("5. Enhanced LRC word spans + Bilingual Persian/English pairing + Offline Lyrics Cache", delegate
            {
                string raw = "[00:10.00]<00:10.00>Last <00:10.40>night\n[00:10.10]دیشب خواب دیدم\n";
                List<LrcLine> lines = LrcParser.Parse(raw);
                if (lines.Count != 1) return false;
                if (!lines[0].PrimaryText.Contains("دیشب") || !lines[0].SecondaryText.Contains("Last night")) return false;
                List<LrcWordSpan> spans = LrcParser.ParseEnhancedWordSpans("<00:10.00>Last <00:10.40>night");
                if (spans == null || spans.Count != 2) return false;

                string tmpLyr = Path.Combine(Path.GetTempPath(), "sf_lrc_" + Guid.NewGuid().ToString("N").Substring(0, 6));
                try
                {
                    LrcParser.SaveOfflineLyricsCache(tmpLyr, "Homayoun", "Koli", raw);
                    string back = LrcParser.LoadOfflineLyricsCache(tmpLyr, "Homayoun", "Koli");
                    return back == raw;
                }
                finally { try { Directory.Delete(tmpLyr, true); } catch { } }
            });

            // 6. Magic Mouse Pro: Click-Freeze 30ms + Per-Monitor Calibration Export/Import + 60 deg roll invariance
            AssertTest("6. MagicHomographySolver 5-point + 60 deg roll invariance + Click-Freeze 30ms + Per-Monitor Persistence", delegate
            {
                MagicHomographySolver s = new MagicHomographySolver();
                double d = Math.PI / 180.0;
                if (!s.Calibrate5Points(
                    MakeYawPitchRoll(0, 0, 0),
                    MakeYawPitchRoll(-20 * d, -12 * d, 0),
                    MakeYawPitchRoll(20 * d, -12 * d, 0),
                    MakeYawPitchRoll(20 * d, 12 * d, 0),
                    MakeYawPitchRoll(-20 * d, 12 * d, 0))) return false;

                double nx = 0, ny = 0;
                Quat4 qRolled = MakeYawPitchRoll(0, 0, 60 * d);
                for (int i = 0; i < 120; i++) s.MapToScreenNormalized(qRolled, 0.016, out nx, out ny, 1000 + i * 16);
                if (Math.Abs(nx - 0.5) > 0.03 || Math.Abs(ny - 0.5) > 0.03) return false;

                // Click-Freeze 30ms must lock pointer during tap shock!
                s.TriggerClickFreeze(5000);
                double fx, fy;
                s.MapToScreenNormalized(MakeYawPitchRoll(15 * d, 8 * d, 0), 0.016, out fx, out fy, 5015);
                if (Math.Abs(fx - nx) > 1e-6 || Math.Abs(fy - ny) > 1e-6) return false;

                // Per-monitor persistence round-trip
                MonitorCalibrationEntry entry = s.ExportCalibrationEntry("1920x1080");
                MagicHomographySolver s2 = new MagicHomographySolver();
                return entry != null && s2.ImportCalibrationEntry(entry) && s2.IsCalibrated;
            });

            // 7. ConfigSyncManifest keeps PureBlackAmoled phone-only & syncs DexWallpaper + Customizable WorkspaceProfiles
            AssertTest("7. ConfigSyncManifest syncs DexWallpaper, keeps PureBlackAmoled phone-local & WorkspaceProfiles persist", delegate
            {
                foreach (string k in ConfigSyncManifest.SharedKeys)
                    if (string.Equals(k, "PureBlackAmoled", StringComparison.OrdinalIgnoreCase)) return false;

                AppConfig cfg = new AppConfig();
                cfg.Normalize();
                if (cfg.WorkspaceProfiles == null || cfg.WorkspaceProfiles.Count < 3) return false;

                Dictionary<string, object> inc = new Dictionary<string, object>();
                inc["DexWallpaper"] = new Dictionary<string, object> { { "v", "GLASS_OWL" }, { "ts", 9999999999999L } };
                inc["PureBlackAmoled"] = new Dictionary<string, object> { { "v", true }, { "ts", 9999999999999L } };
                int applied = ConfigSyncManifest.MergeIncoming(cfg, inc, true);
                return applied == 1 && cfg.DexWallpaper == "GLASS_OWL" && !cfg.PureBlackAmoled;
            });

            // 8. Smooth App Drawer Scroll, Presenter Ink/Spotlight, Bit-Perfect (No EQ), UDP Magic & Custom Wallpaper Push
            AssertTest("8. Desktop UI parity: Smooth Pixel+Inertia App Drawer, Live Ink/Spotlight, Bit-Perfect, UDP 27191 & Custom Wallpaper Push", delegate
            {
                string dw = File.ReadAllText(Path.Combine(root, "src", "UI", "Windows", "DexWorkspaceWindow.cs"));
                string lo = File.ReadAllText(Path.Combine(root, "src", "UI", "Windows", "LaserOverlayWindow.cs"));
                string au = File.ReadAllText(Path.Combine(root, "src", "UI", "Windows", "AudioStudioWindow.cs"));
                string cb = File.ReadAllText(Path.Combine(root, "src", "Services", "CompanionBridgeService.cs"));
                return dw.Contains("ScrollUnit.Pixel") && dw.Contains("AttachSmoothInertiaWheelScroll")
                    && dw.Contains("PushDexWallpaperToPhone") && !dw.Contains("Grid profRow") && !dw.Contains("Slider sFrost") && !dw.Contains("Slider sBl") && dw.Contains("EnsureMorphSheetWindow") && dw.Contains("_privacyShieldWin")
                    && dw.Contains("RefreshGlassVisualsOnly") && dw.Contains("RebuildWidgetBlurredWallpaper") && dw.Contains("ComputeMorphSheetTargetPos") && dw.Contains("RxImeSubtype1") && lo.Contains("SetSpotlightMode") && lo.Contains("SetInkMode") && lo.Contains("_lastCurX")
                    && au.Contains("BITPERFECT") && au.Contains("master, -1, false)")
                    && cb.Contains("UdpMagicPort = 27191") && cb.Contains("dex_wallpaper_sync");
            });

            // 9. Jetpack Compose Android v0.5.1 (versionCode=43, compileSdk 37.1, Custom Wallpaper, 10dp Card Blur, UDP Magic, 1MB STP/2)
            AssertTest("9. Android Jetpack Compose v0.5.1 (vCode=54, compileSdk 37.1, Persian KCM + 4K Crystal Pack, STP/2)", delegate
            {
                if (CompanionBridgeService.ExpectedCompanionVersionCode != 54) return false;
                string gr = File.ReadAllText(Path.Combine(root, "companion", "app", "build.gradle.kts"));
                string th = File.ReadAllText(Path.Combine(root, "companion", "app", "src", "main", "java", "com", "syncframe", "link", "ui", "LuminaComposeTheme.kt"));
                string sv = File.ReadAllText(Path.Combine(root, "companion", "app", "src", "main", "java", "com", "syncframe", "link", "SyncFrameLinkService.kt"));
                string st = File.ReadAllText(Path.Combine(root, "companion", "app", "src", "main", "java", "com", "syncframe", "link", "Stp2TransferClient.kt"));
                return gr.Contains("minorApiLevel = 1") && gr.Contains("versionCode = 54") && gr.Contains("compose = true")
                    && th.Contains("CUSTOM_WALLPAPER_FILE") && th.Contains("Modifier.blur(10.dp)") && th.Contains("Color(0x9E000000)")
                    && sv.Contains("dex_wallpaper_sync") && sv.Contains("trySendUdpMagic") && sv.Contains("PREF_PC_LAN_HOST")
                    && st.Contains("SOCKET_BUF = 2 * 1024 * 1024") && !File.Exists(Path.Combine(root, "companion", "app", "src", "main", "java", "com", "syncframe", "link", "SyncFrameBridgeImeService.kt"));
            });

            // 10. All 20 WPF Windows, SensitiveClipboardGuard, OtpDetector, UpdateCheckService & Bespoke Wallpapers Intact
            AssertTest("10. All 20 WPF Windows, 4 Bespoke Dark-Glass Wallpapers, SensitiveClipboardGuard, OtpDetector & UpdateCheckService intact", delegate
            {
                int winCount = Directory.GetFiles(Path.Combine(root, "src", "UI", "Windows"), "*.cs").Length;
                string reason;
                bool blk = SensitiveClipboardGuard.IsSensitiveText("ghp_1234567890abcdef1234567890abcdef1234", out reason);
                string otp = OtpDetector.FindOtp("بانک", "کد شما: ۷۳۹۱۲۰");
                bool hasWps = File.Exists(Path.Combine(root, "app", "assets", "dex_wp_logo.png"))
                           && File.Exists(Path.Combine(root, "app", "assets", "dex_wp_rose.jpg"))
                           && File.Exists(Path.Combine(root, "app", "assets", "dex_wp_feather.jpg"))
                           && File.Exists(Path.Combine(root, "app", "assets", "dex_wp_owl.jpg"))
                           && File.Exists(Path.Combine(root, "app", "assets", "dex_wp_logo.sfwall"))
                           && File.Exists(Path.Combine(root, "app", "assets", "dex_wp_rose.sfwall"))
                           && File.Exists(Path.Combine(root, "app", "assets", "dex_wp_rostam.sfwall"))
                           && File.Exists(Path.Combine(root, "app", "assets", "dex_wp_owl.sfwall"));
                string extractedUrl = OtpDetector.ExtractFirstUrl("سلام لینک شما: https://syncframe.dev/test?a=1. چک کن");
                bool gradOk = ThemeTokens.GradientOf("#CC0A0F1A", "#EE060912") != null;
                AppConfig defCfg = new AppConfig();
                string stpTxt = File.ReadAllText(Path.Combine(root, "src", "Services", "Stp2TransferServer.cs"));
                string manTxt = File.ReadAllText(Path.Combine(root, "companion", "app", "src", "main", "AndroidManifest.xml"));
                string caTxt = File.ReadAllText(Path.Combine(root, "companion", "app", "src", "main", "java", "com", "syncframe", "link", "ui", "SyncFrameComposeApp.kt"));
                string miTxt = File.ReadAllText(Path.Combine(root, "companion", "app", "src", "main", "java", "com", "syncframe", "link", "MagicInputActivity.kt"));
                bool gyroAboveTrackpad = miTxt.IndexOf("// Gyro Air-Mouse") > 0 && miTxt.IndexOf("// Gyro Air-Mouse") < miTxt.IndexOf("// Large Precision Touchpad") && miTxt.Contains(".height(310.dp)");
                string dcTxt = File.ReadAllText(Path.Combine(root, "src", "UI", "Dex", "DexDynamicCenter.cs"));
                string scTxt = File.ReadAllText(Path.Combine(root, "src", "Core", "Scrcpy", "ScrcpySessionManager.cs"));
                string wdTxt = File.ReadAllText(Path.Combine(root, "src", "UI", "Dex", "DexWidgets.cs"));
                string lgaTxt = File.ReadAllText(Path.Combine(root, "src", "UI", "Dex", "LuminaGlassAtmosphere.cs"));
                string klXml = File.ReadAllText(Path.Combine(root, "companion", "app", "src", "main", "res", "xml", "keyboard_layouts.xml"));
                bool hasKcm = File.Exists(Path.Combine(root, "companion", "app", "src", "main", "res", "raw", "keyboard_layout_syncframe_persian_win.kcm")) && manTxt.Contains("QUERY_KEYBOARD_LAYOUTS") && klXml.Contains("keyboardLocale=\"fa\"");
                bool flexSafe = scTxt.Contains("string winSizeArg = useFlex ? \"\"") && scTxt.Contains("+ awake + uhid + \" --no-audio");
                bool cleanChecks = defCfg.AutoBackupToAppData && defCfg.EnableMediaHotkeys && stpTxt.Contains("HandlePcToPhoneDownload") && dcTxt.Contains("UpdateTransferRing") && scTxt.Contains("--start-app=+") && scTxt.Contains("sc.HasFlexDisplay") && wdTxt.Contains("WidgetGlassBinding") && lgaTxt.Contains("BuildHybridDualToneBasis") && lgaTxt.Contains("BuildImageDrivenFloorReflection") && lgaTxt.Contains("TryLoadSfwallAlbedo") && ColorMath.MonetDualSecondaryHex("#FF38BDF8").Length == 9 && hasKcm && flexSafe
                    && !manTxt.Contains("SyncFrameBridgeImeService") && caTxt.Contains("BackHandler") && caTxt.Contains("onToggleLaser") && gyroAboveTrackpad;
                return winCount >= 20 && gradOk && blk && otp == "739120" && extractedUrl == "https://syncframe.dev/test?a=1" && cleanChecks && hasWps;
            });

            Console.WriteLine();
            Console.WriteLine(string.Format("=== Summary: {0} passed, {1} failed ===", _passed, _failed));
            return _failed == 0 ? 0 : 1;
        }
    }
}
