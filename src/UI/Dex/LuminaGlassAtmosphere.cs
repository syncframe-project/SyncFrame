using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using SyncFrame.Core.Native;
using SyncFrame.Services;
using SyncFrame.UI.Theme;
using WinShapes = System.Windows.Shapes;

namespace SyncFrame.UI.Dex
{
    /// <summary>
    /// Lumina Monet Hybrid v2 Dual-System Optical Crystal Engine:
    /// - Reads `.sfwall` v2 packages (4K albedo + multi-scale 3D Normal Map + 4-channel Optical Mask +
    ///   materialProfile `SmoothGlass` / `FacetedCrystal` + exact `contactY` / `hasFloor` metadata), OR
    ///   automatically computes normals, material profile, and floor contact for any standard `.png`/`.jpg`!
    /// - Hybrid Orbital Lighting: Combines a silky 360-degree Spatial Dual-Tone Wave (78% on SmoothGlass
    ///   like Rose &amp; Logo, 56% on FacetedCrystal like Rostam &amp; Owl) with 3D Normal-Map Facet Refraction,
    ///   blended via physical Soft-Light + Screen optics directly against real crystal luminance so:
    ///     * Smooth petals &amp; glass tubes glow evenly with zero neon wireframe artifacts
    ///     * Cut-diamond sculptures preserve crisp silver-white diamond armor &amp; jet-black obsidian shadows
    ///     * Two Monet-contrasted colors (65-115 deg apart) orbit 360 degrees at ~0% CPU
    /// - Image-Driven Floor Reflection: Vertically mirrors the actual lit lower base of the sculpture around
    ///   `contactY` with glossy floor dispersion blur — zero fake static floor pattern, 1:1 synced to rotation!
    /// </summary>
    public sealed class LuminaGlassAtmosphere : IDisposable
    {
        private struct StarGlintPeak
        {
            public double NormX;
            public double NormY;
            public double AngleRad;
            public double Strength;
        }

        private readonly Grid _root;
        private readonly WinShapes.Rectangle _ambientRect;

        // 4-Basis Dual-Tone Crystal Stack + Synchronized Image-Driven Mirror Floor Reflections + Bloom + Glints
        private readonly Grid _floorHost;
        private readonly Image _floorPosX;
        private readonly Image _floorNegX;
        private readonly Image _floorPosY;
        private readonly Image _floorNegY;

        private readonly Grid _crystalHost;
        private readonly Image _basisPosX;
        private readonly Image _basisNegX;
        private readonly Image _basisPosY;
        private readonly Image _basisNegY;
        private readonly Image _crystalBloomImg;
        private readonly Canvas _glintCanvas;
        private readonly List<FrameworkElement> _glintVisuals = new List<FrameworkElement>();
        private readonly List<StarGlintPeak> _glintPeaks = new List<StarGlintPeak>();

        private readonly RadialGradientBrush _ambientBrush;
        private readonly DispatcherTimer _animTimer;

        // Cached maps extracted once per wallpaper
        private readonly object _srcLock = new object();
        private float[] _nxMap;
        private float[] _nyMap;
        private float[] _nzMap;
        private byte[] _lumMap;
        private byte[] _edgeMap;
        private byte[] _specMap;
        private byte[] _alphaMap;
        private int _srcW = 0;
        private int _srcH = 0;
        private bool _isSmoothGlass = false;
        private double _contactY = 0.90;
        private bool _hasFloor = true;
        private byte[] _bloomLumMap;
        private int _bloomW = 0;
        private int _bloomH = 0;
        private int _renderSeq = 0;
        private string _renderedPaletteKey = "";

        private string _curPrimaryHex = "#FFF72585";
        private string _curSecondaryHex = "#FF7209B7";
        private string _targetPrimaryHex = "#FFF72585";
        private string _targetSecondaryHex = "#FF7209B7";
        private double _lerpProgress = 1.0;

        private double _phase = 0.65;
        private bool _hasCrystalMap = false;
        private bool _isPlaying = false;
        private bool _motionEnabled = true;
        private bool _floorReflectionEnabled = true;
        private double _intensity = 0.75;
        private bool _paused = false;
        private bool _interactionBusy = false;
        private bool _disposed = false;

        public FrameworkElement View { get { return _root; } }
        public bool HasActiveContourMask { get { return _hasCrystalMap; } }
        public bool FloorReflectionEnabled { get { return _floorReflectionEnabled; } }

        public LuminaGlassAtmosphere(string initialPrimaryHex, string initialSecondaryHex, bool motionEnabled, double initialIntensity = 0.75, bool floorReflectionEnabled = true)
        {
            _motionEnabled = motionEnabled;
            _floorReflectionEnabled = floorReflectionEnabled;
            _intensity = Math.Max(0.0, Math.Min(1.5, initialIntensity));
            DeriveMonetDualTonePalette(initialPrimaryHex, initialSecondaryHex, out _curPrimaryHex, out _curSecondaryHex);
            _targetPrimaryHex = _curPrimaryHex;
            _targetSecondaryHex = _curSecondaryHex;

            _root = new Grid
            {
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Stretch,
                IsHitTestVisible = false,
                ClipToBounds = true
            };
            _root.SizeChanged += delegate { LayoutGlintVisuals(); };

            // Layer 0: Subtle ambient fallback for regular bright photos (zero halo on dark crystal statues!)
            _ambientBrush = new RadialGradientBrush
            {
                Center = new Point(0.50, 0.56),
                GradientOrigin = new Point(0.50, 0.56),
                RadiusX = 0.42,
                RadiusY = 0.44
            };
            _ambientBrush.GradientStops.Add(new GradientStop(Color.FromArgb(0x36, 0x38, 0xBD, 0xF8), 0.0));
            _ambientBrush.GradientStops.Add(new GradientStop(Color.FromArgb(0x16, 0x8B, 0x5C, 0xF6), 0.48));
            _ambientBrush.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, 0x02, 0x04, 0x09), 0.88));

            _ambientRect = new WinShapes.Rectangle
            {
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Stretch,
                Fill = _ambientBrush,
                Opacity = 0.0
            };
            _root.Children.Add(_ambientRect);

            // Layer 1: Image-Driven Flip-Y Mirror Floor Reflections (4 directional layers synced 1:1 to sculpture rotation!)
            _floorPosX = CreateCrystalImageLayer();
            _floorNegX = CreateCrystalImageLayer();
            _floorPosY = CreateCrystalImageLayer();
            _floorNegY = CreateCrystalImageLayer();
            _floorHost = new Grid
            {
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Stretch,
                Visibility = _floorReflectionEnabled ? Visibility.Visible : Visibility.Collapsed
            };
            _floorHost.Children.Add(_floorPosX);
            _floorHost.Children.Add(_floorNegX);
            _floorHost.Children.Add(_floorPosY);
            _floorHost.Children.Add(_floorNegY);
            _root.Children.Add(_floorHost);

            // Layer 2: 4-Basis Dual-Tone Crystal Stack + Cached HDR Facet Bloom + Subtle Diamond Starburst Glints
            _basisPosX = CreateCrystalImageLayer();
            _basisNegX = CreateCrystalImageLayer();
            _basisPosY = CreateCrystalImageLayer();
            _basisNegY = CreateCrystalImageLayer();

            _crystalBloomImg = new Image
            {
                Stretch = Stretch.UniformToFill,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                IsHitTestVisible = false,
                Opacity = 0.0,
                Effect = new BlurEffect { Radius = 20.0, KernelType = KernelType.Gaussian, RenderingBias = RenderingBias.Performance }
            };
            LuminaMotion.EnableGpuCache(_crystalBloomImg);

            _glintCanvas = new Canvas
            {
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Stretch,
                IsHitTestVisible = false
            };

            _crystalHost = new Grid
            {
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Stretch,
                Visibility = Visibility.Collapsed
            };
            _crystalHost.Children.Add(_basisPosX);
            _crystalHost.Children.Add(_basisNegX);
            _crystalHost.Children.Add(_basisPosY);
            _crystalHost.Children.Add(_basisNegY);
            _crystalHost.Children.Add(_crystalBloomImg);
            _crystalHost.Children.Add(_glintCanvas);
            _root.Children.Add(_crystalHost);

            ApplyAmbientColors(_curPrimaryHex, _curSecondaryHex);

            _animTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(40) };
            _animTimer.Tick += OnFrameTick;
            UpdateTargetOpacities();
            UpdateTimerState();
        }

        private static Image CreateCrystalImageLayer()
        {
            Image img = new Image
            {
                Stretch = Stretch.UniformToFill,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                IsHitTestVisible = false,
                Opacity = 0.0
            };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.Fant);
            return img;
        }

        /// <summary>
        /// Loads the crisp 4K/HD albedo image directly from a `.sfwall` archive (decoded cleanly to screen width for low RAM).
        /// </summary>
        public static BitmapImage TryLoadSfwallAlbedo(string sfwallPath)
        {
            if (string.IsNullOrWhiteSpace(sfwallPath) || !File.Exists(sfwallPath)) return null;
            try
            {
                using (ZipArchive za = ZipFile.OpenRead(sfwallPath))
                {
                    ZipArchiveEntry entry = za.GetEntry("albedo.jpg") ?? za.GetEntry("albedo.png");
                    if (entry == null) return null;
                    using (Stream s = entry.Open())
                    using (MemoryStream ms = new MemoryStream())
                    {
                        s.CopyTo(ms);
                        ms.Position = 0;
                        BitmapImage bi = new BitmapImage();
                        bi.BeginInit();
                        bi.CacheOption = BitmapCacheOption.OnLoad;
                        bi.StreamSource = ms;
                        bi.EndInit();
                        bi.Freeze();
                        return bi;
                    }
                }
            }
            catch { return null; }
        }

        public void SetWallpaperSource(string path)
        {
            if (_disposed) return;
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
            {
                ClearCrystalSource();
                return;
            }

            string capPath = path;
            int mySeq = Interlocked.Increment(ref _renderSeq);
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    bool loaded = false;
                    if (capPath.EndsWith(".sfwall", StringComparison.OrdinalIgnoreCase))
                    {
                        loaded = TryLoadMapsFromSfwall(capPath, mySeq);
                    }
                    else
                    {
                        string noExt = Path.Combine(Path.GetDirectoryName(capPath) ?? "", Path.GetFileNameWithoutExtension(capPath));
                        string siblingSfwall = noExt + ".sfwall";
                        string siblingNormal = noExt + "_normal.png";
                        if (File.Exists(siblingSfwall))
                            loaded = TryLoadMapsFromSfwall(siblingSfwall, mySeq);
                        else
                            loaded = TryExtractMapsFromImage(capPath, File.Exists(siblingNormal) ? siblingNormal : null, mySeq);
                    }

                    if (!loaded)
                    {
                        DispatchClearIfCurrent(mySeq);
                        return;
                    }

                    RenderAllDualToneLayersAsync(_targetPrimaryHex, _targetSecondaryHex, mySeq);
                }
                catch
                {
                    DispatchClearIfCurrent(mySeq);
                }
            });
        }

        public void SetWallpaperMask(string maskFilePath)
        {
            if (string.IsNullOrEmpty(maskFilePath)) ClearCrystalSource();
        }

        public void SetWallpaperMaskFromCustomImage(string imageFilePath)
        {
            SetWallpaperSource(imageFilePath);
        }

        private static BitmapImage DecodeStreamBitmap(Stream s, int decodeWidth = 0)
        {
            using (MemoryStream ms = new MemoryStream())
            {
                s.CopyTo(ms);
                ms.Position = 0;
                BitmapImage bi = new BitmapImage();
                bi.BeginInit();
                bi.CacheOption = BitmapCacheOption.OnLoad;
                if (decodeWidth > 0) bi.DecodePixelWidth = decodeWidth;
                bi.StreamSource = ms;
                bi.EndInit();
                bi.Freeze();
                return bi;
            }
        }

        private bool TryLoadMapsFromSfwall(string sfwallPath, int mySeq)
        {
            using (ZipArchive za = ZipFile.OpenRead(sfwallPath))
            {
                ZipArchiveEntry nEntry = za.GetEntry("normal.png");
                ZipArchiveEntry mEntry = za.GetEntry("mask.png");
                if (nEntry == null || mEntry == null) return false;

                bool isSmooth = false;
                double contactY = 0.90;
                bool hasFloor = true;
                ZipArchiveEntry manEntry = za.GetEntry("manifest.json");
                if (manEntry != null)
                {
                    try
                    {
                        using (StreamReader sr = new StreamReader(manEntry.Open()))
                        {
                            string json = sr.ReadToEnd();
                            if (json.IndexOf("SmoothGlass", StringComparison.OrdinalIgnoreCase) >= 0) isSmooth = true;
                            if (json.IndexOf("\"hasFloor\": false", StringComparison.OrdinalIgnoreCase) >= 0) hasFloor = false;
                            Match mc = Regex.Match(json, @"""contactY""\s*:\s*([0-9.]+)");
                            double parsedCy;
                            if (mc.Success && double.TryParse(mc.Groups[1].Value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out parsedCy))
                                contactY = Math.Max(0.70, Math.Min(0.96, parsedCy));
                        }
                    }
                    catch { }
                }

                BitmapImage normImg, maskImg;
                using (Stream ns = nEntry.Open()) normImg = DecodeStreamBitmap(ns, 1024);
                using (Stream ms = mEntry.Open()) maskImg = DecodeStreamBitmap(ms, 1024);

                FormatConvertedBitmap normBgra = new FormatConvertedBitmap(normImg, PixelFormats.Bgra32, null, 0);
                FormatConvertedBitmap maskBgra = new FormatConvertedBitmap(maskImg, PixelFormats.Bgra32, null, 0);
                int w = Math.Min(normBgra.PixelWidth, maskBgra.PixelWidth);
                int h = Math.Min(normBgra.PixelHeight, maskBgra.PixelHeight);
                if (w < 64 || h < 64) return false;

                int nStride = normBgra.PixelWidth * 4;
                int mStride = maskBgra.PixelWidth * 4;
                byte[] nPix = new byte[nStride * normBgra.PixelHeight];
                byte[] mPix = new byte[mStride * maskBgra.PixelHeight];
                normBgra.CopyPixels(nPix, nStride, 0);
                maskBgra.CopyPixels(mPix, mStride, 0);

                int total = w * h;
                float[] nx = new float[total];
                float[] ny = new float[total];
                float[] nz = new float[total];
                byte[] lum = new byte[total];
                byte[] edge = new byte[total];
                byte[] spec = new byte[total];
                byte[] alpha = new byte[total];

                for (int y = 0; y < h; y++)
                {
                    int nRow = y * nStride;
                    int mRow = y * mStride;
                    int dRow = y * w;
                    for (int x = 0; x < w; x++)
                    {
                        int no = nRow + x * 4;
                        int mo = mRow + x * 4;
                        int idx = dRow + x;

                        byte a = mPix[mo + 3];
                        alpha[idx] = a;
                        if (a < 8) { nz[idx] = 1.0f; continue; }

                        lum[idx]  = mPix[mo + 2]; // R = exact albedo luminance
                        edge[idx] = mPix[mo + 1]; // G = bevel ridge strength
                        spec[idx] = mPix[mo + 0]; // B = specular peak

                        float vx = (nPix[no + 2] - 128.0f) / 127.0f;
                        float vy = (nPix[no + 1] - 128.0f) / 127.0f;
                        float vz = (nPix[no + 0] - 128.0f) / 127.0f;
                        float len = (float)Math.Sqrt(vx * vx + vy * vy + vz * vz);
                        if (len < 0.001f) { nx[idx] = 0f; ny[idx] = 0f; nz[idx] = 1f; }
                        else { nx[idx] = vx / len; ny[idx] = vy / len; nz[idx] = Math.Max(0.15f, vz / len); }
                    }
                }

                CommitExtractedMaps(w, h, nx, ny, nz, lum, edge, spec, alpha, isSmooth, contactY, hasFloor, mySeq);
                return true;
            }
        }

        private bool TryExtractMapsFromImage(string imagePath, string sidecarNormalPath, int mySeq)
        {
            BitmapImage src = new BitmapImage();
            src.BeginInit();
            src.CacheOption = BitmapCacheOption.OnLoad;
            src.DecodePixelWidth = 1024;
            src.UriSource = new Uri(imagePath, UriKind.Absolute);
            src.EndInit();
            src.Freeze();

            FormatConvertedBitmap bgra = new FormatConvertedBitmap(src, PixelFormats.Bgra32, null, 0);
            int w = bgra.PixelWidth;
            int h = bgra.PixelHeight;
            if (w < 64 || h < 64) return false;

            int stride = w * 4;
            byte[] pix = new byte[stride * h];
            bgra.CopyPixels(pix, stride, 0);

            int total = w * h;
            byte[] lum = new byte[total];
            int darkCount = 0;
            int step = Math.Max(1, total / 4000);
            int sampled = 0;
            for (int i = 0; i < total; i++)
            {
                int off = i * 4;
                int l = (pix[off + 2] * 30 + pix[off + 1] * 59 + pix[off] * 11) / 100;
                lum[i] = (byte)l;
                if ((i % step) == 0) { if (l < 24) darkCount++; sampled++; }
            }
            if (sampled == 0 || (darkCount * 100 / sampled) < 40) return false;

            // Detect contactY & whether subject has open floor space below
            int botNonBlack = 0;
            int botRows = Math.Max(4, h / 40);
            for (int y = h - botRows; y < h; y++)
            {
                int row = y * w;
                for (int x = 0; x < w; x++) if (lum[row + x] > 26) botNonBlack++;
            }
            bool hasFloor = ((double)botNonBlack / (botRows * w)) < 0.60;
            double contactY = 0.90;
            if (hasFloor)
            {
                for (int y = h - 4; y >= h / 2; y--)
                {
                    int row = y * w;
                    int strong = 0;
                    for (int x = 0; x < w; x++) if (lum[row + x] > 78) strong++;
                    if (strong >= Math.Max(8, w / 120))
                    {
                        contactY = Math.Max(0.72, Math.Min(0.95, (double)y / h));
                        break;
                    }
                }
            }

            byte[] sideNormPix = null;
            if (!string.IsNullOrEmpty(sidecarNormalPath) && File.Exists(sidecarNormalPath))
            {
                try
                {
                    BitmapImage sn = new BitmapImage();
                    sn.BeginInit(); sn.CacheOption = BitmapCacheOption.OnLoad; sn.DecodePixelWidth = w;
                    sn.UriSource = new Uri(sidecarNormalPath, UriKind.Absolute); sn.EndInit(); sn.Freeze();
                    FormatConvertedBitmap snB = new FormatConvertedBitmap(sn, PixelFormats.Bgra32, null, 0);
                    if (snB.PixelWidth == w && snB.PixelHeight == h)
                    {
                        sideNormPix = new byte[w * h * 4];
                        snB.CopyPixels(sideNormPix, w * 4, 0);
                    }
                }
                catch { sideNormPix = null; }
            }

            float[] macro = FastBoxBlur(lum, w, h, 14);
            float[] mid = FastBoxBlur(lum, w, h, 3);

            float[] nx = new float[total];
            float[] ny = new float[total];
            float[] nz = new float[total];
            byte[] edge = new byte[total];
            byte[] spec = new byte[total];
            byte[] alpha = new byte[total];

            long edgeSum = 0;
            long fgCount = 0;

            for (int y = 1; y < h - 1; y++)
            {
                int row = y * w;
                for (int x = 1; x < w - 1; x++)
                {
                    int idx = row + x;
                    int l = lum[idx];
                    if (l < 16) { nz[idx] = 1.0f; continue; }

                    fgCount++;
                    double aF = (l >= 42) ? 1.0 : Math.Pow((l - 16.0) / 26.0, 1.25);
                    alpha[idx] = (byte)Math.Min(255, (int)Math.Round(aF * 255.0));
                    spec[idx] = l > 185 ? (byte)Math.Min(255, (int)Math.Round(Math.Pow((l - 185.0) / 70.0, 1.15) * 255.0)) : (byte)0;

                    float gxMic = (lum[idx + 1] - lum[idx - 1]) * 0.5f;
                    float gyMic = (lum[idx + w] - lum[idx - w]) * 0.5f;
                    float gxMid = (mid[idx + 1] - mid[idx - 1]) * 0.5f;
                    float gyMid = (mid[idx + w] - mid[idx - w]) * 0.5f;
                    float em = (float)(Math.Sqrt(gxMic * gxMic + gyMic * gyMic) * 3.2 + Math.Sqrt(gxMid * gxMid + gyMid * gyMid) * 2.0);
                    int ev = em > 255f ? 255 : (int)em;
                    edge[idx] = (byte)ev;
                    edgeSum += ev;

                    if (sideNormPix != null)
                    {
                        int no = idx * 4;
                        float vx = (sideNormPix[no + 2] - 128.0f) / 127.0f;
                        float vy = (sideNormPix[no + 1] - 128.0f) / 127.0f;
                        float vz = (sideNormPix[no + 0] - 128.0f) / 127.0f;
                        float len = (float)Math.Sqrt(vx * vx + vy * vy + vz * vz) + 1e-5f;
                        nx[idx] = vx / len; ny[idx] = vy / len; nz[idx] = Math.Max(0.15f, vz / len);
                    }
                    else
                    {
                        float gxMac = (macro[idx + 1] - macro[idx - 1]) * 0.5f;
                        float gyMac = (macro[idx + w] - macro[idx - w]) * 0.5f;
                        float vx = -(gxMac * 0.14f + gxMid * 0.055f + gxMic * 0.028f);
                        float vy = -(gyMac * 0.14f + gyMid * 0.055f + gyMic * 0.028f);
                        float vz = 0.58f;
                        float len = (float)Math.Sqrt(vx * vx + vy * vy + vz * vz) + 1e-5f;
                        nx[idx] = vx / len; ny[idx] = vy / len; nz[idx] = vz / len;
                    }
                }
            }

            // Auto-classify SmoothGlass (curved petals/tubes) vs FacetedCrystal (cut diamond facets)
            double avgEdge = (fgCount > 0) ? ((double)edgeSum / fgCount) : 40.0;
            bool autoSmooth = (avgEdge < 42.0);

            CommitExtractedMaps(w, h, nx, ny, nz, lum, edge, spec, alpha, autoSmooth, contactY, hasFloor, mySeq);
            return true;
        }

        private static float[] FastBoxBlur(byte[] src, int w, int h, int r)
        {
            float[] tmp = new float[w * h];
            float[] dst = new float[w * h];
            float inv = 1.0f / (2 * r + 1);
            for (int y = 0; y < h; y++)
            {
                int row = y * w;
                float sum = src[row] * (r + 1);
                for (int x = 1; x <= r && x < w; x++) sum += src[row + x];
                for (int x = 0; x < w; x++)
                {
                    tmp[row + x] = sum * inv;
                    int xAdd = Math.Min(w - 1, x + r + 1);
                    int xSub = Math.Max(0, x - r);
                    sum += src[row + xAdd] - src[row + xSub];
                }
            }
            for (int x = 0; x < w; x++)
            {
                float sum = tmp[x] * (r + 1);
                for (int y = 1; y <= r && y < h; y++) sum += tmp[y * w + x];
                for (int y = 0; y < h; y++)
                {
                    dst[y * w + x] = sum * inv;
                    int yAdd = Math.Min(h - 1, y + r + 1);
                    int ySub = Math.Max(0, y - r);
                    sum += tmp[yAdd * w + x] - tmp[ySub * w + x];
                }
            }
            return dst;
        }

        private void CommitExtractedMaps(int w, int h, float[] nx, float[] ny, float[] nz, byte[] lum, byte[] edge, byte[] spec, byte[] alpha, bool isSmoothGlass, double contactY, bool hasFloor, int mySeq)
        {
            int bw = Math.Max(64, w / 3);
            int bh = Math.Max(36, h / 3);
            byte[] bLum = new byte[bw * bh];
            for (int by = 0; by < bh; by++)
            {
                int sy = Math.Min(h - 1, by * 3);
                int sRow = sy * w;
                int bRow = by * bw;
                for (int bx = 0; bx < bw; bx++)
                {
                    int sx = Math.Min(w - 1, bx * 3);
                    int idx = sRow + sx;
                    int v = (spec[idx] * 7 + edge[idx] * 3) / 10;
                    bLum[bRow + bx] = (byte)(alpha[idx] < 16 ? 0 : Math.Min(255, v));
                }
            }

            // Starburst glints ONLY on FacetedCrystal (cut diamond), never cluttering SmoothGlass petals!
            List<StarGlintPeak> peaks = isSmoothGlass ? new List<StarGlintPeak>() : DetectTopDiamondPeaks(w, h, spec, edge, alpha);

            lock (_srcLock)
            {
                if (mySeq != _renderSeq || _disposed) return;
                _nxMap = nx; _nyMap = ny; _nzMap = nz;
                _lumMap = lum; _edgeMap = edge; _specMap = spec; _alphaMap = alpha;
                _srcW = w; _srcH = h;
                _isSmoothGlass = isSmoothGlass;
                _contactY = contactY;
                _hasFloor = hasFloor;
                _bloomLumMap = bLum; _bloomW = bw; _bloomH = bh;
                _renderedPaletteKey = "";
            }

            _root.Dispatcher.BeginInvoke(new Action(delegate
            {
                if (_disposed || mySeq != _renderSeq) return;
                RebuildGlintVisuals(peaks);
            }));
        }

        private static List<StarGlintPeak> DetectTopDiamondPeaks(int w, int h, byte[] spec, byte[] edge, byte[] alpha)
        {
            List<StarGlintPeak> res = new List<StarGlintPeak>();
            int cell = 28;
            List<StarGlintPeak> cands = new List<StarGlintPeak>();
            for (int cy = cell; cy < h - cell; cy += cell)
            {
                for (int cx = cell; cx < w - cell; cx += cell)
                {
                    int bestScore = 0;
                    int bx = cx, by = cy;
                    for (int dy = -12; dy <= 12; dy += 2)
                    {
                        int row = (cy + dy) * w;
                        for (int dx = -12; dx <= 12; dx += 2)
                        {
                            int idx = row + cx + dx;
                            if (alpha[idx] < 90 || spec[idx] < 140) continue;
                            int sc = spec[idx] * 2 + edge[idx];
                            if (sc > bestScore) { bestScore = sc; bx = cx + dx; by = cy + dy; }
                        }
                    }
                    if (bestScore >= 410)
                    {
                        double nx = (double)bx / w;
                        double ny = (double)by / h;
                        double ang = Math.Atan2(ny - 0.50, nx - 0.50);
                        cands.Add(new StarGlintPeak { NormX = nx, NormY = ny, AngleRad = ang, Strength = Math.Min(1.0, bestScore / 720.0) });
                    }
                }
            }
            cands.Sort(delegate(StarGlintPeak a, StarGlintPeak b) { return b.Strength.CompareTo(a.Strength); });
            for (int i = 0; i < cands.Count && res.Count < 6; i++)
            {
                bool tooClose = false;
                for (int j = 0; j < res.Count; j++)
                {
                    double dx = cands[i].NormX - res[j].NormX;
                    double dy = cands[i].NormY - res[j].NormY;
                    if (dx * dx + dy * dy < 0.011) { tooClose = true; break; }
                }
                if (!tooClose) res.Add(cands[i]);
            }
            return res;
        }

        private void RebuildGlintVisuals(List<StarGlintPeak> peaks)
        {
            _glintCanvas.Children.Clear();
            _glintVisuals.Clear();
            _glintPeaks.Clear();
            if (peaks == null || peaks.Count == 0) return;

            byte pr, pg, pb;
            ColorMath.ParseRgb(_curPrimaryHex, out pr, out pg, out pb);

            for (int i = 0; i < peaks.Count; i++)
            {
                _glintPeaks.Add(peaks[i]);
                double sz = 24.0 + peaks[i].Strength * 14.0;
                Grid g = new Grid { Width = sz, Height = sz, IsHitTestVisible = false, Opacity = 0.0 };

                RadialGradientBrush halo = new RadialGradientBrush();
                halo.GradientStops.Add(new GradientStop(Color.FromArgb(0xEE, 255, 255, 255), 0.0));
                halo.GradientStops.Add(new GradientStop(Color.FromArgb(0x88, pr, pg, pb), 0.28));
                halo.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, pr, pg, pb), 1.0));
                halo.Freeze();
                g.Children.Add(new WinShapes.Ellipse { Width = sz * 0.70, Height = sz * 0.70, Fill = halo });

                LinearGradientBrush hSpike = new LinearGradientBrush { StartPoint = new Point(0, 0.5), EndPoint = new Point(1, 0.5) };
                hSpike.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, 255, 255, 255), 0.0));
                hSpike.GradientStops.Add(new GradientStop(Color.FromArgb(0xF5, 255, 255, 255), 0.5));
                hSpike.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, 255, 255, 255), 1.0));
                hSpike.Freeze();
                g.Children.Add(new WinShapes.Rectangle { Width = sz, Height = 1.5, Fill = hSpike, VerticalAlignment = VerticalAlignment.Center });

                LinearGradientBrush vSpike = new LinearGradientBrush { StartPoint = new Point(0.5, 0), EndPoint = new Point(0.5, 1) };
                vSpike.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, 255, 255, 255), 0.0));
                vSpike.GradientStops.Add(new GradientStop(Color.FromArgb(0xF5, 255, 255, 255), 0.5));
                vSpike.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, 255, 255, 255), 1.0));
                vSpike.Freeze();
                g.Children.Add(new WinShapes.Rectangle { Width = 1.5, Height = sz * 0.85, Fill = vSpike, HorizontalAlignment = HorizontalAlignment.Center });

                _glintCanvas.Children.Add(g);
                _glintVisuals.Add(g);
            }
            LayoutGlintVisuals();
        }

        private void LayoutGlintVisuals()
        {
            double cw = _root.ActualWidth;
            double ch = _root.ActualHeight;
            if (cw < 100 || ch < 100 || _glintPeaks.Count == 0 || _srcW <= 0 || _srcH <= 0) return;

            double scale = Math.Max(cw / _srcW, ch / _srcH);
            double renW = _srcW * scale;
            double renH = _srcH * scale;
            double offX = (cw - renW) * 0.5;
            double offY = (ch - renH) * 0.5;

            for (int i = 0; i < _glintPeaks.Count && i < _glintVisuals.Count; i++)
            {
                FrameworkElement fe = _glintVisuals[i];
                double px = offX + _glintPeaks[i].NormX * renW - fe.Width * 0.5;
                double py = offY + _glintPeaks[i].NormY * renH - fe.Height * 0.5;
                Canvas.SetLeft(fe, px);
                Canvas.SetTop(fe, py);
            }
        }

        private void ClearCrystalSource()
        {
            Interlocked.Increment(ref _renderSeq);
            lock (_srcLock)
            {
                _nxMap = null; _nyMap = null; _nzMap = null;
                _lumMap = null; _edgeMap = null; _specMap = null; _alphaMap = null;
                _bloomLumMap = null;
                _srcW = 0; _srcH = 0;
                _renderedPaletteKey = "";
            }
            _hasCrystalMap = false;
            _basisPosX.Source = null; _basisNegX.Source = null;
            _basisPosY.Source = null; _basisNegY.Source = null;
            _floorPosX.Source = null; _floorNegX.Source = null;
            _floorPosY.Source = null; _floorNegY.Source = null;
            _crystalBloomImg.Source = null;
            _glintCanvas.Children.Clear(); _glintVisuals.Clear(); _glintPeaks.Clear();
            _crystalHost.Visibility = Visibility.Collapsed;
            UpdateTargetOpacities();
        }

        private void DispatchClearIfCurrent(int seq)
        {
            if (_disposed || seq != _renderSeq) return;
            try
            {
                _root.Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (!_disposed && seq == _renderSeq) ClearCrystalSource();
                }));
            }
            catch { }
        }

        /// <summary>
        /// Guarantees true Material You / Monet dual-tone contrast (>= 62 deg hue separation) so two distinct,
        /// harmonious colors ALWAYS rotate around the crystal sculpture (never two nearly identical blues!).
        /// </summary>
        private static void DeriveMonetDualTonePalette(string rawPrimary, string rawSecondary, out string outPrimary, out string outSecondary)
        {
            double[] pHsl = ColorMath.HexToHsl(string.IsNullOrEmpty(rawPrimary) ? "#FF38BDF8" : rawPrimary);
            double pHue = pHsl[0];
            double pSat = Math.Max(0.84, Math.Min(1.0, pHsl[1] + 0.22));
            outPrimary = ColorMath.HslToHex(pHue, pSat, 0.55, "FF");

            if (!string.IsNullOrEmpty(rawSecondary))
            {
                double[] sHsl = ColorMath.HexToHsl(rawSecondary);
                double dh = Math.Abs(sHsl[0] - pHue);
                if (dh > 180.0) dh = 360.0 - dh;
                if (dh >= 60.0)
                {
                    outSecondary = ColorMath.HslToHex(sHsl[0], Math.Max(0.82, Math.Min(1.0, sHsl[1] + 0.18)), 0.50, "FF");
                    return;
                }
            }
            string monet2 = ColorMath.MonetDualSecondaryHex(outPrimary);
            double[] mHsl = ColorMath.HexToHsl(monet2);
            outSecondary = ColorMath.HslToHex(mHsl[0], Math.Max(0.84, mHsl[1]), 0.50, "FF");
        }

        private void RenderAllDualToneLayersAsync(string primaryHex, string secondaryHex, int expectedSeq)
        {
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    float[] nx, ny, nz;
                    byte[] lum, edge, spec, alpha, bLum;
                    int w, h, bw, bh;
                    bool isSmooth, hasFloor;
                    double contactY;
                    lock (_srcLock)
                    {
                        if (_disposed || expectedSeq != _renderSeq || _nxMap == null || _srcW <= 0) return;
                        nx = _nxMap; ny = _nyMap; nz = _nzMap;
                        lum = _lumMap; edge = _edgeMap; spec = _specMap; alpha = _alphaMap;
                        w = _srcW; h = _srcH;
                        isSmooth = _isSmoothGlass;
                        contactY = _contactY;
                        hasFloor = _hasFloor;
                        bLum = _bloomLumMap; bw = _bloomW; bh = _bloomH;
                    }

                    byte pR, pG, pB, sR, sG, sB;
                    ColorMath.ParseRgb(primaryHex, out pR, out pG, out pB);
                    ColorMath.ParseRgb(secondaryHex, out sR, out sG, out sB);

                    // Build 4 directional Monet dual-tone basis bitmaps + synchronized Image-Driven Floor Reflections!
                    byte[] pixPosX, pixNegX, pixPosY, pixNegY;
                    BitmapSource bmpPosX = BuildHybridDualToneBasis(w, h, nx, ny, nz, lum, edge, spec, alpha, isSmooth,  1f,  0f, pR, pG, pB, sR, sG, sB, out pixPosX);
                    BitmapSource bmpNegX = BuildHybridDualToneBasis(w, h, nx, ny, nz, lum, edge, spec, alpha, isSmooth, -1f,  0f, pR, pG, pB, sR, sG, sB, out pixNegX);
                    BitmapSource bmpPosY = BuildHybridDualToneBasis(w, h, nx, ny, nz, lum, edge, spec, alpha, isSmooth,  0f, -1f, pR, pG, pB, sR, sG, sB, out pixPosY);
                    BitmapSource bmpNegY = BuildHybridDualToneBasis(w, h, nx, ny, nz, lum, edge, spec, alpha, isSmooth,  0f,  1f, pR, pG, pB, sR, sG, sB, out pixNegY);

                    BitmapSource flPosX = null, flNegX = null, flPosY = null, flNegY = null;
                    if (hasFloor)
                    {
                        flPosX = BuildImageDrivenFloorReflection(pixPosX, w, h, contactY);
                        flNegX = BuildImageDrivenFloorReflection(pixNegX, w, h, contactY);
                        flPosY = BuildImageDrivenFloorReflection(pixPosY, w, h, contactY);
                        flNegY = BuildImageDrivenFloorReflection(pixNegY, w, h, contactY);
                    }

                    BitmapSource bloomBmp = null;
                    if (bLum != null && bw > 0 && bh > 0)
                    {
                        int bStride = bw * 4;
                        byte[] bPix = new byte[bStride * bh];
                        for (int by = 0; by < bh; by++)
                        {
                            int row = by * bw;
                            for (int bx = 0; bx < bw; bx++)
                            {
                                int v = bLum[row + bx];
                                if (v < 110) continue;
                                double f = Math.Pow((v - 110.0) / 145.0, 1.35);
                                byte ba = (byte)Math.Max(0, Math.Min(195, (int)Math.Round(f * 195.0)));
                                float mix = (float)bx / bw;
                                int o = (row + bx) * 4;
                                bPix[o]     = (byte)(pB * (1f - mix) + sB * mix);
                                bPix[o + 1] = (byte)(pG * (1f - mix) + sG * mix);
                                bPix[o + 2] = (byte)(pR * (1f - mix) + sR * mix);
                                bPix[o + 3] = ba;
                            }
                        }
                        bloomBmp = BitmapSource.Create(bw, bh, 96, 96, PixelFormats.Bgra32, null, bPix, bStride);
                        bloomBmp.Freeze();
                    }

                    string doneKey = primaryHex + "|" + secondaryHex;
                    _root.Dispatcher.BeginInvoke(new Action(delegate
                    {
                        if (_disposed || expectedSeq != _renderSeq) return;
                        _basisPosX.Source = bmpPosX; _basisNegX.Source = bmpNegX;
                        _basisPosY.Source = bmpPosY; _basisNegY.Source = bmpNegY;
                        _floorPosX.Source = flPosX;  _floorNegX.Source = flNegX;
                        _floorPosY.Source = flPosY;  _floorNegY.Source = flNegY;
                        _crystalBloomImg.Source = bloomBmp;
                        _crystalHost.Visibility = Visibility.Visible;
                        _hasCrystalMap = true;
                        _renderedPaletteKey = doneKey;
                        LayoutGlintVisuals();
                        ApplyOrbitalPhase(_phase);
                    }));
                }
                catch { }
            });
        }

        private static float SmoothStep(float e0, float e1, float x)
        {
            float t = Math.Max(0.0f, Math.Min(1.0f, (x - e0) / (e1 - e0)));
            return t * t * (3.0f - 2.0f * t);
        }

        /// <summary>
        /// Hybrid Spatial Orbital Wave + Adaptive 3D Normal-Map Facets + Physical Soft-Light/Screen Blending:
        /// - On SmoothGlass (Rose, SyncFrame Logo): lush, silky sweeping dual-tone color wave across the whole glass body!
        /// - On FacetedCrystal (Rostam, Owl, cut-diamond PNGs): smooth 360-deg dual-tone wave + triangle-to-triangle sparkle
        ///   while keeping pure silver-white diamond armor highlights &amp; jet-black obsidian shadows!
        /// </summary>
        private static BitmapSource BuildHybridDualToneBasis(
            int w, int h,
            float[] nx, float[] ny, float[] nz,
            byte[] lum, byte[] edge, byte[] spec, byte[] alpha,
            bool isSmoothGlass,
            float lx, float ly,
            byte pR, byte pG, byte pB,
            byte sR, byte sG, byte sB,
            out byte[] outPixels)
        {
            int stride = w * 4;
            byte[] pix = new byte[stride * h];
            float pRf = pR * (1.0f / 255.0f), pGf = pG * (1.0f / 255.0f), pBf = pB * (1.0f / 255.0f);
            float sRf = sR * (1.0f / 255.0f), sGf = sG * (1.0f / 255.0f), sBf = sB * (1.0f / 255.0f);

            float spatialW = isSmoothGlass ? 0.78f : 0.58f;
            float normalW  = isSmoothGlass ? 0.22f : 0.42f;
            float invW = 1.0f / w;
            float invH = 1.0f / h;

            for (int y = 0; y < h; y++)
            {
                int row = y * w;
                float py = (y * invH - 0.52f) * 2.25f;
                for (int x = 0; x < w; x++)
                {
                    int idx = row + x;
                    byte a = alpha[idx];
                    if (a < 10) continue;

                    float L = lum[idx] * (1.0f / 255.0f);
                    float edgeF = edge[idx] * (1.0f / 255.0f);
                    float specF = spec[idx] * (1.0f / 255.0f);

                    float px = (x * invW - 0.50f) * 2.25f;
                    float spatialDot = Math.Max(-1.0f, Math.Min(1.0f, px * lx + py * ly));
                    float normalDot  = nx[idx] * lx + ny[idx] * ly;

                    // Hybrid directional field: silky global orbital wave + local 3D facet angle variation
                    float dir = spatialDot * spatialW + normalDot * normalW;

                    // Two rich Monet color zones with natural overlap
                    float w1 = SmoothStep(-0.35f, 0.75f, dir);
                    float w2 = SmoothStep(-0.35f, 0.75f, -dir);
                    float wSum = w1 + w2 + 1e-4f;
                    float lR = (pRf * w1 + sRf * w2) / wSum;
                    float lG = (pGf * w1 + sGf * w2) / wSum;
                    float lB = (pBf * w1 + sBf * w2) / wSum;

                    // Physical Soft-Light + Optical Glass Transmission directly against real albedo luminance L!
                    // Dark obsidian facets stay deep dark-jewel; midtone crystal glows vividly; highlights sparkle white-hot!
                    float oR, oG, oB;
                    if (L < 0.5f)
                    {
                        float t = L * 2.0f;
                        // Rich shadow transmission (never muddy gray, never washed out!)
                        oR = t * (0.12f + 0.88f * lR);
                        oG = t * (0.12f + 0.88f * lG);
                        oB = t * (0.12f + 0.88f * lB);
                    }
                    else
                    {
                        float t = (L - 0.5f) * 2.0f;
                        // Screen-like luminous highlight refraction -> transitions smoothly to white diamond!
                        float hiR = lR + (1.0f - lR) * (t * 0.84f);
                        float hiG = lG + (1.0f - lG) * (t * 0.84f);
                        float hiB = lB + (1.0f - lB) * (t * 0.84f);
                        oR = hiR; oG = hiG; oB = hiB;
                    }

                    // Silver-Diamond Armor Preservation on FacetedCrystal:
                    // Center neutral transition zone + flat camera-facing facets keep a touch of pure silver-white crystal!
                    if (!isSmoothGlass)
                    {
                        float frontness = Math.Max(0.0f, nz[idx] - 0.62f) / 0.38f;
                        float centerBand = Math.Max(0.0f, 1.0f - Math.Abs(dir) * 2.1f);
                        float silverMix = Math.Min(0.62f, (frontness * 0.36f + centerBand * 0.24f) * (0.35f + 0.65f * L));
                        silverMix *= (1.0f - edgeF * 0.55f); // Keep sharp bevel edges vividly colored!
                        oR = oR * (1.0f - silverMix) + L * silverMix;
                        oG = oG * (1.0f - silverMix) + L * silverMix;
                        oB = oB * (1.0f - silverMix) + L * silverMix;
                    }
                    else
                    {
                        // Gentle luminous petal/tube edge boost on SmoothGlass (no wireframe outline!)
                        float rim = edgeF * 0.14f;
                        oR = Math.Min(1.0f, oR + lR * rim);
                        oG = Math.Min(1.0f, oG + lG * rim);
                        oB = Math.Min(1.0f, oB + lB * rim);
                    }

                    // Pure white-hot diamond sparkle on extreme specular peaks (L > 0.85)
                    if (specF > 0.15f)
                    {
                        float wh = Math.Min(0.92f, specF * 0.88f);
                        oR = oR + (1.0f - oR) * wh;
                        oG = oG + (1.0f - oG) * wh;
                        oB = oB + (1.0f - oB) * wh;
                    }

                    int o = idx * 4;
                    pix[o]     = (byte)Math.Max(0, Math.Min(255, (int)Math.Round(oB * 255.0f)));
                    pix[o + 1] = (byte)Math.Max(0, Math.Min(255, (int)Math.Round(oG * 255.0f)));
                    pix[o + 2] = (byte)Math.Max(0, Math.Min(255, (int)Math.Round(oR * 255.0f)));
                    pix[o + 3] = a;
                }
            }

            outPixels = pix;
            BitmapSource bmp = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, pix, stride);
            bmp.Freeze();
            return bmp;
        }

        /// <summary>
        /// True Image-Driven Glossy Mirror Floor Reflection:
        /// Vertically mirrors the actual lower sculpture pixels below `contactY` with perspective vertical
        /// compression + glossy horizontal/vertical blur so the floor reflection EXACTLY matches the wallpaper!
        /// </summary>
        private static BitmapSource BuildImageDrivenFloorReflection(byte[] litSculptureBgra, int w, int h, double contactYNorm)
        {
            if (litSculptureBgra == null || w < 64 || h < 64) return null;

            // Work at 1/2 scale for ultra-fast silky glossy floor blur!
            int fw = Math.Max(64, w / 2);
            int fh = Math.Max(36, h / 2);
            int cy = Math.Max(fh / 2, Math.Min(fh - 6, (int)Math.Round(contactYNorm * fh)));
            int reflH = Math.Max(14, fh - cy);

            byte[] rCh = new byte[fw * fh];
            byte[] gCh = new byte[fw * fh];
            byte[] bCh = new byte[fw * fh];
            byte[] aCh = new byte[fw * fh];

            // Mirror pixels from [cy - sampleDepth .. cy] downward into [cy .. fh - 1] with vertical squash (2.2x)
            for (int dy = 0; dy < reflH; dy++)
            {
                int dstY = cy + dy;
                if (dstY >= fh) break;
                double t = (double)dy / reflH;
                double falloff = Math.Pow(Math.Max(0.0, 1.0 - t), 1.65) * 0.72;
                if (falloff < 0.01) continue;

                int srcYHalf = cy - (int)Math.Round(dy * 2.15);
                if (srcYHalf < 0 || srcYHalf >= fh) continue;
                int srcY = Math.Min(h - 1, srcYHalf * 2);

                int dstRow = dstY * fw;
                int srcRow = srcY * w;
                for (int x = 0; x < fw; x++)
                {
                    int srcX = Math.Min(w - 1, x * 2);
                    int so = (srcRow + srcX) * 4;
                    byte sa = litSculptureBgra[so + 3];
                    if (sa < 14) continue;

                    int dIdx = dstRow + x;
                    bCh[dIdx] = litSculptureBgra[so];
                    gCh[dIdx] = litSculptureBgra[so + 1];
                    rCh[dIdx] = litSculptureBgra[so + 2];
                    aCh[dIdx] = (byte)Math.Min(255, (int)Math.Round(sa * falloff));
                }
            }

            // Glossy dark-mirror floor dispersion blur (soft horizontal & vertical spread)
            float[] rBl = FastBoxBlur(rCh, fw, fh, 5);
            float[] gBl = FastBoxBlur(gCh, fw, fh, 5);
            float[] bBl = FastBoxBlur(bCh, fw, fh, 5);
            float[] aBl = FastBoxBlur(aCh, fw, fh, 6);

            byte[] outPix = new byte[fw * fh * 4];
            for (int y = Math.Max(0, cy - 4); y < fh; y++)
            {
                // Soft top mask right at contactY so reflection never leaks upward onto the sculpture!
                double topMask = (y < cy) ? 0.0 : Math.Min(1.0, (y - cy + 1.0) / 4.0);
                int row = y * fw;
                for (int x = 0; x < fw; x++)
                {
                    int idx = row + x;
                    int oa = (int)Math.Round(aBl[idx] * topMask);
                    if (oa < 3) continue;
                    int o = idx * 4;
                    outPix[o]     = (byte)Math.Max(0, Math.Min(255, (int)bBl[idx]));
                    outPix[o + 1] = (byte)Math.Max(0, Math.Min(255, (int)gBl[idx]));
                    outPix[o + 2] = (byte)Math.Max(0, Math.Min(255, (int)rBl[idx]));
                    outPix[o + 3] = (byte)Math.Max(0, Math.Min(235, oa));
                }
            }

            BitmapSource bmp = BitmapSource.Create(fw, fh, 96, 96, PixelFormats.Bgra32, null, outPix, fw * 4);
            bmp.Freeze();
            return bmp;
        }

        public void SetPalette(string primaryHex, string secondaryHex, bool isPlaying)
        {
            if (_disposed) return;
            _isPlaying = isPlaying;
            string nextP, nextS;
            DeriveMonetDualTonePalette(primaryHex, secondaryHex, out nextP, out nextS);

            bool changed = !string.Equals(nextP, _targetPrimaryHex, StringComparison.OrdinalIgnoreCase) ||
                           !string.Equals(nextS, _targetSecondaryHex, StringComparison.OrdinalIgnoreCase);
            if (changed)
            {
                _targetPrimaryHex = nextP;
                _targetSecondaryHex = nextS;
                _lerpProgress = 0.0;
                int curSeq = _renderSeq;
                if (_nxMap != null && !string.Equals(_renderedPaletteKey, nextP + "|" + nextS, StringComparison.OrdinalIgnoreCase))
                {
                    RenderAllDualToneLayersAsync(nextP, nextS, curSeq);
                }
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
                ApplyAmbientColors(_curPrimaryHex, _curSecondaryHex);
                ApplyOrbitalPhase(0.65);
            }
            UpdateTargetOpacities();
            UpdateTimerState();
        }

        public void SetFloorReflectionEnabled(bool enabled)
        {
            _floorReflectionEnabled = enabled;
            _floorHost.Visibility = enabled ? Visibility.Visible : Visibility.Collapsed;
            UpdateTargetOpacities();
            ApplyOrbitalPhase(_phase);
        }

        public void SetIntensity(double intensity)
        {
            _intensity = Math.Max(0.0, Math.Min(1.5, intensity));
            UpdateTargetOpacities();
            ApplyOrbitalPhase(_phase);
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
            if (mult <= 0.005)
            {
                _ambientRect.Opacity = 0.0;
                _basisPosX.Opacity = 0.0; _basisNegX.Opacity = 0.0;
                _basisPosY.Opacity = 0.0; _basisNegY.Opacity = 0.0;
                _floorPosX.Opacity = 0.0; _floorNegX.Opacity = 0.0;
                _floorPosY.Opacity = 0.0; _floorNegY.Opacity = 0.0;
                _crystalBloomImg.Opacity = 0.0;
                for (int i = 0; i < _glintVisuals.Count; i++) _glintVisuals[i].Opacity = 0.0;
                return;
            }

            _ambientRect.Opacity = _hasCrystalMap
                ? Math.Min(0.10, 0.05 * mult)
                : Math.Min(0.55, (_isPlaying ? 0.40 : 0.30) * mult);

            _crystalBloomImg.Opacity = (_hasCrystalMap && mult > 0.35)
                ? Math.Min(0.50, (mult - 0.35) * (_isPlaying ? 0.44 : 0.32))
                : 0.0;
        }

        private void UpdateTimerState()
        {
            if (_disposed) return;
            bool shouldRun = !_paused && !_interactionBusy && (_motionEnabled || _lerpProgress < 1.0);
            if (shouldRun && !_animTimer.IsEnabled) _animTimer.Start();
            else if (!shouldRun && _animTimer.IsEnabled) _animTimer.Stop();
        }

        private void ApplyOrbitalPhase(double theta)
        {
            double mult = Math.Max(0.0, Math.Min(1.5, _intensity));
            if (mult <= 0.005) return;

            double c = Math.Cos(theta);
            double s = Math.Sin(theta);

            if (_hasCrystalMap)
            {
                // Smooth constant-energy 360-degree cross-blend across the 4 Monet dual-tone basis images!
                double strength = Math.Min(1.0, mult * (_isPlaying ? 0.90 : 0.78));
                double c2 = c * c;
                double s2 = s * s;

                double oPX = (c >= 0.0) ? (c2 * strength) : 0.0;
                double oNX = (c <  0.0) ? (c2 * strength) : 0.0;
                double oPY = (s >= 0.0) ? (s2 * strength) : 0.0;
                double oNY = (s <  0.0) ? (s2 * strength) : 0.0;

                _basisPosX.Opacity = oPX;
                _basisNegX.Opacity = oNX;
                _basisPosY.Opacity = oPY;
                _basisNegY.Opacity = oNY;

                // Mirror floor reflections follow the EXACT same 360-degree phase!
                if (_floorReflectionEnabled && _hasFloor)
                {
                    double fScale = Math.Min(1.0, mult * 0.75);
                    _floorPosX.Opacity = oPX * fScale;
                    _floorNegX.Opacity = oNX * fScale;
                    _floorPosY.Opacity = oPY * fScale;
                    _floorNegY.Opacity = oNY * fScale;
                }
                else
                {
                    _floorPosX.Opacity = 0.0; _floorNegX.Opacity = 0.0;
                    _floorPosY.Opacity = 0.0; _floorNegY.Opacity = 0.0;
                }

                double glintCap = Math.Min(0.85, Math.Max(0.0, (mult - 0.30) * 0.70));
                for (int i = 0; i < _glintPeaks.Count && i < _glintVisuals.Count; i++)
                {
                    double align = 0.5 + 0.5 * Math.Cos(theta - _glintPeaks[i].AngleRad);
                    _glintVisuals[i].Opacity = Math.Pow(align, 4.0) * _glintPeaks[i].Strength * glintCap;
                }
            }
            else
            {
                Point ambPt = new Point(0.50 + c * 0.09, 0.56 + s * 0.06);
                _ambientBrush.Center = ambPt;
                _ambientBrush.GradientOrigin = ambPt;
            }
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
                ApplyAmbientColors(p, s);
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

            // Smooth, fluid 360-degree dual-tone wave rotation (~15s orbit when playing, ~30s idle)
            double speed = _isPlaying ? 0.017 : 0.008;
            _phase += speed;
            if (_phase > Math.PI * 200.0) _phase -= Math.PI * 200.0;
            ApplyOrbitalPhase(_phase);
        }

        private void ApplyAmbientColors(string primaryHex, string secondaryHex)
        {
            byte pr, pg, pb, sr, sg, sb;
            ColorMath.ParseRgb(primaryHex, out pr, out pg, out pb);
            ColorMath.ParseRgb(secondaryHex, out sr, out sg, out sb);

            _ambientBrush.GradientStops[0].Color = Color.FromArgb(0x36, pr, pg, pb);
            _ambientBrush.GradientStops[1].Color = Color.FromArgb(0x16, sr, sg, sb);
            _ambientBrush.GradientStops[2].Color = Color.FromArgb(0x00, 0x02, 0x04, 0x09);
        }

        public void Dispose()
        {
            _disposed = true;
            Interlocked.Increment(ref _renderSeq);
            try { _animTimer.Stop(); } catch { }
        }
    }
}
