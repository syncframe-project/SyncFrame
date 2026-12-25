using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using SyncFrame.Core.Adb;
using SyncFrame.Core.Events;
using SyncFrame.Core.Models;
using SyncFrame.Core.Native;
using SyncFrame.Core.Scrcpy;
using SyncFrame.UI.Theme;

namespace SyncFrame.UI.Windows
{
    public class WebcamControlBar : Window
    {
        private readonly string _appVersion;
        private readonly string _baseDir;
        private readonly string _cfgPath;
        private readonly AppConfig _cfg;
        private readonly string _target;
        private readonly DeviceCapabilities _dev;
        private readonly ScrcpyCapabilities _scCaps;
        private readonly SessionFsm _fsm;
        private readonly AdbRunner _adb;
        private readonly ScrcpySessionManager _sc;
        private ThemeTokens _t;
        private Action<ChromaticPaletteEventArgs> _chromaticHandler;
        private volatile bool _isClosed = false;
        private readonly Button _btnStandby;
        private readonly Button _btnObsAuto;
        private readonly Button _btnFacing;
        private readonly Button _btnSize;
        private readonly Button _btnFps;
        private readonly Button _btnRec;
        private readonly Button _btnClean;
        private readonly Button _btnPin;
        private readonly TextBlock _txtToast;
        private readonly DispatcherTimer _watchTimer;
        private bool _pinned = false;
        private bool _inStandby = false;
        private bool _recordingVideo = false;
        private DateTime _recStart = DateTime.MinValue;
        private string _activeRecPath = "";
        private int _obsPollTick = 0;
        private int _iconApplied = 0;
        private volatile bool _restartingCam = false;
        private readonly string _camSaveDir;

        public string NextAction { get; private set; }

        public WebcamControlBar(
            string appVersion,
            string baseDir,
            string cfgPath,
            AppConfig cfg,
            string target,
            DeviceCapabilities dev,
            ScrcpyCapabilities scCaps,
            SessionFsm fsm,
            AdbRunner adb,
            ScrcpySessionManager sc)
        {
            _appVersion = appVersion;
            _baseDir = baseDir;
            _cfgPath = cfgPath;
            _cfg = cfg;
            _target = target;
            _dev = dev;
            _scCaps = scCaps;
            _fsm = fsm;
            _adb = adb;
            _sc = sc;
            _t = ThemeTokens.FromConfig(cfg);
            _camSaveDir = Path.Combine(Win32Native.GetVideosPath(), "SyncFrameCamera");
            NextAction = "Exit";

            bool fa = (cfg.Lang == "FA");
            Title = "SyncFrame Webcam Controls";
            SizeToContent = SizeToContent.WidthAndHeight;
            WindowStartupLocation = WindowStartupLocation.Manual;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            Topmost = true;
            ShowInTaskbar = false;
            FontFamily = new FontFamily("Segoe UI, Tahoma");

            Rect wa = SystemParameters.WorkArea;
            Left = wa.Left + (wa.Width - 710) / 2.0;
            Top = wa.Top + 16;

            StackPanel outer = new StackPanel();
            StackPanel row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

            // 1-Click Camera Standby / Wake (Zero Battery Drain when idle!)
            _btnStandby = UiFactory.CreatePillButton("", _t.PrimaryCont, _t.OnPrimaryCont, 28, 10, 9.4);
            _btnStandby.Margin = new Thickness(0, 0, 5, 0);
            _btnStandby.ToolTip = fa ? "خواباندن/روشن کردن دوربین گوشی برای صرفه‌جویی باتری در حالت بیکار" : "Pause / Wake Phone Camera Sensor (Zero Battery Drain in Standby)";
            _btnStandby.Click += delegate { SetStandby(!_inStandby, false); };
            row.Children.Add(_btnStandby);

            // Smart OBS Auto-Wake / Auto-Standby toggle
            _btnObsAuto = UiFactory.CreatePillButton("OBS Auto", _cfg.WebcamObsAuto ? _t.Primary : _t.SurfaceHigh, _cfg.WebcamObsAuto ? _t.OnPrimary : _t.OnSurfaceVar, 28, 10, 9.2);
            _btnObsAuto.Margin = new Thickness(0, 0, 6, 0);
            _btnObsAuto.ToolTip = fa ? "روشن خودکار دوربین هنگام اجرای OBS و خواب خودکار پس از بستن OBS" : "Auto-Wake Camera when OBS Studio runs & Auto-Standby when OBS closes";
            _btnObsAuto.Click += delegate
            {
                _cfg.WebcamObsAuto = !_cfg.WebcamObsAuto;
                ConfigStore.SaveAtomic(_cfgPath, _cfg);
                RefreshLabels();
                if (_cfg.WebcamObsAuto) EvaluateObsAutoState();
            };
            row.Children.Add(_btnObsAuto);

            // 3 Dropdowns: Facing, Resolution, FPS
            _btnFacing = UiFactory.CreatePillButton("", _t.SurfaceHigh, _t.OnSurface, 28, 10, 9.5);
            _btnFacing.Margin = new Thickness(0, 0, 4, 0);
            _btnFacing.Click += delegate { OpenFacingDropdown(); };
            row.Children.Add(_btnFacing);

            _btnSize = UiFactory.CreatePillButton("", _t.SurfaceHigh, _t.OnSurface, 28, 10, 9.5);
            _btnSize.Margin = new Thickness(0, 0, 4, 0);
            _btnSize.Click += delegate { OpenResolutionDropdown(); };
            row.Children.Add(_btnSize);

            _btnFps = UiFactory.CreatePillButton("", _t.SurfaceHigh, _t.OnSurface, 28, 10, 9.5);
            _btnFps.Margin = new Thickness(0, 0, 7, 0);
            _btnFps.Click += delegate { OpenFpsDropdown(); };
            row.Children.Add(_btnFps);

            // 1-Click Photo + Direct Video Rec + Open Folder
            Button bPhoto = UiFactory.CreateIconButton("Shot", 14, _t.OkGreen, _t.SurfaceHigh, 28, fa ? "عکاسی فوری (ذخیره در سیستم + کلیپ‌بورد)" : "1-Click Photo Capture (Save PNG + Clipboard)");
            bPhoto.Margin = new Thickness(0, 0, 4, 0);
            bPhoto.Click += delegate { CaptureWebcamPhoto(); };
            row.Children.Add(bPhoto);

            _btnRec = UiFactory.CreatePillButton("⏺ " + (fa ? "ضبط" : "REC"), _t.SurfaceHigh, _t.OnSurface, 28, 10, 9.3);
            _btnRec.Margin = new Thickness(0, 0, 4, 0);
            _btnRec.ToolTip = fa ? "شروع / توقف فیلم‌برداری مستقیم روی سیستم" : "Start / Stop Direct Video Recording to PC";
            _btnRec.Click += delegate { ToggleCameraVideoRecording(); };
            row.Children.Add(_btnRec);

            Button bOpenDir = UiFactory.CreateIconButton("Folder", 13, _t.Primary, "Transparent", 28, fa ? "پوشه عکس‌ها و فیلم‌ها" : "Open SyncFrameCamera Folder");
            bOpenDir.Click += delegate { try { if (!Directory.Exists(_camSaveDir)) Directory.CreateDirectory(_camSaveDir); Process.Start("explorer.exe", _camSaveDir); } catch { } };
            row.Children.Add(bOpenDir);

            _btnClean = UiFactory.CreateIconButton("Expand", 13, _cfg.WebcamBorderless ? _t.OnPrimaryCont : _t.OnSurfaceVar, _cfg.WebcamBorderless ? _t.PrimaryCont : "Transparent", 28, fa ? "کپچر بدون حاشیه (آماده OBS)" : "Clean Borderless Capture (OBS Ready)");
            _btnClean.Click += delegate
            {
                _cfg.WebcamBorderless = !_cfg.WebcamBorderless;
                _btnClean.Background = ThemeTokens.BrushOf(_cfg.WebcamBorderless ? _t.PrimaryCont : "Transparent");
                _btnClean.Content = VectorIcons.Create("Expand", 13, _cfg.WebcamBorderless ? _t.OnPrimaryCont : _t.OnSurfaceVar);
                if (!_inStandby) RestartWebcam("");
            };
            row.Children.Add(_btnClean);

            Button bObsGuide = UiFactory.CreateIconButton("Globe", 13, _t.Primary, "Transparent", 28, fa ? "راهنمای OBS Virtual Camera" : "OBS Virtual Camera Guide");
            bObsGuide.Click += delegate { MessageBox.Show(AppStrings.Get(_cfg.Lang, "ObsCamGuide"), "SyncFrame Virtual Camera Guide", MessageBoxButton.OK, MessageBoxImage.Information); };
            row.Children.Add(bObsGuide);

            _btnPin = UiFactory.CreateIconButton("Pin", 13, _t.OnSurfaceVar, "Transparent", 28, fa ? "سنجاق روی صفحه" : "Pin on Top");
            _btnPin.Click += delegate
            {
                _pinned = !_pinned;
                IntPtr h = _sc.MainWindowHandle;
                if (h != IntPtr.Zero) Win32Native.SetTopmost(h, _pinned);
                _btnPin.Background = ThemeTokens.BrushOf(_pinned ? _t.PrimaryCont : "Transparent");
                _btnPin.Content = VectorIcons.Create("Pin", 13, _pinned ? _t.OnPrimaryCont : _t.OnSurfaceVar);
            };
            row.Children.Add(_btnPin);

            Button bBug = UiFactory.CreateIconButton("Debug", 13, _t.WarnAmber, "Transparent", 28, fa ? "گزارش باگ" : "Bug Report");
            bBug.Click += delegate { new BugReporterWindow(_appVersion, _baseDir, "Webcam", _cfg, _dev, _scCaps, _fsm, _adb, _sc).ShowDialog(); };
            row.Children.Add(bBug);

            Button bBack = UiFactory.CreateIconButton("Refresh", 13, _t.OnSurface, "Transparent", 28, fa ? "بازگشت به لانچر" : "Back to Launcher");
            bBack.Click += delegate { NextAction = "Reconnect"; _sc.Stop(true); Close(); };
            row.Children.Add(bBack);

            Button bClose = UiFactory.CreateIconButton("Close", 11, _t.OnErrCont, _t.ErrCont, 28, fa ? "بستن" : "Exit");
            bClose.Margin = new Thickness(4, 0, 0, 0);
            bClose.Click += delegate { NextAction = "Exit"; _sc.Stop(true); Close(); };
            row.Children.Add(bClose);

            outer.Children.Add(row);

            _txtToast = new TextBlock { Foreground = ThemeTokens.BrushOf(_t.OkGreen), FontSize = 9.2, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 3, 0, 0), Visibility = Visibility.Collapsed };
            outer.Children.Add(_txtToast);

            RefreshLabels();
            Content = UiFactory.CreateGlassShell(_t, new Thickness(10, 6, 10, 6), outer, 18.0, false);
            GlassWindowHelper.AttachGlass(this, cfg, 18.0);

            _watchTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(450) };
            _watchTimer.Tick += OnWatchTick;
            Loaded += delegate
            {
                _chromaticHandler = delegate(ChromaticPaletteEventArgs args)
                {
                    if (_isClosed || args == null || !_cfg.GlobalMusicColorSync) return;
                    _t = ThemeTokens.FromConfig(_cfg, args.PrimaryHex);
                    RefreshLabels();
                    if (_cfg.WebcamBorderless) { _btnClean.Background = ThemeTokens.BrushOf(_t.PrimaryCont); _btnClean.Content = VectorIcons.Create("Expand", 13, _t.OnPrimaryCont); }
                    if (_pinned) { _btnPin.Background = ThemeTokens.BrushOf(_t.PrimaryCont); _btnPin.Content = VectorIcons.Create("Pin", 13, _t.OnPrimaryCont); }
                    IntPtr ch = _sc.MainWindowHandle;
                    if (ch != IntPtr.Zero) Win32Native.ApplyLuminaWindowChrome(ch, args.PrimaryHex);
                };
                GlobalChromaticSyncService.PaletteChanged += _chromaticHandler;
                _watchTimer.Start();
                if (_cfg.WebcamObsAuto) EvaluateObsAutoState();
            };
            Closed += delegate
            {
                _isClosed = true;
                if (_chromaticHandler != null) GlobalChromaticSyncService.PaletteChanged -= _chromaticHandler;
                _watchTimer.Stop();
            };
        }

        private void OnWatchTick(object sender, EventArgs e)
        {
            if (_recordingVideo)
            {
                TimeSpan el = DateTime.Now - _recStart;
                _btnRec.Content = string.Format("⏹ {0:mm\\:ss}", el);
            }

            _obsPollTick++;
            if (_cfg.WebcamObsAuto && (_obsPollTick % 4) == 0)
            {
                EvaluateObsAutoState();
            }

            if (_inStandby) { _iconApplied = 0; return; }
            if (_iconApplied < 4) { IntPtr ch = _sc.MainWindowHandle; if (ch != IntPtr.Zero) { Win32Native.ApplyWindowIcon(ch, UiFactory.AppIconPath); _iconApplied++; } }

            WatchdogOutcome wd = _sc.PollWatchdog(_target);
            if (wd == WatchdogOutcome.UserClosed)
            {
                // Closing the preview window cleanly drops into Standby instead of killing the control bar!
                SetStandby(true, false);
            }
            else if (wd == WatchdogOutcome.Failed)
            {
                NextAction = "Reconnect";
                _watchTimer.Stop();
                Close();
            }
        }

        public static bool IsObsProcessRunning()
        {
            try
            {
                if (Process.GetProcessesByName("obs64").Length > 0) return true;
                if (Process.GetProcessesByName("obs32").Length > 0) return true;
                if (Process.GetProcessesByName("obs").Length > 0) return true;
            }
            catch { }
            return false;
        }

        private void EvaluateObsAutoState()
        {
            bool obsOn = IsObsProcessRunning();
            if (!obsOn && !_inStandby && !_recordingVideo)
            {
                SetStandby(true, true);
            }
            else if (obsOn && _inStandby)
            {
                SetStandby(false, true);
            }
        }

        private void SetStandby(bool standby, bool byObsAuto)
        {
            bool fa = (_cfg.Lang == "FA");
            if (standby)
            {
                if (_recordingVideo) ToggleCameraVideoRecording();
                _inStandby = true;
                _sc.Stop(true);
                RefreshLabels();
                ShowToast(byObsAuto
                    ? (fa ? "💤 OBS بسته است — دوربین گوشی برای حفظ باتری خاموش (Standby) شد" : "💤 OBS not running — Phone camera sleeping (Battery Saver)")
                    : (fa ? "💤 حالت خواب دوربین (مصرف باتری گوشی صفر شد)" : "💤 Camera Standby active (Phone sensor & encoder OFF)"));
            }
            else
            {
                _inStandby = false;
                RestartWebcam("");
                ShowToast(byObsAuto
                    ? (fa ? "🟢 OBS فعال شد — دوربین گوشی خودکار روشن شد!" : "🟢 OBS detected — Phone camera auto-woken!")
                    : (fa ? "🟢 دوربین گوشی روشن شد" : "🟢 Phone camera awake"));
            }
        }

        private void OpenFacingDropdown()
        {
            bool fa = (_cfg.Lang == "FA");
            List<UiFactory.DropdownChoice> items = new List<UiFactory.DropdownChoice>
            {
                new UiFactory.DropdownChoice { Value = "back",  Label = fa ? "دوربین عقب (Back)"  : "Back Camera",  Selected = (_cfg.WebcamFacing == "back") },
                new UiFactory.DropdownChoice { Value = "front", Label = fa ? "دوربین جلو (Front)" : "Front Camera", Selected = (_cfg.WebcamFacing == "front") }
            };
            UiFactory.ShowDropdownMenu(this, _btnFacing, _cfg, items, delegate(string val)
            {
                if (_cfg.WebcamFacing != val) { _cfg.WebcamFacing = val; if (!_inStandby) RestartWebcam(""); else { ConfigStore.SaveAtomic(_cfgPath, _cfg); RefreshLabels(); } }
            });
        }

        private void OpenResolutionDropdown()
        {
            List<UiFactory.DropdownChoice> items = new List<UiFactory.DropdownChoice>
            {
                new UiFactory.DropdownChoice { Value = "3840x2160", Label = "4K (3840×2160)",  Selected = (_cfg.WebcamSize == "3840x2160") },
                new UiFactory.DropdownChoice { Value = "2560x1440", Label = "2K (2560×1440)",  Selected = (_cfg.WebcamSize == "2560x1440") },
                new UiFactory.DropdownChoice { Value = "1920x1080", Label = "1080p (FHD)",     Selected = (_cfg.WebcamSize == "1920x1080") },
                new UiFactory.DropdownChoice { Value = "1280x720",  Label = "720p (HD)",       Selected = (_cfg.WebcamSize == "1280x720") },
                new UiFactory.DropdownChoice { Value = "Auto",      Label = "Auto (Native)",   Selected = (_cfg.WebcamSize == "Auto") }
            };
            UiFactory.ShowDropdownMenu(this, _btnSize, _cfg, items, delegate(string val)
            {
                if (_cfg.WebcamSize != val) { _cfg.WebcamSize = val; if (!_inStandby) RestartWebcam(""); else { ConfigStore.SaveAtomic(_cfgPath, _cfg); RefreshLabels(); } }
            });
        }

        private void OpenFpsDropdown()
        {
            List<UiFactory.DropdownChoice> items = new List<UiFactory.DropdownChoice>
            {
                new UiFactory.DropdownChoice { Value = "60", Label = "60 FPS (Smooth)", Selected = (_cfg.WebcamFps == 60) },
                new UiFactory.DropdownChoice { Value = "30", Label = "30 FPS (Standard)", Selected = (_cfg.WebcamFps == 30) },
                new UiFactory.DropdownChoice { Value = "24", Label = "24 FPS (Cinema)", Selected = (_cfg.WebcamFps == 24) }
            };
            UiFactory.ShowDropdownMenu(this, _btnFps, _cfg, items, delegate(string val)
            {
                int fps;
                if (int.TryParse(val, out fps) && _cfg.WebcamFps != fps) { _cfg.WebcamFps = fps; if (!_inStandby) RestartWebcam(""); else { ConfigStore.SaveAtomic(_cfgPath, _cfg); RefreshLabels(); } }
            });
        }

        private void CaptureWebcamPhoto()
        {
            if (_inStandby) { ShowToast(_cfg.Lang == "FA" ? "ابتدا دوربین را روشن کن" : "Wake camera from Standby first"); return; }
            IntPtr h = _sc.MainWindowHandle;
            if (h == IntPtr.Zero) { ShowToast(_cfg.Lang == "FA" ? "پنجره دوربین آماده نیست" : "Camera window not ready"); return; }
            byte[] png = Win32Native.CaptureWindowPngBytes(h);
            if (png == null || png.Length < 256) { ShowToast(_cfg.Lang == "FA" ? "خطا در ثبت عکس" : "Failed to capture photo"); return; }

            try
            {
                if (!Directory.Exists(_camSaveDir)) Directory.CreateDirectory(_camSaveDir);
                string fn = "Photo_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".png";
                File.WriteAllBytes(Path.Combine(_camSaveDir, fn), png);
                using (MemoryStream ms = new MemoryStream(png))
                {
                    BitmapImage bmp = new BitmapImage();
                    bmp.BeginInit(); bmp.CacheOption = BitmapCacheOption.OnLoad; bmp.StreamSource = ms; bmp.EndInit(); bmp.Freeze();
                    Clipboard.SetImage(bmp);
                }
                ShowToast((_cfg.Lang == "FA" ? "✓ عکس ذخیره و کپی شد: " : "✓ Photo saved & copied: ") + fn);
            }
            catch (Exception ex) { ShowToast("Error: " + ex.Message); }
        }

        private void ToggleCameraVideoRecording()
        {
            bool fa = (_cfg.Lang == "FA");
            if (_recordingVideo)
            {
                _recordingVideo = false;
                string savedName = Path.GetFileName(_activeRecPath);
                _activeRecPath = "";
                _btnRec.Background = ThemeTokens.BrushOf(_t.SurfaceHigh);
                _btnRec.Foreground = ThemeTokens.BrushOf(_t.OnSurface);
                _btnRec.Content = "⏺ " + (fa ? "ضبط" : "REC");
                if (!_inStandby) RestartWebcam("");
                ShowToast((fa ? "✓ ویدیو ذخیره شد: " : "✓ Video saved: ") + savedName);
            }
            else
            {
                _inStandby = false;
                if (!Directory.Exists(_camSaveDir)) Directory.CreateDirectory(_camSaveDir);
                _activeRecPath = Path.Combine(_camSaveDir, "Video_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".mkv");
                _recordingVideo = true;
                _recStart = DateTime.Now;
                _btnRec.Background = ThemeTokens.BrushOf(_t.ErrCont);
                _btnRec.Foreground = ThemeTokens.BrushOf(_t.OnErrCont);
                RestartWebcam(_activeRecPath);
                ShowToast(fa ? "⏺ در حال ضبط مستقیم ویدیو روی سیستم..." : "⏺ Recording camera video directly to PC...");
            }
        }

        private void ShowToast(string msg)
        {
            _txtToast.Text = msg;
            _txtToast.Visibility = Visibility.Visible;
            GlassWindowHelper.RefreshClip(this, 18.0);
        }

        private void RefreshLabels()
        {
            bool fa = (_cfg.Lang == "FA");
            _btnStandby.Content = _inStandby ? (fa ? "▶ روشن کردن" : "▶ Wake Cam") : (fa ? "💤 خواب دوربین" : "⏸ Standby");
            _btnStandby.Background = ThemeTokens.BrushOf(_inStandby ? _t.OkGreen : _t.PrimaryCont);
            _btnStandby.Foreground = ThemeTokens.BrushOf(_inStandby ? "#FF0B0E16" : _t.OnPrimaryCont);

            _btnObsAuto.Background = ThemeTokens.BrushOf(_cfg.WebcamObsAuto ? _t.Primary : _t.SurfaceHigh);
            _btnObsAuto.Foreground = ThemeTokens.BrushOf(_cfg.WebcamObsAuto ? _t.OnPrimary : _t.OnSurfaceVar);
            _btnObsAuto.Content = _cfg.WebcamObsAuto ? "✓ OBS Auto" : "OBS Auto";

            _btnFacing.Content = ((_cfg.WebcamFacing == "front") ? (fa ? "جلو" : "Front") : (fa ? "عقب" : "Back")) + " ▾";
            string sz = _cfg.WebcamSize == "3840x2160" ? "4K" : (_cfg.WebcamSize == "2560x1440" ? "2K" : (_cfg.WebcamSize == "1920x1080" ? "1080p" : (_cfg.WebcamSize == "1280x720" ? "720p" : "Auto")));
            _btnSize.Content = sz + " ▾";
            _btnFps.Content = _cfg.WebcamFps + " FPS ▾";
        }

        private void RestartWebcam(string recordFile)
        {
            if (_restartingCam) return;
            _restartingCam = true;
            ConfigStore.SaveAtomic(_cfgPath, _cfg);
            RefreshLabels();
            ScrcpyLaunchPlan plan = _sc.BuildWebcamPlan(_target, _cfg, _dev, recordFile);
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                try { _sc.Launch(plan, true); }
                finally { _restartingCam = false; }
            });
        }
    }
}
