using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using SyncFrame.Core.Native;
using SyncFrame.Services;
using WinShapes = System.Windows.Shapes;

namespace SyncFrame.UI.Dex
{
    /// <summary>
    /// Lumina Frame v0.2.0 True Optical Contour-Emission Lighting Engine.
    /// Completely eliminates clipped/rotated rectangle artifacts by using ONLY full-viewport (100%x100%)
    /// GPU brushes masked by each wallpaper's exact glass-line emission map (`dex_wp_*_mask.png`):
    /// - Layer 1 (Ambient Spill): Seamless full-viewport radial aura orbiting softly behind the lower-center art,
    ///   reaching 0% alpha well inside the viewport so edges stay pure obsidian with ZERO cutoffs.
    /// - Layer 2 (Contour Glass Emission): Masked directly to the exact crystal lines of the SyncFrame Logo,
    ///   Rose Petals, or 3-Feather sculpture — live album-cover colors & a traveling specular catchlight
    ///   literally flow INSIDE and RADIATE OUT OF the glass contours!
    /// </summary>
    public sealed class LuminaGlassAtmosphere : IDisposable
    {
        private readonly Grid _root;
        private readonly WinShapes.Rectangle _ambientRect;
        private readonly Grid _maskedEmissionHost;
        private readonly WinShapes.Rectangle _contourWaveRect;
        private readonly WinShapes.Rectangle _contourSpotRect;

        private readonly RadialGradientBrush _ambientBrush;
        private readonly LinearGradientBrush _waveBrush;
        private readonly RadialGradientBrush _spotBrush;

        private readonly DispatcherTimer _animTimer;

        private string _curPrimaryHex = "#FF38BDF8";
        private string _curSecondaryHex = "#FF8B5CF6";
        private string _targetPrimaryHex = "#FF38BDF8";
        private string _targetSecondaryHex = "#FF8B5CF6";
        private double _lerpProgress = 1.0;

        private double _phase = 0.0;
        private bool _hasContourMask = false;
        private bool _isPlaying = false;
        private bool _motionEnabled = true;
        private double _intensity = 0.75;
        private bool _paused = false;
        private bool _interactionBusy = false;
        private bool _disposed = false;

        public FrameworkElement View { get { return _root; } }
        public bool HasActiveContourMask { get { return _hasContourMask; } }

        public LuminaGlassAtmosphere(string initialPrimaryHex, string initialSecondaryHex, bool motionEnabled, double initialIntensity = 0.75)
        {
            _motionEnabled = motionEnabled;
            _intensity = Math.Max(0.0, Math.Min(1.5, initialIntensity));
            _curPrimaryHex = ColorMath.ClampForUiContrast(initialPrimaryHex);
            _curSecondaryHex = string.IsNullOrEmpty(initialSecondaryHex)
                ? ColorMath.ComplementaryHex(_curPrimaryHex, 42.0)
                : ColorMath.ClampForUiContrast(initialSecondaryHex);
            _targetPrimaryHex = _curPrimaryHex;
            _targetSecondaryHex = _curSecondaryHex;

            _root = new Grid
            {
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Stretch,
                IsHitTestVisible = false,
                ClipToBounds = true
            };

            // Layer 1: Full-Viewport Seamless Ambient Spill (ZERO fixed shapes, ZERO clipped edges!)
            _ambientBrush = new RadialGradientBrush
            {
                Center = new Point(0.50, 0.62),
                GradientOrigin = new Point(0.50, 0.62),
                RadiusX = 0.44,
                RadiusY = 0.46
            };
            _ambientBrush.GradientStops.Add(new GradientStop(Color.FromArgb(0x52, 0x38, 0xBD, 0xF8), 0.0));
            _ambientBrush.GradientStops.Add(new GradientStop(Color.FromArgb(0x22, 0x8B, 0x5C, 0xF6), 0.48));
            _ambientBrush.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, 0x02, 0x04, 0x09), 0.92));

            _ambientRect = new WinShapes.Rectangle
            {
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Stretch,
                Fill = _ambientBrush,
                Opacity = 0.42
            };
            _root.Children.Add(_ambientRect);

            // Layer 2: Exact Glass-Line Masked Optical Refraction Field (Light emanates OUT OF THE GLASS LINES!)
            _waveBrush = new LinearGradientBrush
            {
                StartPoint = new Point(0.15, 0.25),
                EndPoint = new Point(0.85, 0.90)
            };
            _waveBrush.GradientStops.Add(new GradientStop(Color.FromArgb(0xE8, 0x38, 0xBD, 0xF8), 0.0));
            _waveBrush.GradientStops.Add(new GradientStop(Color.FromArgb(0xFF, 0xE8, 0xF4, 0xFF), 0.48));
            _waveBrush.GradientStops.Add(new GradientStop(Color.FromArgb(0xE8, 0x8B, 0x5C, 0xF6), 1.0));

            _spotBrush = new RadialGradientBrush
            {
                Center = new Point(0.50, 0.64),
                GradientOrigin = new Point(0.50, 0.64),
                RadiusX = 0.28,
                RadiusY = 0.34
            };
            _spotBrush.GradientStops.Add(new GradientStop(Color.FromArgb(0xEE, 0xFF, 0xFF, 0xFF), 0.0));
            _spotBrush.GradientStops.Add(new GradientStop(Color.FromArgb(0x8A, 0x38, 0xBD, 0xF8), 0.42));
            _spotBrush.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, 0x38, 0xBD, 0xF8), 1.0));

            _contourWaveRect = new WinShapes.Rectangle
            {
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Stretch,
                Fill = _waveBrush,
                Opacity = 0.72
            };
            _contourSpotRect = new WinShapes.Rectangle
            {
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Stretch,
                Fill = _spotBrush,
                Opacity = 0.56
            };

            _maskedEmissionHost = new Grid
            {
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Stretch,
                Visibility = Visibility.Collapsed
            };
            RenderOptions.SetBitmapScalingMode(_maskedEmissionHost, BitmapScalingMode.LowQuality);
            _maskedEmissionHost.Children.Add(_contourWaveRect);
            _maskedEmissionHost.Children.Add(_contourSpotRect);
            _root.Children.Add(_maskedEmissionHost);

            ApplyBrushColors(_curPrimaryHex, _curSecondaryHex);

            _animTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(52) };
            _animTimer.Tick += OnFrameTick;
            UpdateTargetOpacities();
            UpdateTimerState();
        }

        /// <summary>
        /// Binds the exact wallpaper glass-line emission alpha mask (`dex_wp_*_mask.png`) to the refraction field.
        /// Pass null or non-existent path for custom wallpapers (gracefully uses seamless ambient spill only).
        /// </summary>
        public void SetWallpaperMask(string maskFilePath)
        {
            if (_disposed) return;
            if (!string.IsNullOrEmpty(maskFilePath) && File.Exists(maskFilePath))
            {
                try
                {
                    BitmapImage bi = new BitmapImage();
                    bi.BeginInit();
                    bi.CacheOption = BitmapCacheOption.OnLoad;
                    bi.UriSource = new Uri(maskFilePath, UriKind.Absolute);
                    bi.EndInit();
                    bi.Freeze();

                    ImageBrush maskBrush = new ImageBrush
                    {
                        ImageSource = bi,
                        Stretch = Stretch.UniformToFill,
                        AlignmentX = AlignmentX.Center,
                        AlignmentY = AlignmentY.Center
                    };
                    maskBrush.Freeze();

                    _maskedEmissionHost.OpacityMask = maskBrush;
                    _maskedEmissionHost.Visibility = Visibility.Visible;
                    _hasContourMask = true;
                    UpdateTargetOpacities();
                    return;
                }
                catch { }
            }
            _maskedEmissionHost.OpacityMask = null;
            _maskedEmissionHost.Visibility = Visibility.Collapsed;
            _hasContourMask = false;
            UpdateTargetOpacities();
        }

        public void SetPalette(string primaryHex, string secondaryHex, bool isPlaying)
        {
            if (_disposed) return;
            _isPlaying = isPlaying;
            string nextP = ColorMath.ClampForUiContrast(primaryHex);
            string nextS = string.IsNullOrEmpty(secondaryHex)
                ? ColorMath.ComplementaryHex(nextP, 42.0)
                : ColorMath.ClampForUiContrast(secondaryHex);

            if (!string.Equals(nextP, _targetPrimaryHex, StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(nextS, _targetSecondaryHex, StringComparison.OrdinalIgnoreCase))
            {
                _targetPrimaryHex = nextP;
                _targetSecondaryHex = nextS;
                _lerpProgress = 0.0;
            }
            UpdateTargetOpacities();
            UpdateTimerState();
        }

        public void SetMotionEnabled(bool enabled)
        {
            _motionEnabled = enabled;
            if (!enabled)
            {
                _curPrimaryHex = _targetPrimaryHex;
                _curSecondaryHex = _targetSecondaryHex;
                _lerpProgress = 1.0;
                ApplyBrushColors(_curPrimaryHex, _curSecondaryHex);
                _ambientBrush.Center = new Point(0.50, 0.62);
                _ambientBrush.GradientOrigin = new Point(0.50, 0.62);
                _spotBrush.Center = new Point(0.50, 0.62);
                _spotBrush.GradientOrigin = new Point(0.50, 0.62);
            }
            UpdateTargetOpacities();
            UpdateTimerState();
        }

        public void SetIntensity(double intensity)
        {
            _intensity = Math.Max(0.0, Math.Min(1.5, intensity));
            UpdateTargetOpacities();
        }

        public void SetPaused(bool paused)
        {
            _paused = paused;
            UpdateTimerState();
        }

        public void SetInteractionBusy(bool busy)
        {
            if (_interactionBusy == busy) return;
            _interactionBusy = busy;
            UpdateTimerState();
        }

        private void UpdateTargetOpacities()
        {
            double mult = Math.Max(0.0, Math.Min(1.5, _intensity));
            if (!_motionEnabled)
            {
                _ambientRect.Opacity = Math.Min(1.0, (_hasContourMask ? 0.20 : 0.30) * mult);
                _contourWaveRect.Opacity = Math.Min(1.0, 0.34 * mult);
                _contourSpotRect.Opacity = Math.Min(1.0, 0.18 * mult);
                return;
            }
            if (_isPlaying)
            {
                _ambientRect.Opacity = Math.Min(1.0, (_hasContourMask ? 0.32 : 0.42) * mult);
                _contourWaveRect.Opacity = Math.Min(1.0, 0.56 * mult);
                _contourSpotRect.Opacity = Math.Min(1.0, 0.34 * mult);
            }
            else
            {
                _ambientRect.Opacity = Math.Min(1.0, (_hasContourMask ? 0.22 : 0.32) * mult);
                _contourWaveRect.Opacity = Math.Min(1.0, 0.38 * mult);
                _contourSpotRect.Opacity = Math.Min(1.0, 0.20 * mult);
            }
        }

        private void UpdateTimerState()
        {
            if (_disposed) return;
            bool shouldRun = !_paused && !_interactionBusy && (_motionEnabled || _lerpProgress < 1.0);
            if (shouldRun && !_animTimer.IsEnabled) _animTimer.Start();
            else if (!shouldRun && _animTimer.IsEnabled) _animTimer.Stop();
        }

        private void OnFrameTick(object sender, EventArgs e)
        {
            if (_disposed || _paused) return;
            if (AdbFileSyncService.IsAnyTransferActive || VirtualDragOutService.IsTransferActive) return;

            // Smooth 600ms liquid color interpolation on track change
            if (_lerpProgress < 1.0)
            {
                _lerpProgress = Math.Min(1.0, _lerpProgress + 0.14);
                string p = ColorMath.LerpHex(_curPrimaryHex, _targetPrimaryHex, _lerpProgress);
                string s = ColorMath.LerpHex(_curSecondaryHex, _targetSecondaryHex, _lerpProgress);
                ApplyBrushColors(p, s);
                if (_lerpProgress >= 1.0)
                {
                    _curPrimaryHex = _targetPrimaryHex;
                    _curSecondaryHex = _targetSecondaryHex;
                }
            }

            if (!_motionEnabled)
            {
                if (_lerpProgress >= 1.0) _animTimer.Stop();
                return;
            }

            double speed = _isPlaying ? 0.025 : 0.010;
            _phase += speed;

            // 1. Seamless full-viewport ambient glow gently breathing around the lower-center sculpture
            double ambX = 0.50 + Math.Sin(_phase * 0.68) * 0.085;
            double ambY = 0.62 + Math.Cos(_phase * 0.52) * 0.055;
            Point ambPt = new Point(ambX, ambY);
            _ambientBrush.Center = ambPt;
            _ambientBrush.GradientOrigin = ambPt;
            _ambientBrush.RadiusX = 0.40 + 0.04 * Math.Sin(_phase * 0.75);
            _ambientBrush.RadiusY = 0.42 + 0.04 * Math.Cos(_phase * 0.60);

            if (_hasContourMask)
            {
                // 2. Smoothly rotating chromatic gradient sweeping across the exact glass lines!
                double ang = _phase * 0.55;
                double dx = Math.Cos(ang) * 0.36;
                double dy = Math.Sin(ang) * 0.34;
                _waveBrush.StartPoint = new Point(0.50 - dx, 0.60 - dy);
                _waveBrush.EndPoint = new Point(0.50 + dx, 0.60 + dy);

                // 3. Traveling specular catchlight gliding smoothly over the glass contours!
                double sx = 0.50 + Math.Sin(_phase * 0.95) * 0.19;
                double sy = 0.61 + Math.Cos(_phase * 0.72) * 0.14;
                Point spotPt = new Point(sx, sy);
                _spotBrush.Center = spotPt;
                _spotBrush.GradientOrigin = spotPt;
            }
        }

        private void ApplyBrushColors(string primaryHex, string secondaryHex)
        {
            byte pr, pg, pb, sr, sg, sb;
            ColorMath.ParseRgb(primaryHex, out pr, out pg, out pb);
            ColorMath.ParseRgb(secondaryHex, out sr, out sg, out sb);

            // Soft tint mix toward crisp crystal white for realistic specular glass highlight
            byte hr = (byte)Math.Min(255, (pr + 255) / 2);
            byte hg = (byte)Math.Min(255, (pg + 255) / 2);
            byte hb = (byte)Math.Min(255, (pb + 255) / 2);

            _ambientBrush.GradientStops[0].Color = Color.FromArgb(0x46, pr, pg, pb);
            _ambientBrush.GradientStops[1].Color = Color.FromArgb(0x1C, sr, sg, sb);
            _ambientBrush.GradientStops[2].Color = Color.FromArgb(0x00, 0x02, 0x04, 0x09);

            _waveBrush.GradientStops[0].Color = Color.FromArgb(0xB8, pr, pg, pb);
            _waveBrush.GradientStops[1].Color = Color.FromArgb(0xC2, hr, hg, hb);
            _waveBrush.GradientStops[2].Color = Color.FromArgb(0xB4, sr, sg, sb);

            _spotBrush.GradientStops[0].Color = Color.FromArgb(0xBA, hr, hg, hb);
            _spotBrush.GradientStops[1].Color = Color.FromArgb(0x64, pr, pg, pb);
            _spotBrush.GradientStops[2].Color = Color.FromArgb(0x00, sr, sg, sb);
        }

        public void Dispose()
        {
            _disposed = true;
            try { _animTimer.Stop(); } catch { }
        }
    }
}
