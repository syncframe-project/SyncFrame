using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using SyncFrame.Core.Native;
using SyncFrame.UI.Theme;
using WinShapes = System.Windows.Shapes;

namespace SyncFrame.UI.Windows
{
    public class LaserOverlayWindow : Window
    {
        private readonly Canvas _canvas;
        private readonly WinShapes.Ellipse _outerHalo;
        private readonly WinShapes.Ellipse _innerCore;
        private readonly WinShapes.Path _spotlightMask;
        private readonly CombinedGeometry _spotlightGeo;
        private readonly EllipseGeometry _spotlightHole;
        private readonly WinShapes.Polyline _inkStroke;
        private bool _active = false;
        private bool _spotlightActive = false;
        private bool _inkActive = false;
        private readonly DispatcherTimer _followTimer;
        private int _lastCurX = int.MinValue;
        private int _lastCurY = int.MinValue;

        public bool IsSpotlightActive { get { return _spotlightActive; } }
        public bool IsInkActive { get { return _inkActive; } }

        public bool IsLaserActive { get { return _active; } }

        public LaserOverlayWindow(string laserHex)
        {
            Title = "SyncFrame Presenter Laser";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            Topmost = true;
            ShowInTaskbar = false;
            ShowActivated = false;
            IsHitTestVisible = false;
            Left = 0;
            Top = 0;
            Width = SystemParameters.PrimaryScreenWidth;
            Height = SystemParameters.PrimaryScreenHeight;

            string hex = string.IsNullOrWhiteSpace(laserHex) ? "#FFEF4444" : laserHex;
            _canvas = new Canvas { IsHitTestVisible = false, Background = Brushes.Transparent };

            _outerHalo = new WinShapes.Ellipse
            {
                Width = 42, Height = 42,
                Fill = ThemeTokens.BrushOf(ColorMath.SetAlpha(hex, "44")),
                Stroke = ThemeTokens.BrushOf(ColorMath.SetAlpha(hex, "B8")),
                StrokeThickness = 1.6,
                Visibility = Visibility.Collapsed
            };
            _innerCore = new WinShapes.Ellipse
            {
                Width = 14, Height = 14,
                Fill = ThemeTokens.BrushOf(hex),
                Stroke = Brushes.White,
                StrokeThickness = 1.4,
                Effect = new DropShadowEffect { Color = Colors.Red, BlurRadius = 14, ShadowDepth = 0, Opacity = 0.85, RenderingBias = RenderingBias.Performance },
                Visibility = Visibility.Collapsed
            };
            _spotlightHole = new EllipseGeometry(new Point(Width * 0.5, Height * 0.5), 110, 110);
            _spotlightGeo = new CombinedGeometry(GeometryCombineMode.Exclude, new RectangleGeometry(new Rect(0, 0, Width, Height)), _spotlightHole);
            _spotlightMask = new WinShapes.Path
            {
                Data = _spotlightGeo,
                Fill = new SolidColorBrush(Color.FromArgb(165, 3, 5, 10)),
                Visibility = Visibility.Collapsed,
                IsHitTestVisible = false
            };
            _inkStroke = new WinShapes.Polyline
            {
                Stroke = ThemeTokens.BrushOf(hex),
                StrokeThickness = 4.2,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round,
                Visibility = Visibility.Collapsed,
                IsHitTestVisible = false
            };
            _canvas.Children.Add(_spotlightMask);
            _canvas.Children.Add(_inkStroke);
            _canvas.Children.Add(_outerHalo);
            _canvas.Children.Add(_innerCore);
            Content = _canvas;
            _followTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
            _followTimer.Tick += delegate { UpdateOverlayCursorPosition(); };
            Closed += delegate { try { _followTimer.Stop(); } catch { } };

            SourceInitialized += delegate
            {
                IntPtr h = new WindowInteropHelper(this).Handle;
                Win32Native.SetClickThroughOverlay(h);
            };
        }

        public void SetLaserColor(string hex)
        {
            if (string.IsNullOrWhiteSpace(hex)) return;
            _outerHalo.Fill = ThemeTokens.BrushOf(ColorMath.SetAlpha(hex, "44"));
            _outerHalo.Stroke = ThemeTokens.BrushOf(ColorMath.SetAlpha(hex, "B8"));
            _innerCore.Fill = ThemeTokens.BrushOf(hex);
        }

        public void SetLaserState(bool enabled, double screenX = -1, double screenY = -1)
        {
            _active = enabled;
            if (!enabled)
            {
                _outerHalo.Visibility = Visibility.Collapsed;
                _innerCore.Visibility = Visibility.Collapsed;
                if (!_spotlightActive && !_inkActive) _followTimer.Stop();
                return;
            }
            _lastCurX = int.MinValue; _lastCurY = int.MinValue;
            if (!_followTimer.IsEnabled) _followTimer.Start();
            if (!IsVisible) Show();

            double x = screenX;
            double y = screenY;
            if (x < 0 || y < 0)
            {
                SyncFrame.Services.MagicInputInjector.POINT pt;
                if (SyncFrame.Services.MagicInputInjector.GetCursorPos(out pt))
                {
                    PresentationSource src = PresentationSource.FromVisual(this);
                    double sx = (src != null && src.CompositionTarget != null) ? src.CompositionTarget.TransformFromDevice.M11 : 1.0;
                    double sy = (src != null && src.CompositionTarget != null) ? src.CompositionTarget.TransformFromDevice.M22 : 1.0;
                    x = pt.X * sx;
                    y = pt.Y * sy;
                }
            }
            Canvas.SetLeft(_outerHalo, x - 21);
            Canvas.SetTop(_outerHalo, y - 21);
            Canvas.SetLeft(_innerCore, x - 7);
            Canvas.SetTop(_innerCore, y - 7);
            _outerHalo.Visibility = Visibility.Visible;
            _innerCore.Visibility = Visibility.Visible;
            if (_spotlightActive) { _spotlightHole.Center = new Point(x, y); _spotlightMask.Visibility = Visibility.Visible; }
            if (_inkActive) { _inkStroke.Points.Add(new Point(x, y)); if (_inkStroke.Points.Count > 240) _inkStroke.Points.RemoveAt(0); _inkStroke.Visibility = Visibility.Visible; }
        }

        public void SetSpotlightMode(bool enabled)
        {
            _spotlightActive = enabled;
            if (enabled && !IsVisible) Show();
            _spotlightMask.Visibility = enabled ? Visibility.Visible : Visibility.Collapsed;
            if (enabled) { UpdateOverlayCursorPosition(); if (!_followTimer.IsEnabled) _followTimer.Start(); }
            else if (!_active && !_inkActive) _followTimer.Stop();
        }

        public void SetInkMode(bool enabled)
        {
            _inkActive = enabled;
            if (enabled && !IsVisible) Show();
            if (!enabled) _inkStroke.Points.Clear();
            _inkStroke.Visibility = enabled ? Visibility.Visible : Visibility.Collapsed;
            if (enabled) { if (!_followTimer.IsEnabled) _followTimer.Start(); }
            else if (!_active && !_spotlightActive) _followTimer.Stop();
        }

        public void ClearInk() { _inkStroke.Points.Clear(); }

        public void UpdateOverlayCursorPosition()
        {
            if (!_spotlightActive && !_inkActive && !_active) return;
            SyncFrame.Services.MagicInputInjector.POINT pt;
            if (SyncFrame.Services.MagicInputInjector.GetCursorPos(out pt))
            {
                if (pt.X == _lastCurX && pt.Y == _lastCurY) return;
                _lastCurX = pt.X;
                _lastCurY = pt.Y;
                PresentationSource src = PresentationSource.FromVisual(this);
                double sx = (src != null && src.CompositionTarget != null) ? src.CompositionTarget.TransformFromDevice.M11 : 1.0;
                double sy = (src != null && src.CompositionTarget != null) ? src.CompositionTarget.TransformFromDevice.M22 : 1.0;
                double x = pt.X * sx;
                double y = pt.Y * sy;
                if (_spotlightActive) _spotlightHole.Center = new Point(x, y);
                if (_inkActive) { _inkStroke.Points.Add(new Point(x, y)); if (_inkStroke.Points.Count > 240) _inkStroke.Points.RemoveAt(0); }
                if (_active)
                {
                    Canvas.SetLeft(_outerHalo, x - 21); Canvas.SetTop(_outerHalo, y - 21);
                    Canvas.SetLeft(_innerCore, x - 7); Canvas.SetTop(_innerCore, y - 7);
                }
            }
        }
    }
}
