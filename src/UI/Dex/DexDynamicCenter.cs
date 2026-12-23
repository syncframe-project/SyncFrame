using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using SyncFrame.Audio;
using SyncFrame.Core.Models;
using SyncFrame.Core.Native;
using SyncFrame.Services;
using SyncFrame.UI.Theme;

namespace SyncFrame.UI.Dex
{
    public class DexDynamicHubCallbacks
    {
        public Action ToggleExpanded;
        public Action MediaPrev;
        public Action MediaPlayPause;
        public Action MediaNext;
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
    }

    /// <summary>
    /// Lumina Frame Omnipotent Smart Center Dynamic Island + In-Place Morphing Active App Circle/Capsule.
    /// - Idle: shows a crisp 44x44 circle beside the Dynamic Bar displaying the last-used open Android app (+ count badge).
    /// - Hover: the CIRCLE ITSELF smoothly morphs horizontally into a unified glass capsule displaying all open app icons
    ///   with a smooth QuinticEase animation; left-click focuses any app, right-click closes it; mouse leave contracts cleanly back to circle!
    /// </summary>
    public class DexDynamicCenter
    {
        private readonly AppConfig _cfg;
        private readonly ThemeTokens _t;
        private readonly string _deviceLabel;
        private readonly DexAppIconService _iconSvc;
        private readonly DexDynamicHubCallbacks _cb;

        private readonly StackPanel _container;
        private readonly Border _pill;
        private readonly Grid _contentHost;
        private readonly Border _coverBox;
        private readonly Border _statusDot;
        private readonly StackPanel _eqMini;
        private readonly Border[] _eqBars = new Border[3];
        private readonly TextBlock _txtMain;
        private readonly TextBlock _txtSub;
        private readonly StackPanel _mediaControls;
        private readonly Button _btnPlay;
        private readonly Button _btnLyrics;
        private readonly Button _btnOtpCopy;

        // In-Place Morphing Active App Circle -> Capsule!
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
        private int _eqTick = 0;
        private DateTime _overrideUntil = DateTime.MinValue;
        private PhoneNowPlaying _lastMedia = new PhoneNowPlaying();
        private ImageSource _lastCover;

        public FrameworkElement View { get { return _container; } }
        public bool IsAppCapsuleExpanded { get { return _bubbleExpanded; } }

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
            _idleSubText = fa ? "متصل • مرکز فرمان هوشمند" : "Connected • Smart Dynamic Hub";

            _container = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };

            // ========== MAIN SMART DYNAMIC CAPSULE ==========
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

            _eqMini = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Height = 16, Margin = new Thickness(0, 0, 7, 0), Visibility = Visibility.Collapsed };
            for (int i = 0; i < 3; i++)
            {
                Border bar = new Border { Width = 3, Height = 6 + (i * 3), CornerRadius = new CornerRadius(1.5), Background = ThemeTokens.BrushOf(_t.Primary), Margin = new Thickness(1, 0, 1, 0), VerticalAlignment = VerticalAlignment.Bottom };
                _eqBars[i] = bar;
                _eqMini.Children.Add(bar);
            }
            row.Children.Add(_eqMini);

            StackPanel textSp = new StackPanel { VerticalAlignment = VerticalAlignment.Center, MaxWidth = 236, Margin = new Thickness(0, 0, 6, 0) };
            _txtMain = new TextBlock { Text = _deviceLabel, Foreground = Brushes.White, FontSize = 10.8, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
            _txtSub = new TextBlock { Text = _idleSubText, Foreground = ThemeTokens.BrushOf("#B8CBD5E1"), FontSize = 8.4, TextTrimming = TextTrimming.CharacterEllipsis };
            textSp.Children.Add(_txtMain);
            textSp.Children.Add(_txtSub);
            row.Children.Add(textSp);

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

            _mediaControls = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Collapsed };
            Button bPrev = UiFactory.CreateIconButton("Prev", 10, "#FFF1F5F9", "Transparent", 24, fa ? "آهنگ قبلی" : "Previous");
            bPrev.Click += delegate(object s, RoutedEventArgs e) { e.Handled = true; if (_cb.MediaPrev != null) _cb.MediaPrev(); };
            _btnPlay = UiFactory.CreateIconButton("Play", 11, _t.OnPrimary, _t.Primary, 27, fa ? "پخش / مکث" : "Play / Pause");
            _btnPlay.Margin = new Thickness(2, 0, 2, 0);
            _btnPlay.Click += delegate(object s, RoutedEventArgs e) { e.Handled = true; if (_cb.MediaPlayPause != null) _cb.MediaPlayPause(); };
            Button bNext = UiFactory.CreateIconButton("Next", 10, "#FFF1F5F9", "Transparent", 24, fa ? "آهنگ بعدی" : "Next");
            bNext.Click += delegate(object s, RoutedEventArgs e) { e.Handled = true; if (_cb.MediaNext != null) _cb.MediaNext(); };
            _btnLyrics = UiFactory.CreatePillButton("💬", "Transparent", "#FFE2E8F0", 24, 8, 9.6);
            _btnLyrics.Width = 26; _btnLyrics.Padding = new Thickness(0); _btnLyrics.Margin = new Thickness(3, 0, 0, 0);
            _btnLyrics.ToolTip = fa ? "کپسول لایریکس شناور (همیشه نمایان)" : "Toggle Floating Live Lyrics Capsule";
            _btnLyrics.Click += delegate(object s, RoutedEventArgs e) { e.Handled = true; if (_cb.ToggleLyrics != null) _cb.ToggleLyrics(); };
            _mediaControls.Children.Add(bPrev); _mediaControls.Children.Add(_btnPlay); _mediaControls.Children.Add(bNext); _mediaControls.Children.Add(_btnLyrics);
            row.Children.Add(_mediaControls);

            _contentHost = new Grid();
            _contentHost.Children.Add(row);

            _pill = new Border
            {
                MinWidth = 248,
                Height = 46,
                CornerRadius = new CornerRadius(23),
                Padding = new Thickness(11, 3, 12, 3),
                Background = ThemeTokens.BrushOf("#D20A1122"),
                BorderBrush = ThemeTokens.BrushOf(_t.LuminaRim ?? "#58FFFFFF"),
                BorderThickness = new Thickness(1.0),
                Cursor = Cursors.Hand,
                Effect = new DropShadowEffect { Color = Colors.Black, BlurRadius = 24, ShadowDepth = 4, Opacity = 0.48 },
                ToolTip = fa ? "کلیک = باز و بسته کردن مرکز فرمان هوشمند داینامیک بار" : "Click to Expand / Collapse Smart Dynamic Command Hub",
                Child = _contentHost
            };
            LuminaMotion.AttachInteractiveSpring(_pill, 1.022, 0.978);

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

            // ========== IN-PLACE MORPHING ACTIVE APP CIRCLE -> CAPSULE! ==========
            _appIconsRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center
            };

            _appMorphCapsule = new Border
            {
                Width = 44,
                Height = 44,
                CornerRadius = new CornerRadius(22),
                Padding = new Thickness(3),
                Background = ThemeTokens.BrushOf("#D20A1122"),
                BorderBrush = ThemeTokens.BrushOf(_t.Primary),
                BorderThickness = new Thickness(1.4),
                ClipToBounds = true,
                Cursor = Cursors.Hand,
                Effect = new DropShadowEffect { Color = Colors.Black, BlurRadius = 18, ShadowDepth = 3, Opacity = 0.46 },
                Child = _appIconsRow
            };

            _appCountTxt = new TextBlock { Text = "1", Foreground = ThemeTokens.BrushOf(_t.OnPrimary), FontSize = 8.4, FontWeight = FontWeights.Bold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            _appCountBadge = new Border
            {
                MinWidth = 17, Height = 17, CornerRadius = new CornerRadius(8.5),
                Background = ThemeTokens.BrushOf(_t.Primary),
                BorderBrush = ThemeTokens.BrushOf("#FF0A1122"),
                BorderThickness = new Thickness(1.2),
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, -3, -3, 0),
                Visibility = Visibility.Collapsed,
                IsHitTestVisible = false,
                Child = _appCountTxt
            };

            _appBubbleHost = new Grid
            {
                Height = 46,
                Margin = new Thickness(10, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Visibility = Visibility.Collapsed
            };
            _appBubbleHost.Children.Add(_appMorphCapsule);
            _appBubbleHost.Children.Add(_appCountBadge);

            _appBubbleHost.MouseEnter += delegate
            {
                if (_currentOpenApps.Count > 1) MorphAppBubble(true);
            };
            _appBubbleHost.MouseLeave += delegate
            {
                if (_bubbleExpanded) MorphAppBubble(false);
            };
            _container.Children.Add(_appBubbleHost);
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
                    Width = sz,
                    Height = sz,
                    CornerRadius = new CornerRadius(sz / 2.0),
                    Margin = _bubbleExpanded ? new Thickness(3, 0, 3, 0) : new Thickness(0),
                    BorderBrush = ThemeTokens.BrushOf(isTop && _bubbleExpanded ? _t.Primary : "#38FFFFFF"),
                    BorderThickness = new Thickness(isTop && _bubbleExpanded ? 1.5 : 0.7),
                    Cursor = Cursors.Hand,
                    ToolTip = info.Label + (fa ? "\nکلیک = نمایش روی صفحه  |  راست‌کلیک = بستن" : "\nClick = Bring to Front  |  Right-Click = Close")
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
                    if (_cb.CloseOpenApp != null) _cb.CloseOpenApp(capPkg, capLbl);
                };
                _appIconsRow.Children.Add(icoCircle);
            }
        }

        public void SetExpandedHighlight(bool expanded)
        {
            _pill.BorderBrush = ThemeTokens.BrushOf(expanded ? _t.Primary : (_t.LuminaRim ?? "#58FFFFFF"));
        }

        public void SetLyricsActive(bool open)
        {
            _btnLyrics.Background = ThemeTokens.BrushOf(open ? _t.PrimaryCont : "Transparent");
            _btnLyrics.Foreground = ThemeTokens.BrushOf(open ? _t.OnPrimaryCont : "#FFE2E8F0");
        }

        public void UpdateTelemetry(BatteryThermalSnapshot bat)
        {
            if (bat == null) return;
            bool fa = (_cfg != null && _cfg.Lang == "FA");
            _idleSubText = string.Format("{0}  •  {1}", bat.ShortChipText, fa ? "کلیک = مرکز فرمان هوشمند" : "Click = Smart Command Hub");
            if (_activeMode == "Idle") _txtSub.Text = _idleSubText;
        }

        public void UpdateOpenAppsBubble(List<ChildAppWindowInfo> openApps)
        {
            List<ChildAppWindowInfo> next = openApps ?? new List<ChildAppWindowInfo>();
            if (next.Count == 0)
            {
                _currentOpenApps = next;
                _latestOpenPkg = "";
                _bubbleExpanded = false;
                if (_appBubbleHost.Visibility == Visibility.Visible)
                {
                    _appBubbleHost.Visibility = Visibility.Collapsed;
                    _appMorphCapsule.BeginAnimation(FrameworkElement.WidthProperty, null);
                    _appMorphCapsule.Width = 44;
                }
                return;
            }

            bool firstAppear = (_appBubbleHost.Visibility != Visibility.Visible);
            bool listChanged = (next.Count != _currentOpenApps.Count) ||
                               !string.Equals(_latestOpenPkg, next[0].PackageName, StringComparison.OrdinalIgnoreCase);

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
                circle.Background = new ImageBrush { ImageSource = cached, Stretch = Stretch.UniformToFill, AlignmentX = AlignmentX.Center, AlignmentY = AlignmentY.Center };
                return;
            }
            string accent = AppConfig.PickAppAccentHex(pkg);
            string fbKey = DexAppIconService.GetBrandedFallbackIconKey(pkg, label);
            circle.Background = ThemeTokens.GradientOf(accent, ColorMath.SetAlpha(accent, "CC"));
            if (!string.IsNullOrEmpty(fbKey))
            {
                circle.Child = VectorIcons.Create(fbKey, 17, "#FFFFFFFF");
            }
            else
            {
                string init = string.IsNullOrWhiteSpace(label) ? "A" : (label.Trim().Length >= 2 ? label.Trim().Substring(0, 2).ToUpperInvariant() : label.Trim().ToUpperInvariant());
                circle.Child = new TextBlock { Text = init, Foreground = Brushes.White, FontSize = 12.5, FontWeight = FontWeights.Bold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            }
        }

        public void UpdateMedia(PhoneNowPlaying media, ImageSource cover)
        {
            _lastMedia = media ?? new PhoneNowPlaying();
            if (cover != null && cover != _lastCover)
            {
                _lastCover = cover;
                _coverBox.Child = null;
                _coverBox.Background = new ImageBrush { ImageSource = cover, Stretch = Stretch.UniformToFill, AlignmentX = AlignmentX.Center, AlignmentY = AlignmentY.Center };
            }
            if (DateTime.Now > _overrideUntil) RefreshState();
        }

        public void ShowNotification(PhoneNotificationItem n)
        {
            if (n == null) return;
            bool fa = (_cfg != null && _cfg.Lang == "FA");
            _activeMode = "Notif";
            _activeNotifPkg = n.PackageName ?? "";
            _activeNotifApp = n.AppName ?? "App";
            _activeOtp = n.OtpCode ?? "";
            _overrideUntil = DateTime.Now.AddSeconds(string.IsNullOrEmpty(_activeOtp) ? 5.2 : 9.5);

            _statusDot.Visibility = Visibility.Visible;
            _statusDot.Background = ThemeTokens.BrushOf(string.IsNullOrEmpty(_activeOtp) ? _t.Primary : _t.OkGreen);
            _coverBox.Visibility = Visibility.Collapsed;
            _eqMini.Visibility = Visibility.Collapsed;
            _mediaControls.Visibility = Visibility.Collapsed;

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
            _statusDot.Visibility = Visibility.Visible;
            _statusDot.Background = ThemeTokens.BrushOf(_t.Primary);
            _coverBox.Visibility = Visibility.Collapsed;
            _eqMini.Visibility = Visibility.Collapsed;
            _mediaControls.Visibility = Visibility.Collapsed;
            _btnOtpCopy.Visibility = Visibility.Collapsed;
            _txtMain.Text = message ?? "";
            _txtSub.Text = "SyncFrame Lumina";
            LuminaMotion.AnimateCrossFade(_contentHost, 180);
        }

        public void TickRefresh(bool transferActive)
        {
            bool fa = (_cfg != null && _cfg.Lang == "FA");
            if (_eqMini.Visibility == Visibility.Visible)
            {
                _eqTick++;
                bool playing = (_lastMedia != null && _lastMedia.IsPlaying);
                for (int i = 0; i < 3; i++)
                {
                    _eqBars[i].Height = playing
                        ? (4.0 + 11.0 * Math.Abs(Math.Sin((_eqTick * 0.65) + (i * 1.15))))
                        : 4.0;
                }
            }

            if (transferActive)
            {
                if (_activeMode != "Transfer")
                {
                    _activeMode = "Transfer";
                    _statusDot.Visibility = Visibility.Visible;
                    _statusDot.Background = ThemeTokens.BrushOf(_t.WarnAmber);
                    _coverBox.Visibility = Visibility.Collapsed;
                    _eqMini.Visibility = Visibility.Collapsed;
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
            bool hasMedia = (_lastMedia != null && _lastMedia.Active && !string.IsNullOrWhiteSpace(_lastMedia.Title));
            if (hasMedia)
            {
                bool changed = (_activeMode != "Media");
                _activeMode = "Media";
                _statusDot.Visibility = Visibility.Collapsed;
                _coverBox.Visibility = Visibility.Visible;
                _eqMini.Visibility = Visibility.Visible;
                _mediaControls.Visibility = Visibility.Visible;
                _btnOtpCopy.Visibility = Visibility.Collapsed;

                _txtMain.Text = _lastMedia.Title;
                _txtSub.Text = string.IsNullOrWhiteSpace(_lastMedia.Artist) ? (fa ? "پخش زنده گوشی" : "Phone Audio") : _lastMedia.Artist;
                _btnPlay.Content = VectorIcons.Create(_lastMedia.IsPlaying ? "Pause" : "Play", 11, _t.OnPrimary);
                if (changed) LuminaMotion.AnimateCrossFade(_contentHost, 220);
            }
            else
            {
                bool changed = (_activeMode != "Idle");
                _activeMode = "Idle";
                _statusDot.Visibility = Visibility.Visible;
                _statusDot.Background = ThemeTokens.BrushOf(_t.OkGreen);
                _coverBox.Visibility = Visibility.Collapsed;
                _eqMini.Visibility = Visibility.Collapsed;
                _mediaControls.Visibility = Visibility.Collapsed;
                _btnOtpCopy.Visibility = Visibility.Collapsed;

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
            Action closeHub)
        {
            bool fa = (_cfg != null && _cfg.Lang == "FA");
            StackPanel root = new StackPanel { Width = 472 };

            Grid hdr = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            StackPanel hLeft = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            hLeft.Children.Add(new Border { Width = 8, Height = 8, CornerRadius = new CornerRadius(4), Background = ThemeTokens.BrushOf(_t.OkGreen), Margin = new Thickness(2, 0, 7, 0) });
            hLeft.Children.Add(new TextBlock { Text = fa ? "مرکز فرمان هوشمند Lumina" : "Lumina Smart Dynamic Hub", Foreground = Brushes.White, FontSize = 12.6, FontWeight = FontWeights.Bold });
            hdr.Children.Add(hLeft);

            hdr.Children.Add(new TextBlock
            {
                Text = (bat != null ? bat.ShortChipText : "--%") + "  •  " + _deviceLabel,
                Foreground = ThemeTokens.BrushOf(_t.Primary),
                FontSize = 9.4, FontWeight = FontWeights.SemiBold,
                HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center
            });
            root.Children.Add(hdr);

            string ph = fa ? "جستجوی فوری اپ گوشی، گوگل یا هوش مصنوعی..." : "Instant search: Phone Apps, Google or AI...";
            TextBox omniBox = new TextBox
            {
                Text = ph, Background = Brushes.Transparent, BorderThickness = new Thickness(0),
                Foreground = ThemeTokens.BrushOf("#99CBD5E1"), CaretBrush = Brushes.White,
                FontSize = 11.4, VerticalContentAlignment = VerticalAlignment.Center
            };
            StackPanel searchResults = new StackPanel { Margin = new Thickness(0, 4, 0, 6), Visibility = Visibility.Collapsed };

            omniBox.GotFocus += delegate { if (omniBox.Text == ph) { omniBox.Text = ""; omniBox.Foreground = Brushes.White; } };
            omniBox.LostFocus += delegate { if (string.IsNullOrWhiteSpace(omniBox.Text)) { omniBox.Text = ph; omniBox.Foreground = ThemeTokens.BrushOf("#99CBD5E1"); } };
            omniBox.TextChanged += delegate
            {
                searchResults.Children.Clear();
                string q = (omniBox.Text ?? "").Trim();
                if (q.Length == 0 || q == ph) { searchResults.Visibility = Visibility.Collapsed; return; }
                searchResults.Visibility = Visibility.Visible;

                WrapPanel hits = new WrapPanel { Orientation = Orientation.Horizontal };
                if (knownApps != null)
                {
                    int c = 0;
                    for (int i = 0; i < knownApps.Count && c < 5; i++)
                    {
                        PhoneAppEntry a = knownApps[i];
                        if (a.Name.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0 || a.PackageName.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            PhoneAppEntry cap = a;
                            Button ba = UiFactory.CreatePillButton("▶ " + cap.Name, _t.PrimaryCont, _t.OnPrimaryCont, 26, 9, 9.2);
                            ba.Padding = new Thickness(9, 0, 9, 0); ba.Margin = new Thickness(0, 2, 4, 2);
                            ba.Click += delegate { if (closeHub != null) closeHub(); if (_cb.LaunchApp != null) _cb.LaunchApp(cap.PackageName, cap.Name); };
                            hits.Children.Add(ba);
                            c++;
                        }
                    }
                }
                Button bG = UiFactory.CreatePillButton("G  " + (fa ? "گوگل" : "Google"), "#30FFFFFF", "#FFFFFFFF", 26, 9, 9.0);
                bG.Padding = new Thickness(9, 0, 9, 0); bG.Margin = new Thickness(0, 2, 4, 2);
                bG.Click += delegate { try { Process.Start(new ProcessStartInfo("https://www.google.com/search?q=" + Uri.EscapeDataString(q)) { UseShellExecute = true }); } catch { } if (closeHub != null) closeHub(); };
                hits.Children.Add(bG);

                Button bAi = UiFactory.CreatePillButton("✦ " + _cfg.DexAiEngine, "#386750A4", "#FFFFFFFF", 26, 9, 9.0);
                bAi.Padding = new Thickness(9, 0, 9, 0); bAi.Margin = new Thickness(0, 2, 0, 2);
                bAi.Click += delegate
                {
                    string url = (_cfg.DexAiEngine == "Perplexity") ? ("https://www.perplexity.ai/search?q=" + Uri.EscapeDataString(q))
                        : ((_cfg.DexAiEngine == "ChatGPT") ? ("https://chatgpt.com/?q=" + Uri.EscapeDataString(q)) : ("https://gemini.google.com/app?q=" + Uri.EscapeDataString(q)));
                    try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch { }
                    if (closeHub != null) closeHub();
                };
                hits.Children.Add(bAi);
                searchResults.Children.Add(hits);
            };
            omniBox.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.Key == Key.Enter)
                {
                    string q = (omniBox.Text ?? "").Trim();
                    if (!string.IsNullOrEmpty(q) && q != ph)
                    {
                        try { Process.Start(new ProcessStartInfo("https://www.google.com/search?q=" + Uri.EscapeDataString(q)) { UseShellExecute = true }); } catch { }
                        if (closeHub != null) closeHub();
                    }
                }
            };

            Grid omniRow = new Grid { Height = 36 };
            omniRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(30) });
            omniRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            UIElement sIco = VectorIcons.Create("Scan", 13, _t.Primary);
            Grid.SetColumn(sIco, 0); omniRow.Children.Add(sIco);
            Grid.SetColumn(omniBox, 1); omniRow.Children.Add(omniBox);
            root.Children.Add(new Border { Background = ThemeTokens.BrushOf("#2CFFFFFF"), BorderBrush = ThemeTokens.BrushOf("#3AFFFFFF"), BorderThickness = new Thickness(0.8), CornerRadius = new CornerRadius(12), Padding = new Thickness(4, 0, 8, 0), Margin = new Thickness(0, 0, 0, 6), Child = omniRow });
            root.Children.Add(searchResults);

            Grid medGrid = new Grid();
            medGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(60) });
            medGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            medGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            Border mCov = new Border { Width = 52, Height = 52, CornerRadius = new CornerRadius(12), Background = ThemeTokens.BrushOf(_t.PrimaryCont) };
            if (_lastCover != null) mCov.Background = new ImageBrush { ImageSource = _lastCover, Stretch = Stretch.UniformToFill, AlignmentX = AlignmentX.Center, AlignmentY = AlignmentY.Center };
            else mCov.Child = VectorIcons.Create("Audio", 22, _t.OnPrimaryCont);
            Grid.SetColumn(mCov, 0); medGrid.Children.Add(mCov);

            StackPanel mTxt = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 8, 0) };
            mTxt.Children.Add(new TextBlock { Text = (_lastMedia != null && !string.IsNullOrWhiteSpace(_lastMedia.Title)) ? _lastMedia.Title : (fa ? "پخش موزیک گوشی" : "Phone Live Media"), Foreground = Brushes.White, FontSize = 11.4, FontWeight = FontWeights.Bold, TextTrimming = TextTrimming.CharacterEllipsis });
            mTxt.Children.Add(new TextBlock { Text = (_lastMedia != null && !string.IsNullOrWhiteSpace(_lastMedia.Artist)) ? _lastMedia.Artist : (fa ? "آماده کنترل پخش" : "Ready for media controls"), Foreground = ThemeTokens.BrushOf("#B8CBD5E1"), FontSize = 9.2, TextTrimming = TextTrimming.CharacterEllipsis });
            Grid.SetColumn(mTxt, 1); medGrid.Children.Add(mTxt);

            StackPanel mBtns = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            Button bmP = UiFactory.CreateIconButton("Prev", 11, "#FFFFFFFF", "#26FFFFFF", 28);
            bmP.Click += delegate { if (_cb.MediaPrev != null) _cb.MediaPrev(); };
            Button bmPl = UiFactory.CreateIconButton((_lastMedia != null && _lastMedia.IsPlaying) ? "Pause" : "Play", 13, _t.OnPrimary, _t.Primary, 32);
            bmPl.Margin = new Thickness(4, 0, 4, 0);
            bmPl.Click += delegate { if (_cb.MediaPlayPause != null) _cb.MediaPlayPause(); };
            Button bmN = UiFactory.CreateIconButton("Next", 11, "#FFFFFFFF", "#26FFFFFF", 28);
            bmN.Click += delegate { if (_cb.MediaNext != null) _cb.MediaNext(); };
            Button bmL = UiFactory.CreatePillButton("💬", lyricsOpen ? _t.PrimaryCont : "#26FFFFFF", lyricsOpen ? _t.OnPrimaryCont : "#FFFFFFFF", 28, 9, 10.0);
            bmL.Width = 28; bmL.Padding = new Thickness(0); bmL.Margin = new Thickness(5, 0, 3, 0);
            bmL.Click += delegate { if (_cb.ToggleLyrics != null) _cb.ToggleLyrics(); };
            Button bmA = UiFactory.CreateIconButton("Audio", 12, _t.Primary, "#26FFFFFF", 28, fa ? "استودیوی صوتی" : "Open Audio Studio");
            bmA.Click += delegate { if (closeHub != null) closeHub(); if (_cb.OpenAudioStudio != null) _cb.OpenAudioStudio(); };
            mBtns.Children.Add(bmP); mBtns.Children.Add(bmPl); mBtns.Children.Add(bmN); mBtns.Children.Add(bmL); mBtns.Children.Add(bmA);
            Grid.SetColumn(mBtns, 2); medGrid.Children.Add(mBtns);

            root.Children.Add(new Border { Background = ThemeTokens.BrushOf(_t.SurfaceCont), CornerRadius = new CornerRadius(14), Padding = new Thickness(9, 8, 9, 8), Margin = new Thickness(0, 2, 0, 8), Child = medGrid });

            Grid actGrid = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            for (int c = 0; c < 3; c++) { actGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }); if (c < 2) actGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) }); }
            actGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            actGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(6) });
            actGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            string[] labels = fa
                ? new string[] { "📷 اسکرین‌شات", "📋 دریافت کلیپ", "📤 ارسال کلیپ", "📁 فایل‌منیجر", "🌙 صفحه گوشی", "🔕 سکوت (DND)" }
                : new string[] { "📷 Screenshot", "📋 Pull Clip", "📤 Push Clip", "📁 Files", "🌙 Phone Screen", "🔕 Toggle DND" };
            Action[] actions = new Action[]
            {
                delegate { if (closeHub != null) closeHub(); if (_cb.TakeScreenshot != null) _cb.TakeScreenshot(); },
                delegate { if (closeHub != null) closeHub(); if (_cb.PullClipboard != null) _cb.PullClipboard(); },
                delegate { if (closeHub != null) closeHub(); if (_cb.PushClipboard != null) _cb.PushClipboard(); },
                delegate { if (closeHub != null) closeHub(); if (_cb.OpenFiles != null) _cb.OpenFiles(); },
                delegate { if (_cb.ToggleScreenOff != null) _cb.ToggleScreenOff(); },
                delegate { if (_cb.ToggleDnd != null) _cb.ToggleDnd(); }
            };
            for (int i = 0; i < 6; i++)
            {
                Action act = actions[i];
                Button ba = UiFactory.CreatePillButton(labels[i], "#28FFFFFF", "#FFF1F5F9", 31, 10, 9.4);
                ba.Click += delegate { act(); };
                Grid.SetRow(ba, (i / 3) * 2); Grid.SetColumn(ba, (i % 3) * 2);
                actGrid.Children.Add(ba);
            }
            root.Children.Add(actGrid);

            if (notifs != null && notifs.Count > 0)
            {
                PhoneNotificationItem n = notifs[0];
                DockPanel nRow = new DockPanel();
                if (!string.IsNullOrEmpty(n.OtpCode))
                {
                    string otp = n.OtpCode;
                    Button bO = UiFactory.CreatePillButton((fa ? "کپی " : "Copy ") + otp, _t.OkGreen, "#FF08101A", 22, 8, 8.8);
                    bO.Padding = new Thickness(8, 0, 8, 0);
                    bO.Click += delegate(object s, RoutedEventArgs e) { e.Handled = true; try { Clipboard.SetText(otp); ShowToast("✓ OTP: " + otp, 2.2); } catch { } };
                    DockPanel.SetDock(bO, Dock.Right); nRow.Children.Add(bO);
                }
                StackPanel nTxt = new StackPanel();
                nTxt.Children.Add(new TextBlock { Text = "🔔 " + n.AppName + (string.IsNullOrEmpty(n.Title) ? "" : (" • " + n.Title)), Foreground = Brushes.White, FontSize = 9.8, FontWeight = FontWeights.Bold, TextTrimming = TextTrimming.CharacterEllipsis });
                if (!string.IsNullOrEmpty(n.Text))
                    nTxt.Children.Add(new TextBlock { Text = n.Text, Foreground = ThemeTokens.BrushOf(_t.OnSurfaceVar), FontSize = 8.8, TextTrimming = TextTrimming.CharacterEllipsis });
                nRow.Children.Add(nTxt);
                Border nCard = new Border { Background = ThemeTokens.BrushOf(_t.SurfaceLow), CornerRadius = new CornerRadius(11), Padding = new Thickness(9, 6, 9, 6), Cursor = Cursors.Hand, Child = nRow };
                nCard.MouseLeftButtonUp += delegate { if (closeHub != null) closeHub(); if (_cb.LaunchApp != null) _cb.LaunchApp(n.PackageName, n.AppName); };
                root.Children.Add(nCard);
            }
            return root;
        }
    }
}
