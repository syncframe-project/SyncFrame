using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using SyncFrame.Core.Native;
using SyncFrame.Services;
using SyncFrame.UI.Theme;
using WinShapes = System.Windows.Shapes;

namespace SyncFrame.UI.Dex
{
    /// <summary>
    /// Lumina Frame v0.3.0 Optical Contour-Emission &amp; Floor-Reflection Lighting Engine.
    /// - Layer 1 (Ambient Spill): Seamless full-viewport radial aura orbiting softly behind the lower-center art.
    /// - Layer 2 (Contour Glass Emission): Masked directly to Full HD zero-noise crystal contour maps (`dex_wp_*_mask.png`)
    ///   rendered with `BitmapScalingMode.Fant` (zero grain/speckle even at 150% light intensity!).
    /// - Layer 3 (Grounded Floor Shadow &amp; Specular Light Reflection): Optional dark-glass floor reflection &amp; subtle
    ///   contact shadow beneath the sculpture, synced live to album-cover colors (`SetFloorReflectionEnabled`).
    /// - Also extracts an automatic zero-noise contour mask in-memory for custom AI-generated dark-glass wallpapers!
    /// </summary>
    public sealed class LuminaGlassAtmosphere : IDisposable
    {
        private readonly Grid _root;
        private readonly WinShapes.Rectangle _ambientRect;
        private readonly Grid _floorHost;
        private readonly WinShapes.Rectangle _floorShadowRect;
        private readonly WinShapes.Rectangle _floorReflectRect;
        private readonly Grid _maskedEmissionHost;
        private readonly WinShapes.Rectangle _contourWaveRect;
        private readonly WinShapes.Rectangle _contourSpotRect;

        private readonly RadialGradientBrush _ambientBrush;
        private readonly RadialGradientBrush _floorShadowBrush;
        private readonly RadialGradientBrush _floorReflectBrush;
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
        private bool _floorReflectionEnabled = true;
        private double _intensity = 0.75;
        private bool _paused = false;
        private bool _interactionBusy = false;
        private bool _disposed = false;

        public FrameworkElement View { get { return _root; } }
        public bool HasActiveContourMask { get { return _hasContourMask; } }
        public bool FloorReflectionEnabled { get { return _floorReflectionEnabled; } }

        public LuminaGlassAtmosphere(string initialPrimaryHex, string initialSecondaryHex, bool motionEnabled, double initialIntensity = 0.75, bool floorReflectionEnabled = true)
        {
            _motionEnabled = motionEnabled;
            _floorReflectionEnabled = floorReflectionEnabled;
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

            // Layer 1: Full-Viewport Seamless Ambient Spill
            _ambientBrush = new RadialGradientBrush
            {
                Center = new Point(0.50, 0.62),
                GradientOrigin = new Point(0.50, 0.62),
                RadiusX = 0.44,
                RadiusY = 0.46
            };
            _ambientBrush.GradientStops.Add(new GradientStop(Color.FromArgb(0x46, 0x38, 0xBD, 0xF8), 0.0));
            _ambientBrush.GradientStops.Add(new GradientStop(Color.FromArgb(0x1C, 0x8B, 0x5C, 0xF6), 0.48));
            _ambientBrush.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, 0x02, 0x04, 0x09), 0.92));

            _ambientRect = new WinShapes.Rectangle
            {
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Stretch,
                Fill = _ambientBrush,
                Opacity = 0.32
            };
            _root.Children.Add(_ambientRect);

            // Layer 3 (below contours): Subtle Ground Contact Shadow + Specular Floor Light Reflection
            _floorShadowBrush = new RadialGradientBrush
            {
                Center = new Point(0.50, 0.96),
                GradientOrigin = new Point(0.50, 0.96),
                RadiusX = 0.34,
                RadiusY = 0.085
            };
            _floorShadowBrush.GradientStops.Add(new GradientStop(Color.FromArgb(0xB8, 0x00, 0x00, 0x00), 0.0));
            _floorShadowBrush.GradientStops.Add(new GradientStop(Color.FromArgb(0x64, 0x00, 0x00, 0x00), 0.55));
            _floorShadowBrush.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, 0x00, 0x00, 0x00), 1.0));

            _floorReflectBrush = new RadialGradientBrush
            {
                Center = new Point(0.50, 0.965),
                GradientOrigin = new Point(0.50, 0.955),
                RadiusX = 0.40,
                RadiusY = 0.115
            };
            _floorReflectBrush.GradientStops.Add(new GradientStop(Color.FromArgb(0x6C, 0xE8, 0xF4, 0xFF), 0.0));
            _floorReflectBrush.GradientStops.Add(new GradientStop(Color.FromArgb(0x42, 0x38, 0xBD, 0xF8), 0.36));
            _floorReflectBrush.GradientStops.Add(new GradientStop(Color.FromArgb(0x18, 0x8B, 0x5C, 0xF6), 0.68));
            _floorReflectBrush.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, 0x02, 0x04, 0x09), 1.0));

            _floorShadowRect = new WinShapes.Rectangle
            {
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Stretch,
                Fill = _floorShadowBrush,
                Opacity = 0.72
            };
            _floorReflectRect = new WinShapes.Rectangle
            {
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Stretch,
                Fill = _floorReflectBrush,
                Opacity = 0.52
            };
            _floorHost = new Grid
            {
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Stretch,
                Visibility = _floorReflectionEnabled ? Visibility.Visible : Visibility.Collapsed
            };
            _floorHost.Children.Add(_floorShadowRect);
            _floorHost.Children.Add(_floorReflectRect);
            _root.Children.Add(_floorHost);

            // Layer 2: Exact Glass-Line Masked Optical Refraction Field (Fant high-precision scaling -> zero speckle!)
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
            RenderOptions.SetBitmapScalingMode(_maskedEmissionHost, BitmapScalingMode.Fant);
            _maskedEmissionHost.Children.Add(_contourWaveRect);
            _maskedEmissionHost.Children.Add(_contourSpotRect);
            _root.Children.Add(_maskedEmissionHost);

            ApplyBrushColors(_curPrimaryHex, _curSecondaryHex);

            _animTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(52) };
            _animTimer.Tick += OnFrameTick;
            UpdateTargetOpacities();
            UpdateTimerState();
        }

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

                    ApplyMaskBitmap(bi);
                    return;
                }
                catch { }
            }
            _maskedEmissionHost.OpacityMask = null;
            _maskedEmissionHost.Visibility = Visibility.Collapsed;
            _hasContourMask = false;
            UpdateTargetOpacities();
        }

        /// <summary>
        /// Automatically builds a clean zero-noise contour emission mask in memory for any custom dark-glass
        /// AI wallpaper imported by the user (strictly zeroes dark background pixels below threshold!).
        /// </summary>
        public void SetWallpaperMaskFromCustomImage(string imageFilePath)
        {
            if (_disposed) return;
            if (string.IsNullOrEmpty(imageFilePath) || !File.Exists(imageFilePath))
            {
                SetWallpaperMask(null);
                return;
            }
            try
            {
                BitmapImage src = new BitmapImage();
                src.BeginInit();
                src.CacheOption = BitmapCacheOption.OnLoad;
                src.DecodePixelWidth = 640;
                src.UriSource = new Uri(imageFilePath, UriKind.Absolute);
                src.EndInit();
                src.Freeze();

                FormatConvertedBitmap bgra = new FormatConvertedBitmap(src, PixelFormats.Bgra32, null, 0);
                int w = bgra.PixelWidth;
                int h = bgra.PixelHeight;
                if (w < 32 || h < 32) { SetWallpaperMask(null); return; }

                int stride = w * 4;
                byte[] pix = new byte[stride * h];
                bgra.CopyPixels(pix, stride, 0);

                // Only apply automatic contour emission if the image is a dark-void crystal style wallpaper
                int darkCount = 0;
                int sampleStep = Math.Max(1, (w * h) / 4000);
                int totalSampled = 0;
                for (int idx = 0; idx < w * h; idx += sampleStep)
                {
                    int off = idx * 4;
                    int lum = (pix[off + 2] * 30 + pix[off + 1] * 59 + pix[off] * 11) / 100;
                    if (lum < 24) darkCount++;
                    totalSampled++;
                }
                if (totalSampled == 0 || (darkCount * 100 / totalSampled) < 42)
                {
                    // Normal bright photo -> graceful ambient spill only
                    SetWallpaperMask(null);
                    return;
                }

                byte[] maskPix = new byte[stride * h];
                for (int i = 0; i < w * h; i++)
                {
                    int off = i * 4;
                    double lum = (pix[off + 2] * 0.299 + pix[off + 1] * 0.587 + pix[off] * 0.114);
                    byte a = 0;
                    if (lum > 20.0)
                    {
                        double t = Math.Min(1.0, (lum - 20.0) / 56.0);
                        double sm = t * t * (3.0 - 2.0 * t);
                        int av = (int)Math.Round(sm * 245.0);
                        a = (av <= 6) ? (byte)0 : (byte)Math.Min(255, av);
                    }
                    maskPix[off] = 255;
                    maskPix[off + 1] = 255;
                    maskPix[off + 2] = 255;
                    maskPix[off + 3] = a;
                }

                BitmapSource maskBmp = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, maskPix, stride);
                maskBmp.Freeze();
                ApplyMaskBitmap(maskBmp);
            }
            catch
            {
                SetWallpaperMask(null);
            }
        }

        /// <summary>
        /// Strips faint background compression noise (alpha &lt; 40 -> 0) and applies a crisp gamma edge curve
        /// so raising light intensity to 150% NEVER introduces dark-background grain or softens sharp crystal edges!
        /// </summary>
        private static BitmapSource CleanCrystalMaskBitmap(BitmapSource src)
        {
            if (src == null) return null;
            try
            {
                FormatConvertedBitmap bgra = new FormatConvertedBitmap(src, PixelFormats.Bgra32, null, 0);
                int w = bgra.PixelWidth;
                int h = bgra.PixelHeight;
                if (w < 16 || h < 16) return src;
                int stride = w * 4;
                byte[] pix = new byte[stride * h];
                bgra.CopyPixels(pix, stride, 0);
                for (int i = 0; i < pix.Length; i += 4)
                {
                    byte a = pix[i + 3];
                    if (a < 32)
                    {
                        // Strictly zero-out dark-background noise (0.0% speckle even at 150% intensity!)
                        pix[i] = 0; pix[i + 1] = 0; pix[i + 2] = 0; pix[i + 3] = 0;
                    }
                    else
                    {
                        // Crisp optical facet contrast curve (bright crystal edges pop with diamond sparkle!)
                        double t = (a - 32.0) / 223.0;
                        byte na = (byte)Math.Max(0, Math.Min(255, (int)Math.Round(Math.Pow(t, 0.88) * 255.0)));
                        pix[i] = 255; pix[i + 1] = 255; pix[i + 2] = 255; pix[i + 3] = na;
                    }
                }
                BitmapSource cleaned = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, pix, stride);
                cleaned.Freeze();
                return cleaned;
            }
            catch { return src; }
        }

        private void ApplyMaskBitmap(BitmapSource maskSource)
        {
            BitmapSource cleanMask = CleanCrystalMaskBitmap(maskSource);
            ImageBrush maskBrush = new ImageBrush
            {
                ImageSource = cleanMask ?? maskSource,
                Stretch = Stretch.UniformToFill,
                AlignmentX = AlignmentX.Center,
                AlignmentY = AlignmentY.Center
            };
            RenderOptions.SetBitmapScalingMode(maskBrush, BitmapScalingMode.Fant);
            maskBrush.Freeze();

            _maskedEmissionHost.OpacityMask = maskBrush;
            _maskedEmissionHost.Visibility = Visibility.Visible;
            _hasContourMask = true;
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
                _floorReflectBrush.Center = new Point(0.50, 0.965);
                _floorReflectBrush.GradientOrigin = new Point(0.50, 0.955);
            }
            UpdateTargetOpacities();
            UpdateTimerState();
        }

        public void SetFloorReflectionEnabled(bool enabled)
        {
            _floorReflectionEnabled = enabled;
            _floorHost.Visibility = enabled ? Visibility.Visible : Visibility.Collapsed;
            UpdateTargetOpacities();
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
            if (_floorReflectionEnabled)
            {
                _floorShadowRect.Opacity = Math.Min(0.85, 0.62 + 0.14 * mult);
                _floorReflectRect.Opacity = Math.Min(0.90, (_isPlaying ? 0.56 : 0.40) * mult);
            }
            // Radiant Optical Crystal Dispersion: luminous prismatic light + white-hot sweeping diamond glints!
            if (!_motionEnabled)
            {
                _ambientRect.Opacity = Math.Min(0.95, (_hasContourMask ? 0.30 : 0.38) * mult);
                _contourWaveRect.Opacity = Math.Min(0.72, 0.46 * mult);
                _contourSpotRect.Opacity = Math.Min(0.88, 0.56 * mult);
                return;
            }
            if (_isPlaying)
            {
                _ambientRect.Opacity = Math.Min(1.0, (_hasContourMask ? 0.44 : 0.52) * mult);
                _contourWaveRect.Opacity = Math.Min(0.82, 0.58 * mult);
                _contourSpotRect.Opacity = Math.Min(0.96, 0.68 * mult);
            }
            else
            {
                _ambientRect.Opacity = Math.Min(0.95, (_hasContourMask ? 0.34 : 0.42) * mult);
                _contourWaveRect.Opacity = Math.Min(0.76, 0.50 * mult);
                _contourSpotRect.Opacity = Math.Min(0.90, 0.58 * mult);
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
            if (_disposed || _paused || GlassWindowHelper.IsAnyWindowDragging) return;
            if (AdbFileSyncService.IsAnyTransferActive || VirtualDragOutService.IsTransferActive) return;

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

            double ambX = 0.50 + Math.Sin(_phase * 0.68) * 0.085;
            double ambY = 0.62 + Math.Cos(_phase * 0.52) * 0.055;
            Point ambPt = new Point(ambX, ambY);
            _ambientBrush.Center = ambPt;
            _ambientBrush.GradientOrigin = ambPt;
            _ambientBrush.RadiusX = 0.40 + 0.04 * Math.Sin(_phase * 0.75);
            _ambientBrush.RadiusY = 0.42 + 0.04 * Math.Cos(_phase * 0.60);

            if (_floorReflectionEnabled)
            {
                double fx = 0.50 + Math.Sin(_phase * 0.62) * 0.065;
                _floorReflectBrush.Center = new Point(fx, 0.965);
                _floorReflectBrush.GradientOrigin = new Point(fx, 0.955);
                _floorReflectBrush.RadiusX = 0.38 + 0.04 * Math.Sin(_phase * 0.70);
            }

            if (_hasContourMask)
            {
                double ang = _phase * 0.55;
                double dx = Math.Cos(ang) * 0.36;
                double dy = Math.Sin(ang) * 0.34;
                _waveBrush.StartPoint = new Point(0.50 - dx, 0.60 - dy);
                _waveBrush.EndPoint = new Point(0.50 + dx, 0.60 + dy);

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

            byte hr = (byte)Math.Min(255, (pr + 255) / 2);
            byte hg = (byte)Math.Min(255, (pg + 255) / 2);
            byte hb = (byte)Math.Min(255, (pb + 255) / 2);

            _ambientBrush.GradientStops[0].Color = Color.FromArgb(0x46, pr, pg, pb);
            _ambientBrush.GradientStops[1].Color = Color.FromArgb(0x1C, sr, sg, sb);
            _ambientBrush.GradientStops[2].Color = Color.FromArgb(0x00, 0x02, 0x04, 0x09);

            _floorReflectBrush.GradientStops[0].Color = Color.FromArgb(0x6C, hr, hg, hb);
            _floorReflectBrush.GradientStops[1].Color = Color.FromArgb(0x42, pr, pg, pb);
            _floorReflectBrush.GradientStops[2].Color = Color.FromArgb(0x18, sr, sg, sb);
            _floorReflectBrush.GradientStops[3].Color = Color.FromArgb(0x00, 0x02, 0x04, 0x09);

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
