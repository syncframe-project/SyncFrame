using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using SyncFrame.Core.Models;
using SyncFrame.UI.Theme;
using WinShapes = System.Windows.Shapes;

namespace SyncFrame.UI.Windows
{
    /// <summary>
    /// Fullscreen Lumina 5-Point Air-Mouse Calibration Target Overlay:
    /// Appears immediately on the Windows monitor whenever 5-point calibration starts from Phone or PC,
    /// guiding the user through Center -> Top-Left -> Top-Right -> Bottom-Right -> Bottom-Left!
    /// </summary>
    public class CalibrationOverlayWindow : Window
    {
        private readonly Canvas _canvas;
        private readonly Border _targetHost;
        private readonly TextBlock _txtStep;
        private readonly TextBlock _txtHint;
        private readonly Border[] _dots = new Border[5];
        private readonly bool _fa;
        private readonly ThemeTokens _t;
        private readonly Action _onCaptureClick;
        private readonly Action _onCancelClick;

        public CalibrationOverlayWindow(AppConfig cfg, Action onCaptureClick, Action onCancelClick)
        {
            _t = ThemeTokens.FromConfig(cfg);
            _fa = (cfg != null && cfg.Lang == "FA");
            _onCaptureClick = onCaptureClick;
            _onCancelClick = onCancelClick;

            Title = "SyncFrame 5-Point Air-Mouse Calibration";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = ThemeTokens.BrushOf("#CC04060A");
            Topmost = true;
            ShowInTaskbar = false;
            Left = 0;
            Top = 0;
            Width = SystemParameters.PrimaryScreenWidth;
            Height = SystemParameters.PrimaryScreenHeight;
            FontFamily = new FontFamily("Segoe UI, Tahoma");

            Grid root = new Grid();
            _canvas = new Canvas { Background = Brushes.Transparent, IsHitTestVisible = false };

            // Glowing concentric target reticle
            Grid reticle = new Grid { Width = 58, Height = 58 };
            reticle.Children.Add(new WinShapes.Ellipse
            {
                Width = 58, Height = 58,
                Fill = ThemeTokens.BrushOf("#2638BDF8"),
                Stroke = ThemeTokens.BrushOf(_t.Primary),
                StrokeThickness = 2.2
            });
            reticle.Children.Add(new WinShapes.Ellipse
            {
                Width = 34, Height = 34,
                Stroke = Brushes.White,
                StrokeThickness = 1.4,
                Opacity = 0.85
            });
            reticle.Children.Add(new WinShapes.Ellipse
            {
                Width = 14, Height = 14,
                Fill = ThemeTokens.BrushOf("#FFEF4444"),
                Stroke = Brushes.White,
                StrokeThickness = 1.5,
                Effect = new DropShadowEffect { Color = Colors.Red, BlurRadius = 16, ShadowDepth = 0, Opacity = 0.9, RenderingBias = RenderingBias.Performance }
            });
            _targetHost = new Border { Width = 58, Height = 58, Child = reticle };
            _canvas.Children.Add(_targetHost);
            root.Children.Add(_canvas);

            // Centered Frosted Instruction Card
            StackPanel cardSp = new StackPanel { Width = 410, FlowDirection = AppStrings.Dir(_fa ? "FA" : "EN") };
            cardSp.Children.Add(new TextBlock
            {
                Text = _fa ? "کالیبراسیون ۵ نقطه‌ای موس هوایی (مطلق)" : "5-Point Absolute Air-Mouse Calibration",
                Foreground = ThemeTokens.BrushOf(_t.OnSurface), FontSize = 15.0, FontWeight = FontWeights.Bold,
                HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 6)
            });
            _txtStep = new TextBlock
            {
                Text = "", Foreground = ThemeTokens.BrushOf(_t.Primary), FontSize = 12.0, FontWeight = FontWeights.Bold,
                HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 4)
            };
            cardSp.Children.Add(_txtStep);

            _txtHint = new TextBlock
            {
                Text = _fa
                    ? "گوشی را دقیقاً به سمت هدف قرمز نورانی بگیرید و روی گوشی دکمه «ثبت نقطه» (یا کلید ولوم پایین) را بزنید."
                    : "Aim your phone directly at the glowing red target and tap 'Capture Point' (or press Volume Down) on your phone.",
                Foreground = ThemeTokens.BrushOf(_t.OnSurfaceVar), FontSize = 10.2,
                TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center,
                Margin = new Thickness(6, 0, 6, 12)
            };
            cardSp.Children.Add(_txtHint);

            StackPanel progDots = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 14), FlowDirection = FlowDirection.LeftToRight };
            for (int i = 0; i < 5; i++)
            {
                Border d = new Border { Width = 28, Height = 6, CornerRadius = new CornerRadius(3), Margin = new Thickness(3, 0, 3, 0), Background = ThemeTokens.BrushOf("#33FFFFFF") };
                _dots[i] = d;
                progDots.Children.Add(d);
            }
            cardSp.Children.Add(progDots);

            Grid btns = new Grid();
            btns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            btns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            btns.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            Button bCap = UiFactory.CreatePillButton(_fa ? "ثبت نقطه فعلی (Space)" : "Capture Current Point (Space)", _t.Primary, _t.OnPrimary, 34, 11, 10.0);
            bCap.Click += delegate { if (_onCaptureClick != null) _onCaptureClick(); };
            Button bCan = UiFactory.CreatePillButton(_fa ? "انصراف (Esc)" : "Cancel (Esc)", _t.ErrCont, _t.OnErrCont, 34, 11, 10.0);
            bCan.Padding = new Thickness(14, 0, 14, 0);
            bCan.Click += delegate { if (_onCancelClick != null) _onCancelClick(); Close(); };
            Grid.SetColumn(bCap, 0); Grid.SetColumn(bCan, 2);
            btns.Children.Add(bCap); btns.Children.Add(bCan);
            cardSp.Children.Add(btns);

            Border card = UiFactory.CreateHighContrastPopupShell(_t, new Thickness(20, 16, 20, 16), cardSp, 22.0);
            card.HorizontalAlignment = HorizontalAlignment.Center;
            card.VerticalAlignment = VerticalAlignment.Center;
            card.Margin = new Thickness(0, 120, 0, 0);
            root.Children.Add(card);

            Content = root;
            PreviewKeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.Key == Key.Escape) { e.Handled = true; if (_onCancelClick != null) _onCancelClick(); Close(); }
                else if (e.Key == Key.Space && !e.IsRepeat) { e.Handled = true; if (_onCaptureClick != null) _onCaptureClick(); }
            };
            SetStep(0);
        }

        public void SetStep(int stepIdx)
        {
            int idx = Math.Max(0, Math.Min(4, stepIdx));
            double w = Width > 100 ? Width : SystemParameters.PrimaryScreenWidth;
            double h = Height > 100 ? Height : SystemParameters.PrimaryScreenHeight;
            double nx = 0.5, ny = 0.24;
            string lbl;
            switch (idx)
            {
                case 0: nx = 0.50; ny = 0.50; lbl = _fa ? "نقطه ۱ از ۵ — مرکز صفحه نمایش" : "Target 1 of 5 — Screen Center"; break;
                case 1: nx = 0.04; ny = 0.06; lbl = _fa ? "نقطه ۲ از ۵ — گوشه بالا چپ" : "Target 2 of 5 — Top-Left Corner"; break;
                case 2: nx = 0.96; ny = 0.06; lbl = _fa ? "نقطه ۳ از ۵ — گوشه بالا راست" : "Target 3 of 5 — Top-Right Corner"; break;
                case 3: nx = 0.96; ny = 0.92; lbl = _fa ? "نقطه ۴ از ۵ — گوشه پایین راست" : "Target 4 of 5 — Bottom-Right Corner"; break;
                default: nx = 0.04; ny = 0.92; lbl = _fa ? "نقطه ۵ از ۵ — گوشه پایین چپ" : "Target 5 of 5 — Bottom-Left Corner"; break;
            }
            _txtStep.Text = lbl;
            Canvas.SetLeft(_targetHost, (nx * w) - 29.0);
            Canvas.SetTop(_targetHost, (ny * h) - 29.0);
            for (int i = 0; i < 5; i++)
            {
                _dots[i].Background = ThemeTokens.BrushOf(i < idx ? _t.OkGreen : (i == idx ? _t.Primary : "#33FFFFFF"));
            }
        }
    }
}
