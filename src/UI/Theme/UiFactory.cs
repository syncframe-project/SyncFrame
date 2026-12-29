using System;
using System.Collections.Concurrent;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;

namespace SyncFrame.UI.Theme
{
    public static class UiFactory
    {
        private static readonly ConcurrentDictionary<string, Style> _styleCache = new ConcurrentDictionary<string, Style>(StringComparer.Ordinal);
        private static string _lastGlobalStyleSig = "";

        public static bool CurrentIsMaterial { get; set; }
        public static ImageSource AppIcon { get; private set; }
        public static string AppIconPath { get; private set; }

        public static void LoadAppIcon(string icoPath)
        {
            AppIconPath = icoPath ?? "";
            if (string.IsNullOrEmpty(icoPath) || !System.IO.File.Exists(icoPath)) return;
            try
            {
                // Decode ALL frames of SyncFrame.ico and select the largest (256x256) frame so WPF Taskbar icons are NEVER tiny 16x16!
                IconBitmapDecoder dec = new IconBitmapDecoder(new Uri(icoPath, UriKind.Absolute), BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                BitmapFrame best = null;
                for (int i = 0; i < dec.Frames.Count; i++)
                {
                    BitmapFrame f = dec.Frames[i];
                    if (best == null || f.PixelWidth > best.PixelWidth) best = f;
                }
                if (best != null)
                {
                    if (best.CanFreeze) best.Freeze();
                    AppIcon = best;
                    return;
                }
            }
            catch { }
            try
            {
                BitmapImage bi = new BitmapImage();
                bi.BeginInit();
                bi.CacheOption = BitmapCacheOption.OnLoad;
                bi.UriSource = new Uri(icoPath, UriKind.Absolute);
                bi.EndInit();
                bi.Freeze();
                AppIcon = bi;
            }
            catch { }
        }

        public static void ApplyWindowIcon(Window win)
        {
            if (win != null && AppIcon != null)
            {
                try { win.Icon = AppIcon; } catch { }
            }
        }

        /// <summary>
        /// Builds a sleek theme-matched ToolTip style (eliminates classic Windows white tooltip rectangles globally!).
        /// </summary>
        public static Style BuildThemedToolTipStyle(ThemeTokens t)
        {
            string bg = (t != null && t.IsGlass) ? "#DC121828" : (t != null ? t.SurfaceHigh : "#FF241E30");
            string bd = (t != null && t.IsGlass) ? "#88FFFFFF" : (t != null ? t.Primary : "#FF8B5CF6");
            string fg = (t != null && !string.IsNullOrEmpty(t.OnSurface)) ? t.OnSurface : "#FFF8FAFF";
            string rad = (t != null && !t.IsGlass) ? "12" : "10";
            string cacheKey = "TT|" + bg + "|" + bd + "|" + fg + "|" + rad;
            Style cached;
            if (_styleCache.TryGetValue(cacheKey, out cached)) return cached;
            string xaml =
                "<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' " +
                "xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='{x:Type ToolTip}'>" +
                "<Setter Property='OverridesDefaultStyle' Value='True'/>" +
                "<Setter Property='HasDropShadow' Value='True'/>" +
                "<Setter Property='Foreground' Value='" + fg + "'/>" +
                "<Setter Property='FontFamily' Value='Segoe UI, Tahoma'/>" +
                "<Setter Property='FontSize' Value='10.4'/>" +
                "<Setter Property='Template'><Setter.Value>" +
                "<ControlTemplate TargetType='{x:Type ToolTip}'>" +
                "<Border Background='" + bg + "' BorderBrush='" + bd + "' BorderThickness='1' CornerRadius='" + rad + "' Padding='10,5,10,5' Margin='2'>" +
                "<ContentPresenter HorizontalAlignment='Left' VerticalAlignment='Center'/>" +
                "</Border></ControlTemplate></Setter.Value></Setter></Style>";
            Style st = (Style)System.Windows.Markup.XamlReader.Parse(xaml);
            if (_styleCache.Count > 128) _styleCache.Clear();
            _styleCache[cacheKey] = st;
            return st;
        }

        /// <summary>
        /// Builds a sleek modern rounded Slider / SeekBar style (replaces ugly blocky default WPF Slider globally!).
        /// </summary>
        public static Style BuildSlimSliderStyle(ThemeTokens t)
        {
            string trkBg = (t != null && t.IsGlass) ? "#3AFFFFFF" : (t != null ? t.SurfaceHigh : "#FF302A42");
            string fillBg = (t != null && !string.IsNullOrEmpty(t.Primary)) ? t.Primary : "#FF8B5CF6";
            string thumbBd = (t != null && t.IsGlass) ? "#EEFFFFFF" : "#FF12101A";
            string cacheKey = "SL|" + trkBg + "|" + fillBg + "|" + thumbBd;
            Style cached;
            if (_styleCache.TryGetValue(cacheKey, out cached)) return cached;
            string xaml =
                "<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' " +
                "xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='{x:Type Slider}'>" +
                "<Setter Property='OverridesDefaultStyle' Value='True'/>" +
                "<Setter Property='Height' Value='20'/>" +
                "<Setter Property='IsMoveToPointEnabled' Value='True'/>" +
                "<Setter Property='Cursor' Value='Hand'/>" +
                "<Setter Property='Template'><Setter.Value>" +
                "<ControlTemplate TargetType='{x:Type Slider}'>" +
                "<Grid VerticalAlignment='Center' Background='Transparent'>" +
                "<Border Height='4.5' CornerRadius='2.25' Background='" + trkBg + "' VerticalAlignment='Center'/>" +
                "<Track x:Name='PART_Track'>" +
                "<Track.DecreaseRepeatButton><RepeatButton Command='Slider.DecreaseLarge'><RepeatButton.Template>" +
                "<ControlTemplate TargetType='{x:Type RepeatButton}'><Border Height='4.5' CornerRadius='2.25' Background='" + fillBg + "' VerticalAlignment='Center'/></ControlTemplate>" +
                "</RepeatButton.Template></RepeatButton></Track.DecreaseRepeatButton>" +
                "<Track.IncreaseRepeatButton><RepeatButton Command='Slider.IncreaseLarge'><RepeatButton.Template>" +
                "<ControlTemplate TargetType='{x:Type RepeatButton}'><Border Height='4.5' Background='Transparent' VerticalAlignment='Center'/></ControlTemplate>" +
                "</RepeatButton.Template></RepeatButton></Track.IncreaseRepeatButton>" +
                "<Track.Thumb><Thumb><Thumb.Template><ControlTemplate TargetType='{x:Type Thumb}'>" +
                "<Ellipse x:Name='knob' Width='13' Height='13' Fill='" + fillBg + "' Stroke='" + thumbBd + "' StrokeThickness='1.8'/>" +
                "<ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'>" +
                "<Setter TargetName='knob' Property='Width' Value='16'/><Setter TargetName='knob' Property='Height' Value='16'/>" +
                "</Trigger></ControlTemplate.Triggers></ControlTemplate></Thumb.Template></Thumb></Track.Thumb>" +
                "</Track></Grid></ControlTemplate></Setter.Value></Setter></Style>";
            Style st = (Style)System.Windows.Markup.XamlReader.Parse(xaml);
            if (_styleCache.Count > 128) _styleCache.Clear();
            _styleCache[cacheKey] = st;
            return st;
        }

        /// <summary>
        /// Builds a sleek theme-matched ListBoxItem style so selected rows stay crisp & readable in Frosty Glass & Material 3.
        /// </summary>
        public static Style BuildThemedListBoxItemStyle(ThemeTokens t)
        {
            string selBg = (t != null && !string.IsNullOrEmpty(t.PrimaryCont)) ? t.PrimaryCont : "#B46750A4";
            string hovBg = (t != null && t.IsGlass) ? "#28FFFFFF" : "#22FFFFFF";
            string fg = (t != null && !string.IsNullOrEmpty(t.OnSurface)) ? t.OnSurface : "#FFF8FAFF";
            string cacheKey = "LB|" + selBg + "|" + hovBg + "|" + fg;
            Style cached;
            if (_styleCache.TryGetValue(cacheKey, out cached)) return cached;
            string xaml =
                "<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' " +
                "xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='{x:Type ListBoxItem}'>" +
                "<Setter Property='OverridesDefaultStyle' Value='True'/>" +
                "<Setter Property='Foreground' Value='" + fg + "'/>" +
                "<Setter Property='HorizontalContentAlignment' Value='Stretch'/>" +
                "<Setter Property='Template'><Setter.Value>" +
                "<ControlTemplate TargetType='{x:Type ListBoxItem}'>" +
                "<Border x:Name='bd' Background='Transparent' CornerRadius='9' Padding='6,4,6,4' Margin='0,1,0,1'>" +
                "<ContentPresenter VerticalAlignment='Center'/>" +
                "</Border><ControlTemplate.Triggers>" +
                "<Trigger Property='IsMouseOver' Value='True'><Setter TargetName='bd' Property='Background' Value='" + hovBg + "'/></Trigger>" +
                "<Trigger Property='IsSelected' Value='True'><Setter TargetName='bd' Property='Background' Value='" + selBg + "'/></Trigger>" +
                "</ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>";
            Style st = (Style)System.Windows.Markup.XamlReader.Parse(xaml);
            if (_styleCache.Count > 128) _styleCache.Clear();
            _styleCache[cacheKey] = st;
            return st;
        }

        /// <summary>
        /// Builds a sleek, arrow-free, theme-matched slim rounded ScrollBar style using WPF native XamlReader.
        /// </summary>
        public static Style BuildSlimScrollBarStyle(ThemeTokens t)
        {
            string thumbBg = (t != null && t.IsGlass) ? "#66FFFFFF" : SyncFrame.Core.Native.ColorMath.SetAlpha(t != null ? t.Primary : "#6750A4", "88");
            string thumbHov = (t != null && !string.IsNullOrEmpty(t.Primary)) ? t.Primary : "#FF8B5CF6";
            string cacheKey = "SB|" + thumbBg + "|" + thumbHov;
            Style cached;
            if (_styleCache.TryGetValue(cacheKey, out cached)) return cached;
            string xaml =
                "<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' " +
                "xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='{x:Type ScrollBar}'>" +
                "<Setter Property='OverridesDefaultStyle' Value='True'/>" +
                "<Setter Property='Background' Value='Transparent'/>" +
                "<Setter Property='Width' Value='7'/>" +
                "<Setter Property='MinWidth' Value='7'/>" +
                "<Setter Property='Margin' Value='2,3,2,3'/>" +
                "<Setter Property='Template'><Setter.Value>" +
                "<ControlTemplate TargetType='{x:Type ScrollBar}'>" +
                "<Track x:Name='PART_Track' IsDirectionReversed='True'>" +
                "<Track.Thumb><Thumb><Thumb.Template><ControlTemplate TargetType='{x:Type Thumb}'>" +
                "<Border x:Name='tb' CornerRadius='3.5' Background='" + thumbBg + "'/>" +
                "<ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'>" +
                "<Setter TargetName='tb' Property='Background' Value='" + thumbHov + "'/>" +
                "</Trigger></ControlTemplate.Triggers></ControlTemplate></Thumb.Template></Thumb></Track.Thumb>" +
                "</Track></ControlTemplate></Setter.Value></Setter>" +
                "<Style.Triggers><Trigger Property='Orientation' Value='Horizontal'>" +
                "<Setter Property='Height' Value='6'/><Setter Property='MinHeight' Value='6'/>" +
                "<Setter Property='Width' Value='Auto'/><Setter Property='MinWidth' Value='0'/>" +
                "<Setter Property='Template'><Setter.Value>" +
                "<ControlTemplate TargetType='{x:Type ScrollBar}'>" +
                "<Track x:Name='PART_Track' IsDirectionReversed='False'>" +
                "<Track.Thumb><Thumb><Thumb.Template><ControlTemplate TargetType='{x:Type Thumb}'>" +
                "<Border x:Name='tb' CornerRadius='3' Background='" + thumbBg + "'/>" +
                "<ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'>" +
                "<Setter TargetName='tb' Property='Background' Value='" + thumbHov + "'/>" +
                "</Trigger></ControlTemplate.Triggers></ControlTemplate></Thumb.Template></Thumb></Track.Thumb>" +
                "</Track></ControlTemplate></Setter.Value></Setter>" +
                "</Trigger></Style.Triggers></Style>";
            Style st = (Style)System.Windows.Markup.XamlReader.Parse(xaml);
            if (_styleCache.Count > 128) _styleCache.Clear();
            _styleCache[cacheKey] = st;
            return st;
        }

        /// <summary>
        /// Installs sleek, arrow-free, theme-matched slim rounded scrollbars globally across ALL WPF ScrollViewers & ListBoxes!
        /// </summary>
        public static void ApplyGlobalThemeStyles(Application app, ThemeTokens t)
        {
            if (t != null)
            {
                CurrentIsMaterial = !t.IsGlass;
                VectorIcons.CurrentIsMaterial = !t.IsGlass;
            }
            if (app == null || t == null) return;
            string sig = (t.IsGlass ? "G|" : "M|") + t.Primary + "|" + t.PrimaryCont;
            if (string.Equals(_lastGlobalStyleSig, sig, StringComparison.Ordinal)) return;
            _lastGlobalStyleSig = sig;
            try
            {
                app.Resources[typeof(ScrollBar)] = BuildSlimScrollBarStyle(t);
                app.Resources[typeof(ToolTip)] = BuildThemedToolTipStyle(t);
                app.Resources[typeof(Slider)] = BuildSlimSliderStyle(t);
                app.Resources[typeof(ListBoxItem)] = BuildThemedListBoxItemStyle(t);
            }
            catch { }
        }

        public static Border CreateGlassShell(ThemeTokens t, Thickness padding, UIElement child, double customRadius = -1, bool enableSheen = true)
        {
            double rad = customRadius > 0 ? customRadius : t.CardRadius;
            Border root = new Border();
            root.CornerRadius = new CornerRadius(rad);
            root.BorderThickness = new Thickness(t.IsGlass ? 1.35 : 1.5);
            root.Background = t.IsGlass ? ThemeTokens.GradientOf(t.GlassWindowBg ?? t.GlassCapsuleBg, t.GlassWindowBg2 ?? t.GlassSheetBg) : ThemeTokens.GradientOf(t.WinBg, t.WinBg2);
            root.BorderBrush = ThemeTokens.GradientOf(t.WinBorder, t.WinBorder2);
            if (!t.IsGlass)
            {
                root.Effect = new DropShadowEffect { BlurRadius = 22, ShadowDepth = 6, Opacity = 0.56, Color = Colors.Black, RenderingBias = RenderingBias.Performance };
            }

            Grid g = new Grid();
            Border rimSheen = null;
            if (t.IsGlass && enableSheen)
            {
                // Clean, uniform Liquid Frosty Glass top-edge specular highlight that catches live music chromatics!
                rimSheen = new Border();
                rimSheen.CornerRadius = new CornerRadius(rad, rad, 0, 0);
                rimSheen.Height = 32;
                rimSheen.VerticalAlignment = VerticalAlignment.Top;
                rimSheen.IsHitTestVisible = false;
                LinearGradientBrush lrb = new LinearGradientBrush { StartPoint = new Point(0.5, 0.0), EndPoint = new Point(0.5, 1.0) };
                lrb.GradientStops.Add(new GradientStop(Color.FromArgb(0x28, 0xFF, 0xFF, 0xFF), 0.0));
                lrb.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, 0xFF, 0xFF, 0xFF), 1.0));
                lrb.Freeze();
                rimSheen.Background = lrb;
                g.Children.Add(rimSheen);
            }

            Border contentPad = new Border { Padding = padding, Child = child };
            g.Children.Add(contentPad);
            root.Child = g;
            GlobalChromaticSyncService.RegisterLiveShell(root, rimSheen, rad);
            return root;
        }

        /// <summary>
        /// High-Legibility Frosted Dark-Glass Shell for Context Menus & Dropdowns.
        /// Uses ~92% frosted obsidian backing (#EB09101E) so menu text stays 100% razor-sharp
        /// over bright wallpapers, desktop icons, or app windows!
        /// </summary>
        public static Border CreateHighContrastPopupShell(ThemeTokens t, Thickness padding, UIElement child, double radius = 16.0)
        {
            bool isGlass = (t == null || t.IsGlass);
            double effRad = isGlass ? radius : Math.Max(20.0, radius + 4.0);
            Border root = new Border();
            root.CornerRadius = new CornerRadius(effRad);
            root.BorderThickness = new Thickness(isGlass ? 1.15 : 1.5);
            root.Background = ThemeTokens.BrushOf(isGlass ? t.GlassSheetBg : t.SurfaceOverlay);
            root.BorderBrush = isGlass ? (Brush)ThemeTokens.GradientOf(t.Primary, t.WinBorder2) : (Brush)ThemeTokens.BrushOf(t.WinBorder);
            root.Effect = new DropShadowEffect { BlurRadius = isGlass ? 20 : 24, ShadowDepth = isGlass ? 5 : 6, Opacity = 0.58, Color = Colors.Black, RenderingBias = RenderingBias.Performance };

            Grid g = new Grid();
            Border rim = null;
            if (isGlass)
            {
                rim = new Border
                {
                    CornerRadius = new CornerRadius(effRad, effRad, 0, 0),
                    Height = 26,
                    VerticalAlignment = VerticalAlignment.Top,
                    IsHitTestVisible = false
                };
                LinearGradientBrush lgb = new LinearGradientBrush { StartPoint = new Point(0.5, 0.0), EndPoint = new Point(0.5, 1.0) };
                lgb.GradientStops.Add(new GradientStop(Color.FromArgb(0x26, 0xFF, 0xFF, 0xFF), 0.0));
                lgb.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, 0xFF, 0xFF, 0xFF), 1.0));
                lgb.Freeze();
                rim.Background = lgb;
                g.Children.Add(rim);
            }
            g.Children.Add(new Border { Padding = padding, Child = child });
            root.Child = g;
            GlobalChromaticSyncService.RegisterLiveShell(root, rim, effRad);
            return root;
        }

        public static Border CreateMenuHeader(ThemeTokens t, string iconName, string title, string subtitle = null)
        {
            bool isGlass = (t == null || t.IsGlass);
            StackPanel row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            row.Children.Add(new Border
            {
                Width = 24, Height = 24,
                CornerRadius = new CornerRadius(isGlass ? 8 : 12),
                Background = ThemeTokens.BrushOf(t.PrimaryCont),
                Margin = new Thickness(0, 0, 8, 0),
                Child = VectorIcons.Create(iconName, 12.5, t.OnPrimaryCont)
            });
            StackPanel col = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            col.Children.Add(new TextBlock { Text = title, Foreground = ThemeTokens.BrushOf(t.OnSurface), FontSize = 10.6, FontWeight = FontWeights.Bold });
            if (!string.IsNullOrEmpty(subtitle))
            {
                col.Children.Add(new TextBlock { Text = subtitle, Foreground = ThemeTokens.BrushOf(t.OnSurfaceVar), FontSize = 8.4, Opacity = 0.80 });
            }
            row.Children.Add(col);
            return new Border
            {
                Padding = new Thickness(6, 4, 6, 7),
                BorderBrush = ThemeTokens.BrushOf(isGlass ? "#22FFFFFF" : t.WinBorder2),
                BorderThickness = new Thickness(0, 0, 0, 0.8),
                Margin = new Thickness(0, 0, 0, 5),
                Child = row
            };
        }

        public static Border CreateMenuDivider(ThemeTokens t)
        {
            return new Border
            {
                Height = 1.0,
                Background = ThemeTokens.BrushOf((t == null || t.IsGlass) ? "#22FFFFFF" : t.WinBorder2),
                Margin = new Thickness(8, 5, 8, 5)
            };
        }

        public static Button CreateMenuItemButton(ThemeTokens t, string iconName, string label, Action onClick, string badgeText = null, string accentHex = null, bool isDanger = false)
        {
            bool isGlass = (t == null || t.IsGlass);
            string icColor = isDanger ? t.OnErrCont : (!string.IsNullOrEmpty(accentHex) ? accentHex : t.Primary);
            string icBg = isDanger
                ? SyncFrame.Core.Native.ColorMath.SetAlpha(t.ErrCont, isGlass ? "55" : "CC")
                : SyncFrame.Core.Native.ColorMath.SetAlpha(icColor, isGlass ? "22" : "36");
            string fgHex = isDanger ? t.OnErrCont : t.OnSurface;

            Grid g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            Border icWrap = new Border
            {
                Width = 24, Height = 24,
                CornerRadius = new CornerRadius(isGlass ? 7.5 : 12.0),
                Background = ThemeTokens.BrushOf(icBg),
                Margin = new Thickness(0, 0, 9, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Child = VectorIcons.Create(iconName, 12.5, icColor)
            };
            Grid.SetColumn(icWrap, 0);
            g.Children.Add(icWrap);

            TextBlock tb = new TextBlock
            {
                Text = label,
                Foreground = ThemeTokens.BrushOf(fgHex),
                FontSize = 10.3,
                FontWeight = FontWeights.Medium,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            Grid.SetColumn(tb, 1);
            g.Children.Add(tb);

            if (!string.IsNullOrEmpty(badgeText))
            {
                Border bdg = new Border
                {
                    CornerRadius = new CornerRadius(isGlass ? 6 : 9),
                    Background = ThemeTokens.BrushOf(isGlass ? "#24FFFFFF" : t.SurfaceHigh),
                    Padding = new Thickness(6, 1.5, 6, 1.5),
                    Margin = new Thickness(8, 0, 0, 0),
                    VerticalAlignment = VerticalAlignment.Center,
                    Child = new TextBlock { Text = badgeText, Foreground = ThemeTokens.BrushOf(t.Primary), FontSize = 8.2, FontWeight = FontWeights.Bold }
                };
                Grid.SetColumn(bdg, 2);
                g.Children.Add(bdg);
            }

            Button b = new Button
            {
                Content = g,
                Height = 34,
                Padding = new Thickness(7, 0, 8, 0),
                Margin = new Thickness(0, 1.5, 0, 1.5),
                Background = Brushes.Transparent,
                Foreground = ThemeTokens.BrushOf(fgHex),
                BorderThickness = new Thickness(0),
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                VerticalContentAlignment = VerticalAlignment.Center,
                Cursor = Cursors.Hand,
                Template = MakeRoundedButtonTemplate(isGlass ? 10.0 : 14.0)
            };
            LuminaMotion.AttachInteractiveSpring(b, 1.018, 0.972);
            b.Click += delegate { if (onClick != null) onClick(); };
            return b;
        }

        /// <summary>
        /// Distinct theme motion:
        /// - Frosty Glass: weightless luminous specular shimmer
        /// - Material 3 Expressive: tactile spring scale bounce (1.0 -> 1.028 hover, 0.96 press)
        /// </summary>
        private static readonly Color GlassGlowStop0 = Color.FromArgb(0x44, 0xFF, 0xFF, 0xFF);
        private static readonly Color GlassGlowStop1 = Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF);
        private static readonly Color GlassGlowStop2 = Color.FromArgb(0x04, 0xFF, 0xFF, 0xFF);
        private static readonly Brush GlassRimBrush = ThemeTokens.BrushOf("#88FFFFFF");

        private static void AttachThemeInteractionMotion(Button b)
        {
            if (!CurrentIsMaterial)
            {
                // FROSTY LIQUID GLASS: Zero-allocation reusable cursor-tracking specular light-beam!
                // Reuses ONE RadialGradientBrush per button (no GC pressure on MouseMove) and never clobbers b.Background.
                RadialGradientBrush glow = null;
                Border cachedHov = null;
                b.MouseMove += delegate(object s, MouseEventArgs e)
                {
                    try
                    {
                        if (b.ActualWidth < 8 || b.ActualHeight < 8 || b.Template == null) return;
                        if (cachedHov == null) cachedHov = b.Template.FindName("hov", b) as Border;
                        if (cachedHov == null) return;
                        Point pos = e.GetPosition(b);
                        Point norm = new Point(pos.X / b.ActualWidth, pos.Y / b.ActualHeight);
                        if (glow == null)
                        {
                            glow = new RadialGradientBrush();
                            glow.RadiusX = 0.72;
                            glow.RadiusY = 0.72;
                            glow.GradientStops.Add(new GradientStop(GlassGlowStop0, 0.0));
                            glow.GradientStops.Add(new GradientStop(GlassGlowStop1, 0.62));
                            glow.GradientStops.Add(new GradientStop(GlassGlowStop2, 1.0));
                            cachedHov.Background = glow;
                            cachedHov.BorderBrush = GlassRimBrush;
                        }
                        glow.GradientOrigin = norm;
                        glow.Center = norm;
                        if (cachedHov.BorderThickness.Left < 0.5) cachedHov.BorderThickness = new Thickness(0.85);
                    }
                    catch { }
                };
                b.MouseLeave += delegate
                {
                    try
                    {
                        if (cachedHov != null) cachedHov.BorderThickness = new Thickness(0);
                    }
                    catch { }
                };
                // Subtle Lumina tactile micro-spring on Frosty Glass buttons (zero layout shift!)
                LuminaMotion.AttachInteractiveSpring(b, 1.022, 0.965);
                return;
            }
            ScaleTransform st = new ScaleTransform(1.0, 1.0);
            b.RenderTransformOrigin = new Point(0.5, 0.5);
            b.RenderTransform = st;

            b.MouseEnter += delegate
            {
                DoubleAnimation a = new DoubleAnimation(1.028, TimeSpan.FromMilliseconds(140)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
                st.BeginAnimation(ScaleTransform.ScaleXProperty, a);
                st.BeginAnimation(ScaleTransform.ScaleYProperty, a);
            };
            b.MouseLeave += delegate
            {
                DoubleAnimation a = new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(160)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
                st.BeginAnimation(ScaleTransform.ScaleXProperty, a);
                st.BeginAnimation(ScaleTransform.ScaleYProperty, a);
            };
            b.PreviewMouseLeftButtonDown += delegate
            {
                DoubleAnimation a = new DoubleAnimation(0.955, TimeSpan.FromMilliseconds(75));
                st.BeginAnimation(ScaleTransform.ScaleXProperty, a);
                st.BeginAnimation(ScaleTransform.ScaleYProperty, a);
            };
            b.PreviewMouseLeftButtonUp += delegate
            {
                DoubleAnimation a = new DoubleAnimation(1.028, TimeSpan.FromMilliseconds(120));
                st.BeginAnimation(ScaleTransform.ScaleXProperty, a);
                st.BeginAnimation(ScaleTransform.ScaleYProperty, a);
            };
        }

        private static ControlTemplate MakeRoundedButtonTemplate(double radius)
        {
            double effRad = CurrentIsMaterial ? Math.Min(22.0, radius + 5.0) : radius;
            ControlTemplate tpl = new ControlTemplate(typeof(Button));
            FrameworkElementFactory bd = new FrameworkElementFactory(typeof(Border));
            bd.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Button.BackgroundProperty));
            bd.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Button.BorderBrushProperty));
            bd.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Button.BorderThicknessProperty));
            bd.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Button.PaddingProperty));
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(effRad));

            FrameworkElementFactory g = new FrameworkElementFactory(typeof(Grid));
            FrameworkElementFactory hov = new FrameworkElementFactory(typeof(Border));
            hov.Name = "hov";
            hov.SetValue(Border.BackgroundProperty, ThemeTokens.BrushOf(CurrentIsMaterial ? "#1EFFFFFF" : "#26FFFFFF"));
            hov.SetValue(Border.CornerRadiusProperty, new CornerRadius(effRad));
            hov.SetValue(UIElement.OpacityProperty, 0.0);
            hov.SetValue(UIElement.IsHitTestVisibleProperty, false);

            FrameworkElementFactory cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(FrameworkElement.HorizontalAlignmentProperty, new TemplateBindingExtension(Control.HorizontalContentAlignmentProperty));
            cp.SetValue(FrameworkElement.VerticalAlignmentProperty, new TemplateBindingExtension(Control.VerticalContentAlignmentProperty));

            g.AppendChild(hov);
            g.AppendChild(cp);
            bd.AppendChild(g);
            tpl.VisualTree = bd;

            Trigger trHover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            trHover.Setters.Add(new Setter(UIElement.OpacityProperty, 1.0, "hov"));
            tpl.Triggers.Add(trHover);

            Trigger trPress = new Trigger { Property = Button.IsPressedProperty, Value = true };
            trPress.Setters.Add(new Setter(UIElement.OpacityProperty, 0.55, "hov"));
            tpl.Triggers.Add(trPress);
            return tpl;
        }

        public static Button CreatePillButton(string text, string bgHex, string fgHex, double height = 32, double radius = 12, double fontSize = 10.6)
        {
            Button b = new Button();
            b.Content = text;
            b.Height = height;
            b.Padding = new Thickness(12, 0, 12, 0);
            b.Background = ThemeTokens.BrushOf(bgHex);
            b.Foreground = ThemeTokens.BrushOf(fgHex);
            b.BorderThickness = new Thickness(CurrentIsMaterial ? 0 : 0.75);
            b.BorderBrush = CurrentIsMaterial ? Brushes.Transparent : ThemeTokens.BrushOf("#2EFFFFFF");
            b.FontSize = fontSize;
            b.FontWeight = FontWeights.SemiBold;
            b.HorizontalContentAlignment = HorizontalAlignment.Center;
            b.VerticalContentAlignment = VerticalAlignment.Center;
            b.Cursor = Cursors.Hand;
            b.Template = MakeRoundedButtonTemplate(radius);
            AttachThemeInteractionMotion(b);
            return b;
        }

        public static Button CreateIconButton(string iconName, double iconSize, string strokeHex, string bgHex, double boxSize = 30, string tooltip = null)
        {
            Button b = new Button();
            b.Width = boxSize;
            b.Height = boxSize;
            b.Background = ThemeTokens.BrushOf(bgHex);
            b.BorderThickness = new Thickness(0);
            b.HorizontalContentAlignment = HorizontalAlignment.Center;
            b.VerticalContentAlignment = VerticalAlignment.Center;
            b.Cursor = Cursors.Hand;
            b.Content = VectorIcons.Create(iconName, iconSize, strokeHex);
            b.Template = MakeRoundedButtonTemplate(CurrentIsMaterial ? (boxSize * 0.34) : (boxSize / 2.0));
            AttachThemeInteractionMotion(b);
            if (!string.IsNullOrEmpty(tooltip)) b.ToolTip = tooltip;
            return b;
        }

        public static TextBox CreateTextBox(ThemeTokens t, double height = 38, double fontSize = 13.0)
        {
            TextBox tb = new TextBox();
            tb.Height = height;
            tb.Background = ThemeTokens.BrushOf(t.SurfaceLow);
            tb.Foreground = ThemeTokens.BrushOf(t.OnSurface);
            tb.BorderBrush = ThemeTokens.BrushOf(t.WinBorder2);
            tb.BorderThickness = new Thickness(t.IsGlass ? 1.0 : 1.3);
            tb.Padding = new Thickness(11, 7, 11, 7);
            tb.FontSize = fontSize;
            tb.CaretBrush = ThemeTokens.BrushOf(t.Primary);
            tb.VerticalContentAlignment = VerticalAlignment.Center;
            Style bdStyle = new Style(typeof(Border));
            bdStyle.Setters.Add(new Setter(Border.CornerRadiusProperty, new CornerRadius(t.IsGlass ? 11 : 16)));
            tb.Resources.Add(typeof(Border), bdStyle);
            return tb;
        }

        public static CheckBox CreateToggleSwitch(ThemeTokens t, string label, bool isChecked, bool highlight = false)
        {
            CheckBox cb = new CheckBox();
            cb.Content = label;
            cb.IsChecked = isChecked;
            cb.Foreground = ThemeTokens.BrushOf(highlight ? t.Primary : t.OnSurface);
            cb.FontSize = 10.8;
            cb.FontWeight = highlight ? FontWeights.SemiBold : FontWeights.Normal;
            cb.Margin = new Thickness(0, 3, 0, 3);
            cb.Cursor = Cursors.Hand;

            ControlTemplate tpl = new ControlTemplate(typeof(CheckBox));
            FrameworkElementFactory row = new FrameworkElementFactory(typeof(Border));
            row.Name = "rowBd";
            row.SetValue(Border.BackgroundProperty, Brushes.Transparent);
            row.SetValue(Border.CornerRadiusProperty, new CornerRadius(t.IsGlass ? 10 : 14));
            row.SetValue(Border.PaddingProperty, new Thickness(7, 5, 7, 5));

            FrameworkElementFactory dp = new FrameworkElementFactory(typeof(DockPanel));
            dp.SetValue(DockPanel.LastChildFillProperty, true);

            FrameworkElementFactory trk = new FrameworkElementFactory(typeof(Border));
            trk.Name = "trk";
            trk.SetValue(DockPanel.DockProperty, Dock.Right);
            trk.SetValue(FrameworkElement.WidthProperty, t.IsGlass ? 36.0 : 40.0);
            trk.SetValue(FrameworkElement.HeightProperty, t.IsGlass ? 19.0 : 22.0);
            trk.SetValue(Border.CornerRadiusProperty, new CornerRadius(t.IsGlass ? 9.5 : 11.0));
            trk.SetValue(Border.BackgroundProperty, ThemeTokens.BrushOf(t.SurfaceHigh));
            trk.SetValue(Border.BorderBrushProperty, ThemeTokens.BrushOf(t.WinBorder2));
            trk.SetValue(Border.BorderThicknessProperty, new Thickness(t.IsGlass ? 0.9 : 1.4));
            trk.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            trk.SetValue(FrameworkElement.MarginProperty, new Thickness(10, 0, 0, 0));

            FrameworkElementFactory knb = new FrameworkElementFactory(typeof(System.Windows.Shapes.Ellipse));
            knb.Name = "knb";
            knb.SetValue(FrameworkElement.WidthProperty, t.IsGlass ? 13.0 : 15.0);
            knb.SetValue(FrameworkElement.HeightProperty, t.IsGlass ? 13.0 : 15.0);
            knb.SetValue(System.Windows.Shapes.Shape.FillProperty, ThemeTokens.BrushOf(t.OnSurfaceVar));
            knb.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Left);
            knb.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            knb.SetValue(FrameworkElement.MarginProperty, new Thickness(2.5, 0, 2.5, 0));
            trk.AppendChild(knb);

            FrameworkElementFactory cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            cp.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Left);

            dp.AppendChild(trk);
            dp.AppendChild(cp);
            row.AppendChild(dp);
            tpl.VisualTree = row;

            Trigger trHov = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            trHov.Setters.Add(new Setter(Border.BackgroundProperty, ThemeTokens.BrushOf("#1AFFFFFF"), "rowBd"));
            tpl.Triggers.Add(trHov);

            Trigger trChk = new Trigger { Property = CheckBox.IsCheckedProperty, Value = true };
            trChk.Setters.Add(new Setter(Border.BackgroundProperty, ThemeTokens.BrushOf(t.Primary), "trk"));
            trChk.Setters.Add(new Setter(Border.BorderBrushProperty, ThemeTokens.BrushOf(t.Primary), "trk"));
            trChk.Setters.Add(new Setter(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Right, "knb"));
            trChk.Setters.Add(new Setter(System.Windows.Shapes.Shape.FillProperty, ThemeTokens.BrushOf(t.OnPrimary), "knb"));
            tpl.Triggers.Add(trChk);

            cb.Template = tpl;
            cb.Click += delegate { LuminaMotion.AnimateToggleBounce(cb); };
            return cb;
        }

        public static Button CreateModeCard(ThemeTokens t, string title, string sub, string iconName, string accentHex, string badgeText, out TextBlock titleBlock, out TextBlock subBlock)
        {
            Button btn = new Button();
            btn.MinHeight = 68;
            btn.Background = ThemeTokens.BrushOf(t.SurfaceCont);
            btn.BorderBrush = ThemeTokens.BrushOf(t.IsGlass ? "#45FFFFFF" : t.WinBorder2);
            btn.BorderThickness = new Thickness(t.IsGlass ? 1.0 : 1.3);
            btn.Padding = new Thickness(11, 10, 11, 10);
            btn.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            btn.VerticalContentAlignment = VerticalAlignment.Center;
            btn.Cursor = Cursors.Hand;
            btn.Template = MakeRoundedButtonTemplate(t.IsGlass ? 15 : 22);
            AttachThemeInteractionMotion(btn);

            Grid g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            Border icBox = new Border();
            icBox.Width = 38;
            icBox.Height = 38;
            icBox.CornerRadius = new CornerRadius(t.IsGlass ? 12 : 19);
            icBox.Background = ThemeTokens.BrushOf(SyncFrame.Core.Native.ColorMath.SetAlpha(accentHex, t.IsGlass ? "28" : "44"));
            icBox.BorderBrush = ThemeTokens.BrushOf(SyncFrame.Core.Native.ColorMath.SetAlpha(accentHex, t.IsGlass ? "88" : "00"));
            icBox.BorderThickness = new Thickness(t.IsGlass ? 0.9 : 0);
            icBox.Margin = new Thickness(0, 0, 10, 0);
            icBox.VerticalAlignment = VerticalAlignment.Center;
            icBox.Child = VectorIcons.Create(iconName, 17, accentHex);
            Grid.SetColumn(icBox, 0);
            g.Children.Add(icBox);

            StackPanel sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            StackPanel hd = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            titleBlock = new TextBlock
            {
                Text = title,
                Foreground = ThemeTokens.BrushOf(t.OnSurface),
                FontSize = 12.2,
                FontWeight = FontWeights.Bold,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            hd.Children.Add(titleBlock);

            if (!string.IsNullOrEmpty(badgeText))
            {
                Border bdg = new Border
                {
                    Background = ThemeTokens.BrushOf(t.SurfaceHigh),
                    CornerRadius = new CornerRadius(t.IsGlass ? 6 : 9),
                    Padding = new Thickness(5, 1, 5, 1),
                    Margin = new Thickness(6, 0, 0, 0),
                    VerticalAlignment = VerticalAlignment.Center,
                    Child = new TextBlock { Text = badgeText, Foreground = ThemeTokens.BrushOf(accentHex), FontSize = 8.0, FontWeight = FontWeights.Bold }
                };
                hd.Children.Add(bdg);
            }

            subBlock = new TextBlock
            {
                Text = sub,
                Foreground = ThemeTokens.BrushOf(t.OnSurfaceVar),
                FontSize = 9.4,
                Opacity = 0.88,
                Margin = new Thickness(0, 2, 0, 0),
                TextWrapping = TextWrapping.Wrap
            };
            sp.Children.Add(hd);
            sp.Children.Add(subBlock);
            Grid.SetColumn(sp, 1);
            g.Children.Add(sp);

            btn.Content = g;
            LuminaMotion.AttachCardHoverLift(btn, 1.022, -2.0);
            return btn;
        }

        public class DropdownChoice
        {
            public string Value { get; set; }
            public string Label { get; set; }
            public bool Selected { get; set; }
        }

        public static void ShowDropdownMenu(Window anchorWin, FrameworkElement anchorCtrl, SyncFrame.Core.Models.AppConfig cfg, System.Collections.Generic.List<DropdownChoice> choices, Action<string> onSelected)
        {
            if (choices == null || choices.Count == 0) return;
            ThemeTokens t = ThemeTokens.FromConfig(cfg);
            Window pop = new Window();
            pop.Title = "SyncFrame Menu";
            pop.SizeToContent = SizeToContent.WidthAndHeight;
            pop.MinWidth = 152;
            pop.WindowStyle = WindowStyle.None;
            pop.AllowsTransparency = true;
            pop.Background = Brushes.Transparent;
            pop.Topmost = true;
            pop.ShowInTaskbar = false;
            pop.FontFamily = new FontFamily("Segoe UI, Tahoma");

            StackPanel sp = new StackPanel();
            for (int i = 0; i < choices.Count; i++)
            {
                DropdownChoice ch = choices[i];
                string txt = ch.Selected ? ("✓  " + ch.Label) : ("    " + ch.Label);
                Button b = CreatePillButton(txt, ch.Selected ? t.PrimaryCont : "Transparent", ch.Selected ? t.OnPrimaryCont : t.OnSurface, 28, 9, 10.2);
                b.HorizontalContentAlignment = HorizontalAlignment.Left;
                b.Margin = new Thickness(0, 1, 0, 1);
                b.Padding = new Thickness(10, 0, 12, 0);
                string val = ch.Value;
                b.Click += delegate
                {
                    try { pop.Close(); } catch { }
                    if (onSelected != null) onSelected(val);
                };
                sp.Children.Add(b);
            }

            pop.Content = CreateHighContrastPopupShell(t, new Thickness(7), sp, 15.0);
            GlassWindowHelper.AttachGlass(pop, cfg, 14.0);

            try
            {
                Point screenPt = anchorCtrl.PointToScreen(new Point(0, anchorCtrl.ActualHeight + 4));
                PresentationSource src = PresentationSource.FromVisual(anchorWin);
                double dx = (src != null && src.CompositionTarget != null) ? src.CompositionTarget.TransformFromDevice.M11 : 1.0;
                double dy = (src != null && src.CompositionTarget != null) ? src.CompositionTarget.TransformFromDevice.M22 : 1.0;
                Rect wa = SystemParameters.WorkArea;
                pop.Left = Math.Max(wa.Left + 6, Math.Min(wa.Right - 180, screenPt.X * dx));
                pop.Top = Math.Max(wa.Top + 6, Math.Min(wa.Bottom - 220, screenPt.Y * dy));
            }
            catch { pop.WindowStartupLocation = WindowStartupLocation.CenterScreen; }

            pop.Loaded += delegate
            {
                LuminaMotion.AnimateMenuOpen(pop.Content as FrameworkElement, 8.0, 180);
                LuminaMotion.AnimateStaggeredChildren(sp, 14, 16);
            };
            pop.Deactivated += delegate { try { pop.Close(); } catch { } };
            pop.Show();
            pop.Activate();
        }

        /// <summary>
        /// Displays a theme-matched Frosty Glass / Material 3 Expressive confirmation dialog (replaces classic white Windows MessageBox).
        /// </summary>
        public static bool ShowConfirmDialog(Window owner, SyncFrame.Core.Models.AppConfig cfg, ThemeTokens customTokens, string title, string message, string yesText = null, string noText = null)
        {
            ThemeTokens t = customTokens ?? ThemeTokens.FromConfig(cfg);
            bool fa = (cfg != null && cfg.Lang == "FA");
            string yesLbl = !string.IsNullOrEmpty(yesText) ? yesText : (fa ? "بله، ادامه بده" : "Yes, Continue");
            string noLbl = !string.IsNullOrEmpty(noText) ? noText : (fa ? "انصراف" : "Cancel");
            bool accepted = false;

            Window dlg = new Window();
            dlg.Title = title ?? "SyncFrame";
            dlg.Width = 408;
            dlg.SizeToContent = SizeToContent.Height;
            dlg.WindowStartupLocation = (owner != null && owner.IsVisible) ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen;
            if (owner != null && owner.IsVisible) { try { dlg.Owner = owner; } catch { } }
            dlg.WindowStyle = WindowStyle.None;
            dlg.AllowsTransparency = true;
            dlg.Background = Brushes.Transparent;
            dlg.Topmost = true;
            dlg.ShowInTaskbar = false;
            dlg.FontFamily = new FontFamily("Segoe UI, Tahoma");

            StackPanel root = new StackPanel { FlowDirection = AppStrings.Dir(cfg != null ? cfg.Lang : "EN") };

            Grid hdr = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            StackPanel hLeft = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            hLeft.Children.Add(new Border
            {
                Width = 28, Height = 28, CornerRadius = new CornerRadius(9),
                Background = ThemeTokens.BrushOf(t.PrimaryCont),
                Margin = new Thickness(0, 0, 8, 0),
                Child = VectorIcons.Create("SyncFrame", 15, t.OnPrimaryCont)
            });
            hLeft.Children.Add(new TextBlock
            {
                Text = title ?? "SyncFrame",
                Foreground = ThemeTokens.BrushOf(t.OnSurface),
                FontSize = 13.4,
                FontWeight = FontWeights.Bold,
                VerticalAlignment = VerticalAlignment.Center
            });
            hdr.Children.Add(hLeft);

            Button bX = CreateIconButton("Close", 10, t.OnErrCont, t.ErrCont, 24);
            bX.HorizontalAlignment = HorizontalAlignment.Right;
            bX.Click += delegate { accepted = false; dlg.Close(); };
            hdr.Children.Add(bX);
            root.Children.Add(hdr);

            root.Children.Add(new TextBlock
            {
                Text = message ?? "",
                Foreground = ThemeTokens.BrushOf(t.OnSurfaceVar),
                FontSize = 11.0,
                TextWrapping = TextWrapping.Wrap,
                LineHeight = 18.0,
                Margin = new Thickness(2, 0, 2, 16)
            });

            Grid btns = new Grid();
            btns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            btns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            btns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.2, GridUnitType.Star) });

            Button bNo = CreatePillButton(noLbl, t.SurfaceHigh, t.OnSurface, 34, 11, 10.2);
            bNo.Click += delegate { accepted = false; dlg.Close(); };
            Grid.SetColumn(bNo, 0);
            btns.Children.Add(bNo);

            Button bYes = CreatePillButton("✓  " + yesLbl, t.Primary, t.OnPrimary, 34, 11, 10.4);
            bYes.Click += delegate { accepted = true; dlg.Close(); };
            Grid.SetColumn(bYes, 2);
            btns.Children.Add(bYes);
            root.Children.Add(btns);

            dlg.Content = CreateGlassShell(t, new Thickness(18, 16, 18, 16), root, t.CardRadius, true);
            GlassWindowHelper.AttachGlass(dlg, cfg, t.CardRadius);

            dlg.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.Key == Key.Escape) { accepted = false; dlg.Close(); }
                else if (e.Key == Key.Enter) { accepted = true; dlg.Close(); }
            };

            System.Windows.Threading.DispatcherFrame df = new System.Windows.Threading.DispatcherFrame();
            dlg.Closed += delegate { df.Continue = false; };
            dlg.Show();
            dlg.Activate();
            System.Windows.Threading.Dispatcher.PushFrame(df);
            return accepted;
        }

        public static WriteableBitmap RenderQrBitmap(bool[,] matrix, int scale = 5, int quietModules = 4)
        {
            int n = matrix.GetLength(0);
            int total = (n + quietModules * 2) * scale;
            WriteableBitmap wb = new WriteableBitmap(total, total, 96, 96, PixelFormats.Bgra32, null);
            int stride = total * 4;
            byte[] pixels = new byte[total * stride];
            for (int i = 0; i < pixels.Length; i++) pixels[i] = 255;

            for (int r = 0; r < n; r++)
            {
                for (int c = 0; c < n; c++)
                {
                    if (!matrix[r, c]) continue;
                    int py0 = (r + quietModules) * scale;
                    int px0 = (c + quietModules) * scale;
                    for (int dy = 0; dy < scale; dy++)
                    {
                        int rowOff = (py0 + dy) * stride;
                        for (int dx = 0; dx < scale; dx++)
                        {
                            int off = rowOff + (px0 + dx) * 4;
                            pixels[off] = 18;
                            pixels[off + 1] = 18;
                            pixels[off + 2] = 24;
                            pixels[off + 3] = 255;
                        }
                    }
                }
            }
            wb.WritePixels(new Int32Rect(0, 0, total, total), pixels, stride, 0);
            wb.Freeze();
            return wb;
        }
    }
}
