using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using SyncFrame.Core.Adb;
using SyncFrame.Core.Models;
using SyncFrame.Services;
using SyncFrame.UI.Theme;

namespace SyncFrame.UI.Windows
{
    public class MagicInputWindow : Window
    {
        private readonly AppConfig _cfg;
        private readonly string _cfgPath;
        private readonly string _target;
        private readonly AdbRunner _adb;
        private readonly ThemeTokens _t;
        private readonly TextBlock _txtState;
        private readonly TextBlock _txtLastEvt;
        private readonly LaserOverlayWindow _laser;
        private CalibrationOverlayWindow _calOverlay;
        private readonly MagicHomographySolver _homography = new MagicHomographySolver();
        private Action<Dictionary<string, object>> _magicHandler;
        private bool _laserOn = false;

        public string NextAction { get; private set; }

        public MagicInputWindow(string appVersion, string cfgPath, AppConfig cfg, string target, AdbRunner adb)
        {
            _cfg = cfg;
            _cfgPath = cfgPath;
            _target = target;
            _adb = adb;
            _t = ThemeTokens.FromConfig(cfg);
            NextAction = "Launcher";
            bool fa = (cfg.Lang == "FA");

            Title = "SyncFrame Magic Mouse & Presenter";
            Width = 430;
            SizeToContent = SizeToContent.Height;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            Topmost = true;
            ShowInTaskbar = true;
            FontFamily = new FontFamily("Segoe UI, Tahoma");

            _laser = new LaserOverlayWindow(cfg.MagicLaserColor);
            string monKey = ((int)SystemParameters.PrimaryScreenWidth) + "x" + ((int)SystemParameters.PrimaryScreenHeight);
            MonitorCalibrationEntry savedCal;
            if (cfg.MonitorCalibrationProfiles != null && cfg.MonitorCalibrationProfiles.TryGetValue(monKey, out savedCal) && savedCal != null)
                _homography.ImportCalibrationEntry(savedCal);

            StackPanel root = new StackPanel { FlowDirection = AppStrings.Dir(cfg.Lang) };

            Grid hdr = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            StackPanel hLeft = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            hLeft.Children.Add(new Border
            {
                Width = 32, Height = 32, CornerRadius = new CornerRadius(11),
                Background = ThemeTokens.BrushOf(_t.PrimaryCont), Margin = new Thickness(0, 0, 9, 0),
                Child = VectorIcons.Create("Sparkles", 16, _t.OnPrimaryCont)
            });
            StackPanel hTxt = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            hTxt.Children.Add(new TextBlock { Text = fa ? "موس جادویی، پرزنتر و کیبورد مجازی" : "Magic Mouse, Presenter & Keyboard", Foreground = ThemeTokens.BrushOf(_t.OnSurface), FontSize = 13.0, FontWeight = FontWeights.Bold });
            hTxt.Children.Add(new TextBlock { Text = "SyncFrame " + appVersion + "  •  " + target, Foreground = ThemeTokens.BrushOf(_t.OnSurfaceVar), FontSize = 8.8 });
            hLeft.Children.Add(hTxt);
            hdr.Children.Add(hLeft);

            Button bClose = UiFactory.CreateIconButton("Close", 11, _t.OnErrCont, _t.ErrCont, 28);
            bClose.HorizontalAlignment = HorizontalAlignment.Right;
            bClose.Click += delegate { NextAction = "Launcher"; Close(); };
            hdr.Children.Add(bClose);
            root.Children.Add(hdr);

            _txtState = new TextBlock
            {
                Text = fa ? "آماده دریافت فرمان‌های موس، پرزنتر و کیبورد از اپ SyncFrame Link روی گوشی..." : "Ready for Trackpad, Air Mouse Gyro, Presenter & Virtual Keyboard input from phone...",
                Foreground = ThemeTokens.BrushOf(_t.OkGreen),
                FontSize = 9.8, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(2, 0, 2, 8)
            };
            root.Children.Add(_txtState);

            Grid actRow = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            actRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            actRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
            actRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            Button bWakePhone = UiFactory.CreatePillButton(fa ? "باز کردن کنترلر روی گوشی" : "Open Controller on Phone", _t.Primary, _t.OnPrimary, 32, 11, 9.6);
            bWakePhone.Click += delegate { LaunchMagicControllerOnPhone(); };

            Button bCal5 = UiFactory.CreatePillButton(fa ? "🎯 کالیبره ۵ نقطه‌ای صفحه" : "🎯 5-Point Screen Calibration", _t.PrimaryCont, _t.OnPrimaryCont, 32, 11, 9.6);
            bCal5.Margin = new Thickness(0, 0, 0, 8);
            bCal5.Click += delegate { _homography.StartWizard(); OpenCalibrationOverlay(); };
            root.Children.Add(bCal5);

            Button bLaser = UiFactory.CreatePillButton(fa ? "لیزر پوینتر: خاموش" : "Laser Pointer: Off", _t.SurfaceHigh, _t.OnSurface, 32, 11, 9.6);
            bLaser.Click += delegate
            {
                _laserOn = !_laserOn;
                _laser.SetLaserState(_laserOn);
                bLaser.Content = _laserOn ? (fa ? "لیزر پوینتر: روشن" : "Laser Pointer: On") : (fa ? "لیزر پوینتر: خاموش" : "Laser Pointer: Off");
                bLaser.Background = ThemeTokens.BrushOf(_laserOn ? _t.PrimaryCont : _t.SurfaceHigh);
            };
            Grid.SetColumn(bWakePhone, 0); Grid.SetColumn(bLaser, 2);
            actRow.Children.Add(bWakePhone); actRow.Children.Add(bLaser);
            root.Children.Add(actRow);

            Grid presRow = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            presRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            presRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
            presRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            Button bInk = UiFactory.CreatePillButton(fa ? "✏ قلم نوری صفحه: خاموش" : "✏ Live Screen Ink: Off", _t.SurfaceHigh, _t.OnSurface, 30, 10, 9.2);
            bInk.Click += delegate
            {
                bool on = !_laser.IsInkActive;
                _laser.SetInkMode(on);
                bInk.Content = on ? (fa ? "✏ قلم نوری صفحه: روشن" : "✏ Live Screen Ink: On") : (fa ? "✏ قلم نوری صفحه: خاموش" : "✏ Live Screen Ink: Off");
                bInk.Background = ThemeTokens.BrushOf(on ? _t.PrimaryCont : _t.SurfaceHigh);
            };
            Button bSpot = UiFactory.CreatePillButton(fa ? "🔦 نورافکن تمرکز: خاموش" : "🔦 Spotlight: Off", _t.SurfaceHigh, _t.OnSurface, 30, 10, 9.2);
            bSpot.Click += delegate
            {
                bool on = !_laser.IsSpotlightActive;
                _laser.SetSpotlightMode(on);
                bSpot.Content = on ? (fa ? "🔦 نورافکن تمرکز: روشن" : "🔦 Spotlight: On") : (fa ? "🔦 نورافکن تمرکز: خاموش" : "🔦 Spotlight: Off");
                bSpot.Background = ThemeTokens.BrushOf(on ? _t.PrimaryCont : _t.SurfaceHigh);
            };
            Grid.SetColumn(bInk, 0); Grid.SetColumn(bSpot, 2);
            presRow.Children.Add(bInk); presRow.Children.Add(bSpot);
            root.Children.Add(presRow);

            DockPanel sHdr = new DockPanel { Margin = new Thickness(2, 0, 2, 3) };
            TextBlock sVal = new TextBlock { Text = string.Format("{0:0.0}x", _cfg.MagicSensitivity), Foreground = ThemeTokens.BrushOf(_t.Primary), FontSize = 9.4, FontWeight = FontWeights.Bold };
            DockPanel.SetDock(sVal, Dock.Right);
            sHdr.Children.Add(sVal);
            sHdr.Children.Add(new TextBlock { Text = fa ? "حساسیت حرکت اشاره‌گر / ژیروسکوپ" : "Pointer / Gyroscope Sensitivity", Foreground = ThemeTokens.BrushOf(_t.OnSurfaceVar), FontSize = 9.4 });
            root.Children.Add(sHdr);

            Slider sSens = new Slider { Minimum = 0.4, Maximum = 2.5, Value = _cfg.MagicSensitivity, Style = UiFactory.BuildSlimSliderStyle(_t), Margin = new Thickness(0, 0, 0, 8) };
            sSens.ValueChanged += delegate
            {
                _cfg.MagicSensitivity = Math.Round(sSens.Value, 1);
                sVal.Text = string.Format("{0:0.0}x", _cfg.MagicSensitivity);
            };
            sSens.PreviewMouseLeftButtonUp += delegate
            {
                ConfigSyncManifest.MarkKeyUpdated(_cfg, "MagicSensitivity");
                ConfigStore.SaveAtomic(_cfgPath, _cfg);
            };
            root.Children.Add(sSens);

            _txtLastEvt = new TextBlock
            {
                Text = fa ? "نکته: در گوشی روی دکمه «موس جادویی و پرزنتر» بزنید (یا دکمه بالا را کلیک کنید)." : "Tip: Tap 'Magic Mouse & Presenter' in SyncFrame Link on phone (or click above).",
                Foreground = ThemeTokens.BrushOf(_t.OnSurfaceVar), FontSize = 8.9, TextWrapping = TextWrapping.Wrap
            };
            root.Children.Add(new Border
            {
                Background = ThemeTokens.BrushOf(_t.SurfaceLow),
                CornerRadius = new CornerRadius(11),
                Padding = new Thickness(10, 7, 10, 7),
                Child = _txtLastEvt
            });

            Content = UiFactory.CreateGlassShell(_t, new Thickness(16, 14, 16, 14), root);
            GlassWindowHelper.AttachGlass(this, cfg, _t.CardRadius);

            Loaded += delegate
            {
                _magicHandler = HandleMagicEvent;
                if (CompanionBridgeService.Current != null)
                {
                    CompanionBridgeService.Current.MagicInputReceived += _magicHandler;
                }
                LaunchMagicControllerOnPhone();
            };

            Closed += delegate
            {
                if (CompanionBridgeService.Current != null && _magicHandler != null)
                {
                    CompanionBridgeService.Current.MagicInputReceived -= _magicHandler;
                }
                try { _laser.SetLaserState(false); _laser.Close(); } catch { }
                CloseCalibrationOverlay();
            };
        }

        private void LaunchMagicControllerOnPhone()
        {
            if (_adb != null && !string.IsNullOrEmpty(_target))
            {
                _adb.RunShellAsync(_target, "am start -n com.syncframe.link/.MagicInputActivity 2>/dev/null || true");
            }
        }

        private void OpenCalibrationOverlay()
        {
            CloseCalibrationOverlay();
            _calOverlay = new CalibrationOverlayWindow(_cfg, delegate
            {
                bool done = _homography.CaptureWizardPoint(_homography.LastQuat);
                if (done || _homography.WizardStep < 0)
                {
                    SaveMonitorCalibration();
                    CloseCalibrationOverlay();
                    _txtLastEvt.Text = (_cfg.Lang == "FA") ? "✓ کالیبراسیون ۵ نقطه‌ای فعال شد!" : "✓ 5-Point Absolute Air-Mouse Active!";
                }
                else if (_calOverlay != null) _calOverlay.SetStep(_homography.WizardStep);
            }, delegate { _homography.CancelWizard(); CloseCalibrationOverlay(); });
            _calOverlay.Show();
        }

        private void SaveMonitorCalibration()
        {
            try
            {
                string monKey = ((int)SystemParameters.PrimaryScreenWidth) + "x" + ((int)SystemParameters.PrimaryScreenHeight);
                MonitorCalibrationEntry entry = _homography.ExportCalibrationEntry(monKey);
                if (entry != null && _cfg != null)
                {
                    _cfg.EnsureWorkspaceProfiles();
                    _cfg.MonitorCalibrationProfiles[monKey] = entry;
                    ConfigStore.SaveAtomic(!string.IsNullOrWhiteSpace(_cfgPath) ? _cfgPath : Path.Combine(UserDataPaths.GetActiveDataRoot(), UserDataPaths.ConfigFileName), _cfg);
                }
            }
            catch { }
        }

        private void CloseCalibrationOverlay()
        {
            if (_calOverlay != null) { CalibrationOverlayWindow w = _calOverlay; _calOverlay = null; try { w.Close(); } catch { } }
        }

        private void HandleMagicEvent(Dictionary<string, object> evt)
        {
            if (evt == null) return;
            string kind = evt.ContainsKey("kind") ? (Convert.ToString(evt["kind"]) ?? "") : "";
            if (kind == "cal_start")
            {
                _homography.StartWizard();
                Dispatcher.BeginInvoke(new Action(delegate { OpenCalibrationOverlay(); }));
                return;
            }
            if (kind == "cal_cancel")
            {
                _homography.CancelWizard();
                Dispatcher.BeginInvoke(new Action(delegate { CloseCalibrationOverlay(); }));
                return;
            }
            if (kind == "cal_capture")
            {
                Quat4 qc = evt.ContainsKey("qx")
                    ? new Quat4(Convert.ToDouble(evt["qx"]), Convert.ToDouble(evt["qy"]), Convert.ToDouble(evt["qz"]), Convert.ToDouble(evt["qw"]))
                    : _homography.LastQuat;
                bool done = _homography.CaptureWizardPoint(qc);
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (done || _homography.WizardStep < 0)
                    {
                        SaveMonitorCalibration();
                        CloseCalibrationOverlay();
                        _txtLastEvt.Text = (_cfg.Lang == "FA") ? "✓ کالیبراسیون ۵ نقطه‌ای کامل و فعال شد!" : "✓ 5-Point Absolute Air-Mouse Active!";
                    }
                    else if (_calOverlay != null) _calOverlay.SetStep(_homography.WizardStep);
                }));
                return;
            }
            if (kind == "cal_recenter")
            {
                if (evt.ContainsKey("qx")) _homography.Recenter(new Quat4(Convert.ToDouble(evt["qx"]), Convert.ToDouble(evt["qy"]), Convert.ToDouble(evt["qz"]), Convert.ToDouble(evt["qw"])));
                else _homography.Recenter(_homography.LastQuat);
                return;
            }
            if (kind == "cal_toggle")
            {
                _homography.Enabled = evt.ContainsKey("active") && Convert.ToBoolean(evt["active"]);
                return;
            }
            if (kind == "quat")
            {
                Quat4 q = new Quat4(Convert.ToDouble(evt["qx"]), Convert.ToDouble(evt["qy"]), Convert.ToDouble(evt["qz"]), Convert.ToDouble(evt["qw"]));
                _homography.LastQuat = q;
                double nx, ny;
                if (_homography.Enabled && _homography.IsCalibrated && _homography.MapToScreenNormalized(q, 0.016, out nx, out ny, evt.ContainsKey("ts") ? Convert.ToInt64(evt["ts"]) : 0L, _cfg != null ? _cfg.MagicSensitivity : 1.0))
                {
                    MagicInputInjector.MoveAbsoluteNormalized(nx, ny);
                    if (_laserOn || _laser.IsSpotlightActive || _laser.IsInkActive) Dispatcher.BeginInvoke(new Action(delegate { _laser.UpdateOverlayCursorPosition(); }));
                }
                return;
            }
            if (kind == "move")
            {
                double dx = evt.ContainsKey("dx") ? Convert.ToDouble(evt["dx"]) : 0.0;
                double dy = evt.ContainsKey("dy") ? Convert.ToDouble(evt["dy"]) : 0.0;
                MagicInputInjector.MoveRelative(dx, dy, _cfg.MagicSensitivity);
                if (_laserOn) Dispatcher.BeginInvoke(new Action(delegate { _laser.SetLaserState(true); }));
            }
            else if (kind == "click")
            {
                _homography.TriggerClickFreeze();
                string btn = evt.ContainsKey("button") ? Convert.ToString(evt["button"]) : "left";
                string act = evt.ContainsKey("action") ? Convert.ToString(evt["action"]) : "click";
                MagicInputInjector.MouseButton(btn, act);
            }
            else if (kind == "scroll")
            {
                int dy = evt.ContainsKey("dy") ? Convert.ToInt32(evt["dy"]) : 0;
                int dx = evt.ContainsKey("dx") ? Convert.ToInt32(evt["dx"]) : 0;
                MagicInputInjector.MouseScroll(dy, dx);
            }
            else if (kind == "shortcut")
            {
                string name = evt.ContainsKey("name") ? Convert.ToString(evt["name"]) : "";
                MagicInputInjector.SendShortcut(name);
                Dispatcher.BeginInvoke(new Action(delegate { _txtLastEvt.Text = "Key: " + name; }));
            }
            else if (kind == "text")
            {
                string text = evt.ContainsKey("text") ? Convert.ToString(evt["text"]) : "";
                MagicInputInjector.InjectUnicodeText(text);
                Dispatcher.BeginInvoke(new Action(delegate { _txtLastEvt.Text = "Typed " + text.Length + " char(s)"; }));
            }
            else if (kind == "laser")
            {
                bool on = evt.ContainsKey("active") && Convert.ToBoolean(evt["active"]);
                _laserOn = on;
                Dispatcher.BeginInvoke(new Action(delegate { _laser.SetLaserState(on); }));
            }
        }
    }
}
