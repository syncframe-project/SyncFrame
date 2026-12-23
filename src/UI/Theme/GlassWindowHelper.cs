using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using SyncFrame.Core.Models;
using SyncFrame.Core.Native;

namespace SyncFrame.UI.Theme
{
    public static class GlassWindowHelper
    {
        public static void AttachGlass(Window win, AppConfig cfg, double cornerRadius)
        {
            if (win == null) return;
            UiFactory.ApplyWindowIcon(win);
            bool isGlass = (cfg == null || cfg.Theme != "Material");

            win.SourceInitialized += delegate(object s, EventArgs e)
            {
                try
                {
                    IntPtr h = new WindowInteropHelper(win).Handle;
                    Win32Native.ApplyWindowIcon(h, UiFactory.AppIconPath);
                    Win32Native.SetDwmGlass(h, isGlass);
                    Win32Native.EnableDragDropFilter(h);
                    if (isGlass) RefreshClip(win, cornerRadius);
                }
                catch { }
            };

            win.Loaded += delegate(object s, RoutedEventArgs e)
            {
                if (isGlass) RefreshClip(win, cornerRadius);
                if (!string.Equals(win.Tag as string, "NoEntranceAnim", StringComparison.Ordinal))
                {
                    FrameworkElement shell = win.Content as FrameworkElement;
                    if (shell != null) LuminaMotion.AnimateEntrance(shell, 12.0, 0.965, 220);
                }
            };

            win.SizeChanged += delegate(object s, SizeChangedEventArgs e)
            {
                if (isGlass) RefreshClip(win, cornerRadius);
            };

            win.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                if (!IsInteractiveSource(e.OriginalSource as DependencyObject))
                {
                    try { win.DragMove(); } catch { }
                }
            };
        }

        public static void RefreshClip(Window win, double cornerRadius)
        {
            if (UiFactory.CurrentIsMaterial) return;
            try
            {
                if (win == null || win.ActualWidth < 16 || win.ActualHeight < 16) return;
                IntPtr h = new WindowInteropHelper(win).Handle;
                if (h == IntPtr.Zero) return;
                PresentationSource src = PresentationSource.FromVisual(win);
                double sx = (src != null && src.CompositionTarget != null) ? src.CompositionTarget.TransformToDevice.M11 : 1.0;
                double sy = (src != null && src.CompositionTarget != null) ? src.CompositionTarget.TransformToDevice.M22 : 1.0;
                int wPx = (int)Math.Round(win.ActualWidth * sx);
                int hPx = (int)Math.Round(win.ActualHeight * sy);
                int rPx = (int)Math.Round(cornerRadius * sx);
                string sig = wPx + "x" + hPx + "_" + rPx;
                if (string.Equals(win.Uid, sig, StringComparison.Ordinal)) return;
                win.Uid = sig;
                Win32Native.ClipRoundedGlass(h, wPx, hPx, rPx);
            }
            catch { }
        }

        public static bool IsInteractiveSource(DependencyObject src)
        {
            DependencyObject cur = src;
            while (cur != null)
            {
                if (cur is ButtonBase || cur is TextBoxBase || cur is Slider || cur is Selector || cur is ScrollBar || cur is PasswordBox)
                {
                    return true;
                }
                cur = (cur is Visual) ? VisualTreeHelper.GetParent(cur) : LogicalTreeHelper.GetParent(cur);
            }
            return false;
        }
    }
}
