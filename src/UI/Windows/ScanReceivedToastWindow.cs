using System;
using System.Collections.Specialized;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using SyncFrame.Core.Models;
using SyncFrame.Services;
using SyncFrame.UI.Theme;

namespace SyncFrame.UI.Windows
{
    public class ScanReceivedToastWindow : Window
    {
        private readonly DispatcherTimer _autoCloseTimer;

        public static void ShowForFile(AppConfig cfg, string savedFilePath, bool isScan)
        {
            if (string.IsNullOrWhiteSpace(savedFilePath) || !File.Exists(savedFilePath)) return;
            Application app = Application.Current;
            if (app == null || app.Dispatcher == null || app.Dispatcher.HasShutdownStarted) return;
            app.Dispatcher.BeginInvoke(new Action(delegate
            {
                try
                {
                    ScanReceivedToastWindow w = new ScanReceivedToastWindow(cfg, savedFilePath, isScan);
                    w.Show();
                }
                catch { }
            }));
        }

        public ScanReceivedToastWindow(AppConfig cfg, string savedFilePath, bool isScan)
        {
            ThemeTokens t = ThemeTokens.FromConfig(cfg);
            bool fa = (cfg != null && cfg.Lang == "FA");
            string fileName = Path.GetFileName(savedFilePath);
            string folderPath = Path.GetDirectoryName(savedFilePath) ?? "";

            Title = "SyncFrame File Received";
            Width = 378;
            SizeToContent = SizeToContent.Height;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            Topmost = true;
            ShowInTaskbar = false;
            ShowActivated = false;
            FontFamily = new FontFamily("Segoe UI, Tahoma");

            Left = Math.Max(16, SystemParameters.WorkArea.Right - 398);
            Top = Math.Max(16, SystemParameters.WorkArea.Bottom - 182);

            StackPanel root = new StackPanel { FlowDirection = AppStrings.Dir(fa ? "FA" : "EN") };

            Grid topRow = new Grid { Margin = new Thickness(0, 0, 0, 9) };
            topRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(56) });
            topRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
            topRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            topRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            Border thumbHost = new Border
            {
                Width = 54, Height = 54, CornerRadius = new CornerRadius(11),
                Background = ThemeTokens.BrushOf(t.PrimaryCont), ClipToBounds = true
            };
            if (ThumbnailCacheService.IsImageFileName(savedFilePath))
            {
                try
                {
                    BitmapSource bmp = ThumbnailCacheService.DecodeFrozenThumb(File.ReadAllBytes(savedFilePath), 120);
                    if (bmp != null)
                    {
                        ImageBrush ib = new ImageBrush { ImageSource = bmp, Stretch = Stretch.UniformToFill };
                        if (ib.CanFreeze) ib.Freeze();
                        thumbHost.Background = ib;
                    }
                }
                catch { }
            }
            if (thumbHost.Background is SolidColorBrush)
            {
                thumbHost.Child = VectorIcons.Create(isScan ? "Scan" : "Download", 22, t.OnPrimaryCont);
            }
            Grid.SetColumn(thumbHost, 0);
            topRow.Children.Add(thumbHost);

            StackPanel meta = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            meta.Children.Add(new TextBlock
            {
                Text = isScan ? (fa ? "سند اسکن‌شده ذخیره شد" : "Scanned Document Saved") : (fa ? "فایل از گوشی دریافت و ذخیره شد" : "File Saved from Phone"),
                Foreground = ThemeTokens.BrushOf(t.Primary), FontSize = 10.6, FontWeight = FontWeights.Bold
            });
            meta.Children.Add(new TextBlock
            {
                Text = fileName, Foreground = ThemeTokens.BrushOf(t.OnSurface),
                FontSize = 10.2, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis
            });
            meta.Children.Add(new TextBlock
            {
                Text = folderPath, Foreground = ThemeTokens.BrushOf(t.OnSurfaceVar),
                FontSize = 8.4, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 2, 0, 0)
            });
            Grid.SetColumn(meta, 2);
            topRow.Children.Add(meta);

            Button bCls = UiFactory.CreateIconButton("Close", 10, t.OnSurfaceVar, "Transparent", 24);
            bCls.VerticalAlignment = VerticalAlignment.Top;
            bCls.Click += delegate { Close(); };
            Grid.SetColumn(bCls, 3);
            topRow.Children.Add(bCls);
            root.Children.Add(topRow);

            Grid actRow = new Grid();
            actRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            actRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(5) });
            actRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            actRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(5) });
            actRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            Button bOpen = UiFactory.CreatePillButton(fa ? "باز کردن" : "Open File", t.Primary, t.OnPrimary, 28, 9, 9.0);
            bOpen.Click += delegate { try { Process.Start(new ProcessStartInfo(savedFilePath) { UseShellExecute = true }); } catch { } Close(); };
            Button bDir = UiFactory.CreatePillButton(fa ? "باز کردن پوشه" : "Open Folder", t.SurfaceHigh, t.OnSurface, 28, 9, 9.0);
            bDir.Click += delegate { try { Process.Start("explorer.exe", "/select,\"" + savedFilePath + "\""); } catch { } Close(); };
            Button bCopy = UiFactory.CreatePillButton(fa ? "کپی فایل" : "Copy File", t.PrimaryCont, t.OnPrimaryCont, 28, 9, 9.0);
            bCopy.Click += delegate
            {
                try
                {
                    StringCollection sc = new StringCollection();
                    sc.Add(savedFilePath);
                    Clipboard.SetFileDropList(sc);
                }
                catch { }
                Close();
            };

            Grid.SetColumn(bOpen, 0); Grid.SetColumn(bDir, 2); Grid.SetColumn(bCopy, 4);
            actRow.Children.Add(bOpen); actRow.Children.Add(bDir); actRow.Children.Add(bCopy);
            root.Children.Add(actRow);

            Content = UiFactory.CreateGlassShell(t, new Thickness(12, 11, 12, 11), root, 16.0);
            GlassWindowHelper.AttachGlass(this, cfg, 16.0);

            _autoCloseTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(11.0) };
            _autoCloseTimer.Tick += delegate { _autoCloseTimer.Stop(); try { Close(); } catch { } };
            MouseEnter += delegate { _autoCloseTimer.Stop(); };
            MouseLeave += delegate { _autoCloseTimer.Start(); };
            Loaded += delegate { _autoCloseTimer.Start(); };
            Closed += delegate { _autoCloseTimer.Stop(); };
        }
    }
}
