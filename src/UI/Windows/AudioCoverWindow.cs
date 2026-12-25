using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using SyncFrame.Core.Models;
using SyncFrame.UI.Theme;

namespace SyncFrame.UI.Windows
{
    public class AudioCoverWindow : Window
    {
        private readonly AppConfig _cfg;
        private readonly string _cfgPath;
        private ThemeTokens _t;
        private readonly Border _frame;
        private readonly Border _coverArtBorder;
        private readonly Border _coverFallback;
        private readonly Border _overlay;
        private readonly TextBlock _txtTitle;
        private readonly TextBlock _txtArtist;
        private readonly StackPanel _lyrBox;
        private readonly TextBlock _txtLyrTop;
        private readonly TextBlock _txtLyrBot;
        private readonly Button _btnLyrToggle;
        private readonly Button _btnFav;
        private readonly Button _btnPlay;
        private readonly Button _btnPro;
        private readonly Border _edgeFill;
        private readonly Grid _edgeHost;
        private readonly Border _volHud;
        private readonly TextBlock _txtVolHud;
        private bool _showLyrics;
        private ImageSource _lastCoverRef;
        private string _lastThemePrimary = "";
        private string _lastTitle = "";
        private string _lastArtist = "";
        private string _lastLyrTop = "";
        private string _lastLyrBot = "";
        private bool? _lastIsPlaying;
        private bool? _lastIsFav;

        public AudioCoverWindow(
            AppConfig cfg,
            string cfgPath,
            ThemeTokens tokens,
            Action onPrev,
            Action onPlayPause,
            Action onNext,
            Action onToggleFav,
            Action onToCompact,
            Action onToPro,
            Action<int> onWheelDelta)
        {
            _cfg = cfg;
            _cfgPath = cfgPath;
            _t = tokens;
            _showLyrics = cfg.AudioCoverLyrics;

            Title = "SyncFrame Cover Card";
            Width = 222;
            Height = 296;
            WindowStartupLocation = WindowStartupLocation.Manual;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            Topmost = true;
            ShowInTaskbar = true;
            FontFamily = new FontFamily("Segoe UI, Tahoma");

            Rect wa = SystemParameters.WorkArea;
            Left = wa.Right - Width - 22;
            Top = wa.Bottom - Height - 22;

            Grid root = new Grid();

            // Dead-center UniformToFill ImageBrush on rounded 24px vertical portrait card!
            _coverFallback = new Border
            {
                CornerRadius = new CornerRadius(24),
                Background = ThemeTokens.GradientOf(_t.PrimaryCont, _t.WinBg2),
                Child = VectorIcons.Create("Audio", 56, _t.OnPrimaryCont, 1.5)
            };
            _coverArtBorder = new Border
            {
                CornerRadius = new CornerRadius(24),
                Visibility = Visibility.Collapsed
            };
            root.Children.Add(_coverFallback);
            root.Children.Add(_coverArtBorder);

            LinearGradientBrush scrim = new LinearGradientBrush();
            scrim.StartPoint = new Point(0, 0);
            scrim.EndPoint = new Point(0, 1);
            scrim.GradientStops.Add(new GradientStop(Color.FromArgb(0, 6, 10, 18), 0.0));
            scrim.GradientStops.Add(new GradientStop(Color.FromArgb(145, 6, 10, 18), 0.45));
            scrim.GradientStops.Add(new GradientStop(Color.FromArgb(238, 6, 10, 18), 1.0));
            scrim.Freeze();
            Border bottomScrim = new Border { CornerRadius = new CornerRadius(0, 0, 24, 24), VerticalAlignment = VerticalAlignment.Bottom, Height = 166, Background = scrim, IsHitTestVisible = false };
            root.Children.Add(bottomScrim);

            StackPanel topBtns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 9, 0, 0) };
            _btnFav = UiFactory.CreateIconButton("Heart", 11, "#FFFFFFFF", "#AA0B1020", 23, cfg.Lang == "FA" ? "افزودن / حذف از پلی‌لیست" : "Add / Remove from Active Playlist");
            _btnFav.Margin = new Thickness(0, 0, 4, 0);
            _btnFav.Click += delegate { if (onToggleFav != null) onToggleFav(); };

            _btnLyrToggle = UiFactory.CreatePillButton("💬", _showLyrics ? _t.PrimaryCont : "#AA0B1020", _showLyrics ? _t.OnPrimaryCont : "#FFFFFFFF", 23, 9, 9.5);
            _btnLyrToggle.Width = 26; _btnLyrToggle.Padding = new Thickness(0); _btnLyrToggle.Margin = new Thickness(0, 0, 4, 0);
            _btnLyrToggle.ToolTip = cfg.Lang == "FA" ? "نمایش / مخفی کردن لایریکس روی کاور" : "Toggle Lyrics on Cover Card";
            _btnLyrToggle.Click += delegate { ToggleLyrics(); };

            Button bComp = UiFactory.CreatePillButton("Bar", "#AA0B1020", "#FFFFFFFF", 23, 9, 8.6);
            bComp.Padding = new Thickness(8, 0, 8, 0); bComp.Margin = new Thickness(0, 0, 4, 0);
            bComp.Click += delegate { if (onToCompact != null) onToCompact(); };

            _btnPro = UiFactory.CreatePillButton("Pro", _t.Primary, _t.OnPrimary, 23, 9, 8.6);
            _btnPro.Padding = new Thickness(9, 0, 9, 0);
            _btnPro.Click += delegate { if (onToPro != null) onToPro(); };

            topBtns.Children.Add(_btnFav); topBtns.Children.Add(_btnLyrToggle); topBtns.Children.Add(bComp); topBtns.Children.Add(_btnPro);

            StackPanel midCtrl = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 0, 32) };
            Button bPrev = UiFactory.CreateIconButton("Prev", 14, "#FFFFFFFF", "#A60A0E1A", 32);
            bPrev.Click += delegate { if (onPrev != null) onPrev(); };
            _btnPlay = UiFactory.CreateIconButton("Play", 18, _t.OnPrimary, _t.Primary, 42);
            _btnPlay.Margin = new Thickness(8, 0, 8, 0);
            _btnPlay.Click += delegate { if (onPlayPause != null) onPlayPause(); };
            Button bNext = UiFactory.CreateIconButton("Next", 14, "#FFFFFFFF", "#A60A0E1A", 32);
            bNext.Click += delegate { if (onNext != null) onNext(); };
            midCtrl.Children.Add(bPrev); midCtrl.Children.Add(_btnPlay); midCtrl.Children.Add(bNext);

            Grid ovGrid = new Grid();
            ovGrid.Children.Add(topBtns);
            ovGrid.Children.Add(midCtrl);
            _overlay = new Border { CornerRadius = new CornerRadius(24), Background = ThemeTokens.BrushOf("#46080C18"), Opacity = 0.0, Child = ovGrid };
            root.Children.Add(_overlay);

            StackPanel footer = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(12, 0, 12, 10), IsHitTestVisible = false };
            _txtTitle = new TextBlock { Text = "SyncFrame Cover", Foreground = Brushes.White, FontSize = 12.2, FontWeight = FontWeights.Bold, TextAlignment = TextAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
            _txtArtist = new TextBlock { Text = "", Foreground = ThemeTokens.BrushOf("#CCD2E0FF"), FontSize = 9.2, TextAlignment = TextAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 1, 0, 4) };

            _lyrBox = new StackPanel { Visibility = _showLyrics ? Visibility.Visible : Visibility.Collapsed, Margin = new Thickness(0, 2, 0, 5) };
            _txtLyrTop = new TextBlock { Text = "", Foreground = ThemeTokens.BrushOf(_t.Primary), FontSize = 9.6, FontWeight = FontWeights.Bold, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, MaxHeight = 30 };
            _txtLyrBot = new TextBlock { Text = "", Foreground = ThemeTokens.BrushOf("#DDE2ECFF"), FontSize = 8.4, Opacity = 0.85, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, MaxHeight = 26 };
            _lyrBox.Children.Add(_txtLyrTop);
            _lyrBox.Children.Add(_txtLyrBot);

            _edgeHost = new Grid { Height = 3.0, Background = ThemeTokens.BrushOf("#40FFFFFF"), Margin = new Thickness(4, 2, 4, 0) };
            _edgeFill = new Border { Height = 3.0, HorizontalAlignment = HorizontalAlignment.Left, Width = 0, CornerRadius = new CornerRadius(1.5), Background = ThemeTokens.BrushOf(_t.Primary) };
            _edgeHost.Children.Add(_edgeFill);

            footer.Children.Add(_txtTitle);
            footer.Children.Add(_txtArtist);
            footer.Children.Add(_lyrBox);
            footer.Children.Add(_edgeHost);
            root.Children.Add(footer);

            _txtVolHud = new TextBlock { Text = "🔊 80%", Foreground = Brushes.White, FontSize = 11.4, FontWeight = FontWeights.Bold };
            _volHud = new Border { Background = ThemeTokens.BrushOf("#CC0A0E1A"), CornerRadius = new CornerRadius(12), Padding = new Thickness(11, 4, 11, 4), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 38, 0, 0), Visibility = Visibility.Collapsed, IsHitTestVisible = false, Child = _txtVolHud };
            root.Children.Add(_volHud);

            _frame = new Border { CornerRadius = new CornerRadius(24), BorderThickness = new Thickness(1.35), BorderBrush = ThemeTokens.GradientOf(_t.WinBorder, _t.WinBorder2), Child = root };
            Content = _frame;
            GlassWindowHelper.AttachGlass(this, cfg, 24.0);

            MouseEnter += delegate { _overlay.Opacity = 1.0; };
            MouseLeave += delegate { _overlay.Opacity = 0.0; };
            PreviewMouseWheel += delegate(object s, MouseWheelEventArgs e)
            {
                e.Handled = true;
                if (onWheelDelta != null) onWheelDelta(e.Delta);
            };
        }

        private void ToggleLyrics()
        {
            _showLyrics = !_showLyrics;
            _cfg.AudioCoverLyrics = _showLyrics;
            ConfigStore.SaveAtomic(_cfgPath, _cfg);
            _lyrBox.Visibility = _showLyrics ? Visibility.Visible : Visibility.Collapsed;
            _btnLyrToggle.Background = ThemeTokens.BrushOf(_showLyrics ? _t.PrimaryCont : "#AA0B1020");
            _btnLyrToggle.Foreground = ThemeTokens.BrushOf(_showLyrics ? _t.OnPrimaryCont : "#FFFFFFFF");
        }

        public void ShowVolumeHud(int pct)
        {
            _txtVolHud.Text = "🔊 " + pct + "%";
            _volHud.Visibility = Visibility.Visible;
        }

        public void HideVolumeHud() { _volHud.Visibility = Visibility.Collapsed; }

        public void UpdateState(string title, string artist, string lyricTop, string lyricBottom, bool isPlaying, bool isFav, double progress01, ImageSource cover, ThemeTokens tokens)
        {
            bool themeChanged = (tokens != null && !string.Equals(_lastThemePrimary, tokens.Primary, StringComparison.OrdinalIgnoreCase));
            if (themeChanged)
            {
                _t = tokens;
                _lastThemePrimary = tokens.Primary ?? "";
                _frame.BorderBrush = ThemeTokens.GradientOf(_t.WinBorder, _t.WinBorder2);
                _btnPlay.Background = ThemeTokens.BrushOf(_t.Primary);
                _btnPro.Background = ThemeTokens.BrushOf(_t.Primary);
                _btnPro.Foreground = ThemeTokens.BrushOf(_t.OnPrimary);
                _txtLyrTop.Foreground = ThemeTokens.BrushOf(_t.Primary);
                _edgeFill.Background = ThemeTokens.BrushOf(_t.Primary);
            }
            string effTitle = string.IsNullOrEmpty(title) ? "SyncFrame Cover" : title;
            if (!string.Equals(_lastTitle, effTitle, StringComparison.Ordinal)) { _lastTitle = effTitle; _txtTitle.Text = effTitle; }
            string effArtist = artist ?? "";
            if (!string.Equals(_lastArtist, effArtist, StringComparison.Ordinal)) { _lastArtist = effArtist; _txtArtist.Text = effArtist; }
            string effTop = lyricTop ?? "";
            if (!string.Equals(_lastLyrTop, effTop, StringComparison.Ordinal)) { _lastLyrTop = effTop; _txtLyrTop.Text = effTop; }
            string effBot = lyricBottom ?? "";
            if (!string.Equals(_lastLyrBot, effBot, StringComparison.Ordinal))
            {
                _lastLyrBot = effBot;
                _txtLyrBot.Text = effBot;
                _txtLyrBot.Visibility = string.IsNullOrEmpty(effBot) ? Visibility.Collapsed : Visibility.Visible;
            }
            if (!_lastIsPlaying.HasValue || _lastIsPlaying.Value != isPlaying || themeChanged)
            {
                _lastIsPlaying = isPlaying;
                _btnPlay.Content = VectorIcons.Create(isPlaying ? "Pause" : "Play", 18, _t.OnPrimary);
            }
            if (!_lastIsFav.HasValue || _lastIsFav.Value != isFav)
            {
                _lastIsFav = isFav;
                _btnFav.Background = ThemeTokens.BrushOf(isFav ? "#CCBE123C" : "#AA0B1020");
                _btnFav.Content = VectorIcons.Create("Heart", 11, isFav ? "#FFFFE4E6" : "#FFFFFFFF");
            }

            if (cover != _lastCoverRef)
            {
                _lastCoverRef = cover;
                if (cover != null)
                {
                    _coverArtBorder.Background = new ImageBrush { ImageSource = cover, Stretch = Stretch.UniformToFill, AlignmentX = AlignmentX.Center, AlignmentY = AlignmentY.Center };
                    _coverArtBorder.Visibility = Visibility.Visible;
                    _coverFallback.Visibility = Visibility.Collapsed;
                }
                else
                {
                    _coverArtBorder.Visibility = Visibility.Collapsed;
                    _coverFallback.Visibility = Visibility.Visible;
                }
            }
            double maxW = Math.Max(0, _edgeHost.ActualWidth > 10 ? _edgeHost.ActualWidth : 190.0);
            _edgeFill.Width = Math.Max(0, Math.Min(maxW, maxW * Math.Max(0.0, Math.Min(1.0, progress01))));
        }
    }
}
