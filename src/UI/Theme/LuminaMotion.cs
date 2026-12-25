using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace SyncFrame.UI.Theme
{
    /// <summary>
    /// Lumina Frame Kinetic Motion Engine (C# 5 / WPF .NET 4.8).
    /// Animates ONLY GPU-accelerated properties (RenderTransform Scale/Translate + inner-element Opacity)
    /// — never Window.Opacity — eliminating DWM BlurBehind flicker and GDI clip thrashing.
    /// </summary>
    public static class LuminaMotion
    {
        public static bool Enabled { get; set; }

        private static readonly QuinticEase SharedQuintOut;
        private static readonly CubicEase SharedCubicOut;
        private static readonly ExponentialEase SharedExpoOut;

        static LuminaMotion()
        {
            Enabled = true;
            SharedQuintOut = new QuinticEase { EasingMode = EasingMode.EaseOut };
            SharedQuintOut.Freeze();
            SharedCubicOut = new CubicEase { EasingMode = EasingMode.EaseOut };
            SharedCubicOut.Freeze();
            SharedExpoOut = new ExponentialEase { EasingMode = EasingMode.EaseOut, Exponent = 5.0 };
            SharedExpoOut.Freeze();
        }

        public static void EnableGpuCache(UIElement el)
        {
            if (el == null) return;
            try
            {
                if (el.CacheMode == null)
                {
                    el.CacheMode = new BitmapCache { EnableClearType = true, SnapsToDevicePixels = false };
                }
            }
            catch { }
        }

        public static void AnimateInPlaceMorphOpen(FrameworkElement contentHost, double slideY = 10.0, int durationMs = 210)
        {
            if (contentHost == null) return;
            contentHost.Visibility = Visibility.Visible;
            if (!Enabled) { contentHost.Opacity = 1.0; return; }
            try
            {
                ScaleTransform st;
                TranslateTransform tt;
                EnsureTransformGroup(contentHost, out st, out tt);
                contentHost.RenderTransformOrigin = new Point(0.5, slideY >= 0 ? 1.0 : 0.0);

                Duration dur = TimeSpan.FromMilliseconds(Math.Max(90, durationMs));
                contentHost.Opacity = 0.0;
                st.ScaleX = 0.94;
                st.ScaleY = 0.88;
                tt.Y = slideY;

                DoubleAnimation aOp = new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(Math.Max(80, durationMs - 25))) { EasingFunction = SharedExpoOut };
                DoubleAnimation aSx = new DoubleAnimation(0.94, 1.0, dur) { EasingFunction = SharedExpoOut };
                DoubleAnimation aSy = new DoubleAnimation(0.88, 1.0, dur) { EasingFunction = SharedExpoOut };
                DoubleAnimation aTy = new DoubleAnimation(slideY, 0.0, dur) { EasingFunction = SharedExpoOut };
                Timeline.SetDesiredFrameRate(aOp, 60);
                Timeline.SetDesiredFrameRate(aSx, 60);
                Timeline.SetDesiredFrameRate(aSy, 60);
                Timeline.SetDesiredFrameRate(aTy, 60);

                contentHost.BeginAnimation(UIElement.OpacityProperty, aOp);
                st.BeginAnimation(ScaleTransform.ScaleXProperty, aSx);
                st.BeginAnimation(ScaleTransform.ScaleYProperty, aSy);
                tt.BeginAnimation(TranslateTransform.YProperty, aTy);
            }
            catch { contentHost.Opacity = 1.0; }
        }

        private static TransformGroup EnsureTransformGroup(FrameworkElement el, out ScaleTransform st, out TranslateTransform tt)
        {
            el.RenderTransformOrigin = new Point(0.5, 0.5);
            TransformGroup tg = el.RenderTransform as TransformGroup;
            if (tg != null && tg.Children.Count >= 2 && tg.Children[0] is ScaleTransform && tg.Children[1] is TranslateTransform)
            {
                st = (ScaleTransform)tg.Children[0];
                tt = (TranslateTransform)tg.Children[1];
                return tg;
            }
            st = new ScaleTransform(1.0, 1.0);
            tt = new TranslateTransform(0.0, 0.0);
            tg = new TransformGroup();
            tg.Children.Add(st);
            tg.Children.Add(tt);
            el.RenderTransform = tg;
            return tg;
        }

        public static void AnimateEntrance(FrameworkElement target, double slideY = 14.0, double startScale = 0.96, int durationMs = 230)
        {
            if (!Enabled || target == null) return;
            try
            {
                ScaleTransform st;
                TranslateTransform tt;
                EnsureTransformGroup(target, out st, out tt);

                QuinticEase ease = new QuinticEase { EasingMode = EasingMode.EaseOut };
                Duration dur = TimeSpan.FromMilliseconds(Math.Max(80, durationMs));

                target.Opacity = 0.0;
                st.ScaleX = startScale;
                st.ScaleY = startScale;
                tt.Y = slideY;

                DoubleAnimation aOp = new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(Math.Max(80, durationMs - 30))) { EasingFunction = ease };
                DoubleAnimation aSx = new DoubleAnimation(startScale, 1.0, dur) { EasingFunction = ease };
                DoubleAnimation aSy = new DoubleAnimation(startScale, 1.0, dur) { EasingFunction = ease };
                DoubleAnimation aTy = new DoubleAnimation(slideY, 0.0, dur) { EasingFunction = ease };

                target.BeginAnimation(UIElement.OpacityProperty, aOp);
                st.BeginAnimation(ScaleTransform.ScaleXProperty, aSx);
                st.BeginAnimation(ScaleTransform.ScaleYProperty, aSy);
                tt.BeginAnimation(TranslateTransform.YProperty, aTy);
            }
            catch { }
        }

        public static void AnimateScalePop(FrameworkElement target, double peak = 1.07, int durationMs = 190)
        {
            if (!Enabled || target == null) return;
            try
            {
                ScaleTransform st;
                TranslateTransform tt;
                EnsureTransformGroup(target, out st, out tt);

                DoubleAnimationUsingKeyFrames kf = new DoubleAnimationUsingKeyFrames();
                kf.KeyFrames.Add(new EasingDoubleKeyFrame(peak, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(durationMs * 0.42)), new CubicEase { EasingMode = EasingMode.EaseOut }));
                kf.KeyFrames.Add(new EasingDoubleKeyFrame(1.0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(durationMs)), new CubicEase { EasingMode = EasingMode.EaseInOut }));
                st.BeginAnimation(ScaleTransform.ScaleXProperty, kf);
                st.BeginAnimation(ScaleTransform.ScaleYProperty, kf);
            }
            catch { }
        }

        public static void AttachInteractiveSpring(FrameworkElement el, double hoverScale = 1.03, double pressScale = 0.96)
        {
            if (!Enabled || el == null) return;
            try
            {
                ScaleTransform st;
                TranslateTransform tt;
                EnsureTransformGroup(el, out st, out tt);

                el.MouseEnter += delegate
                {
                    if (!Enabled) return;
                    DoubleAnimation a = new DoubleAnimation(hoverScale, TimeSpan.FromMilliseconds(140)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
                    st.BeginAnimation(ScaleTransform.ScaleXProperty, a);
                    st.BeginAnimation(ScaleTransform.ScaleYProperty, a);
                };
                el.MouseLeave += delegate
                {
                    if (!Enabled) return;
                    DoubleAnimation a = new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(160)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
                    st.BeginAnimation(ScaleTransform.ScaleXProperty, a);
                    st.BeginAnimation(ScaleTransform.ScaleYProperty, a);
                };
                el.PreviewMouseLeftButtonDown += delegate
                {
                    if (!Enabled) return;
                    DoubleAnimation a = new DoubleAnimation(pressScale, TimeSpan.FromMilliseconds(75)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
                    st.BeginAnimation(ScaleTransform.ScaleXProperty, a);
                    st.BeginAnimation(ScaleTransform.ScaleYProperty, a);
                };
                el.PreviewMouseLeftButtonUp += delegate
                {
                    if (!Enabled) return;
                    double targetSc = el.IsMouseOver ? hoverScale : 1.0;
                    DoubleAnimation a = new DoubleAnimation(targetSc, TimeSpan.FromMilliseconds(125)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
                    st.BeginAnimation(ScaleTransform.ScaleXProperty, a);
                    st.BeginAnimation(ScaleTransform.ScaleYProperty, a);
                };
            }
            catch { }
        }

        public static void AnimateStaggeredChildren(Panel panel, int stepMs = 16, int maxAnimated = 28)
        {
            if (!Enabled || panel == null) return;
            try
            {
                int count = Math.Min(panel.Children.Count, maxAnimated);
                QuinticEase ease = new QuinticEase { EasingMode = EasingMode.EaseOut };
                for (int i = 0; i < count; i++)
                {
                    FrameworkElement fe = panel.Children[i] as FrameworkElement;
                    if (fe == null) continue;
                    ScaleTransform st;
                    TranslateTransform tt;
                    EnsureTransformGroup(fe, out st, out tt);

                    TimeSpan delay = TimeSpan.FromMilliseconds(i * stepMs);
                    fe.Opacity = 0.0;
                    st.ScaleX = 0.94;
                    st.ScaleY = 0.94;
                    tt.Y = 10.0;

                    DoubleAnimation aOp = new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(190)) { BeginTime = delay, EasingFunction = ease };
                    DoubleAnimation aSx = new DoubleAnimation(0.94, 1.0, TimeSpan.FromMilliseconds(220)) { BeginTime = delay, EasingFunction = ease };
                    DoubleAnimation aSy = new DoubleAnimation(0.94, 1.0, TimeSpan.FromMilliseconds(220)) { BeginTime = delay, EasingFunction = ease };
                    DoubleAnimation aTy = new DoubleAnimation(10.0, 0.0, TimeSpan.FromMilliseconds(220)) { BeginTime = delay, EasingFunction = ease };

                    fe.BeginAnimation(UIElement.OpacityProperty, aOp);
                    st.BeginAnimation(ScaleTransform.ScaleXProperty, aSx);
                    st.BeginAnimation(ScaleTransform.ScaleYProperty, aSy);
                    tt.BeginAnimation(TranslateTransform.YProperty, aTy);
                }
            }
            catch { }
        }

        public static void AnimateCrossFade(FrameworkElement el, int durationMs = 210)
        {
            if (!Enabled || el == null) return;
            try
            {
                DoubleAnimation a = new DoubleAnimation(0.25, 1.0, TimeSpan.FromMilliseconds(durationMs))
                {
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                };
                el.BeginAnimation(UIElement.OpacityProperty, a);
            }
            catch { }
        }

        public static void AnimateCapsuleExpand(FrameworkElement el, Point origin, double slideY = 18.0, int durationMs = 240)
        {
            if (el == null) return;
            el.Visibility = Visibility.Visible;
            if (!Enabled)
            {
                el.Opacity = 1.0;
                return;
            }
            try
            {
                el.RenderTransformOrigin = origin;
                ScaleTransform st;
                TranslateTransform tt;
                EnsureTransformGroup(el, out st, out tt);
                el.RenderTransformOrigin = origin;

                QuinticEase ease = new QuinticEase { EasingMode = EasingMode.EaseOut };
                Duration dur = TimeSpan.FromMilliseconds(Math.Max(90, durationMs));

                el.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(Math.Max(80, durationMs - 40))) { EasingFunction = ease });
                st.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.92, 1.0, dur) { EasingFunction = ease });
                st.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.90, 1.0, dur) { EasingFunction = ease });
                tt.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(slideY, 0.0, dur) { EasingFunction = ease });
            }
            catch { el.Opacity = 1.0; }
        }

        public static void AnimateCapsuleCollapse(FrameworkElement el, Point origin, double slideY = 14.0, int durationMs = 155, Action onDone = null)
        {
            if (el == null) { if (onDone != null) onDone(); return; }
            if (!Enabled || el.Visibility != Visibility.Visible)
            {
                el.Visibility = Visibility.Collapsed;
                if (onDone != null) onDone();
                return;
            }
            try
            {
                ScaleTransform st;
                TranslateTransform tt;
                EnsureTransformGroup(el, out st, out tt);
                el.RenderTransformOrigin = origin;

                CubicEase ease = new CubicEase { EasingMode = EasingMode.EaseIn };
                Duration dur = TimeSpan.FromMilliseconds(Math.Max(70, durationMs));

                DoubleAnimation aOp = new DoubleAnimation(el.Opacity, 0.0, dur) { EasingFunction = ease };
                aOp.Completed += delegate
                {
                    el.Visibility = Visibility.Collapsed;
                    el.BeginAnimation(UIElement.OpacityProperty, null);
                    el.Opacity = 1.0;
                    if (onDone != null) onDone();
                };
                el.BeginAnimation(UIElement.OpacityProperty, aOp);
                st.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1.0, 0.93, dur) { EasingFunction = ease });
                st.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1.0, 0.91, dur) { EasingFunction = ease });
                tt.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0.0, slideY, dur) { EasingFunction = ease });
            }
            catch
            {
                el.Visibility = Visibility.Collapsed;
                if (onDone != null) onDone();
            }
        }

        public static void AnimateBounceIn(FrameworkElement el, int durationMs = 280)
        {
            if (el == null) return;
            el.Visibility = Visibility.Visible;
            if (!Enabled) { el.Opacity = 1.0; return; }
            try
            {
                ScaleTransform st;
                TranslateTransform tt;
                EnsureTransformGroup(el, out st, out tt);
                BackEase back = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.45 };
                Duration dur = TimeSpan.FromMilliseconds(durationMs);

                el.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(160)));
                st.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.45, 1.0, dur) { EasingFunction = back });
                st.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.45, 1.0, dur) { EasingFunction = back });
            }
            catch { el.Opacity = 1.0; }
        }

        public static void AnimateMenuOpen(FrameworkElement el, double slideY = 8.0, int durationMs = 190)
        {
            if (el == null) return;
            el.Visibility = Visibility.Visible;
            if (!Enabled) { el.Opacity = 1.0; return; }
            try
            {
                ScaleTransform st;
                TranslateTransform tt;
                EnsureTransformGroup(el, out st, out tt);
                el.RenderTransformOrigin = new Point(0.5, 0.0);

                QuinticEase ease = new QuinticEase { EasingMode = EasingMode.EaseOut };
                Duration dur = TimeSpan.FromMilliseconds(Math.Max(90, durationMs));

                el.Opacity = 0.0;
                st.ScaleX = 0.94;
                st.ScaleY = 0.92;
                tt.Y = slideY;

                el.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(Math.Max(80, durationMs - 30))) { EasingFunction = ease });
                st.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.94, 1.0, dur) { EasingFunction = ease });
                st.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.92, 1.0, dur) { EasingFunction = ease });
                tt.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(slideY, 0.0, dur) { EasingFunction = ease });
            }
            catch { el.Opacity = 1.0; }
        }

        public static void AnimateSheetContentSwap(FrameworkElement el, int durationMs = 175)
        {
            if (!Enabled || el == null) return;
            try
            {
                ScaleTransform st;
                TranslateTransform tt;
                EnsureTransformGroup(el, out st, out tt);
                QuinticEase ease = new QuinticEase { EasingMode = EasingMode.EaseOut };
                Duration dur = TimeSpan.FromMilliseconds(Math.Max(80, durationMs));
                el.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.35, 1.0, dur) { EasingFunction = ease });
                tt.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(6.0, 0.0, dur) { EasingFunction = ease });
            }
            catch { }
        }

        public static void AttachCardHoverLift(FrameworkElement el, double hoverScale = 1.022, double liftY = -2.2)
        {
            if (!Enabled || el == null) return;
            try
            {
                ScaleTransform st;
                TranslateTransform tt;
                EnsureTransformGroup(el, out st, out tt);

                el.MouseEnter += delegate
                {
                    if (!Enabled) return;
                    CubicEase ease = new CubicEase { EasingMode = EasingMode.EaseOut };
                    Duration dur = TimeSpan.FromMilliseconds(150);
                    st.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(hoverScale, dur) { EasingFunction = ease });
                    st.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(hoverScale, dur) { EasingFunction = ease });
                    tt.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(liftY, dur) { EasingFunction = ease });
                };
                el.MouseLeave += delegate
                {
                    if (!Enabled) return;
                    CubicEase ease = new CubicEase { EasingMode = EasingMode.EaseOut };
                    Duration dur = TimeSpan.FromMilliseconds(170);
                    st.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1.0, dur) { EasingFunction = ease });
                    st.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1.0, dur) { EasingFunction = ease });
                    tt.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0.0, dur) { EasingFunction = ease });
                };
                el.PreviewMouseLeftButtonDown += delegate
                {
                    if (!Enabled) return;
                    Duration dur = TimeSpan.FromMilliseconds(75);
                    st.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.97, dur));
                    st.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.97, dur));
                    tt.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0.5, dur));
                };
                el.PreviewMouseLeftButtonUp += delegate
                {
                    if (!Enabled) return;
                    Duration dur = TimeSpan.FromMilliseconds(125);
                    st.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(el.IsMouseOver ? hoverScale : 1.0, dur));
                    st.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(el.IsMouseOver ? hoverScale : 1.0, dur));
                    tt.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(el.IsMouseOver ? liftY : 0.0, dur));
                };
            }
            catch { }
        }

        public static void AnimateToggleBounce(FrameworkElement el)
        {
            AnimateScalePop(el, 1.045, 165);
        }

        public static void AnimateSnapPosition(UIElement el, double targetX, double targetY, int durationMs = 190)
        {
            if (el == null) return;
            if (!Enabled)
            {
                Canvas.SetLeft(el, targetX);
                Canvas.SetTop(el, targetY);
                return;
            }
            try
            {
                double curX = Canvas.GetLeft(el);
                double curY = Canvas.GetTop(el);
                if (double.IsNaN(curX)) curX = targetX;
                if (double.IsNaN(curY)) curY = targetY;

                CubicEase ease = new CubicEase { EasingMode = EasingMode.EaseOut };
                Duration dur = TimeSpan.FromMilliseconds(durationMs);

                DoubleAnimation ax = new DoubleAnimation(curX, targetX, dur) { EasingFunction = ease, FillBehavior = FillBehavior.Stop };
                ax.Completed += delegate { Canvas.SetLeft(el, targetX); };
                DoubleAnimation ay = new DoubleAnimation(curY, targetY, dur) { EasingFunction = ease, FillBehavior = FillBehavior.Stop };
                ay.Completed += delegate { Canvas.SetTop(el, targetY); };

                el.BeginAnimation(Canvas.LeftProperty, ax);
                el.BeginAnimation(Canvas.TopProperty, ay);
            }
            catch
            {
                Canvas.SetLeft(el, targetX);
                Canvas.SetTop(el, targetY);
            }
        }
    }
}
