using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using SyncFrame.Core.Adb;
using SyncFrame.Core.Device;
using SyncFrame.Core.Events;
using SyncFrame.Core.Models;
using SyncFrame.Core.Native;
using SyncFrame.Core.Scrcpy;
using SyncFrame.Services;
using SyncFrame.UI.Theme;

namespace SyncFrame.UI.Windows
{
    public class LauncherWindow : Window
    {
        private readonly string _appVersion;
        private readonly string _baseDir;
        private readonly string _cfgPath;
        private readonly string _logoPath;
        private readonly AppConfig _cfg;
        private readonly AdbRunner _adb;
        private readonly DeviceProfiler _profiler;
        private readonly SessionFsm _fsm;
        private readonly ScrcpySessionManager _sc;
        private ThemeTokens _t;
        private Action<ChromaticPaletteEventArgs> _chromaticHandler;

        private readonly TextBox _txtIp;
        private readonly StackPanel _historyPanel;
        private readonly TextBlock _txtStatus;
        private readonly TextBlock _txtVerBadge;
        private readonly Border _heroAccentStrip;
        private readonly Button _btnDexHero;
        private readonly Button _btnUpdatePill;
        private readonly Button[] _qualBtns = new Button[4];
        private readonly string[] _qualKeys = new string[] { "Auto", "Low", "Balanced", "High" };
        private string _updateReleaseUrl = UpdateCheckService.ReleasesUrl;
        private UpdateCheckResult _latestUpdateResult;
        private volatile bool _isClosed = false;

        public string SelectedMode { get; private set; }
        public string SelectedTarget { get; private set; }
        public bool RequestReload { get; private set; }

        public LauncherWindow(
            string appVersion,
            string baseDir,
            string cfgPath,
            string logoPath,
            AppConfig cfg,
            AdbRunner adb,
            DeviceProfiler profiler,
            SessionFsm fsm,
            ScrcpySessionManager sc,
            string initialStatus)
        {
            _appVersion = appVersion;
            _baseDir = baseDir;
            _cfgPath = cfgPath;
            _logoPath = logoPath;
            _cfg = cfg;
            _adb = adb;
            _profiler = profiler;
            _fsm = fsm;
            _sc = sc;
            _t = ThemeTokens.FromConfig(cfg);
            SelectedMode = "Exit";
            SelectedTarget = "";

            string lang = cfg.Lang;
            bool fa = (lang == "FA");
            Title = "SyncFrame";
            Width = 502;
            SizeToContent = SizeToContent.Height;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            Topmost = false;
            ShowInTaskbar = true;
            AllowDrop = true;
            FontFamily = new FontFamily("Segoe UI, Tahoma");

            StackPanel root = new StackPanel();

            Grid hdr = new Grid { Margin = new Thickness(0, 0, 0, 14) };
            StackPanel brand = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            Border logoBox = new Border
            {
                Width = 38, Height = 38,
                CornerRadius = new CornerRadius(_t.IsGlass ? 12 : 19),
                ClipToBounds = true,
                Margin = new Thickness(0, 0, 10, 0),
                Background = ThemeTokens.BrushOf(_t.Primary),
                BorderBrush = ThemeTokens.BrushOf(_t.LuminaRim),
                BorderThickness = new Thickness(0.9)
            };
            if (!string.IsNullOrEmpty(_logoPath) && File.Exists(_logoPath))
            {
                try
                {
                    BitmapImage bi = new BitmapImage();
                    bi.BeginInit();
                    bi.CacheOption = BitmapCacheOption.OnLoad;
                    bi.DecodePixelWidth = 96;
                    bi.UriSource = new Uri(_logoPath, UriKind.Absolute);
                    bi.EndInit();
                    bi.Freeze();
                    logoBox.Background = Brushes.Transparent;
                    logoBox.Child = new Image { Source = bi, Stretch = Stretch.Uniform };
                }
                catch { logoBox.Child = VectorIcons.Create("SyncFrame", 19, _t.OnPrimary); }
            }
            else
            {
                logoBox.Child = VectorIcons.Create("SyncFrame", 19, _t.OnPrimary);
            }
            brand.Children.Add(logoBox);

            StackPanel titleCol = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            StackPanel titleRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            titleRow.Children.Add(new TextBlock { Text = "SyncFrame", Foreground = ThemeTokens.BrushOf(_t.OnSurface), FontSize = 18.2, FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center });
            _txtVerBadge = new TextBlock { Text = appVersion, Foreground = ThemeTokens.BrushOf(_t.Primary), FontSize = 8.8, FontWeight = FontWeights.Bold };
            titleRow.Children.Add(new Border
            {
                Background = ThemeTokens.BrushOf(_t.SurfaceHigh),
                CornerRadius = new CornerRadius(_t.IsGlass ? 8 : 11),
                Padding = new Thickness(7, 2, 7, 2),
                Margin = new Thickness(8, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Child = _txtVerBadge
            });
            titleCol.Children.Add(titleRow);
            titleCol.Children.Add(new TextBlock
            {
                Text = _t.IsGlass ? (fa ? "پوسته فراستی گلس • Lumina Frame" : "Frosty Glass • Lumina Frame") : (fa ? "پوسته متریال ۳ اکسپرسیو" : "Material 3 Expressive"),
                Foreground = ThemeTokens.BrushOf(_t.OnSurfaceVar),
                FontSize = 8.8,
                Opacity = 0.78
            });
            brand.Children.Add(titleCol);
            hdr.Children.Add(brand);

            StackPanel hdrRight = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };

            Button bSkin = UiFactory.CreateIconButton("Palette", 13, _t.Primary, _t.SurfaceHigh, 28,
                _t.IsGlass ? (fa ? "تغییر سریع به متریال ۳ اکسپرسیو" : "Quick Switch to Material 3 Expressive") : (fa ? "تغییر سریع به فراستی گلس" : "Quick Switch to Frosty Glass"));
            bSkin.Margin = new Thickness(0, 0, 4, 0);
            bSkin.Click += delegate
            {
                _cfg.Theme = (_cfg.Theme == "Material") ? "Glass" : "Material";
                ConfigStore.SaveAtomic(_cfgPath, _cfg);
                RequestReload = true;
                Close();
            };
            hdrRight.Children.Add(bSkin);

            Button bSet = UiFactory.CreateIconButton("Settings", 13.5, _t.OnSurface, _t.SurfaceHigh, 28, AppStrings.Get(lang, "Settings"));
            bSet.Margin = new Thickness(0, 0, 4, 0);
            bSet.Click += delegate { OpenSettings(); };
            hdrRight.Children.Add(bSet);

            Button bWiz = UiFactory.CreateIconButton("Wizard", 13.5, _t.OnPrimaryCont, _t.PrimaryCont, 28, AppStrings.Get(lang, "WizTitle"));
            bWiz.Margin = new Thickness(0, 0, 4, 0);
            bWiz.Click += delegate { OpenWizard(); };
            hdrRight.Children.Add(bWiz);

            Button bBug = UiFactory.CreateIconButton("Debug", 13, _t.WarnAmber, _t.SurfaceHigh, 28, AppStrings.Get(lang, "BugTitle"));
            bBug.Margin = new Thickness(0, 0, 4, 0);
            bBug.Click += delegate { OpenBugReporter(); };
            hdrRight.Children.Add(bBug);

            Button bLang = UiFactory.CreatePillButton(fa ? "EN" : "فا", _t.SurfaceHigh, _t.OnSurface, 28, 12, 9.8);
            bLang.Width = 34;
            bLang.Padding = new Thickness(0);
            bLang.Margin = new Thickness(0, 0, 4, 0);
            bLang.Click += delegate
            {
                _cfg.Lang = (_cfg.Lang == "FA") ? "EN" : "FA";
                ConfigStore.SaveAtomic(_cfgPath, _cfg);
                RequestReload = true;
                Close();
            };
            hdrRight.Children.Add(bLang);

            Button bMin = UiFactory.CreateIconButton("Minimize", 12, _t.OnSurface, _t.SurfaceHigh, 28, fa ? "کوچک کردن در تسک‌بار" : "Minimize to Taskbar");
            bMin.Margin = new Thickness(0, 0, 4, 0);
            bMin.Click += delegate { WindowState = WindowState.Minimized; };
            hdrRight.Children.Add(bMin);

            Button bClose = UiFactory.CreateIconButton("Close", 11, _t.OnErrCont, _t.ErrCont, 28, fa ? "بستن" : "Exit");
            bClose.Click += delegate { SelectedMode = "Exit"; Close(); };
            hdrRight.Children.Add(bClose);
            hdr.Children.Add(hdrRight);
            root.Children.Add(hdr);

            StackPanel body = new StackPanel { FlowDirection = AppStrings.Dir(lang) };

            StackPanel connDeck = new StackPanel();
            DockPanel ipLblRow = new DockPanel { Margin = new Thickness(2, 0, 2, 6) };
            StackPanel ipLblLeft = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            ipLblLeft.Children.Add(VectorIcons.Create("Link", 12, _t.Primary));
            ipLblLeft.Children.Add(new TextBlock { Text = AppStrings.Get(lang, "IpLabel"), Foreground = ThemeTokens.BrushOf(_t.OnSurfaceVar), FontSize = 10.0, FontWeight = FontWeights.SemiBold, Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
            ipLblRow.Children.Add(ipLblLeft);
            connDeck.Children.Add(ipLblRow);

            Grid ipRow = new Grid { Margin = new Thickness(0, 0, 0, 6) };
            ipRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            ipRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(7) });
            ipRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(38) });

            _txtIp = UiFactory.CreateTextBox(_t, 38, 13.0);
            _txtIp.FlowDirection = FlowDirection.LeftToRight;
            if (cfg.History.Count > 0) _txtIp.Text = cfg.History[0];
            Grid.SetColumn(_txtIp, 0);
            ipRow.Children.Add(_txtIp);

            Button bScan = UiFactory.CreateIconButton("Scan", 15, _t.OnPrimary, _t.Primary, 38, AppStrings.Get(lang, "ScanTip"));
            bScan.Click += delegate { ScanDevices(); };
            Grid.SetColumn(bScan, 2);
            ipRow.Children.Add(bScan);
            connDeck.Children.Add(ipRow);

            if (cfg.History.Count == 0)
            {
                Button bFirstGuide = UiFactory.CreatePillButton(
                    fa ? "اولین بار است؟ راهنمای گام‌به‌گام اتصال گوشی" : "First time here? Open Step-by-Step Connection Guide",
                    _t.PrimaryCont,
                    _t.OnPrimaryCont,
                    31,
                    11,
                    9.8);
                bFirstGuide.Margin = new Thickness(0, 2, 0, 6);
                bFirstGuide.Click += delegate { OpenWizard(); };
                connDeck.Children.Add(bFirstGuide);
            }

            _historyPanel = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 0, 8) };
            BuildHistoryChips();
            connDeck.Children.Add(_historyPanel);

            Grid qGrid = new Grid();
            string[] qLabels = new string[]
            {
                AppStrings.Get(lang, "QualAuto"),
                AppStrings.Get(lang, "QualLow"),
                AppStrings.Get(lang, "QualBal"),
                AppStrings.Get(lang, "QualHigh")
            };
            for (int i = 0; i < 4; i++)
            {
                qGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                string key = _qualKeys[i];
                Button qb = UiFactory.CreatePillButton(qLabels[i], "Transparent", _t.OnSurfaceVar, 27, 10, 9.8);
                qb.Margin = new Thickness(1.5, 0, 1.5, 0);
                qb.Click += delegate { _cfg.Quality = key; ConfigStore.SaveAtomic(_cfgPath, _cfg); RefreshQualityButtons(); };
                Grid.SetColumn(qb, i);
                _qualBtns[i] = qb;
                qGrid.Children.Add(qb);
            }
            RefreshQualityButtons();
            connDeck.Children.Add(new Border
            {
                Background = ThemeTokens.BrushOf(_t.SurfaceLow),
                CornerRadius = new CornerRadius(_t.IsGlass ? 11 : 15),
                Padding = new Thickness(3),
                Child = qGrid
            });

            Border connCard = new Border
            {
                Background = ThemeTokens.BrushOf(_t.SurfaceCont),
                BorderBrush = ThemeTokens.BrushOf(_t.WinBorder2),
                BorderThickness = new Thickness(_t.IsGlass ? 0.9 : 1.3),
                CornerRadius = new CornerRadius(ThemeTokens.ConcentricRadius(_t.CardRadius, 5.0)),
                Padding = new Thickness(12, 10, 12, 10),
                Margin = new Thickness(0, 0, 0, 11),
                Child = connDeck
            };
            body.Children.Add(connCard);

            TextBlock tDesk, sDesk;
            _btnDexHero = UiFactory.CreateModeCard(_t, AppStrings.Get(lang, "ModeDesktop"), AppStrings.Get(lang, "ModeDesktopSub"), "Desktop", _t.Primary, "LUMINA", out tDesk, out sDesk);
            _btnDexHero.MinHeight = 86;
            _btnDexHero.Padding = new Thickness(14, 12, 14, 12);
            _btnDexHero.BorderBrush = ThemeTokens.BrushOf(_t.Primary);
            _btnDexHero.BorderThickness = new Thickness(1.4);
            _btnDexHero.Margin = new Thickness(0, 0, 0, 9);
            tDesk.FontSize = 14.6;
            sDesk.FontSize = 10.0;

            Grid heroGrid = _btnDexHero.Content as Grid;
            if (heroGrid != null && heroGrid.Children.Count >= 2)
            {
                StackPanel heroSp = heroGrid.Children[1] as StackPanel;
                if (heroSp != null)
                {
                    StackPanel tagsRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 0) };
                    string[] heroTags = fa
                        ? new string[] { "ویجت‌های زنده", "چندپنجره‌ای", "نورپردازی موزیک" }
                        : new string[] { "Live Widgets", "Multi-App", "Chromatic Glass" };
                    for (int ti = 0; ti < heroTags.Length; ti++)
                    {
                        tagsRow.Children.Add(new Border
                        {
                            Background = ThemeTokens.BrushOf(_t.IsGlass ? "#22FFFFFF" : _t.SurfaceHigh),
                            CornerRadius = new CornerRadius(_t.IsGlass ? 6 : 9),
                            Padding = new Thickness(6, 1.5, 6, 1.5),
                            Margin = new Thickness(0, 0, 5, 0),
                            Child = new TextBlock { Text = heroTags[ti], Foreground = ThemeTokens.BrushOf(_t.OnSurfaceVar), FontSize = 8.0, FontWeight = FontWeights.SemiBold }
                        });
                    }
                    heroSp.Children.Add(tagsRow);
                }
            }
            _heroAccentStrip = new Border { Width = 3.5, Height = 36, CornerRadius = new CornerRadius(2), Background = ThemeTokens.BrushOf(_t.Primary), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false };
            _btnDexHero.Click += delegate { GoMode("Desktop"); };
            body.Children.Add(_btnDexHero);

            Grid cards = new Grid();
            cards.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            cards.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(9) });
            cards.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            cards.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            cards.RowDefinitions.Add(new RowDefinition { Height = new GridLength(9) });
            cards.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            TextBlock t2, s2, t3, s3, t4, s4, t5, s5;

            Button cMirror = UiFactory.CreateModeCard(_t, AppStrings.Get(lang, "ModeMirror"), AppStrings.Get(lang, "ModeMirrorSub"), "Mirror", "#FF38BDF8", "LIVE", out t2, out s2);
            cMirror.Click += delegate { GoMode("Mirror"); };
            Grid.SetRow(cMirror, 0); Grid.SetColumn(cMirror, 0); cards.Children.Add(cMirror);

            Button cAudio = UiFactory.CreateModeCard(_t, AppStrings.Get(lang, "ModeAudio"), AppStrings.Get(lang, "ModeAudioSub"), "Audio", "#FFF472B6", "STUDIO", out t5, out s5);
            cAudio.Click += delegate { GoMode("Audio"); };
            Grid.SetRow(cAudio, 0); Grid.SetColumn(cAudio, 2); cards.Children.Add(cAudio);

            Button cSync = UiFactory.CreateModeCard(_t, AppStrings.Get(lang, "ModeSync"), AppStrings.Get(lang, "ModeSyncSub"), "Sync", "#FFFBBF24", "FAST", out t4, out s4);
            cSync.Click += delegate { GoMode("Sync"); };
            Grid.SetRow(cSync, 2); Grid.SetColumn(cSync, 0); cards.Children.Add(cSync);

            Button cWebcam = UiFactory.CreateModeCard(_t, AppStrings.Get(lang, "ModeWebcam"), AppStrings.Get(lang, "ModeWebcamSub"), "Camera", "#FF34D399", "PRO", out t3, out s3);
            cWebcam.Click += delegate { GoMode("Webcam"); };
            Grid.SetRow(cWebcam, 2); Grid.SetColumn(cWebcam, 2); cards.Children.Add(cWebcam);

            body.Children.Add(cards);

            TextBlock tMag, sMag;
            Button cMagic = UiFactory.CreateModeCard(_t,
                fa ? "موس جادویی، پرزنتر و کیبورد مجازی" : "Magic Mouse, Presenter & Keyboard",
                fa ? "تاچ‌پد، ایرموس ژیروسکوپ، لیزر پوینتر و تایپ فارسی/انگلیسی روی سیستم (اختیاری)" : "Trackpad, Gyro Air Mouse, Laser Pointer & Virtual Keyboard (Opt-In)",
                "Sparkles", "#FFA855F7", "OPT-IN", out tMag, out sMag);
            cMagic.Margin = new Thickness(0, 8, 0, 0);
            cMagic.MinHeight = 58;
            cMagic.Click += delegate { GoMode("MagicInput"); };
            body.Children.Add(cMagic);

            _txtStatus = new TextBlock
            {
                Text = initialStatus ?? "",
                Foreground = ThemeTokens.BrushOf(_t.Primary),
                FontSize = 10.0,
                Margin = new Thickness(0, 8, 0, 0),
                HorizontalAlignment = HorizontalAlignment.Center,
                TextWrapping = TextWrapping.Wrap
            };
            body.Children.Add(_txtStatus);
            GlobalChromaticSyncService.RegisterAccentElement(_txtStatus, "AccentText");

            Grid footBar = new Grid { Margin = new Thickness(0, 10, 0, 0), FlowDirection = FlowDirection.LeftToRight };
            footBar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            footBar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            footBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel ghSp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            ghSp.Children.Add(VectorIcons.Create("Github", 12, _t.OnSurfaceVar));
            ghSp.Children.Add(new TextBlock { Text = "syncframe-project/SyncFrame", Foreground = ThemeTokens.BrushOf(_t.OnSurfaceVar), FontSize = 8.9, FontWeight = FontWeights.SemiBold, Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
            Button bGithub = UiFactory.CreatePillButton("", _t.SurfaceLow, _t.OnSurfaceVar, 28, 10, 8.9);
            bGithub.Content = ghSp;
            bGithub.HorizontalContentAlignment = HorizontalAlignment.Left;
            bGithub.Padding = new Thickness(10, 0, 10, 0);
            bGithub.ToolTip = UpdateCheckService.RepoUrl;
            bGithub.Click += delegate
            {
                try { Process.Start(new ProcessStartInfo(UpdateCheckService.RepoUrl) { UseShellExecute = true }); } catch { }
            };
            Grid.SetColumn(bGithub, 0);
            footBar.Children.Add(bGithub);

            _btnUpdatePill = UiFactory.CreatePillButton(fa ? "بررسی آپدیت..." : "Checking updates...", _t.SurfaceLow, _t.OnSurfaceVar, 28, 10, 8.8);
            _btnUpdatePill.Padding = new Thickness(10, 0, 10, 0);
            _btnUpdatePill.ToolTip = fa ? "باز کردن مرکز آپدیت (آنلاین یا نصب از فایل ZIP محلی)" : "Open Update Hub (Online or Install from Local .zip)";
            _btnUpdatePill.Click += delegate
            {
                OpenSelfUpdateDialog(_latestUpdateResult, null);
            };
            Grid.SetColumn(_btnUpdatePill, 2);
            footBar.Children.Add(_btnUpdatePill);
            body.Children.Add(footBar);

            root.Children.Add(body);

            Content = UiFactory.CreateGlassShell(_t, new Thickness(20, 18, 20, 14), root);
            GlassWindowHelper.AttachGlass(this, cfg, _t.CardRadius);
            Action glassLiveRefresh = delegate { Dispatcher.BeginInvoke(new Action(delegate { GlassWindowHelper.ApplyGlassBackdrop(this, _cfg); })); };
            GlassWindowHelper.GlassAppearanceChanged += glassLiveRefresh;
            Closed += delegate { GlassWindowHelper.GlassAppearanceChanged -= glassLiveRefresh; };

            PreviewDragOver += delegate(object s, DragEventArgs e)
            {
                if (e.Data != null && e.Data.GetDataPresent(DataFormats.FileDrop))
                {
                    string[] files = e.Data.GetData(DataFormats.FileDrop) as string[];
                    if (files != null && files.Length > 0 && files[0].EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                    {
                        e.Effects = DragDropEffects.Copy;
                        e.Handled = true;
                        return;
                    }
                }
                e.Effects = DragDropEffects.None;
            };
            Drop += delegate(object s, DragEventArgs e)
            {
                if (e.Data != null && e.Data.GetDataPresent(DataFormats.FileDrop))
                {
                    string[] files = e.Data.GetData(DataFormats.FileDrop) as string[];
                    if (files != null && files.Length > 0 && File.Exists(files[0]) && files[0].EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                    {
                        e.Handled = true;
                        OpenSelfUpdateDialog(_latestUpdateResult, files[0]);
                    }
                }
            };

            Loaded += delegate
            {
                LuminaMotion.AnimateEntrance(connCard, 8.0, 0.97, 200);
                LuminaMotion.AnimateEntrance(_btnDexHero, 12.0, 0.96, 230);
                LuminaMotion.AnimateStaggeredChildren(cards, 32, 6);

                _chromaticHandler = delegate(ChromaticPaletteEventArgs args)
                {
                    if (_isClosed || args == null || !_cfg.GlobalMusicColorSync) return;
                    ApplyChromaticTheme(args.PrimaryHex);
                };
                GlobalChromaticSyncService.PaletteChanged += _chromaticHandler;

                UpdateCheckService.CheckLatestAsync(_appVersion, delegate(UpdateCheckResult res)
                {
                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        if (_isClosed || res == null) return;
                        bool isFa = (_cfg.Lang == "FA");
                        _latestUpdateResult = res;
                        if (res.Checked && res.UpdateAvailable)
                        {
                            _updateReleaseUrl = res.ReleaseUrl;
                            _btnUpdatePill.Content = (isFa ? "آپدیت جدید: " : "Update: ") + res.LatestVersion;
                            _btnUpdatePill.Background = ThemeTokens.BrushOf(_t.Primary);
                            _btnUpdatePill.Foreground = ThemeTokens.BrushOf(_t.OnPrimary);
                            _btnUpdatePill.ToolTip = (isFa ? "نسخه جدید روی گیت‌هاب منتشر شده است! کلیک برای دانلود: " : "New release available on GitHub! Click to download: ") + res.ReleaseUrl;
                            LuminaMotion.AnimateScalePop(_btnUpdatePill, 1.08, 220);
                        }
                        else if (res.Checked)
                        {
                            _updateReleaseUrl = res.ReleaseUrl;
                            _btnUpdatePill.Content = (isFa ? "✓ به‌روز (" : "✓ Up to date (") + _appVersion + ")";
                            _btnUpdatePill.Foreground = ThemeTokens.BrushOf(_t.OkGreen);
                        }
                        else
                        {
                            _btnUpdatePill.Content = isFa ? "صفحه انتشارها ↗" : "Releases ↗";
                        }
                    }));
                });
            };

            Closed += delegate
            {
                _isClosed = true;
                if (_chromaticHandler != null) GlobalChromaticSyncService.PaletteChanged -= _chromaticHandler;
            };
        }

        private void ApplyChromaticTheme(string primaryHex)
        {
            if (_isClosed || string.IsNullOrEmpty(primaryHex)) return;
            _t = ThemeTokens.FromConfig(_cfg, primaryHex);
            _txtVerBadge.Foreground = ThemeTokens.BrushOf(_t.Primary);
            _btnDexHero.BorderBrush = ThemeTokens.BrushOf(_t.Primary);
            if (_heroAccentStrip != null) _heroAccentStrip.Background = ThemeTokens.BrushOf(_t.Primary);
            RefreshQualityButtons();
        }

        private void BuildHistoryChips()
        {
            _historyPanel.Children.Clear();
            int count = Math.Min(4, _cfg.History.Count);
            if (count == 0) return;

            for (int i = 0; i < count; i++)
            {
                string addr = _cfg.History[i];
                bool isSel = string.Equals((_txtIp.Text ?? "").Trim(), addr, StringComparison.OrdinalIgnoreCase);
                bool isUsb = !addr.Contains(":");
                string devModel = "";
                if (_cfg.DeviceProfiles != null && _cfg.DeviceProfiles.ContainsKey(addr) && _cfg.DeviceProfiles[addr] != null)
                {
                    devModel = _cfg.DeviceProfiles[addr].Name ?? "";
                }
                string label = !string.IsNullOrWhiteSpace(devModel) ? devModel : addr;

                StackPanel cardSp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                cardSp.Children.Add(new Border
                {
                    Width = 6, Height = 6, CornerRadius = new CornerRadius(3),
                    Background = ThemeTokens.BrushOf(isSel ? _t.OkGreen : (isUsb ? _t.Primary : _t.OnSurfaceVar)),
                    Margin = new Thickness(0, 0, 5, 0), VerticalAlignment = VerticalAlignment.Center
                });
                cardSp.Children.Add(new TextBlock
                {
                    Text = label,
                    Foreground = ThemeTokens.BrushOf(isSel ? _t.OnPrimaryCont : _t.OnSurface),
                    FontSize = 8.8, FontWeight = isSel ? FontWeights.Bold : FontWeights.Medium,
                    MaxWidth = 104, TextTrimming = TextTrimming.CharacterEllipsis,
                    VerticalAlignment = VerticalAlignment.Center
                });

                Border card = new Border
                {
                    Background = ThemeTokens.BrushOf(isSel ? _t.PrimaryCont : _t.SurfaceLow),
                    BorderBrush = ThemeTokens.BrushOf(isSel ? _t.Primary : _t.WinBorder2),
                    BorderThickness = new Thickness(isSel ? 1.1 : 0.8),
                    CornerRadius = new CornerRadius(_t.IsGlass ? 10 : 14),
                    Padding = new Thickness(8, 4, 9, 4),
                    Margin = new Thickness(0, 0, 5, 0),
                    Cursor = Cursors.Hand,
                    ToolTip = addr + (isUsb ? " (USB)" : " (Wi-Fi)"),
                    Child = cardSp
                };
                card.MouseLeftButtonUp += delegate
                {
                    _txtIp.Text = addr;
                    BuildHistoryChips();
                };
                _historyPanel.Children.Add(card);
            }
        }

        private void RefreshQualityButtons()
        {
            for (int i = 0; i < 4; i++)
            {
                bool active = string.Equals(_cfg.Quality, _qualKeys[i], StringComparison.OrdinalIgnoreCase);
                _qualBtns[i].Background = ThemeTokens.BrushOf(active ? _t.Primary : "Transparent");
                _qualBtns[i].Foreground = ThemeTokens.BrushOf(active ? _t.OnPrimary : _t.OnSurfaceVar);
            }
        }

        private void ScanDevices()
        {
            _txtStatus.Text = AppStrings.Get(_cfg.Lang, "ScanBusy");
            ThreadPool.QueueUserWorkItem(delegate
            {
                List<DiscoveredDevice> devs = _adb.ListDevices();
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (_isClosed) return;
                    if (devs.Count > 0)
                    {
                        DiscoveredDevice d = devs[0];
                        _txtIp.Text = d.Address;
                        _txtStatus.Text = AppStrings.Get(_cfg.Lang, "ScanFound") + " " + d.DisplayText + " [" + d.Source + "]";
                    }
                    else
                    {
                        _txtStatus.Text = AppStrings.Get(_cfg.Lang, "ScanNone");
                    }
                }));
            });
        }

        private void GoMode(string mode)
        {
            string raw = _txtIp.Text.Trim();
            if (string.IsNullOrWhiteSpace(raw) || raw.Contains(" "))
            {
                _txtStatus.Text = AppStrings.Get(_cfg.Lang, "BadIp");
                return;
            }
            bool isBareIp = Regex.IsMatch(raw, @"^\d{1,3}(?:\.\d{1,3}){3}$");
            string target = isBareIp ? (raw + ":" + _cfg.DefaultPort) : raw;

            _cfg.RememberHost(raw);
            ConfigStore.SaveAtomic(_cfgPath, _cfg);

            SelectedMode = mode;
            SelectedTarget = target;
            Close();
        }

        private void OpenSettings()
        {
            SettingsWindow sw = new SettingsWindow(_cfg, _cfgPath, _profiler, _txtIp.Text.Trim());
            sw.ShowDialog();
            if (sw.ThemeChanged)
            {
                RequestReload = true;
                Close();
            }
            else
            {
                GlassWindowHelper.ApplyGlassBackdrop(this, _cfg);
            }
        }

        private void OpenWizard()
        {
            SetupWizardWindow wiz = new SetupWizardWindow(_cfg, _cfgPath, _adb);
            wiz.ShowDialog();
            if (!string.IsNullOrEmpty(wiz.ResolvedTarget))
            {
                _txtIp.Text = wiz.ResolvedTarget;
                _txtStatus.Text = AppStrings.Get(_cfg.Lang, "ScanFound") + " " + wiz.ResolvedTarget;
            }
        }

        private void OpenSelfUpdateDialog(UpdateCheckResult upd, string preselectedZipPath = null)
        {
            bool fa = (_cfg.Lang == "FA");
            bool hasOnlineUpd = (upd != null && upd.UpdateAvailable);
            string releaseUrl = (upd != null && !string.IsNullOrWhiteSpace(upd.ReleaseUrl)) ? upd.ReleaseUrl : _updateReleaseUrl;

            Window dlg = new Window
            {
                Title = fa ? "مرکز آپدیت SyncFrame (آنلاین + فایل ZIP)" : "SyncFrame Update Hub (Online + Local ZIP)",
                Width = 452,
                SizeToContent = SizeToContent.Height,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Owner = this,
                WindowStyle = WindowStyle.None,
                AllowsTransparency = true,
                Background = Brushes.Transparent,
                ShowInTaskbar = false,
                FontFamily = new FontFamily("Segoe UI, Tahoma")
            };

            StackPanel sp = new StackPanel { FlowDirection = AppStrings.Dir(_cfg.Lang) };

            Grid hdr = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            StackPanel hLeft = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            hLeft.Children.Add(new Border
            {
                Width = 30, Height = 30, CornerRadius = new CornerRadius(_t.IsGlass ? 10 : 15),
                Background = ThemeTokens.BrushOf(_t.PrimaryCont), Margin = new Thickness(0, 0, 9, 0),
                Child = VectorIcons.Create("Download", 15, _t.OnPrimaryCont)
            });
            StackPanel hTxt = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            string hdrTitle = hasOnlineUpd
                ? (fa ? ("آپدیت جدید " + upd.LatestVersion + " آماده است") : ("Update " + upd.LatestVersion + " Available"))
                : (fa ? "مرکز آپدیت SyncFrame" : "SyncFrame Update Hub");
            string hdrSub = hasOnlineUpd
                ? (_appVersion + "  →  " + upd.LatestVersion)
                : ((fa ? "نسخه فعلی: " : "Current version: ") + _appVersion + (fa ? "  •  آپدیت آنلاین یا با فایل ZIP" : "  •  Online or Local .zip"));
            hTxt.Children.Add(new TextBlock { Text = hdrTitle, Foreground = ThemeTokens.BrushOf(_t.OnSurface), FontSize = 13.0, FontWeight = FontWeights.Bold });
            hTxt.Children.Add(new TextBlock { Text = hdrSub, Foreground = ThemeTokens.BrushOf(_t.Primary), FontSize = 9.2, FontWeight = FontWeights.SemiBold });
            hLeft.Children.Add(hTxt);
            hdr.Children.Add(hLeft);

            Button bX = UiFactory.CreateIconButton("Close", 10, _t.OnErrCont, _t.ErrCont, 26, fa ? "بستن" : "Close");
            bX.HorizontalAlignment = HorizontalAlignment.Right;
            bX.Click += delegate { dlg.Close(); };
            hdr.Children.Add(bX);
            sp.Children.Add(hdr);

            sp.Children.Add(new Border
            {
                Background = ThemeTokens.BrushOf(_t.SurfaceCont),
                BorderBrush = ThemeTokens.BrushOf(_t.WinBorder2),
                BorderThickness = new Thickness(0.9),
                CornerRadius = new CornerRadius(_t.IsGlass ? 12 : 16),
                Padding = new Thickness(11, 9, 11, 9),
                Margin = new Thickness(0, 0, 0, 10),
                Child = new TextBlock
                {
                    Text = fa
                        ? "می‌توانی هم آنلاین آپدیت کنی و هم مستقیم فایل ZIP نسخه جدید (پرتابل یا سورس) را انتخاب کنی یا روی لانچر بندازی — تمام تنظیمات، پوشه .git، اسکرین‌شات‌ها و ADB/Scrcpy حفظ می‌شوند."
                        : "Update online or select/drag-drop any SyncFrame .zip (Portable or Source). All settings, .git, screenshots & ADB/Scrcpy are 100% preserved.",
                    Foreground = ThemeTokens.BrushOf(_t.OnSurfaceVar),
                    FontSize = 9.4,
                    TextWrapping = TextWrapping.Wrap
                }
            });

            if (hasOnlineUpd && !string.IsNullOrWhiteSpace(upd.ReleaseNotes))
            {
                sp.Children.Add(new Border
                {
                    Background = ThemeTokens.BrushOf(_t.SurfaceLow),
                    CornerRadius = new CornerRadius(10),
                    Padding = new Thickness(10, 7, 10, 7),
                    Margin = new Thickness(0, 0, 0, 10),
                    Child = new TextBlock
                    {
                        Text = upd.ReleaseNotes,
                        Foreground = ThemeTokens.BrushOf(_t.OnSurfaceVar),
                        FontSize = 8.9,
                        TextWrapping = TextWrapping.Wrap,
                        MaxHeight = 100
                    }
                });
            }

            ProgressBar pb = new ProgressBar
            {
                Minimum = 0, Maximum = 100, Value = 0, Height = 6,
                Visibility = Visibility.Collapsed,
                Foreground = ThemeTokens.BrushOf(_t.Primary),
                Background = ThemeTokens.BrushOf(_t.SurfaceLow),
                BorderThickness = new Thickness(0),
                Margin = new Thickness(0, 0, 0, 6)
            };
            sp.Children.Add(pb);

            TextBlock txtProg = new TextBlock
            {
                Text = !string.IsNullOrEmpty(preselectedZipPath)
                    ? ((fa ? "فایل آماده اعمال: " : "ZIP ready to apply: ") + Path.GetFileName(preselectedZipPath))
                    : (hasOnlineUpd && upd.CanSelfUpdate
                        ? (fa ? ("بسته آنلاین آماده دانلود: " + upd.DownloadAssetName) : ("Online package ready: " + upd.DownloadAssetName))
                        : (fa ? "برای آپدیت دستی، فایل ZIP نسخه جدید را انتخاب کن." : "Choose a local SyncFrame .zip package to apply an in-place update.")),
                Foreground = ThemeTokens.BrushOf(_t.Primary),
                FontSize = 9.2,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(2, 0, 2, 10)
            };
            sp.Children.Add(txtProg);

            Button bLocalZip = UiFactory.CreatePillButton(
                !string.IsNullOrEmpty(preselectedZipPath)
                    ? (fa ? "اعمال این فایل ZIP و راه‌اندازی مجدد" : "Apply Dropped ZIP & Restart")
                    : (fa ? "نصب آپدیت از فایل ZIP محلی (.zip)..." : "Install Update from Local ZIP (.zip)..."),
                (!hasOnlineUpd || !string.IsNullOrEmpty(preselectedZipPath)) ? _t.Primary : _t.PrimaryCont,
                (!hasOnlineUpd || !string.IsNullOrEmpty(preselectedZipPath)) ? _t.OnPrimary : _t.OnPrimaryCont,
                35, _t.IsGlass ? 11 : 17, 10.0);
            bLocalZip.Margin = new Thickness(0, 0, 0, 8);

            Grid btns = new Grid();
            btns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            btns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            btns.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            Button bInstall = UiFactory.CreatePillButton(
                (hasOnlineUpd && upd.CanSelfUpdate)
                    ? (fa ? "آپدیت آنلاین خودکار" : "1-Click Online Update")
                    : (fa ? "صفحه انتشارهای گیت‌هاب ↗" : "GitHub Releases ↗"),
                (hasOnlineUpd && upd.CanSelfUpdate) ? _t.Primary : _t.SurfaceHigh,
                (hasOnlineUpd && upd.CanSelfUpdate) ? _t.OnPrimary : _t.OnSurface,
                33, _t.IsGlass ? 11 : 17, 9.8);

            Button bGitHub = UiFactory.CreatePillButton(fa ? "گیت‌هاب ↗" : "GitHub ↗", _t.SurfaceHigh, _t.OnSurface, 33, _t.IsGlass ? 11 : 17, 9.4);
            bGitHub.Padding = new Thickness(12, 0, 12, 0);
            bGitHub.Click += delegate
            {
                try { Process.Start(new ProcessStartInfo(releaseUrl) { UseShellExecute = true }); } catch { }
            };

            Action<string> runLocalZip = delegate(string chosenZip)
            {
                bLocalZip.IsEnabled = false;
                bInstall.IsEnabled = false;
                bX.IsEnabled = false;
                pb.Visibility = Visibility.Visible;
                string installRoot = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\');
                SelfUpdateService.ApplyLocalZipAsync(
                    chosenZip,
                    installRoot,
                    fa,
                    delegate(int pct, string msg)
                    {
                        dlg.Dispatcher.BeginInvoke(new Action(delegate { pb.Value = pct; txtProg.Text = msg; }));
                    },
                    delegate(bool ok, string msg)
                    {
                        dlg.Dispatcher.BeginInvoke(new Action(delegate
                        {
                            txtProg.Text = msg;
                            txtProg.Foreground = ThemeTokens.BrushOf(ok ? _t.OkGreen : _t.OnErrCont);
                            if (ok)
                            {
                                SelectedMode = "Exit";
                                dlg.Close();
                                Close();
                            }
                            else
                            {
                                bLocalZip.IsEnabled = true;
                                bInstall.IsEnabled = true;
                                bX.IsEnabled = true;
                            }
                        }));
                    });
            };

            bLocalZip.Click += delegate
            {
                if (!string.IsNullOrEmpty(preselectedZipPath) && File.Exists(preselectedZipPath))
                {
                    runLocalZip(preselectedZipPath);
                    return;
                }
                OpenFileDialog ofd = new OpenFileDialog
                {
                    Title = fa ? "انتخاب فایل ZIP آپدیت SyncFrame" : "Select SyncFrame Update ZIP",
                    Filter = "SyncFrame Update Package (*.zip)|*.zip|All Files (*.*)|*.*"
                };
                if (ofd.ShowDialog() == true && File.Exists(ofd.FileName))
                {
                    runLocalZip(ofd.FileName);
                }
            };

            bInstall.Click += delegate
            {
                if (!hasOnlineUpd || !upd.CanSelfUpdate)
                {
                    try { Process.Start(new ProcessStartInfo(releaseUrl) { UseShellExecute = true }); } catch { }
                    dlg.Close();
                    return;
                }
                bLocalZip.IsEnabled = false;
                bInstall.IsEnabled = false;
                bX.IsEnabled = false;
                pb.Visibility = Visibility.Visible;
                string installRoot = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\');
                SelfUpdateService.DownloadAndApplyAsync(
                    upd,
                    installRoot,
                    fa,
                    delegate(int pct, string msg)
                    {
                        dlg.Dispatcher.BeginInvoke(new Action(delegate { pb.Value = pct; txtProg.Text = msg; }));
                    },
                    delegate(bool ok, string msg)
                    {
                        dlg.Dispatcher.BeginInvoke(new Action(delegate
                        {
                            txtProg.Text = msg;
                            txtProg.Foreground = ThemeTokens.BrushOf(ok ? _t.OkGreen : _t.OnErrCont);
                            if (ok)
                            {
                                SelectedMode = "Exit";
                                dlg.Close();
                                Close();
                            }
                            else
                            {
                                bLocalZip.IsEnabled = true;
                                bInstall.IsEnabled = true;
                                bX.IsEnabled = true;
                            }
                        }));
                    });
            };

            sp.Children.Add(bLocalZip);
            Grid.SetColumn(bInstall, 0); Grid.SetColumn(bGitHub, 2);
            btns.Children.Add(bInstall);
            if (hasOnlineUpd && upd.CanSelfUpdate) btns.Children.Add(bGitHub);
            sp.Children.Add(btns);

            dlg.Content = UiFactory.CreateGlassShell(_t, new Thickness(18, 16, 18, 16), sp);
            GlassWindowHelper.AttachGlass(dlg, _cfg, _t.CardRadius);
            dlg.ShowDialog();
        }

        private void OpenBugReporter()
        {
            BugReporterWindow br = new BugReporterWindow(_appVersion, _baseDir, "Launcher", _cfg, null, _profiler.DetectScrcpyCapabilities(false), _fsm, _adb, _sc);
            br.ShowDialog();
        }
    }
}
