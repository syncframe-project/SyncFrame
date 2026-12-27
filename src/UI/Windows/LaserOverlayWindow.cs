using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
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
        private bool _active = false;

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
            _canvas.Children.Add(_outerHalo);
            _canvas.Children.Add(_innerCore);
            Content = _canvas;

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
                return;
            }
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
        }
    }
}
