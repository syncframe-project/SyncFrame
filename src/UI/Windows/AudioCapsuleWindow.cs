using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using SyncFrame.Core.Models;
using SyncFrame.UI.Theme;

namespace SyncFrame.UI.Windows
{
    public class AudioCapsuleWindow : Window
    {
        private readonly AppConfig _cfg;
        private readonly string _cfgPath;
        private ThemeTokens _t;
        private readonly Border _shell;
        private readonly Border _coverArtBorder;
        private readonly Border _coverFallback;
        private readonly TextBlock _txtTitle;
        private readonly TextBlock _txtSub;
        private readonly Button _btnPlay;
        private readonly Button _btnFav;
        private readonly Button _btnLyrToggle;
        private readonly Border _lyrDrawer;
        private readonly TextBlock _txtLyrTop;
        private readonly TextBlock _txtLyrBot;
        private readonly Border _volHud;
        private readonly TextBlock _txtVolHud;
        private readonly Border _edgeFill;
        private readonly Grid _edgeHost;
        private bool _showLyrics;
        private ImageSource _lastCoverRef;
        private string _lastThemePrimary = "";
        private string _lastTitle = "";
        private string _lastSub = "";
        private string _lastLyrTop = "";
        private string _lastLyrBot = "";
        private bool? _lastIsPlaying;
        private bool? _lastIsFav;

        public AudioCapsuleWindow(
            AppConfig cfg,
            string cfgPath,
            ThemeTokens tokens,
            Action onPrev,
            Action onPlayPause,
            Action onNext,
            Action onToggleFav,
            Action onToCover,
            Action onToPro,
            Action<int> onWheelDelta)
        {
            _cfg = cfg;
            _cfgPath = cfgPath;
            _t = tokens;
            _showLyrics = cfg.AudioCompactLyrics;

            Title = "SyncFrame Dynamic Music Bar";
            Width = 432;
            Height = _showLyrics ? 86 : 48;
            WindowStartupLocation = WindowStartupLocation.Manual;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            Topmost = true;
            ShowInTaskbar = true;
            FontFamily = new FontFamily("Segoe UI, Tahoma");

            Rect wa = SystemParameters.WorkArea;
            Left = wa.Left + (wa.Width - Width) / 2.0;
            Top = wa.Top + 12;

            Grid host = new Grid();
            StackPanel stack = new StackPanel();

            Grid row = new Grid { Height = 44, Margin = new Thickness(7, 1, 7, 0) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(36) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            Grid covHost = new Grid { Width = 32, Height = 32, VerticalAlignment = VerticalAlignment.Center, Cursor = System.Windows.Input.Cursors.Hand, ToolTip = "Cover Card" };
            _coverFallback = new Border { CornerRadius = new CornerRadius(16), Background = ThemeTokens.BrushOf(_t.PrimaryCont), Child = VectorIcons.Create("Audio", 14, _t.OnPrimaryCont) };
            _coverArtBorder = new Border { CornerRadius = new CornerRadius(16), Visibility = Visibility.Collapsed };
            covHost.Children.Add(_coverFallback);
            covHost.Children.Add(_coverArtBorder);
            covHost.MouseLeftButtonUp += delegate { if (onToCover != null) onToCover(); };
            Grid.SetColumn(covHost, 0);
            row.Children.Add(covHost);

            StackPanel info = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(5, 0, 6, 0) };
            _txtTitle = new TextBlock { Text = "SyncFrame Music", Foreground = ThemeTokens.BrushOf(_t.OnSurface), FontSize = 10.6, FontWeight = FontWeights.Bold, TextTrimming = TextTrimming.CharacterEllipsis };
            _txtSub = new TextBlock { Text = "", Foreground = ThemeTokens.BrushOf(_t.OnSurfaceVar), FontSize = 8.4, Opacity = 0.85, TextTrimming = TextTrimming.CharacterEllipsis };
            info.Children.Add(_txtTitle);
            info.Children.Add(_txtSub);
            Grid.SetColumn(info, 1);
            row.Children.Add(info);

            StackPanel ctrls = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            Button bPrev = UiFactory.CreateIconButton("Prev", 11, _t.OnSurface, "Transparent", 24, "Previous");
            bPrev.Click += delegate { if (onPrev != null) onPrev(); };
            _btnPlay = UiFactory.CreateIconButton("Play", 12, _t.OnPrimary, _t.Primary, 28, "Play / Pause");
            _btnPlay.Margin = new Thickness(2, 0, 2, 0);
            _btnPlay.Click += delegate { if (onPlayPause != null) onPlayPause(); };
            Button bNext = UiFactory.CreateIconButton("Next", 11, _t.OnSurface, "Transparent", 24, "Next");
            bNext.Click += delegate { if (onNext != null) onNext(); };

            _btnFav = UiFactory.CreateIconButton("Heart", 11, _t.OnSurfaceVar, "Transparent", 24, cfg.Lang == "FA" ? "افزودن / حذف از پلی‌لیست" : "Add / Remove from Active Playlist");
            _btnFav.Margin = new Thickness(3, 0, 1, 0);
            _btnFav.Click += delegate { if (onToggleFav != null) onToggleFav(); };

            _btnLyrToggle = UiFactory.CreatePillButton("💬", _showLyrics ? _t.PrimaryCont : "Transparent", _showLyrics ? _t.OnPrimaryCont : _t.OnSurfaceVar, 24, 12, 10.0);
            _btnLyrToggle.Width = 24; _btnLyrToggle.Padding = new Thickness(0); _btnLyrToggle.Margin = new Thickness(1, 0, 1, 0);
            _btnLyrToggle.ToolTip = cfg.Lang == "FA" ? "نمایش / مخفی کردن لایریکس در داینامیک بار" : "Toggle Live Lyrics in Dynamic Bar";
            _btnLyrToggle.Click += delegate { ToggleLyricsDrawer(); };

            Button bCov = UiFactory.CreateIconButton("Camera", 11, _t.OnSurfaceVar, "Transparent", 24, "Cover Player");
            bCov.Click += delegate { if (onToCover != null) onToCover(); };

            Button bExp = UiFactory.CreateIconButton("Expand", 11, _t.Primary, "Transparent", 24, "Expand Audio");
            bExp.Click += delegate { if (onToPro != null) onToPro(); };

            ctrls.Children.Add(bPrev); ctrls.Children.Add(_btnPlay); ctrls.Children.Add(bNext);
            ctrls.Children.Add(_btnFav); ctrls.Children.Add(_btnLyrToggle); ctrls.Children.Add(bCov); ctrls.Children.Add(bExp);
            Grid.SetColumn(ctrls, 2);
            row.Children.Add(ctrls);
            stack.Children.Add(row);

            StackPanel lyrSp = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            _txtLyrTop = new TextBlock { Text = "", Foreground = ThemeTokens.BrushOf(_t.Primary), FontSize = 9.8, FontWeight = FontWeights.Bold, TextAlignment = TextAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
            _txtLyrBot = new TextBlock { Text = "", Foreground = ThemeTokens.BrushOf(_t.OnSurfaceVar), FontSize = 8.6, Opacity = 0.85, TextAlignment = TextAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
            lyrSp.Children.Add(_txtLyrTop);
            lyrSp.Children.Add(_txtLyrBot);
            _lyrDrawer = new Border
            {
                Height = 36,
                Margin = new Thickness(14, 0, 14, 2),
                Visibility = _showLyrics ? Visibility.Visible : Visibility.Collapsed,
                Child = lyrSp
            };
            stack.Children.Add(_lyrDrawer);

            _edgeHost = new Grid { Height = 2.5, Margin = new Thickness(20, 0, 20, 1.5), Background = ThemeTokens.BrushOf("#28FFFFFF") };
            _edgeFill = new Border { Height = 2.5, HorizontalAlignment = HorizontalAlignment.Left, Width = 0, CornerRadius = new CornerRadius(1.25), Background = ThemeTokens.BrushOf(_t.Primary) };
            _edgeHost.Children.Add(_edgeFill);
            stack.Children.Add(_edgeHost);

            host.Children.Add(stack);

            _txtVolHud = new TextBlock { Text = "🔊 80%", Foreground = Brushes.White, FontSize = 10.6, FontWeight = FontWeights.Bold };
            _volHud = new Border
            {
                Background = ThemeTokens.BrushOf("#D40A0E1A"),
                CornerRadius = new CornerRadius(14),
                Padding = new Thickness(12, 3, 12, 3),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Visibility = Visibility.Collapsed,
                IsHitTestVisible = false,
                Child = _txtVolHud
            };
            host.Children.Add(_volHud);

            _shell = UiFactory.CreateGlassShell(_t, new Thickness(0), host, 24.0, false);
            Content = _shell;
            GlassWindowHelper.AttachGlass(this, cfg, 24.0);

            PreviewMouseWheel += delegate(object s, System.Windows.Input.MouseWheelEventArgs e)
            {
                e.Handled = true;
                if (onWheelDelta != null) onWheelDelta(e.Delta);
            };
        }

        private void ToggleLyricsDrawer()
        {
            _showLyrics = !_showLyrics;
            _cfg.AudioCompactLyrics = _showLyrics;
            ConfigStore.SaveAtomic(_cfgPath, _cfg);
            _lyrDrawer.Visibility = _showLyrics ? Visibility.Visible : Visibility.Collapsed;
            _btnLyrToggle.Background = ThemeTokens.BrushOf(_showLyrics ? _t.PrimaryCont : "Transparent");
            _btnLyrToggle.Foreground = ThemeTokens.BrushOf(_showLyrics ? _t.OnPrimaryCont : _t.OnSurfaceVar);
            Height = _showLyrics ? 86 : 48;
            GlassWindowHelper.RefreshClip(this, 24.0);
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
                _shell.Background = ThemeTokens.GradientOf(_t.WinBg, _t.WinBg2);
                _shell.BorderBrush = ThemeTokens.GradientOf(_t.WinBorder, _t.WinBorder2);
                _btnPlay.Background = ThemeTokens.BrushOf(_t.Primary);
                _txtLyrTop.Foreground = ThemeTokens.BrushOf(_t.Primary);
                _edgeFill.Background = ThemeTokens.BrushOf(_t.Primary);
                if (_showLyrics) _btnLyrToggle.Background = ThemeTokens.BrushOf(_t.PrimaryCont);
            }
            string effTitle = string.IsNullOrEmpty(title) ? "SyncFrame Music" : title;
            if (!string.Equals(_lastTitle, effTitle, StringComparison.Ordinal)) { _lastTitle = effTitle; _txtTitle.Text = effTitle; }
            string effSub = artist ?? "";
            if (!string.Equals(_lastSub, effSub, StringComparison.Ordinal)) { _lastSub = effSub; _txtSub.Text = effSub; }
            string effTop = !string.IsNullOrEmpty(lyricTop) ? lyricTop : effSub;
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
                _btnPlay.Content = VectorIcons.Create(isPlaying ? "Pause" : "Play", 12, _t.OnPrimary);
            }
            if (!_lastIsFav.HasValue || _lastIsFav.Value != isFav || themeChanged)
            {
                _lastIsFav = isFav;
                _btnFav.Background = ThemeTokens.BrushOf(isFav ? "#38F43F5E" : "Transparent");
                _btnFav.Content = VectorIcons.Create("Heart", 11, isFav ? "#FFFB7185" : _t.OnSurfaceVar);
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
            double maxW = Math.Max(0, _edgeHost.ActualWidth > 10 ? _edgeHost.ActualWidth : 392.0);
            _edgeFill.Width = Math.Max(0, Math.Min(maxW, maxW * Math.Max(0.0, Math.Min(1.0, progress01))));
        }
    }
}
