using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using SyncFrame.Core.Adb;
using SyncFrame.Core.Device;
using SyncFrame.Core.Events;
using SyncFrame.Core.Models;
using SyncFrame.Core.Scrcpy;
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
        private readonly ThemeTokens _t;

        private readonly TextBox _txtIp;
        private readonly StackPanel _historyPanel;
        private readonly TextBlock _txtStatus;
        private readonly Button[] _qualBtns = new Button[4];
        private readonly string[] _qualKeys = new string[] { "Auto", "Low", "Balanced", "High" };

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
            Title = "SyncFrame";
            Width = 478;
            SizeToContent = SizeToContent.Height;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            Topmost = false;
            ShowInTaskbar = true;
            FontFamily = new FontFamily("Segoe UI, Tahoma");

            StackPanel root = new StackPanel();

            // Header
            Grid hdr = new Grid { Margin = new Thickness(0, 0, 0, 14) };
            StackPanel brand = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            Border logoBox = new Border { Width = 34, Height = 34, CornerRadius = new CornerRadius(10), ClipToBounds = true, Margin = new Thickness(0, 0, 9, 0), Background = ThemeTokens.BrushOf(_t.Primary) };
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
                catch { logoBox.Child = VectorIcons.Create("SyncFrame", 18, _t.OnPrimary); }
            }
            else
            {
                logoBox.Child = VectorIcons.Create("SyncFrame", 18, _t.OnPrimary);
            }
            brand.Children.Add(logoBox);
            brand.Children.Add(new TextBlock { Text = "SyncFrame", Foreground = ThemeTokens.BrushOf(_t.OnSurface), FontSize = 18, FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center });
            brand.Children.Add(new Border
            {
                Background = ThemeTokens.BrushOf(_t.SurfaceHigh),
                CornerRadius = new CornerRadius(9),
                Padding = new Thickness(7, 2, 7, 2),
                Margin = new Thickness(8, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock { Text = appVersion, Foreground = ThemeTokens.BrushOf(_t.Primary), FontSize = 9.4, FontWeight = FontWeights.Bold }
            });
            hdr.Children.Add(brand);

            StackPanel hdrRight = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
            Button bSet = UiFactory.CreatePillButton("⚙ " + AppStrings.Get(lang, "Settings"), _t.SurfaceHigh, _t.OnSurface, 30, 13, 10.0);
            bSet.Margin = new Thickness(0, 0, 4, 0);
            bSet.Click += delegate { OpenSettings(); };
            hdrRight.Children.Add(bSet);

            Button bWiz = UiFactory.CreateIconButton("Wizard", 13, _t.OnPrimaryCont, _t.PrimaryCont, 28, AppStrings.Get(lang, "WizTitle"));
            bWiz.Margin = new Thickness(0, 0, 4, 0);
            bWiz.Click += delegate { OpenWizard(); };
            hdrRight.Children.Add(bWiz);

            Button bBug = UiFactory.CreateIconButton("Debug", 13, _t.Primary, _t.SurfaceHigh, 28, AppStrings.Get(lang, "BugTitle"));
            bBug.Margin = new Thickness(0, 0, 4, 0);
            bBug.Click += delegate { OpenBugReporter(); };
            hdrRight.Children.Add(bBug);

            Button bLang = UiFactory.CreatePillButton(lang == "FA" ? "EN" : "فا", _t.SurfaceHigh, _t.OnSurface, 28, 12, 10.0);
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

            Button bMin = UiFactory.CreateIconButton("Minimize", 12, _t.OnSurface, _t.SurfaceHigh, 28, lang == "FA" ? "کوچک کردن در تسک‌بار" : "Minimize to Taskbar");
            bMin.Margin = new Thickness(0, 0, 4, 0);
            bMin.Click += delegate { WindowState = WindowState.Minimized; };
            hdrRight.Children.Add(bMin);

            Button bClose = UiFactory.CreateIconButton("Close", 11, _t.OnErrCont, _t.ErrCont, 28, lang == "FA" ? "بستن" : "Exit");
            bClose.Click += delegate { SelectedMode = "Exit"; Close(); };
            hdrRight.Children.Add(bClose);
            hdr.Children.Add(hdrRight);
            root.Children.Add(hdr);

            // Body (RTL-aware)
            StackPanel body = new StackPanel { FlowDirection = AppStrings.Dir(lang) };

            body.Children.Add(new TextBlock { Text = AppStrings.Get(lang, "IpLabel"), Foreground = ThemeTokens.BrushOf(_t.OnSurfaceVar), FontSize = 10.4, FontWeight = FontWeights.SemiBold, Margin = new Thickness(2, 0, 2, 5) });

            Grid ipRow = new Grid { Margin = new Thickness(0, 0, 0, 6) };
            ipRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            ipRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(7) });
            ipRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(40) });

            _txtIp = UiFactory.CreateTextBox(_t, 40, 13.5);
            _txtIp.FlowDirection = FlowDirection.LeftToRight;
            if (cfg.History.Count > 0) _txtIp.Text = cfg.History[0];
            Grid.SetColumn(_txtIp, 0);
            ipRow.Children.Add(_txtIp);

            Button bScan = UiFactory.CreateIconButton("Scan", 15, _t.Primary, _t.SurfaceHigh, 40, AppStrings.Get(lang, "ScanTip"));
            bScan.Click += delegate { ScanDevices(); };
            Grid.SetColumn(bScan, 2);
            ipRow.Children.Add(bScan);
            body.Children.Add(ipRow);

            if (cfg.History.Count == 0)
            {
                Button bFirstGuide = UiFactory.CreatePillButton(
                    lang == "FA" ? "✨ اولین بار است؟ راهنمای گام‌به‌گام اتصال گوشی" : "✨ First time here? Open Step-by-Step Connection Guide",
                    _t.PrimaryCont,
                    _t.OnPrimaryCont,
                    31,
                    11,
                    10.0);
                bFirstGuide.Margin = new Thickness(0, 2, 0, 10);
                bFirstGuide.Click += delegate { OpenWizard(); };
                body.Children.Add(bFirstGuide);
            }

            _historyPanel = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 0, 12) };
            BuildHistoryChips();
            body.Children.Add(_historyPanel);

            // Stream Quality segmented bar
            body.Children.Add(new TextBlock { Text = AppStrings.Get(lang, "QualLabel"), Foreground = ThemeTokens.BrushOf(_t.OnSurfaceVar), FontSize = 10.2, FontWeight = FontWeights.SemiBold, Margin = new Thickness(2, 0, 2, 5) });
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
                Button qb = UiFactory.CreatePillButton(qLabels[i], "Transparent", _t.OnSurfaceVar, 29, 10, 10.2);
                qb.Margin = new Thickness(1.5, 0, 1.5, 0);
                qb.Click += delegate { _cfg.Quality = key; ConfigStore.SaveAtomic(_cfgPath, _cfg); RefreshQualityButtons(); };
                Grid.SetColumn(qb, i);
                _qualBtns[i] = qb;
                qGrid.Children.Add(qb);
            }
            RefreshQualityButtons();
            body.Children.Add(new Border { Background = ThemeTokens.BrushOf(_t.SurfaceLow), CornerRadius = new CornerRadius(13), Padding = new Thickness(3), Margin = new Thickness(0, 0, 0, 14), Child = qGrid });

            // 4 Mode Cards (2x2 Grid)
            Grid cards = new Grid();
            cards.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            cards.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(9) });
            cards.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            cards.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            cards.RowDefinitions.Add(new RowDefinition { Height = new GridLength(9) });
            cards.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            TextBlock t1, s1, t2, s2, t3, s3, t4, s4;
            Button cDesk = UiFactory.CreateModeCard(_t, AppStrings.Get(lang, "ModeDesktop"), AppStrings.Get(lang, "ModeDesktopSub"), "Desktop", "#FFA78BFA", "2.0", out t1, out s1);
            cDesk.Click += delegate { GoMode("Desktop"); };
            Grid.SetRow(cDesk, 0); Grid.SetColumn(cDesk, 0); cards.Children.Add(cDesk);

            Button cMirror = UiFactory.CreateModeCard(_t, AppStrings.Get(lang, "ModeMirror"), AppStrings.Get(lang, "ModeMirrorSub"), "Mirror", "#FF38BDF8", "2.0", out t2, out s2);
            cMirror.Click += delegate { GoMode("Mirror"); };
            Grid.SetRow(cMirror, 0); Grid.SetColumn(cMirror, 2); cards.Children.Add(cMirror);

            Button cWebcam = UiFactory.CreateModeCard(_t, AppStrings.Get(lang, "ModeWebcam"), AppStrings.Get(lang, "ModeWebcamSub"), "Camera", "#FF34D399", "PRO", out t3, out s3);
            cWebcam.Click += delegate { GoMode("Webcam"); };
            Grid.SetRow(cWebcam, 2); Grid.SetColumn(cWebcam, 0); cards.Children.Add(cWebcam);

            Button cSync = UiFactory.CreateModeCard(_t, AppStrings.Get(lang, "ModeSync"), AppStrings.Get(lang, "ModeSyncSub"), "Sync", "#FFFBBF24", "NEW", out t4, out s4);
            cSync.Click += delegate { GoMode("Sync"); };
            Grid.SetRow(cSync, 2); Grid.SetColumn(cSync, 2); cards.Children.Add(cSync);
            body.Children.Add(cards);

            TextBlock t5, s5;
            Button cAudio = UiFactory.CreateModeCard(_t, AppStrings.Get(lang, "ModeAudio"), AppStrings.Get(lang, "ModeAudioSub"), "Audio", "#FFF472B6", "STUDIO", out t5, out s5);
            cAudio.Margin = new Thickness(0, 9, 0, 0);
            cAudio.Click += delegate { GoMode("Audio"); };
            body.Children.Add(cAudio);

            _txtStatus = new TextBlock
            {
                Text = initialStatus ?? "",
                Foreground = ThemeTokens.BrushOf(_t.Primary),
                FontSize = 10.4,
                Margin = new Thickness(0, 9, 0, 0),
                HorizontalAlignment = HorizontalAlignment.Center,
                TextWrapping = TextWrapping.Wrap
            };
            body.Children.Add(_txtStatus);
            GlobalChromaticSyncService.RegisterAccentElement(_txtStatus, "AccentText");

            root.Children.Add(body);

            Content = UiFactory.CreateGlassShell(_t, new Thickness(20, 18, 20, 15), root);
            GlassWindowHelper.AttachGlass(this, cfg, _t.CardRadius);
            Loaded += delegate
            {
                LuminaMotion.AnimateStaggeredChildren(cards, 30, 6);
                LuminaMotion.AnimateEntrance(cAudio, 12.0, 0.96, 250);
            };
        }

        private void BuildHistoryChips()
        {
            _historyPanel.Children.Clear();
            if (_cfg.History.Count == 0) { _historyPanel.Visibility = Visibility.Collapsed; return; }
            _historyPanel.Visibility = Visibility.Visible;
            for (int i = 0; i < _cfg.History.Count; i++)
            {
                string h = _cfg.History[i];
                string lbl = h;
                DeviceProfileEntry prof;
                if (_cfg.DeviceProfiles.TryGetValue(h, out prof) && !string.IsNullOrEmpty(prof.Name))
                {
                    lbl = prof.Name + " • " + h;
                }
                Button chip = UiFactory.CreatePillButton(lbl, _t.SurfaceHigh, _t.OnSurface, 24, 11, 9.6);
                chip.Margin = new Thickness(0, 0, 6, 0);
                chip.Padding = new Thickness(9, 0, 9, 0);
                chip.Click += delegate { _txtIp.Text = h; };
                _historyPanel.Children.Add(chip);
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

        private void OpenBugReporter()
        {
            BugReporterWindow br = new BugReporterWindow(_appVersion, _baseDir, "Launcher", _cfg, null, _profiler.DetectScrcpyCapabilities(false), _fsm, _adb, _sc);
            br.ShowDialog();
        }
    }
}
