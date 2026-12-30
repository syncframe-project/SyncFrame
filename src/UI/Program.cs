using System;
using System.IO;
using System.Windows;
using SyncFrame.Core.Adb;
using SyncFrame.Core.Device;
using SyncFrame.Core.Events;
using SyncFrame.Core.Logging;
using SyncFrame.Core.Models;
using SyncFrame.Core.Native;
using SyncFrame.Core.Scrcpy;
using SyncFrame.UI.Theme;
using SyncFrame.UI.Windows;

namespace SyncFrame.UI
{
    public static class Program
    {
        public const string AppVersion = "v0.5.1";

        [STAThread]
        public static void Main(string[] args)
        {
            if (args != null && args.Length >= 7 && string.Equals(args[0], "--updater-ui", StringComparison.OrdinalIgnoreCase))
            {
                int oldPid = 0;
                int.TryParse(args[1], out oldPid);
                string instRoot = args[3];
                string appDirU = Path.Combine(instRoot, "app");
                if (!Directory.Exists(appDirU)) appDirU = instRoot;
                string dataDirU = UserDataPaths.ResolveDataDirectory(instRoot, appDirU);
                AppConfig uCfg = ConfigStore.Load(Path.Combine(dataDirU, UserDataPaths.ConfigFileName));
                Application uApp = new Application();
                UiFactory.LoadAppIcon(Path.Combine(Path.Combine(appDirU, "assets"), "SyncFrame.ico"));
                UiFactory.ApplyGlobalThemeStyles(uApp, ThemeTokens.FromConfig(uCfg));
                UpdaterProgressWindow uWin = new UpdaterProgressWindow(uCfg, oldPid, args[2], instRoot, args[4], args[5], args[6]);
                uApp.Run(uWin);
                return;
            }

            using (SingleInstanceGuard guard = new SingleInstanceGuard("Global\\SyncFrame_NextGen_SingleInstance_Mutex"))
            {
                if (!guard.IsFirstInstance)
                {
                    SingleInstanceGuard.FocusExistingWindow("SyncFrame");
                    return;
                }

                string rootDir = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\');
                string appDir = Path.Combine(rootDir, "app");
                if (!Directory.Exists(appDir)) appDir = rootDir;

                string dataDir = UserDataPaths.ResolveDataDirectory(rootDir, appDir);
                AppLogger.Initialize(dataDir);
                UserDataPaths.MigrateLegacyConfigIfNeeded(appDir, dataDir);
                string cfgPath = Path.Combine(dataDir, UserDataPaths.ConfigFileName);
                string logoPath = Path.Combine(Path.Combine(appDir, "assets"), "logo.png");
                string icoPath = Path.Combine(Path.Combine(appDir, "assets"), "SyncFrame.ico");
                string binDir = Path.Combine(appDir, "bin");

                AppConfig cfg = ConfigStore.Load(cfgPath);
                AppLogger.QuietMode = cfg.QuietLog;
                cfg.EnsureWorkspaceProfiles();
                SyncFrame.Services.CompanionBridgeService.ConfigureReceiveSaveFolders(cfg.SharedFilesSaveFolder, cfg.ScansSaveFolder);
                AppLogger.Info("Startup", "SyncFrame " + AppVersion + " (Native C# WPF Core) started | Theme=" + cfg.Theme + " | Lang=" + cfg.Lang);

                Application app = new Application();
                app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
                UiFactory.LoadAppIcon(icoPath);
                GlobalChromaticSyncService.Configure(cfg, app.Dispatcher);
            UiFactory.ApplyGlobalThemeStyles(app, ThemeTokens.FromConfig(cfg));
                app.DispatcherUnhandledException += delegate(object s, System.Windows.Threading.DispatcherUnhandledExceptionEventArgs e)
                {
                    AppLogger.Exception("Dispatcher", e.Exception);
                    MessageBox.Show(e.Exception.Message, "SyncFrame Error", MessageBoxButton.OK, MessageBoxImage.Error);
                    e.Handled = true;
                };

                EventBus bus = new EventBus();
                SessionFsm fsm = new SessionFsm(bus);
                AdbRunner adb = new AdbRunner(rootDir, appDir);
                DeviceProfiler profiler = new DeviceProfiler(adb);
                DisplayPowerService power = new DisplayPowerService(adb);
                ScrcpySessionManager sc = new ScrcpySessionManager(adb, fsm);

                System.Windows.Forms.NotifyIcon tray = CreateTrayIcon(icoPath, app, sc);
                SyncFrame.Services.WindowsNotificationBridge.Initialize(tray, cfg);
                string activeTarget = "";
                DeviceCapabilities activeDev = null;
                bool cleanedUp = false;

                AppDomain.CurrentDomain.ProcessExit += delegate
                {
                    if (cleanedUp) return;
                    cleanedUp = true;
                    try { sc.Stop(true); } catch { }
                    try { if (!string.IsNullOrEmpty(activeTarget)) power.RestoreSilentlyOnExit(activeTarget, activeDev); } catch { }
                    try { if (cfg.KillAdbOnExit) adb.KillServer(); } catch { }
                };

                try
                {
                    // 1-Click Official Binary Installer if adb.exe or scrcpy.exe missing
                    if (!adb.HasRequiredBinaries)
                    {
                        BinarySetupWindow bsw = new BinarySetupWindow(cfg, binDir);
                        bsw.ShowDialog();
                        adb.RefreshBinaryPaths();
                        if (!adb.HasRequiredBinaries) return;
                    }

                    string statusHint = "";
                    string mode = "Launcher";
                    string target = "";

                    while (mode != "Exit")
                    {
                        if (mode == "Launcher" || mode == "Reconnect")
                        {
                            UiFactory.ApplyGlobalThemeStyles(app, ThemeTokens.FromConfig(cfg));
                            fsm.Transition(SessionState.Idle, "Launcher ready", "None", DisconnectReason.None);
                            LauncherWindow lw = new LauncherWindow(AppVersion, appDir, cfgPath, logoPath, cfg, adb, profiler, fsm, sc, statusHint);
                            statusHint = "";
                            lw.ShowDialog();
                            if (lw.RequestReload) continue;
                            mode = lw.SelectedMode;
                            target = lw.SelectedTarget;
                            if (mode == "Exit") break;
                        }

                        activeTarget = target;
                        fsm.Transition(SessionState.Connecting, "Connecting Direct ADB TCP", mode, DisconnectReason.None);
                        if (!adb.EnsureConnected(target, false))
                        {
                            statusHint = AppStrings.Get(cfg.Lang, "ConnectFailed");
                            mode = "Launcher";
                            continue;
                        }

                        ScrcpyCapabilities scCaps = profiler.DetectScrcpyCapabilities(false);
                        activeDev = profiler.ProbeDevice(target, false);
                        AppLogger.Info("Session", "Entering " + mode + " | " + activeDev.ToSummaryString());

                        if (activeDev.Detected)
                        {
                            cfg.DeviceProfiles[target] = new DeviceProfileEntry
                            {
                                Name = activeDev.Model,
                                Quality = cfg.Quality,
                                UseH265 = cfg.UseH265,
                                ScreenOff = cfg.ScreenOff,
                                DeskProfile = cfg.DeskProfile
                            };
                            ConfigStore.SaveAtomic(cfgPath, cfg);
                        }

                        if (activeDev.IsHyperOS && !activeDev.AdbInputOk && mode != "Webcam")
                        {
                            ShowBalloon(tray, "SyncFrame — HyperOS Notice", AppStrings.Get(cfg.Lang, "HyperWarn"), System.Windows.Forms.ToolTipIcon.Warning);
                        }

                        // Global Automatic Two-Way Clipboard Sync across ALL modes (DeX, Mirror, Webcam, Sync, Audio)!
                        using (SyncFrame.Services.GlobalClipboardSyncManager clipMgr = new SyncFrame.Services.GlobalClipboardSyncManager(adb, cfg, target, scCaps != null ? scCaps.Version : "3.1", app.Dispatcher))
                        using (SyncFrame.Services.CompanionBridgeService compBridge = new SyncFrame.Services.CompanionBridgeService(adb, target, appDir, true))
                        {
                            LaserOverlayWindow globalLaserWin = null;
                            compBridge.MagicInputReceived += delegate(System.Collections.Generic.Dictionary<string, object> evt)
                            {
                                if (evt == null || mode == "Desktop" || mode == "MagicInput") return;
                                string kind = evt.ContainsKey("kind") ? (Convert.ToString(evt["kind"]) ?? "") : "";
                                if (kind != "laser") return;
                                bool on = evt.ContainsKey("active") && Convert.ToBoolean(evt["active"]);
                                app.Dispatcher.BeginInvoke(new Action(delegate
                                {
                                    try
                                    {
                                        if (on && globalLaserWin == null) globalLaserWin = new LaserOverlayWindow(cfg.MagicLaserColor);
                                        if (globalLaserWin != null) globalLaserWin.SetLaserState(on);
                                    }
                                    catch { }
                                }));
                            };
                            compBridge.MediaStateReceived += delegate(SyncFrame.Services.CompanionMediaState ms)
                            {
                                if (ms == null) return;
                                if (!ms.Active) { GlobalChromaticSyncService.SetPlayingState(false); return; }
                                if (ms.HasNewArt && ms.ArtBytes != null && ms.ArtBytes.Length > 128)
                                {
                                    GlobalChromaticSyncService.ApplyCoverBytes(ms.ArtBytes, (ms.PackageName ?? "") + "|" + (ms.Title ?? ""), ms.IsPlaying);
                                }
                                else
                                {
                                    GlobalChromaticSyncService.SetPlayingState(ms.IsPlaying);
                                }
                            };
                            compBridge.HandshakeCompleted += delegate
                            {
                                compBridge.SendConfigSyncHello(cfg);
                            };
                            compBridge.ConfigSyncDetailedReceived += delegate(System.Collections.Generic.Dictionary<string, object> entries, bool isImmediate)
                            {
                                int merged = ConfigSyncManifest.MergeIncoming(cfg, entries, isImmediate);
                                if (merged > 0)
                                {
                                    ConfigStore.SaveAtomic(cfgPath, cfg);
                                    SyncFrame.Services.CompanionBridgeService.RaiseLiveConfigApplied("Phone");
                                    AppLogger.Info("ConfigSync", "Live-synced " + merged + " setting(s) from SyncFrame Link (immediate=" + isImmediate + ")");
                                }
                            };
                            SyncFrame.Services.CompanionBridgeService.ConfigureReceiveSaveFolder(cfg.SharedFilesSaveFolder);
                            compBridge.ShareToPcReceived += delegate(string sKind, string sPath)
                            {
                                if ((sKind == "file" || sKind == "scan" || sKind == "stp2_file" || sKind == "stp2_scan") && !string.IsNullOrWhiteSpace(sPath) && File.Exists(sPath))
                                {
                                    bool isScan = Path.GetFileName(sPath).StartsWith("SyncFrame_Scan_", StringComparison.OrdinalIgnoreCase);
                                    ScanReceivedToastWindow.ShowForFile(cfg, sPath, isScan);
                                }
                            };
                            compBridge.StartBridgeAndWakeCompanion();
                            // Capture phone original settings (Auto-Rotate, Timeout, Stay-On, Brightness) BEFORE launching any mode!
                            power.CaptureOriginalPhoneState(target);
                            try
                            {
                        if (mode == "Desktop")
                        {
                            SyncFrame.Services.WindowsNotificationBridge.ResetSession();
                            fsm.Transition(SessionState.Active, "DeX Desktop Workspace active", "Desktop", DisconnectReason.None);
                            DexWorkspaceWindow dexWin = new DexWorkspaceWindow(AppVersion, appDir, cfgPath, cfg, target, activeDev, scCaps, fsm, adb, power, sc);
                            ShowModalSafe(dexWin);
                            sc.Stop(true);
                            power.RestoreSilentlyOnExit(target, activeDev);
                            mode = dexWin.NextAction;
                        }
                        else if (mode == "Mirror")
                        {
                            ScrcpyLaunchPlan plan = sc.BuildMirrorPlan(target, cfg, activeDev, scCaps);
                            if (!sc.Launch(plan, true))
                            {
                                statusHint = fsm.LastError;
                                mode = "Launcher";
                                continue;
                            }
                            // Mirror mode uses native scrcpy --turn-screen-off (Alt+O) so mouse/touch control stays 100% active!
                            SyncFrame.Services.WindowsNotificationBridge.ResetSession();
                            MirrorDockWindow dock = new MirrorDockWindow(AppVersion, appDir, cfgPath, cfg, target, mode, activeDev, scCaps, fsm, adb, power, sc);
                            ShowModalSafe(dock);
                            sc.Stop(true);
                            power.RestoreSilentlyOnExit(target, activeDev);
                            mode = dock.NextAction;
                        }
                        else if (mode == "Webcam")
                        {
                            ScrcpyLaunchPlan plan = sc.BuildWebcamPlan(target, cfg, activeDev, "");
                            if (!sc.Launch(plan, true))
                            {
                                statusHint = fsm.LastError;
                                mode = "Launcher";
                                continue;
                            }
                            WebcamControlBar wcb = new WebcamControlBar(AppVersion, appDir, cfgPath, cfg, target, activeDev, scCaps, fsm, adb, sc);
                            ShowModalSafe(wcb);
                            sc.Stop(true);
                            mode = wcb.NextAction;
                        }
                        else if (mode == "Sync")
                        {
                            fsm.Transition(SessionState.Active, "Sync active", "Sync", DisconnectReason.None);
                            SyncFrame.Services.WindowsNotificationBridge.ResetSession();
                            SyncHubWindow syncWin = new SyncHubWindow(AppVersion, appDir, cfg, target, activeDev, scCaps, fsm, adb, sc);
                            ShowModalSafe(syncWin);
                            mode = syncWin.NextAction;
                        }
                        else if (mode == "Audio")
                        {
                            fsm.Transition(SessionState.Active, "Audio active", "Audio", DisconnectReason.None);
                            AudioStudioWindow audWin = new AudioStudioWindow(AppVersion, appDir, cfgPath, cfg, target, activeDev, scCaps, fsm, adb, sc);
                            ShowModalSafe(audWin);
                            sc.Stop(true);
                            mode = audWin.NextAction;
                        }
                        else if (mode == "MagicInput")
                        {
                            fsm.Transition(SessionState.Active, "Magic Mouse & Presenter active", "MagicInput", DisconnectReason.None);
                            MagicInputWindow magWin = new MagicInputWindow(AppVersion, cfgPath, cfg, target, adb);
                            ShowModalSafe(magWin);
                            mode = magWin.NextAction;
                        }
                        else
                        {
                            mode = "Launcher";
                        }
                            }
                            finally
                            {
                                if (globalLaserWin != null) { try { app.Dispatcher.Invoke(new Action(delegate { globalLaserWin.SetLaserState(false); globalLaserWin.Close(); })); } catch { } globalLaserWin = null; }
                                try { power.RestoreSilentlyOnExit(target, activeDev); } catch { }
                            }
                        } // End GlobalClipboardSyncManager scope
                    }
                }
                catch (Exception ex)
                {
                    AppLogger.Exception("MainLoop", ex);
                    MessageBox.Show(ex.Message, "SyncFrame Error", MessageBoxButton.OK, MessageBoxImage.Error);
                }
                finally
                {
                    cleanedUp = true;
                    fsm.Transition(SessionState.Cleanup, "Zero-footprint shutdown", "None", DisconnectReason.UserIntentional);
                    sc.Stop(true);
                    power.RestoreSilentlyOnExit(activeTarget, activeDev);
                    if (cfg.KillAdbOnExit) adb.KillServer();
                    if (tray != null) { try { tray.Visible = false; tray.Dispose(); } catch { } }
                    AppLogger.Info("Shutdown", "SyncFrame " + AppVersion + " closed cleanly (zero-footprint)");
                    app.Shutdown();
                }
            }
        }

        /// <summary>
        /// Runs a window on a non-modal DispatcherFrame that ONLY exits when Closed (NEVER when Hidden on Minimize!).
        /// Eliminates the WPF ShowDialog() crash when Mirror/DeX docks hide while scrcpy is minimized.
        /// </summary>
        private static void ShowModalSafe(Window win)
        {
            if (win == null) return;
            System.Windows.Threading.DispatcherFrame frame = new System.Windows.Threading.DispatcherFrame();
            win.Closed += delegate { frame.Continue = false; };
            win.Show();
            System.Windows.Threading.Dispatcher.PushFrame(frame);
        }

        private static void RestoreAllWindows(Application app, ScrcpySessionManager sc)
        {
            try
            {
                if (sc != null)
                {
                    IntPtr sh = sc.MainWindowHandle;
                    if (sh != IntPtr.Zero && Win32Native.IsWindow(sh))
                    {
                        Win32Native.ShowWindow(sh, Win32Native.SW_RESTORE);
                        Win32Native.SetForegroundWindow(sh);
                    }
                }
            }
            catch { }
            try
            {
                if (app != null)
                {
                    app.Dispatcher.BeginInvoke(new Action(delegate
                    {
                        foreach (Window w in app.Windows)
                        {
                            try
                            {
                                if (w.WindowState == WindowState.Minimized) w.WindowState = WindowState.Normal;
                                if (!w.IsVisible && (w is LauncherWindow || w is SyncHubWindow || w is AudioStudioWindow)) w.Show();
                                w.Activate();
                            }
                            catch { }
                        }
                    }));
                }
            }
            catch { }
        }

        private static System.Windows.Forms.NotifyIcon CreateTrayIcon(string icoPath, Application app, ScrcpySessionManager sc)
        {
            try
            {
                System.Windows.Forms.NotifyIcon ni = new System.Windows.Forms.NotifyIcon();
                ni.Text = "SyncFrame " + AppVersion + " (Click to Restore)";
                if (File.Exists(icoPath)) ni.Icon = new System.Drawing.Icon(icoPath);
                else ni.Icon = System.Drawing.SystemIcons.Application;

                System.Windows.Forms.ContextMenuStrip menu = new System.Windows.Forms.ContextMenuStrip();
                menu.Items.Add("Show / Restore SyncFrame", null, delegate { RestoreAllWindows(app, sc); });
                menu.Items.Add("Exit SyncFrame", null, delegate
                {
                    app.Dispatcher.BeginInvoke(new Action(delegate
                    {
                        foreach (Window w in app.Windows) { try { w.Close(); } catch { } }
                    }));
                });
                ni.ContextMenuStrip = menu;
                ni.MouseClick += delegate(object s, System.Windows.Forms.MouseEventArgs e)
                {
                    if (e.Button == System.Windows.Forms.MouseButtons.Left) RestoreAllWindows(app, sc);
                };
                ni.DoubleClick += delegate { RestoreAllWindows(app, sc); };
                ni.Visible = true;
                return ni;
            }
            catch { return null; }
        }

        private static void ShowBalloon(System.Windows.Forms.NotifyIcon tray, string title, string text, System.Windows.Forms.ToolTipIcon icon)
        {
            try { if (tray != null) tray.ShowBalloonTip(6000, title, text, icon); } catch { }
        }
    }
}
