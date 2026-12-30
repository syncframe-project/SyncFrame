using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using SyncFrame.Audio;
using SyncFrame.Core.Models;
using SyncFrame.Core.Native;
using SyncFrame.Services;
using SyncFrame.UI.Theme;
using WinShapes = System.Windows.Shapes;

namespace SyncFrame.UI.Dex
{
    public class DexDynamicHubCallbacks
    {
        public Action ToggleExpanded;
        public Action MediaPrev;
        public Action MediaPlayPause;
        public Action MediaNext;
        public Action<long> MediaSeekMs;
        public Action<int> StepVolume;
        public Action ToggleLyrics;
        public Action OpenAudioStudio;
        public Action TakeScreenshot;
        public Action PullClipboard;
        public Action PushClipboard;
        public Action OpenFiles;
        public Action ToggleScreenOff;
        public Action ToggleDnd;
        public Action<string, string> LaunchApp;
        public Action<string> FocusOpenApp;
        public Action<string, string> CloseOpenApp;
        public Action<string> AnswerCall;
        public Action DeclineCall;
        public Action<string, string, Point> OpenAppContextMenu;
        public Action<string> DialPhoneNumber;
        public Action StartDocScan;
        public Action TogglePrivacyShield;
    }

    /// <summary>
    /// Lumina Frame Omnipotent Smart Center Dynamic Island (v0.1.1 — Phase 5 Final Polish):
    /// - LEFT DROPLET: Liquid water-droplet Cover Art circle that detaches smoothly to the LEFT when a notification
    ///   arrives during active music playback (click it to open the Dynamic Command Hub!).
    /// - CENTER CAPSULE: Ultra-thin 7-bar Lumina Gradient Spectrum Visualizer aligned on the RIGHT, Mouse-Wheel PC
    ///   Stream Volume HUD, live Media Controls, and Click-to-Expand Command Hub with live SeekBar & Play/Pause sync.
    /// - RIGHT BUBBLE: Active App Circle that morphs IN-PLACE horizontally into a glass capsule of all open apps on hover!
    /// </summary>
    public class DexDynamicCenter : IDisposable
    {
        private readonly AppConfig _cfg;
        private ThemeTokens _t;
        private readonly string _deviceLabel;
        private readonly DexAppIconService _iconSvc;
        private readonly DexDynamicHubCallbacks _cb;

        private readonly StackPanel _container;

        // LEFT LIQUID WATER-DROPLET MUSIC COVER (separates smoothly on notification during music!)
        private readonly Grid _musicDropletHost;
        private readonly Border _musicDropletCircle;
        private readonly Border _musicDropletDot;

        private readonly Border _pill;
        private readonly Grid _contentHost;
        private readonly Border _coverBox;
        private readonly Border _statusDot;

        // Ultra-thin 7-Bar Lumina Gradient Spectrum Visualizer (RIGHT-aligned!)
        private readonly StackPanel _eqHost;
        private readonly Grid _transferRingHost;
        private readonly WinShapes.Path _transferArcPath;
        private readonly TextBlock _transferArrowTxt;
        private bool _transferRingActive = false;
        private DateTime _transferDoneUntilUtc = DateTime.MinValue;
        private readonly Border[] _eqBars = new Border[7];
        private readonly DispatcherTimer _vizTimer;
        private static readonly double[] VizWeights = new double[] { 0.54, 0.78, 0.94, 1.0, 0.92, 0.76, 0.52 };
        private static readonly double[] VizFreqs = new double[] { 1.38, 1.88, 1.18, 2.12, 1.56, 1.96, 1.28 };
        private double _vizPhase = 0.0;
        private double _vizBurst = 0.0;

        // Inline Volume HUD Bar (Mouse-Wheel Scroll!)
        private readonly StackPanel _volHudBox;
        private readonly TextBlock _volHudPct;
        private readonly Border _volHudFill;

        private readonly StackPanel _textSp;
        private readonly TextBlock _txtMain;
        private readonly TextBlock _txtSub;
        private readonly StackPanel _mediaControls;
        private readonly Button _btnPlay;
        private readonly Button _btnLyrics;
        private readonly Button _btnOtpCopy;
        private readonly StackPanel _callControls;
        private readonly Button _btnCallAns;
        private readonly Button _btnCallDec;

        // Live references to Redesigned Dynamic Bar Flyout controls for INSTANT zero-lag cover-color & playback sync!
        private Border _hubHeroCard;
        private Border _hubCoverBox;
        private TextBlock _hubTitleTxt;
        private TextBlock _hubArtistTxt;
        private TextBlock _hubLyricTxt;
        private TextBlock _hubLyricBotTxt;
        private Border _hubLyricBox;
        private Button _hubPlayBtn;
        private Button _hubLyricsBtn;
        private Slider _hubSeekSlider;
        private TextBlock _hubSeekCurTxt;
        private TextBlock _hubSeekTotTxt;
        private Button _hubScreenTile;
        private Border _hubScreenIconWrap;
        private TextBlock _hubScreenLbl;
        private Border _hubTabStrip;
        private Button _hubTabMediaBtn;
        private Button _hubTabToolsBtn;
        private Button _hubTabSearchBtn;
        private TextBlock _hubTimerBigTxt;
        private Button _hubTimerStartBtn;
        private bool _hubLyricsOpen = false;
        private bool _hubScreenOff = false;
        private string _hubActiveTab = "Media";
        private string _lastLyricLine = "";
        private string _lastLyricBot = "";

        // Built-in Live Focus Timer (Pomodoro / Countdown Live Activity on the Dynamic Bar pill!)
        private int _timerRemainSec = 25 * 60;
        private bool _timerRunning = false;
        private DateTime _lastTimerTickUtc = DateTime.UtcNow;
        private readonly Border _pillTimerChip;
        private readonly TextBlock _pillTimerTxt;

        // RIGHT: In-Place Morphing Active App Circle -> Capsule
        private readonly Grid _appBubbleHost;
        private readonly Border _appMorphCapsule;
        private readonly StackPanel _appIconsRow;
        private readonly Border _appCountBadge;
        private readonly TextBlock _appCountTxt;

        private List<ChildAppWindowInfo> _currentOpenApps = new List<ChildAppWindowInfo>();
        private bool _bubbleExpanded = false;
        private string _activeMode = "Idle";
        private string _activeNotifPkg = "";
        private string _activeNotifApp = "";
        private string _activeOtp = "";
        private string _idleSubText = "";
        private string _latestOpenPkg = "";
        private DateTime _overrideUntil = DateTime.MinValue;
        private DateTime _lastWheelUtc = DateTime.MinValue;
        private PhoneNowPlaying _lastMedia = new PhoneNowPlaying();
        private ImageSource _lastCover;
        private bool? _lastRenderedPlaying;

        public FrameworkElement View { get { return _container; } }
        public bool IsAppCapsuleExpanded { get { return _bubbleExpanded; } }
        public bool IsFocusTimerRunning { get { return _timerRunning; } }

        public DexDynamicCenter(
            AppConfig cfg,
            ThemeTokens tokens,
            string deviceLabel,
            DexAppIconService iconSvc,
            DexDynamicHubCallbacks callbacks)
        {
            _cfg = cfg;
            _t = tokens;
            _deviceLabel = string.IsNullOrWhiteSpace(deviceLabel) ? "Android DeX" : deviceLabel;
            _iconSvc = iconSvc;
            _cb = callbacks ?? new DexDynamicHubCallbacks();
            bool fa = (cfg != null && cfg.Lang == "FA");
            _idleSubText = fa ? "متصل • مرکز فرمان هوشمند (اسکرول = صدا)" : "Connected • Smart Hub (Scroll = Volume)";

            _container = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };

            // ========== 1. LEFT LIQUID WATER-DROPLET MUSIC COVER ==========
            _musicDropletCircle = new Border
            {
                Width = 44,
                Height = 44,
                CornerRadius = new CornerRadius(22),
                Background = ThemeTokens.BrushOf(_t.PrimaryCont),
                BorderBrush = ThemeTokens.BrushOf(_t.Primary),
                BorderThickness = new Thickness(1.6),
                Cursor = Cursors.Hand,
                Effect = new DropShadowEffect { Color = Colors.Black, BlurRadius = 14, ShadowDepth = 3, Opacity = 0.42, RenderingBias = RenderingBias.Performance },
                ToolTip = fa ? "موزیک در حال پخش — کلیک برای باز کردن منوی داینامیک بار" : "Now Playing — Click to Open Dynamic Hub",
                Child = VectorIcons.Create("Audio", 18, _t.OnPrimaryCont)
            };
            _musicDropletDot = new Border
            {
                Width = 10,
                Height = 10,
                CornerRadius = new CornerRadius(5),
                Background = ThemeTokens.BrushOf(_t.OkGreen),
                BorderBrush = ThemeTokens.BrushOf(_t.SurfaceLow),
                BorderThickness = new Thickness(1.4),
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Bottom,
                IsHitTestVisible = false
            };
            _musicDropletHost = new Grid
            {
                Width = 46,
                Height = 46,
                Margin = new Thickness(0, 0, 10, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Visibility = Visibility.Collapsed
            };
            _musicDropletHost.Children.Add(_musicDropletCircle);
            _musicDropletHost.Children.Add(_musicDropletDot);
            LuminaMotion.AttachInteractiveSpring(_musicDropletHost, 1.09, 0.92);
            _musicDropletHost.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                LuminaMotion.AnimateScalePop(_musicDropletCircle, 1.15, 170);
                if (_cb.ToggleExpanded != null) _cb.ToggleExpanded();
            };
            _container.Children.Add(_musicDropletHost);

            // ========== 2. MAIN SMART DYNAMIC CAPSULE ==========
            StackPanel row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

            _statusDot = new Border
            {
                Width = 8, Height = 8, CornerRadius = new CornerRadius(4),
                Background = ThemeTokens.BrushOf(_t.OkGreen),
                Margin = new Thickness(5, 0, 8, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            row.Children.Add(_statusDot);

            _coverBox = new Border
            {
                Width = 30, Height = 30, CornerRadius = new CornerRadius(9),
                Background = ThemeTokens.BrushOf(_t.PrimaryCont),
                Margin = new Thickness(0, 0, 8, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Visibility = Visibility.Collapsed,
                Child = VectorIcons.Create("Audio", 14, _t.OnPrimaryCont)
            };
            row.Children.Add(_coverBox);

            // Gradient brush shared by Volume HUD & Right-Side Thin 7-Bar Visualizer
            LinearGradientBrush vizBrush = new LinearGradientBrush { StartPoint = new Point(0.5, 1.0), EndPoint = new Point(0.5, 0.0) };
            vizBrush.GradientStops.Add(new GradientStop(Color.FromRgb(0x38, 0xBD, 0xF8), 0.0));
            vizBrush.GradientStops.Add(new GradientStop(Color.FromRgb(0x81, 0x8C, 0xF8), 0.55));
            vizBrush.GradientStops.Add(new GradientStop(Color.FromRgb(0xC0, 0x84, 0xFC), 1.0));
            vizBrush.Freeze();

            // Live Inline Volume HUD (Mouse-Wheel Scroll!)
            _volHudBox = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Collapsed, Margin = new Thickness(2, 0, 6, 0) };
            _volHudPct = new TextBlock { Text = "🔊 75%", Foreground = Brushes.White, FontSize = 10.6, FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center, Width = 54 };
            Grid volTrack = new Grid { Width = 128, Height = 7, Background = ThemeTokens.BrushOf("#2EFFFFFF"), VerticalAlignment = VerticalAlignment.Center };
            _volHudFill = new Border { Width = 80, Height = 7, CornerRadius = new CornerRadius(3.5), HorizontalAlignment = HorizontalAlignment.Left, Background = vizBrush };
            volTrack.Children.Add(_volHudFill);
            _volHudBox.Children.Add(_volHudPct);
            _volHudBox.Children.Add(new Border { CornerRadius = new CornerRadius(3.5), ClipToBounds = true, VerticalAlignment = VerticalAlignment.Center, Child = volTrack });
            row.Children.Add(_volHudBox);

            _textSp = new StackPanel { VerticalAlignment = VerticalAlignment.Center, MaxWidth = 224, Margin = new Thickness(0, 0, 6, 0) };
            _txtMain = new TextBlock { Text = _deviceLabel, Foreground = Brushes.White, FontSize = 10.8, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
            _txtSub = new TextBlock { Text = _idleSubText, Foreground = ThemeTokens.BrushOf("#B8CBD5E1"), FontSize = 8.4, TextTrimming = TextTrimming.CharacterEllipsis };
            _textSp.Children.Add(_txtMain);
            _textSp.Children.Add(_txtSub);
            row.Children.Add(_textSp);

            _btnOtpCopy = UiFactory.CreatePillButton("", _t.OkGreen, "#FF08101A", 24, 10, 8.8);
            _btnOtpCopy.Padding = new Thickness(8, 0, 8, 0);
            _btnOtpCopy.Margin = new Thickness(4, 0, 2, 0);
            _btnOtpCopy.Visibility = Visibility.Collapsed;
            _btnOtpCopy.Click += delegate(object s, RoutedEventArgs e)
            {
                e.Handled = true;
                if (!string.IsNullOrEmpty(_activeOtp))
                {
                    try { Clipboard.SetText(_activeOtp); } catch { }
                    ShowToast((fa ? "✓ کد تایید کپی شد: " : "✓ Copied OTP: ") + _activeOtp, 2.2);
                }
            };
            row.Children.Add(_btnOtpCopy);

            // Live Incoming Call Controls on Dynamic Bar (Answer according to CallAnswerMode + Decline)
            _callControls = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Collapsed };
            _btnCallAns = UiFactory.CreatePillButton(fa ? "پاسخ" : "Answer", _t.OkGreen, "#FF061014", 25, 11, 8.8);
            _btnCallAns.Padding = new Thickness(9, 0, 9, 0);
            _btnCallAns.Margin = new Thickness(4, 0, 4, 0);
            _btnCallAns.Click += delegate(object s, RoutedEventArgs e)
            {
                e.Handled = true;
                if (_cb.AnswerCall != null) _cb.AnswerCall(_cfg != null ? _cfg.CallAnswerMode : "Phone");
            };
            _btnCallDec = UiFactory.CreatePillButton(fa ? "رد" : "Decline", "#FFEF4444", "#FFFFFFFF", 25, 11, 8.8);
            _btnCallDec.Padding = new Thickness(8, 0, 8, 0);
            _btnCallDec.Click += delegate(object s, RoutedEventArgs e)
            {
                e.Handled = true;
                if (_cb.DeclineCall != null) _cb.DeclineCall();
                _overrideUntil = DateTime.MinValue;
                RefreshState();
            };
            _callControls.Children.Add(_btnCallAns);
            _callControls.Children.Add(_btnCallDec);
            row.Children.Add(_callControls);

            _mediaControls = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Collapsed };
            Button bPrev = UiFactory.CreateIconButton("Prev", 10, "#FFF1F5F9", "Transparent", 24, fa ? "آهنگ قبلی" : "Previous");
            bPrev.Click += delegate(object s, RoutedEventArgs e) { e.Handled = true; _vizBurst = 1.0; if (_cb.MediaPrev != null) _cb.MediaPrev(); };
            _btnPlay = UiFactory.CreateIconButton("Play", 11, _t.OnPrimary, _t.Primary, 27, fa ? "پخش / مکث" : "Play / Pause");
            _btnPlay.Margin = new Thickness(2, 0, 2, 0);
            _btnPlay.Click += delegate(object s, RoutedEventArgs e) { e.Handled = true; _vizBurst = 1.0; if (_cb.MediaPlayPause != null) _cb.MediaPlayPause(); };
            Button bNext = UiFactory.CreateIconButton("Next", 10, "#FFF1F5F9", "Transparent", 24, fa ? "آهنگ بعدی" : "Next");
            bNext.Click += delegate(object s, RoutedEventArgs e) { e.Handled = true; _vizBurst = 1.0; if (_cb.MediaNext != null) _cb.MediaNext(); };
            _btnLyrics = UiFactory.CreateIconButton("Lyrics", 12, "#FFE2E8F0", "Transparent", 25, fa ? "کپسول لایریکس شناور (همیشه نمایان)" : "Toggle Floating Live Lyrics Capsule");
            _btnLyrics.Margin = new Thickness(3, 0, 0, 0);
            _btnLyrics.Click += delegate(object s, RoutedEventArgs e) { e.Handled = true; if (_cb.ToggleLyrics != null) _cb.ToggleLyrics(); };
            _mediaControls.Children.Add(bPrev); _mediaControls.Children.Add(_btnPlay); _mediaControls.Children.Add(bNext); _mediaControls.Children.Add(_btnLyrics);
            row.Children.Add(_mediaControls);

            // Live Focus Timer Chip (appears cleanly on the Dynamic Bar pill whenever countdown is active!)
            _pillTimerTxt = new TextBlock { Text = "25:00", Foreground = ThemeTokens.BrushOf(_t.OnPrimaryCont), FontSize = 9.0, FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center };
            _pillTimerChip = new Border
            {
                CornerRadius = new CornerRadius(9),
                Background = ThemeTokens.BrushOf(_t.PrimaryCont),
                BorderBrush = ThemeTokens.BrushOf(_t.Primary),
                BorderThickness = new Thickness(0.8),
                Padding = new Thickness(7, 2, 7, 2),
                Margin = new Thickness(5, 0, 2, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Visibility = Visibility.Collapsed,
                Child = _pillTimerTxt
            };
            row.Children.Add(_pillTimerChip);

            // Ultra-thin 7-Bar Symmetric Lumina Gradient Spectrum Visualizer on the RIGHT!
            _eqHost = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center,
                Height = 22,
                Margin = new Thickness(8, 0, 2, 0),
                Visibility = Visibility.Collapsed
            };
            for (int i = 0; i < 7; i++)
            {
                Border bar = new Border
                {
                    Width = 1.8,
                    Height = 4.0,
                    CornerRadius = new CornerRadius(0.9),
                    Background = vizBrush,
                    Margin = new Thickness(0.9, 0, 0.9, 0),
                    VerticalAlignment = VerticalAlignment.Center
                };
                _eqBars[i] = bar;
                _eqHost.Children.Add(bar);
            }
            row.Children.Add(_eqHost);

            // Live Circular Upload/Download Progress Ring (replaces visualizer bars during STP/2 file transfer!)
            _transferRingHost = new Grid
            {
                Width = 26,
                Height = 26,
                Margin = new Thickness(7, 0, 2, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Visibility = Visibility.Collapsed
            };
            _transferRingHost.Children.Add(new WinShapes.Ellipse
            {
                Width = 24, Height = 24,
                Stroke = ThemeTokens.BrushOf("#38FFFFFF"),
                StrokeThickness = 2.2,
                Fill = ThemeTokens.BrushOf("#20000000"),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            });
            _transferArcPath = new WinShapes.Path
            {
                Stroke = ThemeTokens.BrushOf(_t.Primary),
                StrokeThickness = 2.4,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                Width = 24, Height = 24,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            _transferArrowTxt = new TextBlock
            {
                Text = "↓",
                Foreground = Brushes.White,
                FontSize = 11.5,
                FontWeight = FontWeights.Bold,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, -1, 0, 0)
            };
            _transferRingHost.Children.Add(_transferArcPath);
            _transferRingHost.Children.Add(_transferArrowTxt);
            row.Children.Add(_transferRingHost);

            _contentHost = new Grid();
            _contentHost.Children.Add(row);

            bool isGlassInit = (_t == null || _t.IsGlass);
            _pill = new Border
            {
                MinWidth = 256,
                Height = isGlassInit ? 46 : 48,
                CornerRadius = new CornerRadius(isGlassInit ? 23 : 24),
                Padding = new Thickness(11, 3, 12, 3),
                Background = ThemeTokens.BrushOf(isGlassInit ? _t.GlassCapsuleBg : _t.WinBg),
                BorderBrush = ThemeTokens.BrushOf(isGlassInit ? (_t.LuminaRim ?? "#58FFFFFF") : _t.WinBorder),
                BorderThickness = new Thickness(isGlassInit ? 1.05 : 1.55),
                Cursor = Cursors.Hand,
                Effect = new DropShadowEffect { Color = Colors.Black, BlurRadius = isGlassInit ? 20 : 24, ShadowDepth = isGlassInit ? 4 : 5, Opacity = isGlassInit ? 0.46 : 0.60, RenderingBias = RenderingBias.Performance },
                ToolTip = fa ? "کلیک = باز کردن منوی هوشمند داینامیک بار  |  اسکرول موس = تنظیم صدا" : "Click = Open Smart Dynamic Menu  |  Mouse Wheel = Adjust Volume",
                Child = _contentHost
            };
            LuminaMotion.AttachInteractiveSpring(_pill, 1.022, 0.978);
            LuminaMotion.EnableGpuCache(_pill);
            LuminaMotion.EnableGpuCache(_musicDropletCircle);

            _pill.PreviewMouseWheel += delegate(object s, MouseWheelEventArgs e)
            {
                e.Handled = true;
                DateTime now = DateTime.UtcNow;
                if ((now - _lastWheelUtc).TotalMilliseconds < 45.0) return;
                _lastWheelUtc = now;
                int step = e.Delta > 0 ? 1 : -1;
                if (_cb.StepVolume != null) _cb.StepVolume(step);
            };

            _pill.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                if (GlassWindowHelper.IsInteractiveSource(e.OriginalSource as DependencyObject)) return;
                e.Handled = true;
                if (_activeMode == "Notif" && !string.IsNullOrEmpty(_activeNotifPkg) && _cb.LaunchApp != null)
                {
                    _cb.LaunchApp(_activeNotifPkg, _activeNotifApp);
                    _overrideUntil = DateTime.MinValue;
                    RefreshState();
                }
                else if (_cb.ToggleExpanded != null)
                {
                    _cb.ToggleExpanded();
                }
            };
            _container.Children.Add(_pill);

            _vizTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(60) };
            _vizTimer.Tick += OnVisualizerTick;

            // ========== 3. RIGHT IN-PLACE MORPHING ACTIVE APP CIRCLE -> CAPSULE ==========
            _appIconsRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
            _appMorphCapsule = new Border
            {
                Width = 44, Height = 44, CornerRadius = new CornerRadius(isGlassInit ? 22 : 16), Padding = new Thickness(3),
                Background = ThemeTokens.BrushOf(isGlassInit ? _t.GlassCapsuleBg : _t.SurfaceCont),
                BorderBrush = ThemeTokens.BrushOf(isGlassInit ? _t.Primary : _t.WinBorder), BorderThickness = new Thickness(isGlassInit ? 1.4 : 1.6),
                ClipToBounds = true, Cursor = Cursors.Hand,
                Effect = new DropShadowEffect { Color = Colors.Black, BlurRadius = 14, ShadowDepth = 3, Opacity = 0.44, RenderingBias = RenderingBias.Performance },
                Child = _appIconsRow
            };
            _appCountTxt = new TextBlock { Text = "1", Foreground = ThemeTokens.BrushOf(_t.OnPrimary), FontSize = 8.4, FontWeight = FontWeights.Bold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            _appCountBadge = new Border
            {
                MinWidth = 17, Height = 17, CornerRadius = new CornerRadius(8.5),
                Background = ThemeTokens.BrushOf(_t.Primary), BorderBrush = ThemeTokens.BrushOf(_t.SurfaceLow), BorderThickness = new Thickness(1.2),
                HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, -3, -3, 0),
                Visibility = Visibility.Collapsed, IsHitTestVisible = false, Child = _appCountTxt
            };
            _appBubbleHost = new Grid { Height = 46, Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Collapsed };
            _appBubbleHost.Children.Add(_appMorphCapsule);
            _appBubbleHost.Children.Add(_appCountBadge);
            _appBubbleHost.MouseEnter += delegate { if (_currentOpenApps.Count > 1) MorphAppBubble(true); };
            LuminaMotion.EnableGpuCache(_appMorphCapsule);
            _appBubbleHost.MouseLeave += delegate { if (_bubbleExpanded) MorphAppBubble(false); };
            _container.Children.Add(_appBubbleHost);
        }

        private void ShowMusicDroplet(bool show)
        {
            if (show)
            {
                SyncDropletCover();
                if (_musicDropletHost.Visibility != Visibility.Visible)
                {
                    _musicDropletHost.Visibility = Visibility.Visible;
                    if (LuminaMotion.Enabled)
                    {
                        try
                        {
                            TransformGroup tg = new TransformGroup();
                            ScaleTransform st = new ScaleTransform(0.42, 0.42);
                            TranslateTransform tt = new TranslateTransform(26.0, 0.0);
                            tg.Children.Add(st);
                            tg.Children.Add(tt);
                            _musicDropletHost.RenderTransformOrigin = new Point(0.5, 0.5);
                            _musicDropletHost.RenderTransform = tg;
                            BackEase back = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.52 };
                            Duration dur = TimeSpan.FromMilliseconds(310);
                            _musicDropletHost.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(180)));
                            st.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.42, 1.0, dur) { EasingFunction = back });
                            st.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.42, 1.0, dur) { EasingFunction = back });
                            tt.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(26.0, 0.0, dur) { EasingFunction = back });
                        }
                        catch { }
                    }
                }
            }
            else if (_musicDropletHost.Visibility == Visibility.Visible)
            {
                _musicDropletHost.Visibility = Visibility.Collapsed;
            }
        }

        private void SyncDropletCover()
        {
            if (_lastCover != null)
            {
                _musicDropletCircle.Child = null;
                _musicDropletCircle.Background = MakeFrozenFillBrush(_lastCover);
            }
            else
            {
                _musicDropletCircle.Background = ThemeTokens.BrushOf(_t.PrimaryCont);
                _musicDropletCircle.Child = VectorIcons.Create("Audio", 18, _t.OnPrimaryCont);
            }
            _musicDropletDot.Background = ThemeTokens.BrushOf((_lastMedia != null && _lastMedia.IsPlaying) ? _t.OkGreen : _t.WarnAmber);
        }

        private void OnVisualizerTick(object sender, EventArgs e)
        {
            if (GlassWindowHelper.IsAnyWindowDragging) return;
            if (_eqHost.Visibility != Visibility.Visible || _lastMedia == null || !_lastMedia.IsPlaying)
            {
                for (int i = 0; i < _eqBars.Length; i++) _eqBars[i].Height = 3.5;
                _vizTimer.Stop();
                return;
            }
            _vizPhase += 0.36;
            if (_vizBurst > 0.01) _vizBurst *= 0.84;
            for (int i = 0; i < 7; i++)
            {
                double wave = 0.5 + 0.5 * Math.Sin(_vizPhase * VizFreqs[i] + i * 0.95) * Math.Cos(_vizPhase * 0.58 - i * 0.42);
                double h = 3.5 + (16.5 * VizWeights[i] * Math.Min(1.0, wave + (_vizBurst * 0.35)));
                _eqBars[i].Height = Math.Max(3.0, Math.Min(21.0, h));
            }
        }

        public void ShowVolumeHud(int pct)
        {
            pct = Math.Max(0, Math.Min(100, pct));
            _activeMode = "Volume";
            _overrideUntil = DateTime.Now.AddSeconds(1.8);
            ShowMusicDroplet(false);
            _statusDot.Visibility = Visibility.Collapsed;
            _coverBox.Visibility = Visibility.Collapsed;
            _eqHost.Visibility = Visibility.Collapsed;
            _mediaControls.Visibility = Visibility.Collapsed;
            _btnOtpCopy.Visibility = Visibility.Collapsed;
            _textSp.Visibility = Visibility.Collapsed;
            _volHudBox.Visibility = Visibility.Visible;
            _volHudPct.Text = (pct == 0 ? "🔇 " : "🔊 ") + pct + "%";
            _volHudFill.Width = Math.Max(4.0, (128.0 * pct) / 100.0);
        }

        private void MorphAppBubble(bool expand)
        {
            _bubbleExpanded = expand && (_currentOpenApps.Count > 1);
            _appCountBadge.Visibility = (!_bubbleExpanded && _currentOpenApps.Count > 1) ? Visibility.Visible : Visibility.Collapsed;
            RenderAppCapsuleIcons();

            double targetW = _bubbleExpanded ? (Math.Min(_currentOpenApps.Count, 6) * 40.0 + 12.0) : 44.0;
            if (LuminaMotion.Enabled)
            {
                double curW = _appMorphCapsule.ActualWidth > 10 ? _appMorphCapsule.ActualWidth : _appMorphCapsule.Width;
                DoubleAnimation aw = new DoubleAnimation(curW, targetW, TimeSpan.FromMilliseconds(_bubbleExpanded ? 240 : 190))
                {
                    EasingFunction = new QuinticEase { EasingMode = EasingMode.EaseOut }
                };
                _appMorphCapsule.BeginAnimation(FrameworkElement.WidthProperty, aw);
            }
            else
            {
                _appMorphCapsule.BeginAnimation(FrameworkElement.WidthProperty, null);
                _appMorphCapsule.Width = targetW;
            }
        }

        private void RenderAppCapsuleIcons()
        {
            _appIconsRow.Children.Clear();
            if (_currentOpenApps.Count == 0) return;

            bool fa = (_cfg != null && _cfg.Lang == "FA");
            int countToShow = _bubbleExpanded ? Math.Min(_currentOpenApps.Count, 6) : 1;
            for (int i = 0; i < countToShow; i++)
            {
                ChildAppWindowInfo info = _currentOpenApps[i];
                bool isTop = (i == 0);
                double sz = _bubbleExpanded ? 34.0 : 36.0;
                Border icoCircle = new Border
                {
                    Width = sz, Height = sz, CornerRadius = new CornerRadius(sz / 2.0),
                    Margin = _bubbleExpanded ? new Thickness(3, 0, 3, 0) : new Thickness(0),
                    BorderBrush = ThemeTokens.BrushOf(isTop && _bubbleExpanded ? _t.Primary : "#38FFFFFF"),
                    BorderThickness = new Thickness(isTop && _bubbleExpanded ? 1.5 : 0.7),
                    Cursor = Cursors.Hand,
                    ToolTip = info.Label + (fa ? "\nکلیک = نمایش  |  راست‌کلیک = چیدمان ۵۰/۵۰ یا بستن" : "\nClick = Focus  |  Right-Click = Snap 50/50 or Close")
                };
                ApplyAppIconToCircle(icoCircle, info.PackageName, info.Label);
                LuminaMotion.AttachInteractiveSpring(icoCircle, 1.10, 0.92);

                string capPkg = info.PackageName;
                string capLbl = info.Label;
                icoCircle.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
                {
                    e.Handled = true;
                    LuminaMotion.AnimateScalePop(icoCircle, 1.15, 160);
                    if (_cb.FocusOpenApp != null) _cb.FocusOpenApp(capPkg);
                    if (_bubbleExpanded) MorphAppBubble(false);
                };
                icoCircle.MouseRightButtonUp += delegate(object s, MouseButtonEventArgs e)
                {
                    e.Handled = true;
                    if (_cb.OpenAppContextMenu != null)
                    {
                        Window hostWin = Window.GetWindow(icoCircle);
                        Point pt = (hostWin != null) ? e.GetPosition(hostWin) : e.GetPosition(icoCircle);
                        _cb.OpenAppContextMenu(capPkg, capLbl, pt);
                    }
                    else if (_cb.CloseOpenApp != null)
                    {
                        _cb.CloseOpenApp(capPkg, capLbl);
                    }
                };
                _appIconsRow.Children.Add(icoCircle);
            }
        }

        public void ApplySkinTokens(ThemeTokens tokens)
        {
            if (tokens == null) return;
            _t = tokens;
            bool isGlass = _t.IsGlass;
            _pill.Height = isGlass ? 46 : 48;
            _pill.CornerRadius = new CornerRadius(isGlass ? 23 : 24);
            _pill.Background = ThemeTokens.BrushOf(isGlass ? _t.GlassCapsuleBg : _t.WinBg);
            _pill.BorderBrush = ThemeTokens.BrushOf(isGlass ? (_t.LuminaRim ?? "#58FFFFFF") : _t.WinBorder);
            _pill.BorderThickness = new Thickness(isGlass ? 1.05 : 1.55);
            _appMorphCapsule.CornerRadius = new CornerRadius(isGlass ? 22 : 16);
            _appMorphCapsule.Background = ThemeTokens.BrushOf(isGlass ? _t.GlassCapsuleBg : _t.SurfaceCont);
            _appMorphCapsule.BorderBrush = ThemeTokens.BrushOf(isGlass ? _t.Primary : _t.WinBorder);
            _appMorphCapsule.BorderThickness = new Thickness(isGlass ? 1.4 : 1.6);
            _musicDropletCircle.Background = ThemeTokens.BrushOf(isGlass ? _t.PrimaryCont : _t.SurfaceHigh);
            _btnPlay.Background = ThemeTokens.BrushOf(_t.Primary);
            _btnPlay.Content = VectorIcons.Create((_lastMedia != null && _lastMedia.IsPlaying) ? "Pause" : "Play", 11, _t.OnPrimary);
        }

        public void ApplyChromaticAccent(string primaryHex, string secondaryHex, ThemeTokens updatedTokens = null)
        {
            if (string.IsNullOrWhiteSpace(primaryHex)) return;
            try
            {
                // CRITICAL: Always update _t so Dynamic Bar Flyout, SeekBar, Active Tiles & Tabs sync 100% live!
                _t = updatedTokens ?? ThemeTokens.FromConfig(_cfg, primaryHex);
                byte pr, pg, pb, sr, sg, sb;
                ColorMath.ParseRgb(_t.Primary, out pr, out pg, out pb);
                ColorMath.ParseRgb(string.IsNullOrWhiteSpace(secondaryHex) ? (_t.SecondaryAccent ?? ColorMath.ComplementaryHex(_t.Primary, 42.0)) : secondaryHex, out sr, out sg, out sb);

                LinearGradientBrush viz = new LinearGradientBrush { StartPoint = new Point(0.5, 1.0), EndPoint = new Point(0.5, 0.0) };
                viz.GradientStops.Add(new GradientStop(Color.FromRgb(pr, pg, pb), 0.0));
                viz.GradientStops.Add(new GradientStop(Color.FromRgb(sr, sg, sb), 1.0));
                viz.Freeze();

                for (int i = 0; i < _eqBars.Length; i++)
                {
                    if (_eqBars[i] != null) _eqBars[i].Background = viz;
                }
                if (_volHudFill != null) _volHudFill.Background = viz;

                SolidColorBrush priBrush = ThemeTokens.BrushOf(_t.Primary);
                SolidColorBrush onPriBrush = ThemeTokens.BrushOf(_t.OnPrimary);
                SolidColorBrush priContBrush = ThemeTokens.BrushOf(_t.PrimaryCont);
                LinearGradientBrush rimBrush = new LinearGradientBrush(
                    Color.FromArgb(0x9A, pr, pg, pb),
                    Color.FromArgb(0x52, sr, sg, sb),
                    new Point(0, 0), new Point(1, 1));
                rimBrush.Freeze();

                _pill.Background = ThemeTokens.BrushOf(_t.IsGlass ? _t.GlassCapsuleBg : _t.WinBg);
                _pill.BorderBrush = (!_t.IsGlass) ? (Brush)ThemeTokens.BrushOf(_t.WinBorder) : (Brush)rimBrush;
                _appMorphCapsule.Background = ThemeTokens.BrushOf(_t.IsGlass ? _t.GlassCapsuleBg : _t.SurfaceCont);
                _btnPlay.Background = priBrush;
                _btnPlay.Content = VectorIcons.Create((_lastMedia != null && _lastMedia.IsPlaying) ? "Pause" : "Play", 11, _t.OnPrimary);
                _appMorphCapsule.BorderBrush = priBrush;
                _appCountBadge.Background = priBrush;
                _appCountTxt.Foreground = onPriBrush;
                _musicDropletCircle.BorderBrush = priBrush;
                _pillTimerChip.Background = priContBrush;
                _pillTimerChip.BorderBrush = priBrush;
                _pillTimerTxt.Foreground = ThemeTokens.BrushOf(_t.OnPrimaryCont);

                // Live-recolor ALL open Dynamic Bar Flyout elements instantly!
                if (_hubPlayBtn != null)
                {
                    _hubPlayBtn.Background = priBrush;
                    _hubPlayBtn.Content = VectorIcons.Create((_lastMedia != null && _lastMedia.IsPlaying) ? "Pause" : "Play", 14, _t.OnPrimary);
                }
                if (_hubCoverBox != null) _hubCoverBox.BorderBrush = priBrush;
                if (_hubLyricTxt != null) _hubLyricTxt.Foreground = priBrush;
                if (_hubHeroCard != null)
                {
                    LinearGradientBrush heroTint = new LinearGradientBrush(
                        Color.FromArgb((byte)(_t.IsGlass ? 0x36 : 0x48), pr, pg, pb),
                        Color.FromArgb((byte)(_t.IsGlass ? 0x16 : 0x26), sr, sg, sb),
                        new Point(0, 0), new Point(1, 1));
                    heroTint.Freeze();
                    _hubHeroCard.Background = heroTint;
                    _hubHeroCard.BorderBrush = rimBrush;
                }
                if (_hubSeekSlider != null) _hubSeekSlider.Style = UiFactory.BuildSlimSliderStyle(_t);
                if (_hubLyricsBtn != null)
                {
                    _hubLyricsBtn.Background = ThemeTokens.BrushOf(_hubLyricsOpen ? _t.PrimaryCont : (_t.IsGlass ? "#20FFFFFF" : _t.SurfaceHigh));
                    _hubLyricsBtn.Content = VectorIcons.Create("Lyrics", 12, _hubLyricsOpen ? _t.OnPrimaryCont : _t.OnSurface);
                }
                if (_hubScreenTile != null)
                {
                    _hubScreenTile.Background = ThemeTokens.BrushOf(_hubScreenOff ? _t.Primary : (_t.IsGlass ? "#1EFFFFFF" : _t.SurfaceHigh));
                    if (_hubScreenIconWrap != null)
                    {
                        _hubScreenIconWrap.Background = ThemeTokens.BrushOf(_hubScreenOff ? ColorMath.SetAlpha(_t.OnPrimary, "28") : (_t.IsGlass ? "#20FFFFFF" : _t.SurfaceLow));
                        _hubScreenIconWrap.Child = VectorIcons.Create(_hubScreenOff ? "ScreenOff" : "ScreenOn", 14, _hubScreenOff ? _t.OnPrimary : _t.Primary);
                    }
                    if (_hubScreenLbl != null) _hubScreenLbl.Foreground = ThemeTokens.BrushOf(_hubScreenOff ? _t.OnPrimary : _t.OnSurface);
                }
                StyleHubTabButtons();
            }
            catch { }
        }

        private void ClearHubRefs()
        {
            _hubHeroCard = null;
            _hubCoverBox = null;
            _hubTitleTxt = null;
            _hubArtistTxt = null;
            _hubLyricTxt = null;
            _hubLyricBotTxt = null;
            _hubLyricBox = null;
            _hubPlayBtn = null;
            _hubLyricsBtn = null;
            _hubSeekSlider = null;
            _hubSeekCurTxt = null;
            _hubSeekTotTxt = null;
            _hubScreenTile = null;
            _hubScreenIconWrap = null;
            _hubScreenLbl = null;
            _hubTabStrip = null;
            _hubTabMediaBtn = null;
            _hubTabToolsBtn = null;
            _hubTabSearchBtn = null;
            _hubTimerBigTxt = null;
            _hubTimerStartBtn = null;
        }

        private void StyleHubTabButtons()
        {
            if (_hubTabMediaBtn == null || _hubTabToolsBtn == null || _hubTabSearchBtn == null) return;
            StyleSingleTab(_hubTabMediaBtn, _hubActiveTab == "Media");
            StyleSingleTab(_hubTabToolsBtn, _hubActiveTab == "Tools");
            StyleSingleTab(_hubTabSearchBtn, _hubActiveTab == "Search");
        }

        private void StyleSingleTab(Button btn, bool active)
        {
            if (btn == null) return;
            btn.Background = ThemeTokens.BrushOf(active ? _t.Primary : "Transparent");
            btn.Foreground = ThemeTokens.BrushOf(active ? _t.OnPrimary : _t.OnSurfaceVar);
        }

        public void SetExpandedHighlight(bool expanded)
        {
            _pill.BorderBrush = ThemeTokens.BrushOf(expanded ? _t.Primary : (_t.LuminaRim ?? "#58FFFFFF"));
            if (!expanded) ClearHubRefs();
        }

        /// <summary>
        /// Replaces the Dynamic Bar visualizer with a crisp circular progress ring + Upload (↑) / Download (↓) icon
        /// during live STP/2 transfers, then automatically restores the visualizer after completion!
        /// </summary>
        public void UpdateTransferRing(string direction, string fileName, int percent, double mbps)
        {
            if (percent < 0)
            {
                _transferRingActive = false;
                _transferDoneUntilUtc = DateTime.MinValue;
                _transferRingHost.Visibility = Visibility.Collapsed;
                RefreshState();
                return;
            }

            int clamped = Math.Max(0, Math.Min(100, percent));
            bool isUpload = string.Equals(direction, "up", StringComparison.OrdinalIgnoreCase);
            _transferRingActive = true;
            _transferArrowTxt.Text = isUpload ? "↑" : "↓";
            _transferArcPath.Stroke = ThemeTokens.BrushOf(clamped >= 100 ? _t.OkGreen : _t.Primary);
            _transferArrowTxt.Foreground = ThemeTokens.BrushOf(clamped >= 100 ? _t.OkGreen : "#FFFFFFFF");
            _transferArcPath.Data = BuildProgressArcGeometry(12.0, 12.0, 10.8, clamped);
            _transferRingHost.ToolTip = string.Format("{0} {1} — {2}% ({3:F1} MB/s)",
                isUpload ? "↑" : "↓", fileName ?? "File", clamped, mbps);

            _eqHost.Visibility = Visibility.Collapsed;
            _vizTimer.Stop();
            _transferRingHost.Visibility = Visibility.Visible;

            if (clamped >= 100)
            {
                _transferDoneUntilUtc = DateTime.UtcNow.AddSeconds(1.6);
                DispatcherTimer hideT = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1650) };
                hideT.Tick += delegate
                {
                    hideT.Stop();
                    if (DateTime.UtcNow >= _transferDoneUntilUtc)
                    {
                        _transferRingActive = false;
                        _transferRingHost.Visibility = Visibility.Collapsed;
                        RefreshState();
                    }
                };
                hideT.Start();
            }
            else
            {
                _transferDoneUntilUtc = DateTime.MaxValue;
            }
        }

        private static Geometry BuildProgressArcGeometry(double cx, double cy, double r, int percent)
        {
            if (percent <= 0) return Geometry.Empty;
            if (percent >= 100)
            {
                EllipseGeometry full = new EllipseGeometry(new Point(cx, cy), r, r);
                full.Freeze();
                return full;
            }
            double angleRad = (percent / 100.0) * 2.0 * Math.PI;
            double endX = cx + r * Math.Sin(angleRad);
            double endY = cy - r * Math.Cos(angleRad);
            bool isLarge = percent > 50;
            PathFigure fig = new PathFigure { StartPoint = new Point(cx, cy - r), IsClosed = false, IsFilled = false };
            fig.Segments.Add(new ArcSegment(new Point(endX, endY), new Size(r, r), 0.0, isLarge, SweepDirection.Clockwise, true));
            PathGeometry geo = new PathGeometry();
            geo.Figures.Add(fig);
            geo.Freeze();
            return geo;
        }

        public void SetLyricsActive(bool open)
        {
            _hubLyricsOpen = open;
            _btnLyrics.Background = ThemeTokens.BrushOf(open ? _t.PrimaryCont : "Transparent");
            _btnLyrics.Content = VectorIcons.Create("Lyrics", 12, open ? _t.OnPrimaryCont : "#FFE2E8F0");
            if (_hubLyricsBtn != null)
            {
                _hubLyricsBtn.Background = ThemeTokens.BrushOf(open ? _t.PrimaryCont : (_t.IsGlass ? "#22FFFFFF" : _t.SurfaceHigh));
                _hubLyricsBtn.Content = VectorIcons.Create("Lyrics", 12, open ? _t.OnPrimaryCont : _t.OnSurface);
            }
        }

        public void UpdateTelemetry(BatteryThermalSnapshot bat)
        {
            if (bat == null) return;
            bool fa = (_cfg != null && _cfg.Lang == "FA");
            _idleSubText = string.Format("{0}  •  {1}", bat.ShortChipText, fa ? "اسکرول = صدا • کلیک = مرکز فرمان" : "Scroll = Vol • Click = Hub");
            if (_activeMode == "Idle") _txtSub.Text = _idleSubText;
        }

        public void UpdateOpenAppsBubble(List<ChildAppWindowInfo> openApps)
        {
            List<ChildAppWindowInfo> next = openApps ?? new List<ChildAppWindowInfo>();
            if (next.Count == 0)
            {
                _currentOpenApps = next; _latestOpenPkg = ""; _bubbleExpanded = false;
                if (_appBubbleHost.Visibility == Visibility.Visible)
                {
                    _appBubbleHost.Visibility = Visibility.Collapsed;
                    _appMorphCapsule.BeginAnimation(FrameworkElement.WidthProperty, null);
                    _appMorphCapsule.Width = 44;
                }
                return;
            }

            bool firstAppear = (_appBubbleHost.Visibility != Visibility.Visible);
            bool listChanged = (next.Count != _currentOpenApps.Count) || !string.Equals(_latestOpenPkg, next[0].PackageName, StringComparison.OrdinalIgnoreCase);

            _currentOpenApps = next;
            _latestOpenPkg = next[0].PackageName;

            if (!_bubbleExpanded)
            {
                _appCountTxt.Text = next.Count.ToString();
                _appCountBadge.Visibility = (next.Count > 1) ? Visibility.Visible : Visibility.Collapsed;
            }

            if (firstAppear || listChanged)
            {
                if (_bubbleExpanded && next.Count <= 1) MorphAppBubble(false);
                else if (_bubbleExpanded) MorphAppBubble(true);
                else RenderAppCapsuleIcons();

                if (firstAppear) LuminaMotion.AnimateBounceIn(_appBubbleHost, 290);
                else if (!_bubbleExpanded) LuminaMotion.AnimateScalePop(_appMorphCapsule, 1.10, 175);
            }
        }

        private void ApplyAppIconToCircle(Border circle, string pkg, string label)
        {
            ImageSource cached = (_iconSvc != null) ? _iconSvc.TryGetCachedIcon(pkg) : null;
            if (cached != null)
            {
                circle.Child = null;
                circle.Background = MakeFrozenFillBrush(cached);
                return;
            }
            string accent = AppConfig.PickAppAccentHex(pkg);
            string fbKey = DexAppIconService.GetBrandedFallbackIconKey(pkg, label);
            circle.Background = ThemeTokens.GradientOf(accent, ColorMath.SetAlpha(accent, "CC"));
            if (!string.IsNullOrEmpty(fbKey)) circle.Child = VectorIcons.Create(fbKey, 17, "#FFFFFFFF");
            else
            {
                string init = string.IsNullOrWhiteSpace(label) ? "A" : (label.Trim().Length >= 2 ? label.Trim().Substring(0, 2).ToUpperInvariant() : label.Trim().ToUpperInvariant());
                circle.Child = new TextBlock { Text = init, Foreground = Brushes.White, FontSize = 12.5, FontWeight = FontWeights.Bold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            }
        }

        public void UpdateMedia(PhoneNowPlaying media, ImageSource cover, string liveLyricLine = null, string liveLyricBot = null)
        {
            _lastMedia = media ?? new PhoneNowPlaying();
            if (liveLyricLine != null) _lastLyricLine = liveLyricLine;
            if (liveLyricBot != null) _lastLyricBot = liveLyricBot;
            if (cover != null && cover != _lastCover)
            {
                _lastCover = cover;
                _coverBox.Child = null;
                _coverBox.Background = MakeFrozenFillBrush(cover);
            }
            bool playing = (_lastMedia.Active && _lastMedia.IsPlaying);
            if (!_lastRenderedPlaying.HasValue || _lastRenderedPlaying.Value != playing)
            {
                _lastRenderedPlaying = playing;
                _btnPlay.Content = VectorIcons.Create(playing ? "Pause" : "Play", 11, _t.OnPrimary);
                if (_hubPlayBtn != null) _hubPlayBtn.Content = VectorIcons.Create(playing ? "Pause" : "Play", 14, _t.OnPrimary);
            }
            // Live-sync open Dynamic Bar Flyout immediately (zero flicker, no full rebuild needed!)
            if (_hubTitleTxt != null)
            {
                bool fa = (_cfg != null && _cfg.Lang == "FA");
                _hubTitleTxt.Text = !string.IsNullOrWhiteSpace(_lastMedia.Title) ? _lastMedia.Title : (fa ? "پخش موزیک گوشی" : "Phone Live Media");
                if (_hubArtistTxt != null) _hubArtistTxt.Text = !string.IsNullOrWhiteSpace(_lastMedia.Artist) ? _lastMedia.Artist : (fa ? "آماده کنترل پخش" : "Ready for playback");
                bool hasLyr = !string.IsNullOrWhiteSpace(_lastLyricLine) || !string.IsNullOrWhiteSpace(_lastLyricBot);
                if (_hubLyricBox != null) _hubLyricBox.Visibility = hasLyr ? Visibility.Visible : Visibility.Collapsed;
                if (_hubLyricTxt != null)
                {
                    _hubLyricTxt.Text = string.IsNullOrWhiteSpace(_lastLyricLine) ? "" : ("♪ " + _lastLyricLine);
                    _hubLyricTxt.Visibility = string.IsNullOrWhiteSpace(_lastLyricLine) ? Visibility.Collapsed : Visibility.Visible;
                }
                if (_hubLyricBotTxt != null)
                {
                    _hubLyricBotTxt.Text = _lastLyricBot ?? "";
                    _hubLyricBotTxt.Visibility = string.IsNullOrWhiteSpace(_lastLyricBot) ? Visibility.Collapsed : Visibility.Visible;
                }
                if (_hubCoverBox != null && _lastCover != null)
                {
                    _hubCoverBox.Child = null;
                    _hubCoverBox.Background = MakeFrozenFillBrush(_lastCover);
                }
                if (_hubSeekSlider != null && !_hubSeekSlider.IsMouseCaptureWithin)
                {
                    double dSec = (_lastMedia.DurationMs > 1000) ? (_lastMedia.DurationMs / 1000.0) : 180.0;
                    double pSec = (_lastMedia.PositionMs > 0) ? Math.Min(dSec, _lastMedia.PositionMs / 1000.0) : 0.0;
                    _hubSeekSlider.Maximum = dSec;
                    _hubSeekSlider.Value = pSec;
                    _hubSeekSlider.IsEnabled = _lastMedia.Active;
                    if (_hubSeekCurTxt != null) _hubSeekCurTxt.Text = FormatMmSs(pSec);
                    if (_hubSeekTotTxt != null) _hubSeekTotTxt.Text = (_lastMedia.DurationMs > 1000) ? FormatMmSs(dSec) : "--:--";
                }
            }
            if (_musicDropletHost.Visibility == Visibility.Visible) SyncDropletCover();
            if (DateTime.Now > _overrideUntil) RefreshState();
        }

        public void ShowLiveActivity(PhoneNotificationItem live)
        {
            if (live == null) return;
            if (_activeMode == "Call" && DateTime.Now < _overrideUntil) return;
            _activeMode = "LiveActivity";
            _activeNotifPkg = live.PackageName ?? "";
            _activeNotifApp = live.AppName ?? "Live";
            _overrideUntil = DateTime.Now.AddSeconds(12.0);
            ShowMusicDroplet(_lastMedia != null && _lastMedia.Active);
            _volHudBox.Visibility = Visibility.Collapsed;
            _textSp.Visibility = Visibility.Visible;
            _statusDot.Visibility = Visibility.Visible;
            _statusDot.Background = ThemeTokens.BrushOf(_t.Primary);
            _coverBox.Visibility = Visibility.Collapsed;
            _eqHost.Visibility = Visibility.Collapsed;
            _vizTimer.Stop();
            _mediaControls.Visibility = Visibility.Collapsed;
            _btnOtpCopy.Visibility = Visibility.Collapsed;
            _callControls.Visibility = Visibility.Collapsed;

            string pct = (live.ProgressMax > 0) ? (" (" + Math.Min(100, (int)Math.Round(100.0 * live.ProgressCurrent / live.ProgressMax)) + "%)") : "";
            _txtMain.Text = "● " + (!string.IsNullOrWhiteSpace(live.Title) ? live.Title : live.AppName) + pct;
            _txtSub.Text = !string.IsNullOrWhiteSpace(live.Text) ? live.Text : live.AppName;
        }

        public void ShowIncomingCall(IncomingCallState call)
        {
            if (call == null) return;
            bool fa = (_cfg != null && _cfg.Lang == "FA");
            string st = (call.State ?? "IDLE").ToUpperInvariant();
            if (st == "IDLE")
            {
                if (_activeMode == "Call")
                {
                    _overrideUntil = DateTime.MinValue;
                    RefreshState();
                }
                return;
            }
            _activeMode = "Call";
            _overrideUntil = DateTime.Now.AddSeconds(45.0);
            ShowMusicDroplet(false);
            _volHudBox.Visibility = Visibility.Collapsed;
            _textSp.Visibility = Visibility.Visible;
            _statusDot.Visibility = Visibility.Visible;
            _statusDot.Background = ThemeTokens.BrushOf(st == "RINGING" ? _t.OkGreen : _t.Primary);
            _coverBox.Visibility = Visibility.Collapsed;
            _eqHost.Visibility = Visibility.Collapsed;
            _vizTimer.Stop();
            _mediaControls.Visibility = Visibility.Collapsed;
            _btnOtpCopy.Visibility = Visibility.Collapsed;
            _callControls.Visibility = Visibility.Visible;

            bool isPcRoute = (_cfg != null && string.Equals(_cfg.CallAnswerMode, "PC", StringComparison.OrdinalIgnoreCase));
            _btnCallAns.Visibility = (st == "RINGING") ? Visibility.Visible : Visibility.Collapsed;
            _btnCallAns.Content = isPcRoute ? (fa ? "پاسخ روی سیستم" : "Answer (PC)") : (fa ? "پاسخ روی گوشی" : "Answer (Phone)");
            _btnCallDec.Content = (st == "RINGING") ? (fa ? "رد" : "Decline") : (fa ? "قطع" : "End");
            _txtMain.Text = (st == "RINGING" ? (fa ? "تماس ورودی: " : "Incoming: ") : (fa ? "در حال مکالمه: " : "In Call: ")) + call.DisplayLabel;
            _txtSub.Text = isPcRoute
                ? (fa ? "مسیر پاسخ: سیستم (Bluetooth HFP)" : "Route: PC (Bluetooth HFP)")
                : (fa ? "مسیر پاسخ: گوشی" : "Route: Phone");
            LuminaMotion.AnimateScalePop(_pill, 1.045, 220);
        }

        public void ShowNotification(PhoneNotificationItem n)
        {
            if (n == null) return;
            bool fa = (_cfg != null && _cfg.Lang == "FA");
            _activeMode = "Notif";
            _activeNotifPkg = n.PackageName ?? "";
            _activeNotifApp = n.AppName ?? "App";
            _activeOtp = n.OtpCode ?? "";
            _overrideUntil = DateTime.Now.AddSeconds(string.IsNullOrEmpty(_activeOtp) ? 5.6 : 9.5);

            // Detach Music Cover Art as a liquid water-droplet to the LEFT while showing the notification!
            bool hasMusic = (_lastMedia != null && _lastMedia.Active && !string.IsNullOrWhiteSpace(_lastMedia.Title));
            ShowMusicDroplet(hasMusic);

            _volHudBox.Visibility = Visibility.Collapsed;
            _textSp.Visibility = Visibility.Visible;
            _statusDot.Visibility = Visibility.Visible;
            _statusDot.Background = ThemeTokens.BrushOf(string.IsNullOrEmpty(_activeOtp) ? _t.Primary : _t.OkGreen);
            _coverBox.Visibility = Visibility.Collapsed;
            _eqHost.Visibility = Visibility.Collapsed;
            _vizTimer.Stop();
            _mediaControls.Visibility = Visibility.Collapsed;
            _callControls.Visibility = Visibility.Collapsed;

            _txtMain.Text = _activeNotifApp + (string.IsNullOrEmpty(n.Title) ? "" : (" • " + n.Title));
            _txtSub.Text = !string.IsNullOrEmpty(n.Text) ? n.Text : (fa ? "کلیک برای باز کردن در پنجره DeX" : "Click to open in DeX window");

            if (!string.IsNullOrEmpty(_activeOtp))
            {
                _btnOtpCopy.Content = (fa ? "کپی " : "Copy ") + _activeOtp;
                _btnOtpCopy.Visibility = Visibility.Visible;
            }
            else _btnOtpCopy.Visibility = Visibility.Collapsed;

            LuminaMotion.AnimateCrossFade(_contentHost, 210);
            LuminaMotion.AnimateScalePop(_pill, 1.04, 210);
        }

        public void ShowToast(string message, double seconds = 2.6)
        {
            _activeMode = "Toast";
            _overrideUntil = DateTime.Now.AddSeconds(seconds);
            ShowMusicDroplet(false);
            _volHudBox.Visibility = Visibility.Collapsed;
            _textSp.Visibility = Visibility.Visible;
            _statusDot.Visibility = Visibility.Visible;
            _statusDot.Background = ThemeTokens.BrushOf(_t.Primary);
            _coverBox.Visibility = Visibility.Collapsed;
            _eqHost.Visibility = Visibility.Collapsed;
            _vizTimer.Stop();
            _mediaControls.Visibility = Visibility.Collapsed;
            _btnOtpCopy.Visibility = Visibility.Collapsed;
            _callControls.Visibility = Visibility.Collapsed;
            _txtMain.Text = message ?? "";
            _txtSub.Text = "SyncFrame Lumina";
            LuminaMotion.AnimateCrossFade(_contentHost, 180);
        }

        public void TickRefresh(bool transferActive)
        {
            bool fa = (_cfg != null && _cfg.Lang == "FA");
            if (_timerRunning)
            {
                DateTime nowU = DateTime.UtcNow;
                int elapsed = (int)(nowU - _lastTimerTickUtc).TotalSeconds;
                if (elapsed >= 1)
                {
                    _lastTimerTickUtc = nowU;
                    _timerRemainSec = Math.Max(0, _timerRemainSec - elapsed);
                    string fmt = FormatMmSs(_timerRemainSec);
                    _pillTimerTxt.Text = fmt;
                    _pillTimerChip.Visibility = Visibility.Visible;
                    if (_hubTimerBigTxt != null) _hubTimerBigTxt.Text = fmt;
                    if (_timerRemainSec <= 0)
                    {
                        _timerRunning = false;
                        _pillTimerChip.Visibility = Visibility.Collapsed;
                        ShowToast(fa ? "تایمر تمرکز به پایان رسید!" : "Focus Timer Complete!", 4.5);
                        if (_hubTimerStartBtn != null) _hubTimerStartBtn.Content = fa ? "شروع" : "Start";
                    }
                }
            }
            if (transferActive)
            {
                if (_activeMode != "Transfer")
                {
                    _activeMode = "Transfer";
                    ShowMusicDroplet(false);
                    _volHudBox.Visibility = Visibility.Collapsed;
                    _textSp.Visibility = Visibility.Visible;
                    _statusDot.Visibility = Visibility.Visible;
                    _statusDot.Background = ThemeTokens.BrushOf(_t.WarnAmber);
                    _coverBox.Visibility = Visibility.Collapsed;
                    _eqHost.Visibility = Visibility.Collapsed;
                    _vizTimer.Stop();
                    _mediaControls.Visibility = Visibility.Collapsed;
                    _btnOtpCopy.Visibility = Visibility.Collapsed;
                    _txtMain.Text = fa ? "در حال انتقال فایل (سرعت کامل)" : "Transferring files (Full Speed)";
                    _txtSub.Text = "Direct ADB TCP";
                    LuminaMotion.AnimateCrossFade(_contentHost, 190);
                }
                return;
            }
            if (DateTime.Now > _overrideUntil) RefreshState();
        }

        private void RefreshState()
        {
            bool fa = (_cfg != null && _cfg.Lang == "FA");
            ShowMusicDroplet(false);
            _volHudBox.Visibility = Visibility.Collapsed;
            _textSp.Visibility = Visibility.Visible;

            bool hasMedia = (_lastMedia != null && _lastMedia.Active && !string.IsNullOrWhiteSpace(_lastMedia.Title));
            if (hasMedia)
            {
                bool changed = (_activeMode != "Media");
                _activeMode = "Media";
                _statusDot.Visibility = Visibility.Collapsed;
                _coverBox.Visibility = Visibility.Visible;
                _eqHost.Visibility = Visibility.Visible;
                _mediaControls.Visibility = Visibility.Visible;
                _btnOtpCopy.Visibility = Visibility.Collapsed;
                _callControls.Visibility = Visibility.Collapsed;

                _txtMain.Text = _lastMedia.Title;
                _txtSub.Text = string.IsNullOrWhiteSpace(_lastMedia.Artist) ? (fa ? "پخش زنده گوشی" : "Phone Audio") : _lastMedia.Artist;
                _btnPlay.Content = VectorIcons.Create(_lastMedia.IsPlaying ? "Pause" : "Play", 11, _t.OnPrimary);

                if (_transferRingActive) { _eqHost.Visibility = Visibility.Collapsed; _vizTimer.Stop(); }
                else if (_lastMedia.IsPlaying) { _eqHost.Visibility = Visibility.Visible; if (!_vizTimer.IsEnabled) _vizTimer.Start(); }
                else { _vizTimer.Stop(); for (int i = 0; i < _eqBars.Length; i++) _eqBars[i].Height = 3.5; }

                if (changed) LuminaMotion.AnimateCrossFade(_contentHost, 220);
            }
            else
            {
                bool changed = (_activeMode != "Idle");
                _activeMode = "Idle";
                _statusDot.Visibility = Visibility.Visible;
                _statusDot.Background = ThemeTokens.BrushOf(_t.OkGreen);
                _coverBox.Visibility = Visibility.Collapsed;
                _eqHost.Visibility = Visibility.Collapsed;
                _vizTimer.Stop();
                _mediaControls.Visibility = Visibility.Collapsed;
                _btnOtpCopy.Visibility = Visibility.Collapsed;
                _callControls.Visibility = Visibility.Collapsed;

                _txtMain.Text = _deviceLabel;
                _txtSub.Text = _idleSubText;
                if (changed) LuminaMotion.AnimateCrossFade(_contentHost, 220);
            }
        }

        public UIElement BuildExpandedCommandHub(
            List<PhoneAppEntry> knownApps,
            List<PhoneNotificationItem> notifs,
            BatteryThermalSnapshot bat,
            bool lyricsOpen,
            Action closeHub,
            bool screenOff = false,
            bool dndOn = false,
            bool isTopDock = false)
        {
            ClearHubRefs();
            _hubLyricsOpen = lyricsOpen;
            _hubScreenOff = screenOff;

            bool fa = (_cfg != null && _cfg.Lang == "FA");
            bool isGlass = (_t == null || _t.IsGlass);

            StackPanel root = new StackPanel { Width = 392, FlowDirection = AppStrings.Dir(_cfg != null ? _cfg.Lang : "EN") };

            // ==================== 1. MINIMAL LUMINA SEGMENTED HEADER (Media | Tools | Search + Close) ====================
            Grid topBar = new Grid { Margin = new Thickness(0, 0, 0, 12), FlowDirection = FlowDirection.LeftToRight };
            topBar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            topBar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            topBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            Grid segGrid = new Grid();
            segGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            segGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            segGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            _hubTabMediaBtn = UiFactory.CreatePillButton(fa ? "پخش و کنترل" : "Now Playing", "Transparent", _t.OnSurfaceVar, 28, isGlass ? 10 : 14, 9.4);
            _hubTabToolsBtn = UiFactory.CreatePillButton(fa ? "تایمر و کلیپ" : "Focus & Clip", "Transparent", _t.OnSurfaceVar, 28, isGlass ? 10 : 14, 9.4);
            _hubTabSearchBtn = UiFactory.CreatePillButton(fa ? "جستجو" : "Spotlight", "Transparent", _t.OnSurfaceVar, 28, isGlass ? 10 : 14, 9.4);
            Grid.SetColumn(_hubTabMediaBtn, 0);
            Grid.SetColumn(_hubTabToolsBtn, 1);
            Grid.SetColumn(_hubTabSearchBtn, 2);
            segGrid.Children.Add(_hubTabMediaBtn);
            segGrid.Children.Add(_hubTabToolsBtn);
            segGrid.Children.Add(_hubTabSearchBtn);
            StyleHubTabButtons();

            _hubTabStrip = new Border
            {
                Background = ThemeTokens.BrushOf(isGlass ? "#1EFFFFFF" : _t.SurfaceLow),
                BorderBrush = ThemeTokens.BrushOf(isGlass ? "#28FFFFFF" : _t.WinBorder2),
                BorderThickness = new Thickness(0.85),
                CornerRadius = new CornerRadius(isGlass ? 13 : 16),
                Padding = new Thickness(3),
                Child = segGrid
            };
            Grid.SetColumn(_hubTabStrip, 0);
            topBar.Children.Add(_hubTabStrip);

            Button bClose = UiFactory.CreateIconButton("Close", 10, _t.OnSurfaceVar, isGlass ? "#1EFFFFFF" : _t.SurfaceHigh, 32, fa ? "بستن" : "Close");
            bClose.Click += delegate { if (closeHub != null) closeHub(); };
            Grid.SetColumn(bClose, 2);
            topBar.Children.Add(bClose);
            root.Children.Add(topBar);

            // ==================== 2. DYNAMIC TAB BODY HOST (Zero clutter — 1 clean view at a time!) ====================
            Border tabBodyHost = new Border();
            root.Children.Add(tabBodyHost);

            Action<string, bool> renderTab = delegate(string tabKey, bool animate)
            {
                _hubActiveTab = tabKey;
                StyleHubTabButtons();
                if (tabKey == "Media")
                {
                    tabBodyHost.Child = BuildMediaFocusView(notifs, closeHub, fa, isGlass);
                }
                else if (tabKey == "Tools")
                {
                    tabBodyHost.Child = BuildToolsFocusView(closeHub, fa, isGlass);
                }
                else
                {
                    tabBodyHost.Child = BuildSpotlightView(knownApps, closeHub, fa, isGlass);
                }
                if (animate) LuminaMotion.AnimateSheetContentSwap(tabBodyHost, 160);
            };

            _hubTabMediaBtn.Click += delegate { if (_hubActiveTab != "Media") renderTab("Media", true); };
            _hubTabToolsBtn.Click += delegate { if (_hubActiveTab != "Tools") renderTab("Tools", true); };
            _hubTabSearchBtn.Click += delegate { if (_hubActiveTab != "Search") renderTab("Search", true); };

            renderTab(_hubActiveTab, false);
            return root;
        }

        private UIElement BuildMediaFocusView(List<PhoneNotificationItem> notifs, Action closeHub, bool fa, bool isGlass)
        {
            StackPanel sp = new StackPanel();

            // 1. EDITORIAL LUMINA ALBUM CARD (Airy, balanced, synced 100% with live album cover accent!)
            byte pr, pg, pb, sr, sg, sb;
            ColorMath.ParseRgb(_t.Primary, out pr, out pg, out pb);
            ColorMath.ParseRgb(_t.SecondaryAccent ?? ColorMath.ComplementaryHex(_t.Primary, 42.0), out sr, out sg, out sb);

            LinearGradientBrush heroTint = new LinearGradientBrush(
                Color.FromArgb((byte)(isGlass ? 0x36 : 0x48), pr, pg, pb),
                Color.FromArgb((byte)(isGlass ? 0x16 : 0x26), sr, sg, sb),
                new Point(0, 0), new Point(1, 1));
            heroTint.Freeze();
            LinearGradientBrush heroRim = new LinearGradientBrush(
                Color.FromArgb(0x90, pr, pg, pb),
                Color.FromArgb(0x46, sr, sg, sb),
                new Point(0, 0), new Point(1, 1));
            heroRim.Freeze();

            StackPanel cardSp = new StackPanel { FlowDirection = FlowDirection.LeftToRight };

            Grid topRow = new Grid();
            topRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(52) });
            topRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            topRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _hubCoverBox = new Border
            {
                Width = 44, Height = 44,
                CornerRadius = new CornerRadius(isGlass ? 11 : 14),
                Background = ThemeTokens.BrushOf(_t.PrimaryCont),
                BorderBrush = ThemeTokens.BrushOf(_t.Primary),
                BorderThickness = new Thickness(1.2),
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center,
                Cursor = Cursors.Hand,
                ToolTip = fa ? "باز کردن استودیوی صوتی" : "Open Audio Studio"
            };
            if (_lastCover != null)
            {
                _hubCoverBox.Background = MakeFrozenFillBrush(_lastCover);
            }
            else
            {
                _hubCoverBox.Child = VectorIcons.Create("Audio", 22, _t.OnPrimaryCont);
            }
            _hubCoverBox.MouseLeftButtonUp += delegate { if (closeHub != null) closeHub(); if (_cb.OpenAudioStudio != null) _cb.OpenAudioStudio(); };
            Grid.SetColumn(_hubCoverBox, 0);
            topRow.Children.Add(_hubCoverBox);

            StackPanel infoCol = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 8, 0) };
            _hubTitleTxt = new TextBlock
            {
                Text = (_lastMedia != null && !string.IsNullOrWhiteSpace(_lastMedia.Title)) ? _lastMedia.Title : (fa ? "پخش موزیک گوشی" : "Phone Live Media"),
                Foreground = Brushes.White,
                FontSize = 12.8, FontWeight = FontWeights.Bold,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            _hubArtistTxt = new TextBlock
            {
                Text = (_lastMedia != null && !string.IsNullOrWhiteSpace(_lastMedia.Artist)) ? _lastMedia.Artist : (fa ? "آماده کنترل پخش" : "Ready for playback"),
                Foreground = ThemeTokens.BrushOf("#D2CBD5E1"),
                FontSize = 9.6,
                Margin = new Thickness(0, 1.5, 0, 0),
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            infoCol.Children.Add(_hubTitleTxt);
            infoCol.Children.Add(_hubArtistTxt);
            Grid.SetColumn(infoCol, 1);
            topRow.Children.Add(infoCol);

            StackPanel rightQuick = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _hubLyricsBtn = UiFactory.CreateIconButton("Lyrics", 11.5, _hubLyricsOpen ? _t.OnPrimaryCont : _t.OnSurface, _hubLyricsOpen ? _t.PrimaryCont : (isGlass ? "#22FFFFFF" : _t.SurfaceHigh), 28, fa ? "کپسول لایریکس شناور" : "Live Lyrics Capsule");
            _hubLyricsBtn.Margin = new Thickness(0, 0, 4, 0);
            _hubLyricsBtn.Click += delegate { if (_cb.ToggleLyrics != null) _cb.ToggleLyrics(); };
            Button bmA = UiFactory.CreateIconButton("Audio", 11.5, _t.OnSurface, isGlass ? "#22FFFFFF" : _t.SurfaceHigh, 28, fa ? "استودیوی صوتی" : "Audio Studio");
            bmA.Click += delegate { if (closeHub != null) closeHub(); if (_cb.OpenAudioStudio != null) _cb.OpenAudioStudio(); };
            rightQuick.Children.Add(_hubLyricsBtn);
            rightQuick.Children.Add(bmA);
            Grid.SetColumn(rightQuick, 2);
            topRow.Children.Add(rightQuick);
            cardSp.Children.Add(topRow);

            bool hasLyr = !string.IsNullOrWhiteSpace(_lastLyricLine) || !string.IsNullOrWhiteSpace(_lastLyricBot);
            StackPanel lyrLines = new StackPanel();
            _hubLyricTxt = new TextBlock
            {
                Text = string.IsNullOrWhiteSpace(_lastLyricLine) ? "" : ("♪ " + _lastLyricLine),
                Foreground = ThemeTokens.BrushOf(_t.Primary),
                FontSize = 9.6, FontWeight = FontWeights.SemiBold,
                TextAlignment = TextAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Visibility = string.IsNullOrWhiteSpace(_lastLyricLine) ? Visibility.Collapsed : Visibility.Visible
            };
            _hubLyricBotTxt = new TextBlock
            {
                Text = _lastLyricBot ?? "",
                Foreground = ThemeTokens.BrushOf("#DCE2E8F0"),
                FontSize = 8.9, Opacity = 0.88,
                TextAlignment = TextAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 1.5, 0, 0),
                Visibility = string.IsNullOrWhiteSpace(_lastLyricBot) ? Visibility.Collapsed : Visibility.Visible
            };
            lyrLines.Children.Add(_hubLyricTxt);
            lyrLines.Children.Add(_hubLyricBotTxt);
            _hubLyricBox = new Border
            {
                Background = ThemeTokens.BrushOf(_t.SurfaceLow),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(9, 5, 9, 5),
                Margin = new Thickness(0, 8, 0, 0),
                Visibility = hasLyr ? Visibility.Visible : Visibility.Collapsed,
                Child = lyrLines
            };
            cardSp.Children.Add(_hubLyricBox);

            double durSec = (_lastMedia != null && _lastMedia.DurationMs > 1000) ? (_lastMedia.DurationMs / 1000.0) : 180.0;
            double posSec = (_lastMedia != null && _lastMedia.PositionMs > 0) ? Math.Min(durSec, _lastMedia.PositionMs / 1000.0) : 0.0;
            Grid seekRow = new Grid { Margin = new Thickness(0, 6, 0, 4) };
            seekRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(34) });
            seekRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            seekRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(34) });

            _hubSeekCurTxt = new TextBlock { Text = FormatMmSs(posSec), Foreground = ThemeTokens.BrushOf("#B8CBD5E1"), FontSize = 8.2, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left };
            _hubSeekSlider = new Slider
            {
                Minimum = 0, Maximum = durSec, Value = posSec,
                IsEnabled = (_lastMedia != null && _lastMedia.Active),
                Style = UiFactory.BuildSlimSliderStyle(_t),
                VerticalAlignment = VerticalAlignment.Center
            };
            _hubSeekTotTxt = new TextBlock { Text = (_lastMedia != null && _lastMedia.DurationMs > 1000) ? FormatMmSs(durSec) : "--:--", Foreground = ThemeTokens.BrushOf("#B8CBD5E1"), FontSize = 8.2, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right };
            _hubSeekSlider.PreviewMouseLeftButtonUp += delegate
            {
                _hubSeekCurTxt.Text = FormatMmSs(_hubSeekSlider.Value);
                if (_cb.MediaSeekMs != null) _cb.MediaSeekMs((long)(_hubSeekSlider.Value * 1000.0));
            };
            Grid.SetColumn(_hubSeekCurTxt, 0); Grid.SetColumn(_hubSeekSlider, 1); Grid.SetColumn(_hubSeekTotTxt, 2);
            seekRow.Children.Add(_hubSeekCurTxt); seekRow.Children.Add(_hubSeekSlider); seekRow.Children.Add(_hubSeekTotTxt);
            cardSp.Children.Add(seekRow);

            StackPanel midCtrl = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            Button bmP = UiFactory.CreateIconButton("Prev", 11, "#FFFFFFFF", isGlass ? "#1EFFFFFF" : _t.SurfaceHigh, 26, fa ? "قبلی" : "Previous");
            bmP.Click += delegate { if (_cb.MediaPrev != null) _cb.MediaPrev(); };

            _hubPlayBtn = UiFactory.CreateIconButton((_lastMedia != null && _lastMedia.IsPlaying) ? "Pause" : "Play", 12.5, _t.OnPrimary, _t.Primary, 31, fa ? "پخش / مکث" : "Play / Pause");
            _hubPlayBtn.Margin = new Thickness(10, 0, 10, 0);
            _hubPlayBtn.Click += delegate { if (_cb.MediaPlayPause != null) _cb.MediaPlayPause(); };

            Button bmN = UiFactory.CreateIconButton("Next", 11, "#FFFFFFFF", isGlass ? "#1EFFFFFF" : _t.SurfaceHigh, 26, fa ? "بعدی" : "Next");
            bmN.Click += delegate { if (_cb.MediaNext != null) _cb.MediaNext(); };
            midCtrl.Children.Add(bmP); midCtrl.Children.Add(_hubPlayBtn); midCtrl.Children.Add(bmN);
            cardSp.Children.Add(midCtrl);

            _hubHeroCard = new Border
            {
                Background = heroTint,
                BorderBrush = heroRim,
                BorderThickness = new Thickness(1.0),
                CornerRadius = new CornerRadius(isGlass ? 15 : 18),
                Padding = new Thickness(11, 8, 11, 8),
                Margin = new Thickness(0, 0, 0, 8),
                Child = cardSp
            };
            sp.Children.Add(_hubHeroCard);

            // 2. SINGLE MINIMAL 4-ACTION UTILITY STRIP (Airy, balanced, zero 6-box clutter!)
            Grid dock4 = new Grid();
            for (int c = 0; c < 4; c++)
            {
                dock4.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                if (c < 3) dock4.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            }

            string[] icons4 = new string[] { "Shot", "Download", "Upload", _hubScreenOff ? "ScreenOff" : "ScreenOn" };
            string[] lbls4 = fa
                ? new string[] { "اسکرین‌شات", "دریافت کلیپ", "ارسال کلیپ", _hubScreenOff ? "صفحه خاموش" : "صفحه گوشی" }
                : new string[] { "Screenshot", "Pull Clip", "Push Clip", _hubScreenOff ? "Screen Off" : "Screen" };
            Action[] acts4 = new Action[]
            {
                delegate { if (closeHub != null) closeHub(); if (_cb.TakeScreenshot != null) _cb.TakeScreenshot(); },
                delegate { if (closeHub != null) closeHub(); if (_cb.PullClipboard != null) _cb.PullClipboard(); },
                delegate { if (closeHub != null) closeHub(); if (_cb.PushClipboard != null) _cb.PushClipboard(); },
                delegate { if (_cb.ToggleScreenOff != null) _cb.ToggleScreenOff(); }
            };

            for (int i = 0; i < 4; i++)
            {
                Action act = acts4[i];
                bool active = (i == 3 && _hubScreenOff);

                StackPanel col = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                Border iWrap = new Border
                {
                    Width = 28, Height = 28,
                    CornerRadius = new CornerRadius(isGlass ? 9 : 14),
                    Background = ThemeTokens.BrushOf(active ? ColorMath.SetAlpha(_t.OnPrimary, "28") : (isGlass ? "#20FFFFFF" : _t.SurfaceLow)),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Margin = new Thickness(0, 0, 0, 5),
                    Child = VectorIcons.Create(icons4[i], 14, active ? _t.OnPrimary : _t.Primary)
                };
                TextBlock lbl = new TextBlock
                {
                    Text = lbls4[i],
                    Foreground = ThemeTokens.BrushOf(active ? _t.OnPrimary : _t.OnSurface),
                    FontSize = 8.6, FontWeight = FontWeights.SemiBold,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    TextTrimming = TextTrimming.CharacterEllipsis
                };
                col.Children.Add(iWrap);
                col.Children.Add(lbl);

                Button btn = UiFactory.CreatePillButton("", active ? _t.Primary : (isGlass ? "#1EFFFFFF" : _t.SurfaceHigh), active ? _t.OnPrimary : _t.OnSurface, 60, isGlass ? 15 : 18, 8.6);
                btn.Content = col;
                btn.Padding = new Thickness(4, 6, 4, 6);
                btn.Click += delegate { act(); };
                if (i == 3)
                {
                    _hubScreenTile = btn;
                    _hubScreenIconWrap = iWrap;
                    _hubScreenLbl = lbl;
                }
                Grid.SetColumn(btn, i * 2);
                dock4.Children.Add(btn);
            }
            sp.Children.Add(dock4);

            // 3. SMART NON-MEDIA ALERT STRIP (Never duplicates the music player's own media notification!)
            PhoneNotificationItem smartNotif = FindFirstNonMediaNotification(notifs);
            if (smartNotif != null)
            {
                DockPanel nRow = new DockPanel();
                if (!string.IsNullOrEmpty(smartNotif.OtpCode))
                {
                    string otp = smartNotif.OtpCode;
                    Button bO = UiFactory.CreatePillButton((fa ? "کپی " : "Copy ") + otp, _t.OkGreen, "#FF08101A", 24, 9, 8.6);
                    bO.Padding = new Thickness(9, 0, 9, 0);
                    bO.Click += delegate(object s, RoutedEventArgs e) { e.Handled = true; try { Clipboard.SetText(otp); ShowToast("OTP: " + otp, 2.2); } catch { } };
                    DockPanel.SetDock(bO, Dock.Right); nRow.Children.Add(bO);
                }
                StackPanel nTxt = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                nTxt.Children.Add(VectorIcons.Create("Bell", 13, _t.Primary));
                StackPanel nLines = new StackPanel { Margin = new Thickness(8, 0, 0, 0) };
                nLines.Children.Add(new TextBlock { Text = smartNotif.AppName + (string.IsNullOrEmpty(smartNotif.Title) ? "" : (" • " + smartNotif.Title)), Foreground = ThemeTokens.BrushOf(_t.OnSurface), FontSize = 9.5, FontWeight = FontWeights.Bold, TextTrimming = TextTrimming.CharacterEllipsis });
                if (!string.IsNullOrEmpty(smartNotif.Text)) nLines.Children.Add(new TextBlock { Text = smartNotif.Text, Foreground = ThemeTokens.BrushOf(_t.OnSurfaceVar), FontSize = 8.5, TextTrimming = TextTrimming.CharacterEllipsis });
                nTxt.Children.Add(nLines);
                nRow.Children.Add(nTxt);
                Border nCard = new Border
                {
                    Background = ThemeTokens.BrushOf(isGlass ? "#1CFFFFFF" : _t.SurfaceCont),
                    BorderBrush = ThemeTokens.BrushOf(isGlass ? "#28FFFFFF" : _t.WinBorder2),
                    BorderThickness = new Thickness(0.85),
                    CornerRadius = new CornerRadius(isGlass ? 14 : 18),
                    Padding = new Thickness(11, 8, 11, 8),
                    Margin = new Thickness(0, 10, 0, 0),
                    Cursor = Cursors.Hand,
                    Child = nRow
                };
                nCard.MouseLeftButtonUp += delegate { if (closeHub != null) closeHub(); if (_cb.LaunchApp != null) _cb.LaunchApp(smartNotif.PackageName, smartNotif.AppName); };
                sp.Children.Add(nCard);
            }

            return sp;
        }

        private PhoneNotificationItem FindFirstNonMediaNotification(List<PhoneNotificationItem> notifs)
        {
            if (notifs == null || notifs.Count == 0) return null;
            string mediaPkg = (_lastMedia != null && _lastMedia.Active) ? (_lastMedia.PackageName ?? "") : "";
            string mediaTitle = (_lastMedia != null && _lastMedia.Active) ? (_lastMedia.Title ?? "") : "";
            for (int i = 0; i < notifs.Count; i++)
            {
                PhoneNotificationItem n = notifs[i];
                if (n == null) continue;
                if (!string.IsNullOrEmpty(mediaPkg) && string.Equals(n.PackageName, mediaPkg, StringComparison.OrdinalIgnoreCase)) continue;
                if (!string.IsNullOrEmpty(mediaTitle) && !string.IsNullOrEmpty(n.Title) && n.Title.IndexOf(mediaTitle, StringComparison.OrdinalIgnoreCase) >= 0) continue;
                if (!string.IsNullOrEmpty(mediaTitle) && !string.IsNullOrEmpty(n.Text) && n.Text.IndexOf(mediaTitle, StringComparison.OrdinalIgnoreCase) >= 0) continue;
                return n;
            }
            return null;
        }

        private UIElement BuildToolsFocusView(Action closeHub, bool fa, bool isGlass)
        {
            StackPanel sp = new StackPanel();

            // 1. Live Focus Timer Card (Pomodoro / Countdown Live Activity on the Dynamic Bar pill!)
            StackPanel tmSp = new StackPanel { FlowDirection = FlowDirection.LeftToRight };
            DockPanel tmHdr = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
            tmHdr.Children.Add(new TextBlock { Text = fa ? "تایمر تمرکز (نمایش زنده روی داینامیک بار)" : "Focus Timer (Live on Dynamic Bar)", Foreground = ThemeTokens.BrushOf(_t.OnSurfaceVar), FontSize = 9.4, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
            tmSp.Children.Add(tmHdr);

            Grid tmMain = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            tmMain.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            tmMain.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _hubTimerBigTxt = new TextBlock
            {
                Text = FormatMmSs(_timerRemainSec),
                Foreground = ThemeTokens.BrushOf(_t.OnSurface),
                FontSize = 28.0, FontWeight = FontWeights.Bold,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(_hubTimerBigTxt, 0);
            tmMain.Children.Add(_hubTimerBigTxt);

            StackPanel tmBtns = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _hubTimerStartBtn = UiFactory.CreatePillButton(_timerRunning ? (fa ? "مکث" : "Pause") : (fa ? "شروع" : "Start"), _t.Primary, _t.OnPrimary, 32, isGlass ? 11 : 16, 9.6);
            _hubTimerStartBtn.Padding = new Thickness(14, 0, 14, 0);
            _hubTimerStartBtn.Margin = new Thickness(0, 0, 6, 0);
            _hubTimerStartBtn.Click += delegate
            {
                _timerRunning = !_timerRunning;
                _lastTimerTickUtc = DateTime.UtcNow;
                _hubTimerStartBtn.Content = _timerRunning ? (fa ? "مکث" : "Pause") : (fa ? "شروع" : "Start");
                _pillTimerTxt.Text = FormatMmSs(_timerRemainSec);
                _pillTimerChip.Visibility = _timerRunning ? Visibility.Visible : Visibility.Collapsed;
            };
            Button bResetTm = UiFactory.CreateIconButton("Refresh", 12, _t.OnSurface, isGlass ? "#22FFFFFF" : _t.SurfaceHigh, 32, fa ? "ریست" : "Reset");
            bResetTm.Click += delegate
            {
                _timerRunning = false;
                _timerRemainSec = 25 * 60;
                _pillTimerChip.Visibility = Visibility.Collapsed;
                _hubTimerBigTxt.Text = FormatMmSs(_timerRemainSec);
                _hubTimerStartBtn.Content = fa ? "شروع" : "Start";
            };
            tmBtns.Children.Add(_hubTimerStartBtn);
            tmBtns.Children.Add(bResetTm);
            Grid.SetColumn(tmBtns, 1);
            tmMain.Children.Add(tmBtns);
            tmSp.Children.Add(tmMain);

            Grid preRow = new Grid();
            int[] mins = new int[] { 5, 15, 25, 45 };
            for (int c = 0; c < 4; c++) { preRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }); if (c < 3) preRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) }); }
            for (int i = 0; i < 4; i++)
            {
                int m = mins[i];
                Button bp = UiFactory.CreatePillButton(m + (fa ? " دقیقه" : " min"), isGlass ? "#1EFFFFFF" : _t.SurfaceHigh, _t.OnSurface, 26, isGlass ? 9 : 13, 8.8);
                bp.Click += delegate
                {
                    _timerRunning = true;
                    _timerRemainSec = m * 60;
                    _lastTimerTickUtc = DateTime.UtcNow;
                    _hubTimerBigTxt.Text = FormatMmSs(_timerRemainSec);
                    _hubTimerStartBtn.Content = fa ? "مکث" : "Pause";
                    _pillTimerTxt.Text = FormatMmSs(_timerRemainSec);
                    _pillTimerChip.Visibility = Visibility.Visible;
                };
                Grid.SetColumn(bp, i * 2);
                preRow.Children.Add(bp);
            }
            tmSp.Children.Add(preRow);

            sp.Children.Add(new Border
            {
                Background = ThemeTokens.BrushOf(isGlass ? "#1CFFFFFF" : _t.SurfaceCont),
                BorderBrush = ThemeTokens.BrushOf(isGlass ? "#28FFFFFF" : _t.WinBorder2),
                BorderThickness = new Thickness(0.9),
                CornerRadius = new CornerRadius(isGlass ? 16 : 20),
                Padding = new Thickness(14, 11, 14, 11),
                Margin = new Thickness(0, 0, 0, 10),
                Child = tmSp
            });

            // 2. Instant Clipboard & File Bridge Card
            StackPanel clSp = new StackPanel();
            string latestClip = "";
            try
            {
                List<string> hist = GlobalClipboardSyncManager.GetRecentHistory();
                if (hist != null && hist.Count > 0) latestClip = hist[0];
            }
            catch { }
            clSp.Children.Add(new TextBlock
            {
                Text = fa ? "آخرین کلیپ‌بورد همگام‌شده" : "Latest Synced Clipboard",
                Foreground = ThemeTokens.BrushOf(_t.Primary),
                FontSize = 9.2, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 4)
            });
            clSp.Children.Add(new TextBlock
            {
                Text = string.IsNullOrWhiteSpace(latestClip) ? (fa ? "هنوز متنی همگام نشده است." : "No synced clipboard text yet.") : latestClip,
                Foreground = ThemeTokens.BrushOf(_t.OnSurface),
                FontSize = 9.6, MaxHeight = 42, TextWrapping = TextWrapping.Wrap, TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 0, 0, 8)
            });

            Grid clBtns = new Grid();
            for (int c = 0; c < 3; c++) { clBtns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }); if (c < 2) clBtns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) }); }
            Button bPull = UiFactory.CreatePillButton(fa ? "دریافت از گوشی" : "Pull Phone", isGlass ? "#22FFFFFF" : _t.SurfaceHigh, _t.OnSurface, 30, isGlass ? 10 : 14, 8.9);
            bPull.Click += delegate { if (closeHub != null) closeHub(); if (_cb.PullClipboard != null) _cb.PullClipboard(); };
            Button bPush = UiFactory.CreatePillButton(fa ? "ارسال به گوشی" : "Push PC", _t.PrimaryCont, _t.OnPrimaryCont, 30, isGlass ? 10 : 14, 8.9);
            bPush.Click += delegate { if (closeHub != null) closeHub(); if (_cb.PushClipboard != null) _cb.PushClipboard(); };
            Button bFil = UiFactory.CreatePillButton(fa ? "فایل‌منیجر" : "File Explorer", isGlass ? "#22FFFFFF" : _t.SurfaceHigh, _t.OnSurface, 30, isGlass ? 10 : 14, 8.9);
            bFil.Click += delegate { if (closeHub != null) closeHub(); if (_cb.OpenFiles != null) _cb.OpenFiles(); };
            Grid.SetColumn(bPull, 0); Grid.SetColumn(bPush, 2); Grid.SetColumn(bFil, 4);
            clBtns.Children.Add(bPull); clBtns.Children.Add(bPush); clBtns.Children.Add(bFil);
            clSp.Children.Add(clBtns);

            // 3. Phase 3 Local Quick Dialer + Quick Document Scan + Privacy Shield Strip
            Grid dialRow = new Grid { Margin = new Thickness(0, 8, 0, 0) };
            dialRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.45, GridUnitType.Star) });
            dialRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(5) });
            dialRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            dialRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(5) });
            dialRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            dialRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(5) });
            dialRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            TextBox tbDial = UiFactory.CreateTextBox(_t, 28, 9.8);
            tbDial.ToolTip = fa ? "شماره تماس محلی (مثال: 0912...)" : "Local Quick Dialer (enter phone number)";
            Button bDial = UiFactory.CreatePillButton(fa ? "تماس" : "Dial", _t.OkGreen, "#FF050812", 28, 9, 8.8);
            bDial.Padding = new Thickness(10, 0, 10, 0);
            bDial.Click += delegate
            {
                string num = (tbDial.Text ?? "").Trim();
                if (!string.IsNullOrEmpty(num) && _cb.DialPhoneNumber != null)
                {
                    if (closeHub != null) closeHub();
                    _cb.DialPhoneNumber(num);
                }
            };
            Button bScan = UiFactory.CreatePillButton(fa ? "اسکن سند" : "Doc Scan", _t.PrimaryCont, _t.OnPrimaryCont, 28, 9, 8.6);
            bScan.Padding = new Thickness(8, 0, 8, 0);
            bScan.Click += delegate { if (closeHub != null) closeHub(); if (_cb.StartDocScan != null) _cb.StartDocScan(); };
            Button bPriv = UiFactory.CreatePillButton(fa ? "حریم خصوصی" : "Privacy", isGlass ? "#22FFFFFF" : _t.SurfaceHigh, _t.WarnAmber, 28, 9, 8.6);
            bPriv.Padding = new Thickness(8, 0, 8, 0);
            bPriv.Click += delegate { if (closeHub != null) closeHub(); if (_cb.TogglePrivacyShield != null) _cb.TogglePrivacyShield(); };

            Grid.SetColumn(tbDial, 0); Grid.SetColumn(bDial, 2); Grid.SetColumn(bScan, 4); Grid.SetColumn(bPriv, 6);
            dialRow.Children.Add(tbDial); dialRow.Children.Add(bDial); dialRow.Children.Add(bScan); dialRow.Children.Add(bPriv);
            clSp.Children.Add(dialRow);

            sp.Children.Add(new Border
            {
                Background = ThemeTokens.BrushOf(isGlass ? "#1CFFFFFF" : _t.SurfaceCont),
                BorderBrush = ThemeTokens.BrushOf(isGlass ? "#28FFFFFF" : _t.WinBorder2),
                BorderThickness = new Thickness(0.9),
                CornerRadius = new CornerRadius(isGlass ? 16 : 20),
                Padding = new Thickness(14, 11, 14, 11),
                Child = clSp
            });

            return sp;
        }

        private UIElement BuildSpotlightView(List<PhoneAppEntry> knownApps, Action closeHub, bool fa, bool isGlass)
        {
            StackPanel sp = new StackPanel();
            string ph = fa ? "جستجوی فوری اپ گوشی، گوگل یا هوش مصنوعی..." : "Search Phone Apps, Google or AI...";
            TextBox omniBox = new TextBox { Text = ph, Background = Brushes.Transparent, BorderThickness = new Thickness(0), Foreground = ThemeTokens.BrushOf("#99CBD5E1"), CaretBrush = Brushes.White, FontSize = 11.2, VerticalContentAlignment = VerticalAlignment.Center };
            StackPanel searchResults = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };

            Action<string> renderHits = delegate(string q)
            {
                searchResults.Children.Clear();
                WrapPanel hits = new WrapPanel { Orientation = Orientation.Horizontal };
                bool hasQuery = (!string.IsNullOrEmpty(q) && q != ph);
                if (knownApps != null)
                {
                    int maxShow = hasQuery ? 6 : 8;
                    int c = 0;
                    for (int i = 0; i < knownApps.Count && c < maxShow; i++)
                    {
                        PhoneAppEntry a = knownApps[i];
                        if (hasQuery && a.Name.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0 && a.PackageName.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0) continue;
                        PhoneAppEntry cap = a;
                        Button ba = UiFactory.CreatePillButton(cap.Name, isGlass ? "#22FFFFFF" : _t.SurfaceHigh, _t.OnSurface, 30, isGlass ? 11 : 15, 9.2);
                        ba.Padding = new Thickness(11, 0, 11, 0); ba.Margin = new Thickness(0, 0, 6, 6);
                        ba.Click += delegate { if (closeHub != null) closeHub(); if (_cb.LaunchApp != null) _cb.LaunchApp(cap.PackageName, cap.Name); };
                        hits.Children.Add(ba); c++;
                    }
                }
                if (hasQuery)
                {
                    Button bG = UiFactory.CreatePillButton("Google: " + q, _t.PrimaryCont, _t.OnPrimaryCont, 30, isGlass ? 11 : 15, 9.2);
                    bG.Padding = new Thickness(11, 0, 11, 0); bG.Margin = new Thickness(0, 0, 6, 6);
                    bG.Click += delegate { try { Process.Start(new ProcessStartInfo("https://www.google.com/search?q=" + Uri.EscapeDataString(q)) { UseShellExecute = true }); } catch { } if (closeHub != null) closeHub(); };
                    hits.Children.Add(bG);

                    Button bAi = UiFactory.CreatePillButton(_cfg.DexAiEngine + ": " + q, _t.Primary, _t.OnPrimary, 30, isGlass ? 11 : 15, 9.2);
                    bAi.Padding = new Thickness(11, 0, 11, 0); bAi.Margin = new Thickness(0, 0, 0, 6);
                    bAi.Click += delegate
                    {
                        string url = (_cfg.DexAiEngine == "Perplexity") ? ("https://www.perplexity.ai/search?q=" + Uri.EscapeDataString(q))
                            : ((_cfg.DexAiEngine == "ChatGPT") ? ("https://chatgpt.com/?q=" + Uri.EscapeDataString(q)) : ("https://gemini.google.com/app?q=" + Uri.EscapeDataString(q)));
                        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch { }
                        if (closeHub != null) closeHub();
                    };
                    hits.Children.Add(bAi);
                }
                searchResults.Children.Add(hits);
            };

            omniBox.GotFocus += delegate { if (omniBox.Text == ph) { omniBox.Text = ""; omniBox.Foreground = Brushes.White; } };
            omniBox.LostFocus += delegate { if (string.IsNullOrWhiteSpace(omniBox.Text)) { omniBox.Text = ph; omniBox.Foreground = ThemeTokens.BrushOf("#99CBD5E1"); } };
            omniBox.TextChanged += delegate { renderHits((omniBox.Text ?? "").Trim()); };
            omniBox.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.Key == Key.Enter)
                {
                    string q = (omniBox.Text ?? "").Trim();
                    if (!string.IsNullOrEmpty(q) && q != ph) { try { Process.Start(new ProcessStartInfo("https://www.google.com/search?q=" + Uri.EscapeDataString(q)) { UseShellExecute = true }); } catch { } if (closeHub != null) closeHub(); }
                }
            };

            Grid omniRow = new Grid { Height = 38 };
            omniRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(34) });
            omniRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            UIElement sIco = VectorIcons.Create("Scan", 14, _t.Primary);
            Grid.SetColumn(sIco, 0); omniRow.Children.Add(sIco);
            Grid.SetColumn(omniBox, 1); omniRow.Children.Add(omniBox);
            sp.Children.Add(new Border
            {
                Background = ThemeTokens.BrushOf(isGlass ? "#22FFFFFF" : _t.SurfaceLow),
                BorderBrush = ThemeTokens.BrushOf(_t.Primary),
                BorderThickness = new Thickness(1.0),
                CornerRadius = new CornerRadius(isGlass ? 14 : 18),
                Padding = new Thickness(4, 0, 10, 0),
                Child = omniRow
            });
            sp.Children.Add(searchResults);
            renderHits("");
            return sp;
        }

        private static ImageBrush MakeFrozenFillBrush(ImageSource src)
        {
            ImageBrush ib = new ImageBrush { ImageSource = src, Stretch = Stretch.UniformToFill, AlignmentX = AlignmentX.Center, AlignmentY = AlignmentY.Center };
            try { if (src != null && src.IsFrozen && ib.CanFreeze) ib.Freeze(); } catch { }
            return ib;
        }

        private static string FormatMmSs(double sec)
        {
            if (sec < 0) sec = 0;
            int s = (int)sec;
            return string.Format("{0:00}:{1:00}", s / 60, s % 60);
        }

        public void Dispose()
        {
            try { _vizTimer.Stop(); } catch { }
        }
    }
}
