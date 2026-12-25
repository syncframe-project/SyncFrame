using System;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using SyncFrame.Core.Adb;
using SyncFrame.Core.Device;
using SyncFrame.Core.Events;
using SyncFrame.Core.Models;
using SyncFrame.Core.Native;
using SyncFrame.Core.Scrcpy;
using SyncFrame.UI.Theme;

namespace SyncFrame.UI.Windows
{
    public class MirrorDockWindow : Window
    {
        private readonly string _appVersion;
        private readonly string _baseDir;
        private readonly string _cfgPath;
        private readonly AppConfig _cfg;
        private readonly string _target;
        private readonly string _modeName;
        private readonly DeviceCapabilities _dev;
        private readonly ScrcpyCapabilities _scCaps;
        private readonly SessionFsm _fsm;
        private readonly AdbRunner _adb;
        private readonly DisplayPowerService _power;
        private readonly ScrcpySessionManager _sc;
        private ThemeTokens _t;
        private Action<ChromaticPaletteEventArgs> _chromaticHandler;
        private readonly SyncFrame.Services.AdbFileSyncService _fileSvc;
        private readonly SyncFrame.Services.NotificationService _notifSvc;
        private readonly DispatcherTimer _notifTimer;
        private volatile bool _notifPollBusy = false;
        private volatile bool _isClosed = false;
        private int _iconAppliedForHwnd = 0;

        private readonly StackPanel _btnStrip;
        private readonly Button _btnRec;
        private readonly Button _btnPin;
        private readonly DispatcherTimer _dockTimer;
        private IntPtr _scHwnd = IntPtr.Zero;
        private bool _pinned = false;
        private string _edge = "Right";
        private int _watchTicks = 0;

        public string NextAction { get; private set; }

        public MirrorDockWindow(
            string appVersion,
            string baseDir,
            string cfgPath,
            AppConfig cfg,
            string target,
            string modeName,
            DeviceCapabilities dev,
            ScrcpyCapabilities scCaps,
            SessionFsm fsm,
            AdbRunner adb,
            DisplayPowerService power,
            ScrcpySessionManager sc)
        {
            _appVersion = appVersion;
            _baseDir = baseDir;
            _cfgPath = cfgPath;
            _cfg = cfg;
            _target = target;
            _modeName = modeName;
            _dev = dev;
            _scCaps = scCaps;
            _fsm = fsm;
            _adb = adb;
            _power = power;
            _sc = sc;
            _t = ThemeTokens.FromConfig(cfg);
            _fileSvc = new SyncFrame.Services.AdbFileSyncService(adb);
            _notifSvc = new SyncFrame.Services.NotificationService(adb);
            _edge = string.IsNullOrEmpty(cfg.MirrorDockEdge) ? "Right" : cfg.MirrorDockEdge;
            NextAction = "Exit";

            bool fa = (cfg.Lang == "FA");
            Title = "SyncFrame " + modeName + " Dock";
            SizeToContent = SizeToContent.WidthAndHeight;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            AllowDrop = true;
            Topmost = true;
            ShowInTaskbar = false;
            FontFamily = new FontFamily("Segoe UI, Tahoma");

            _btnStrip = new StackPanel { Orientation = IsHorizontalEdge() ? Orientation.Horizontal : Orientation.Vertical };

            AddDockBtn("Bell", _t.OnSurface, fa ? "باز کردن پنل نوتیفیکیشن (F5)" : "Expand Notifications (F5)", delegate { _adb.RunShellAsync(_target, "cmd statusbar expand-notifications"); });
            AddDockBtn("Sliders", _t.OnSurface, fa ? "تنظیمات سریع گوشی (F6)" : "Expand Quick Settings (F6)", delegate { _adb.RunShellAsync(_target, "cmd statusbar expand-settings"); });

            AddSeparator();

            AddDockBtn("ScreenOff", _t.OnSurface, fa ? "خاموش کردن صفحه گوشی با حفظ کامل لمس و موس (Alt+O)" : "Turn Phone Screen Off (Keep Full Mouse/Touch Control — Alt+O)", delegate { if (_scHwnd != IntPtr.Zero) Win32Native.SendAltKey(_scHwnd, 0x4F); });
            AddDockBtn("ScreenOn", _t.OnSurface, fa ? "روشن کردن صفحه گوشی (Alt+Shift+O)" : "Turn Phone Screen On (Alt+Shift+O)", delegate { if (_scHwnd != IntPtr.Zero) Win32Native.SendAltShiftKey(_scHwnd, 0x4F); });
            AddDockBtn("Back", _t.OnSurface, fa ? "بازگشت (Esc)" : "Back (Esc)", delegate { _adb.RunShellAsync(_target, "input keyevent 4"); });
            AddDockBtn("Home", _t.OnSurface, fa ? "صفحه اصلی" : "Home", delegate { _adb.RunShellAsync(_target, "input keyevent 3"); });
            AddDockBtn("Recents", _t.OnSurface, fa ? "برنامه‌های اخیر" : "Recents", delegate { _adb.RunShellAsync(_target, "input keyevent 187"); });
            AddDockBtn("Rotate", _t.OnSurface, fa ? "چرخش صفحه" : "Rotate Display", delegate { _adb.RunShellAsync(_target, "cmd window set-user-rotation free; input keyevent 187; input keyevent 4"); });

            AddSeparator();

            AddDockBtn("Folder", _t.Primary, fa ? "فایل‌منیجر (یا فایل/پوشه/APK را روی داک بکش و رها کن!)" : "File Explorer (or Drag & Drop Files / Folders / APK here!)", delegate { new FileExplorerWindow(_cfg, _target, _fileSvc).Show(); });
            AddDockBtn("Clipboard", _t.Primary, fa ? "ارسال کلیپ‌بورد ویندوز به گوشی (Paste)" : "Send Windows Clipboard to Phone (Ctrl+V)", delegate { if (_scHwnd != IntPtr.Zero) Win32Native.SendCtrlV(_scHwnd); });
            AddDockBtn("Shot", _t.Primary, fa ? "اسکرین‌شات فوری به کلیپ‌بورد" : "1-Click Screenshot to Clipboard", delegate { CaptureToClipboard(); });
            _btnRec = AddDockBtn("Record", _t.OnSurface, fa ? "شروع / توقف ضبط MKV" : "Start / Stop MKV Recording", delegate { ToggleRecording(); });
            AddDockBtn("Camera", _t.Primary, fa ? "تغییر به حالت وب‌کم گوشی" : "Switch to Phone Webcam Mode", delegate { SwitchMode("Webcam"); });
            AddDockBtn("Magnet", _t.OnSurface, fa ? "تغییر لبه مگنتیک داک (چپ/راست/بالا/پایین)" : "Cycle Magnetic Dock Edge (Left/Right/Top/Bottom)", delegate { CycleEdge(); });
            _btnPin = AddDockBtn("Pin", _t.OnSurfaceVar, fa ? "سنجاق روی همه پنجره‌ها" : "Always on Top", delegate { TogglePin(); });
            AddDockBtn("Expand", _t.OnSurface, fa ? "تمام‌صفحه (Alt+F)" : "Fullscreen (Alt+F)", delegate { if (_scHwnd != IntPtr.Zero) Win32Native.SendAltKey(_scHwnd, 0x46); });
            AddDockBtn("Debug", _t.WarnAmber, fa ? "گزارش سریع مشکل + لاگ امن" : "Quick Bug Report + Safe Logs", delegate { OpenBugReporter(); });

            AddSeparator();

            AddDockBtn("Refresh", _t.OnSurface, fa ? "بازگشت به لانچر اصلی" : "Back to Launcher", delegate { SwitchMode("Reconnect"); });
            Button bExit = UiFactory.CreateIconButton("Close", 12, _t.OnErrCont, _t.ErrCont, 30, fa ? "بستن نشست" : "Close Session");
            bExit.Margin = new Thickness(2);
            bExit.Click += delegate { NextAction = "Exit"; _sc.Stop(true); Close(); };
            _btnStrip.Children.Add(bExit);

            Content = UiFactory.CreateGlassShell(_t, new Thickness(5), _btnStrip, 16.0, false);
            GlassWindowHelper.AttachGlass(this, cfg, 16.0);

            PreviewDragEnter += delegate(object s, DragEventArgs e)
            {
                e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
                e.Handled = true;
            };
            PreviewDragOver += delegate(object s, DragEventArgs e)
            {
                e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
                e.Handled = true;
            };
            PreviewDrop += delegate(object s, DragEventArgs e)
            {
                if (e.Data.GetDataPresent(DataFormats.FileDrop))
                {
                    e.Handled = true;
                    string[] files = e.Data.GetData(DataFormats.FileDrop) as string[];
                    if (files != null && files.Length > 0) new TransferProgressWindow(_cfg, _target, _fileSvc, files, "/sdcard/Download").Show();
                }
            };
            KeyDown += OnDockKeyDown;

            _dockTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(35) };
            _dockTimer.Tick += OnDockTick;

            _notifTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4.5) };
            _notifTimer.Tick += delegate
            {
                if (!_cfg.WinNotifBridge || _notifPollBusy || _isClosed) return;
                _notifPollBusy = true;
                ThreadPool.QueueUserWorkItem(delegate
                {
                    try { SyncFrame.Services.WindowsNotificationBridge.PublishBatch(_notifSvc.PollActive(_target)); }
                    catch { }
                    finally { _notifPollBusy = false; }
                });
            };

            Loaded += delegate
            {
                InvalidateMeasure(); UpdateLayout(); GlassWindowHelper.RefreshClip(this, 16.0);
                _chromaticHandler = delegate(ChromaticPaletteEventArgs args)
                {
                    if (_isClosed || args == null || !_cfg.GlobalMusicColorSync) return;
                    _t = ThemeTokens.FromConfig(_cfg, args.PrimaryHex);
                    if (_scHwnd != IntPtr.Zero) Win32Native.ApplyLuminaWindowChrome(_scHwnd, args.PrimaryHex);
                    if (_pinned) { _btnPin.Background = ThemeTokens.BrushOf(_t.PrimaryCont); _btnPin.Content = VectorIcons.Create("Pin", 14, _t.OnPrimaryCont); }
                };
                GlobalChromaticSyncService.PaletteChanged += _chromaticHandler;
                _dockTimer.Start(); _notifTimer.Start();
            };
            Closed += delegate
            {
                _isClosed = true;
                if (_chromaticHandler != null) GlobalChromaticSyncService.PaletteChanged -= _chromaticHandler;
                _dockTimer.Stop();
                _notifTimer.Stop();
            };
        }

        private bool IsHorizontalEdge() { return _edge == "Top" || _edge == "Bottom"; }

        private Button AddDockBtn(string icon, string strokeHex, string tip, Action onClick)
        {
            Button b = UiFactory.CreateIconButton(icon, 14, strokeHex, "Transparent", 30, tip);
            b.Margin = new Thickness(2);
            b.Click += delegate { if (onClick != null) onClick(); };
            _btnStrip.Children.Add(b);
            return b;
        }

        private void AddSeparator()
        {
            Border sep = new Border
            {
                Background = ThemeTokens.BrushOf(_t.WinBorder2),
                Opacity = 0.45,
                Width = IsHorizontalEdge() ? 1 : 20,
                Height = IsHorizontalEdge() ? 20 : 1,
                Margin = new Thickness(3)
            };
            _btnStrip.Children.Add(sep);
        }

        private void OnDockKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape) { e.Handled = true; _adb.RunShellAsync(_target, "input keyevent 4"); }
            else if (e.Key == Key.F5) { e.Handled = true; _adb.RunShellAsync(_target, "cmd statusbar expand-notifications"); }
            else if (e.Key == Key.F6) { e.Handled = true; _adb.RunShellAsync(_target, "cmd statusbar expand-settings"); }
            else if (e.Key == Key.F11) { e.Handled = true; if (_scHwnd != IntPtr.Zero) Win32Native.SendAltKey(_scHwnd, 0x46); }
        }

        private void OnDockTick(object sender, EventArgs e)
        {
            _watchTicks++;
            if ((_watchTicks % 10) == 0)
            {
                WatchdogOutcome wd = _sc.PollWatchdog(_target);
                if (wd == WatchdogOutcome.UserClosed || wd == WatchdogOutcome.Failed)
                {
                    NextAction = "Reconnect";
                    _dockTimer.Stop();
                    Close();
                    return;
                }
                if (wd == WatchdogOutcome.Recovered) _scHwnd = IntPtr.Zero;
            }

            if (_scHwnd == IntPtr.Zero || !Win32Native.IsWindow(_scHwnd))
            {
                _scHwnd = _sc.MainWindowHandle;
                if (_scHwnd == IntPtr.Zero) return;
                _iconAppliedForHwnd = 0;
                Win32Native.ApplyWindowIcon(_scHwnd, UiFactory.AppIconPath);
                if (_pinned) Win32Native.SetTopmost(_scHwnd, true);
            }
            if (_iconAppliedForHwnd < 4 && (_watchTicks % 15) == 0)
            {
                Win32Native.ApplyWindowIcon(_scHwnd, UiFactory.AppIconPath);
                _iconAppliedForHwnd++;
            }

            if (Win32Native.IsIconic(_scHwnd) || !Win32Native.IsWindowVisible(_scHwnd))
            {
                if (Visibility == Visibility.Visible) Visibility = Visibility.Hidden;
                return;
            }
            if (Visibility != Visibility.Visible) Visibility = Visibility.Visible;

            Win32Native.RECT r;
            if (!Win32Native.GetWindowRect(_scHwnd, out r)) return;

            PresentationSource src = PresentationSource.FromVisual(this);
            double dx = (src != null && src.CompositionTarget != null) ? src.CompositionTarget.TransformFromDevice.M11 : 1.0;
            double dy = (src != null && src.CompositionTarget != null) ? src.CompositionTarget.TransformFromDevice.M22 : 1.0;

            double sl = r.Left * dx;
            double st = r.Top * dy;
            double sr = r.Right * dx;
            double sb = r.Bottom * dy;
            double sw = Math.Max(100, sr - sl);
            double sh = Math.Max(100, sb - st);

            Rect wa = SystemParameters.WorkArea;
            double targetX = Left;
            double targetY = Top;

            if (_edge == "Right")
            {
                targetX = sr + 6;
                if (targetX + ActualWidth > wa.Right) targetX = sl - ActualWidth - 6;
                targetY = st + ((sh - ActualHeight) / 2.0);
            }
            else if (_edge == "Left")
            {
                targetX = sl - ActualWidth - 6;
                if (targetX < wa.Left) targetX = sr + 6;
                targetY = st + ((sh - ActualHeight) / 2.0);
            }
            else if (_edge == "Top")
            {
                targetX = sl + ((sw - ActualWidth) / 2.0);
                targetY = st - ActualHeight - 6;
                if (targetY < wa.Top) targetY = sb + 6;
            }
            else
            {
                targetX = sl + ((sw - ActualWidth) / 2.0);
                targetY = sb + 6;
                if (targetY + ActualHeight > wa.Bottom) targetY = st - ActualHeight - 6;
            }

            targetX = Math.Max(wa.Left + 4, Math.Min(wa.Right - ActualWidth - 4, targetX));
            targetY = Math.Max(wa.Top + 4, Math.Min(wa.Bottom - ActualHeight - 4, targetY));

            if (Math.Abs(Left - targetX) > 1.5) Left = targetX;
            if (Math.Abs(Top - targetY) > 1.5) Top = targetY;
        }

        private void CycleEdge()
        {
            if (_edge == "Right") _edge = "Left";
            else if (_edge == "Left") _edge = "Top";
            else if (_edge == "Top") _edge = "Bottom";
            else _edge = "Right";

            _cfg.MirrorDockEdge = _edge;
            ConfigStore.SaveAtomic(_cfgPath, _cfg);

            bool horiz = IsHorizontalEdge();
            _btnStrip.Orientation = horiz ? Orientation.Horizontal : Orientation.Vertical;
            for (int i = 0; i < _btnStrip.Children.Count; i++)
            {
                Border sep = _btnStrip.Children[i] as Border;
                if (sep != null) { sep.Width = horiz ? 1 : 20; sep.Height = horiz ? 20 : 1; }
            }
            GlassWindowHelper.RefreshClip(this, 16.0);
        }

        private void TogglePin()
        {
            _pinned = !_pinned;
            Topmost = true;
            if (_scHwnd != IntPtr.Zero) Win32Native.SetTopmost(_scHwnd, _pinned);
            _btnPin.Background = ThemeTokens.BrushOf(_pinned ? _t.PrimaryCont : "Transparent");
            _btnPin.Content = VectorIcons.Create("Pin", 14, _pinned ? _t.OnPrimaryCont : _t.OnSurfaceVar);
        }

        private void CaptureToClipboard()
        {
            ThreadPool.QueueUserWorkItem(delegate
            {
                byte[] png = _adb.CaptureScreenshotBytes(_target);
                if (png != null && png.Length > 512)
                {
                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        try
                        {
                            using (MemoryStream ms = new MemoryStream(png))
                            {
                                BitmapImage bmp = new BitmapImage();
                                bmp.BeginInit();
                                bmp.CacheOption = BitmapCacheOption.OnLoad;
                                bmp.StreamSource = ms;
                                bmp.EndInit();
                                bmp.Freeze();
                                Clipboard.SetImage(bmp);
                            }
                        }
                        catch { }
                    }));
                }
            });
        }

        private void ToggleRecording()
        {
            if (_sc.IsRecording)
            {
                _sc.StopRecording();
                _btnRec.Background = Brushes.Transparent;
                _btnRec.Content = VectorIcons.Create("Record", 14, _t.OnSurface);
            }
            else
            {
                string f;
                if (_sc.StartRecording(_target, out f))
                {
                    _btnRec.Background = ThemeTokens.BrushOf(_t.ErrCont);
                    _btnRec.Content = VectorIcons.Create("Record", 14, _t.OnErrCont);
                }
            }
        }

        private void SwitchMode(string mode)
        {
            NextAction = mode;
            _sc.Stop(true);
            Close();
        }

        private void OpenBugReporter()
        {
            BugReporterWindow br = new BugReporterWindow(_appVersion, _baseDir, _modeName, _cfg, _dev, _scCaps, _fsm, _adb, _sc);
            br.ShowDialog();
        }
    }
}
