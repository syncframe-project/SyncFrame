using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using SyncFrame.Core.Device;
using SyncFrame.Core.Models;
using SyncFrame.Core.Native;
using SyncFrame.UI.Theme;

namespace SyncFrame.UI.Windows
{
    public class SettingsWindow : Window
    {
        private readonly AppConfig _cfg;
        private readonly string _cfgPath;
        private readonly DeviceProfiler _profiler;
        private readonly string _currentTarget;
        private readonly CheckBox _chkH265;
        private readonly CheckBox _chkMtk;
        private readonly CheckBox _chkThermal;
        private readonly CheckBox _chkIsolatedVd;
        private readonly CheckBox _chkScreenOff;
        private readonly CheckBox _chkBorderless;
        private readonly CheckBox _chkWinNotif;
        private readonly CheckBox _chkAutoClip;
        private readonly CheckBox _chkKillAdb;
        private readonly CheckBox _chkQuietLog;
        private readonly TextBlock _txtMsg;

        public bool ThemeChanged { get; private set; }

        public SettingsWindow(AppConfig cfg, string cfgPath, DeviceProfiler profiler, string currentTarget)
        {
            _cfg = cfg;
            _cfgPath = cfgPath;
            _profiler = profiler;
            _currentTarget = currentTarget;
            ThemeTokens t = ThemeTokens.FromConfig(cfg);
            string lang = cfg.Lang;

            Title = "SyncFrame Settings";
            Width = 452;
            SizeToContent = SizeToContent.Height;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            Topmost = true;
            ShowInTaskbar = false;
            FontFamily = new FontFamily("Segoe UI, Tahoma");

            StackPanel root = new StackPanel { FlowDirection = AppStrings.Dir(lang) };

            Grid hdr = new Grid { Margin = new Thickness(0, 0, 0, 12) };
            StackPanel left = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            left.Children.Add(new Border { Width = 30, Height = 30, CornerRadius = new CornerRadius(10), Background = ThemeTokens.BrushOf(t.SurfaceHigh), Margin = new Thickness(0, 0, 8, 0), Child = VectorIcons.Create("Settings", 15, t.Primary) });
            left.Children.Add(new TextBlock { Text = AppStrings.Get(lang, "SettingsTitle"), Foreground = ThemeTokens.BrushOf(t.OnSurface), FontSize = 15, FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center });
            hdr.Children.Add(left);

            Button btnClose = UiFactory.CreateIconButton("Close", 11, t.OnErrCont, t.ErrCont, 28);
            btnClose.HorizontalAlignment = HorizontalAlignment.Right;
            btnClose.Click += delegate { SaveAndClose(false); };
            hdr.Children.Add(btnClose);
            root.Children.Add(hdr);

            // Section 1: Theme & Palette
            StackPanel sec1 = new StackPanel();
            sec1.Children.Add(new TextBlock { Text = AppStrings.Get(lang, "SkinLabel"), Foreground = ThemeTokens.BrushOf(t.OnSurfaceVar), FontSize = 10, FontWeight = FontWeights.SemiBold, Margin = new Thickness(2, 0, 2, 5) });

            Grid skinGrid = new Grid();
            skinGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            skinGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(5) });
            skinGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            Button bGlass = UiFactory.CreatePillButton(AppStrings.Get(lang, "SkinGlass"), cfg.Theme == "Glass" ? t.PrimaryCont : "Transparent", cfg.Theme == "Glass" ? t.OnPrimaryCont : t.OnSurfaceVar, 30, 10, 10.6);
            Button bMat = UiFactory.CreatePillButton(AppStrings.Get(lang, "SkinM3"), cfg.Theme == "Material" ? t.Primary : "Transparent", cfg.Theme == "Material" ? t.OnPrimary : t.OnSurfaceVar, 30, 10, 10.6);
            bGlass.Click += delegate { if (_cfg.Theme != "Glass") { _cfg.Theme = "Glass"; SaveAndClose(true); } };
            bMat.Click += delegate { if (_cfg.Theme != "Material") { _cfg.Theme = "Material"; SaveAndClose(true); } };
            Grid.SetColumn(bGlass, 0);
            Grid.SetColumn(bMat, 2);
            skinGrid.Children.Add(bGlass);
            skinGrid.Children.Add(bMat);

            sec1.Children.Add(new Border { Background = ThemeTokens.BrushOf(t.SurfaceLow), CornerRadius = new CornerRadius(12), Padding = new Thickness(3), Margin = new Thickness(0, 0, 0, 10), Child = skinGrid });

            sec1.Children.Add(new TextBlock { Text = AppStrings.Get(lang, "PaletteLabel"), Foreground = ThemeTokens.BrushOf(t.OnSurfaceVar), FontSize = 10, FontWeight = FontWeights.SemiBold, Margin = new Thickness(2, 0, 2, 6) });
            DockPanel palRow = new DockPanel();
            StackPanel palBtns = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(palBtns, Dock.Right);

            Button bWin = UiFactory.CreatePillButton(AppStrings.Get(lang, "WinAccent"), t.SurfaceHigh, t.OnSurface, 26, 10, 9.6);
            bWin.Margin = new Thickness(0, 0, 5, 0);
            bWin.Click += delegate
            {
                string hx = ColorMath.GetWindowsAccentHex();
                if (!string.IsNullOrEmpty(hx)) { _cfg.SeedHex = hx; SaveAndClose(true); }
                else _txtMsg.Text = "Could not read Windows accent color.";
            };
            Button bPh = UiFactory.CreatePillButton(AppStrings.Get(lang, "PhoneAccent"), t.PrimaryCont, t.OnPrimaryCont, 26, 10, 9.6);
            bPh.Click += delegate
            {
                _txtMsg.Text = (lang == "FA") ? "در حال خواندن رنگ Monet گوشی..." : "Reading phone Monet accent...";
                bPh.IsEnabled = false;
                System.Threading.ThreadPool.QueueUserWorkItem(delegate
                {
                    string hx = _profiler != null ? _profiler.GetPhoneMonetAccentHex(_currentTarget) : null;
                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        bPh.IsEnabled = true;
                        if (!string.IsNullOrEmpty(hx)) { _cfg.SeedHex = hx; SaveAndClose(true); }
                        else _txtMsg.Text = (lang == "FA") ? "رنگ Monet گوشی خوانده نشد؛ یکی از رنگ‌های آماده را بزن." : "Phone Monet color unavailable; pick a swatch.";
                    }));
                });
            };
            palBtns.Children.Add(bWin);
            palBtns.Children.Add(bPh);
            palRow.Children.Add(palBtns);

            StackPanel swatches = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            string[] colors = new string[] { "#6750A4", "#2979FF", "#00A859", "#E91E63", "#F59E0B" };
            for (int i = 0; i < colors.Length; i++)
            {
                string cHex = colors[i];
                Button sw = UiFactory.CreatePillButton("", "#FF" + cHex.Substring(1), "#FFFFFFFF", 24, 12, 8);
                sw.Width = 24;
                sw.Padding = new Thickness(0);
                sw.BorderBrush = ThemeTokens.BrushOf("#CCFFFFFF");
                sw.BorderThickness = new Thickness(1.3);
                sw.Margin = new Thickness(0, 0, 6, 0);
                sw.Click += delegate { _cfg.SeedHex = cHex; SaveAndClose(true); };
                swatches.Children.Add(sw);
            }
            palRow.Children.Add(swatches);
            sec1.Children.Add(palRow);

            // Call Answer Route selector (Phone vs PC via Bluetooth HFP)
            StackPanel callSec = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
            callSec.Children.Add(new TextBlock
            {
                Text = (lang == "FA") ? "شیوه پاسخ به تماس ورودی" : "Incoming Call Answer Mode",
                Foreground = ThemeTokens.BrushOf(t.OnSurfaceVar),
                FontSize = 9.4, FontWeight = FontWeights.SemiBold, Margin = new Thickness(2, 0, 0, 5)
            });
            Grid callRow = new Grid();
            callRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            callRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
            callRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            bool callOnPc = string.Equals(cfg.CallAnswerMode, "PC", StringComparison.OrdinalIgnoreCase);
            Button bCallPh = UiFactory.CreatePillButton((lang == "FA") ? "پاسخ روی گوشی" : "Answer on Phone", !callOnPc ? t.Primary : t.SurfaceHigh, !callOnPc ? t.OnPrimary : t.OnSurface, 28, 10, 9.2);
            Button bCallPc = UiFactory.CreatePillButton((lang == "FA") ? "پاسخ روی سیستم (HFP)" : "Answer on PC (HFP)", callOnPc ? t.Primary : t.SurfaceHigh, callOnPc ? t.OnPrimary : t.OnSurface, 28, 10, 9.2);
            bCallPh.Click += delegate
            {
                _cfg.CallAnswerMode = "Phone";
                bCallPh.Background = ThemeTokens.BrushOf(t.Primary); bCallPh.Foreground = ThemeTokens.BrushOf(t.OnPrimary);
                bCallPc.Background = ThemeTokens.BrushOf(t.SurfaceHigh); bCallPc.Foreground = ThemeTokens.BrushOf(t.OnSurface);
                _txtMsg.Text = (lang == "FA") ? "تماس‌ها روی گوشی پاسخ داده می‌شوند." : "Calls will be answered on Phone.";
            };
            bCallPc.Click += delegate
            {
                _cfg.CallAnswerMode = "PC";
                bCallPc.Background = ThemeTokens.BrushOf(t.Primary); bCallPc.Foreground = ThemeTokens.BrushOf(t.OnPrimary);
                bCallPh.Background = ThemeTokens.BrushOf(t.SurfaceHigh); bCallPh.Foreground = ThemeTokens.BrushOf(t.OnSurface);
                _txtMsg.Text = (lang == "FA") ? "تماس‌ها روی سیستم (از طریق بلوتوث HFP) پاسخ داده می‌شوند." : "Calls will route to PC (Bluetooth HFP).";
            };
            Grid.SetColumn(bCallPh, 0); Grid.SetColumn(bCallPc, 2);
            callRow.Children.Add(bCallPh); callRow.Children.Add(bCallPc);
            callSec.Children.Add(callRow);
            sec1.Children.Add(callSec);

            root.Children.Add(new Border
            {
                Background = ThemeTokens.BrushOf(t.SurfaceCont),
                BorderBrush = ThemeTokens.BrushOf(t.WinBorder2),
                BorderThickness = new Thickness(0.85),
                CornerRadius = new CornerRadius(16),
                Padding = new Thickness(12, 10, 12, 10),
                Margin = new Thickness(0, 0, 0, 10),
                Child = sec1
            });

            // Section 2: Toggles
            StackPanel opts = new StackPanel();
            _chkMtk = UiFactory.CreateToggleSwitch(t, AppStrings.Get(lang, "OptMtk"), cfg.MtkAutoFix, true);
            _chkThermal = UiFactory.CreateToggleSwitch(t, AppStrings.Get(lang, "OptThermal"), cfg.ThermalGuard, true);
            _chkIsolatedVd = UiFactory.CreateToggleSwitch(t, AppStrings.Get(lang, "OptIsolatedVd"), cfg.DeskIsolatedVd, true);
            _chkH265 = UiFactory.CreateToggleSwitch(t, AppStrings.Get(lang, "OptH265"), cfg.UseH265, true);
            _chkScreenOff = UiFactory.CreateToggleSwitch(t, AppStrings.Get(lang, "OptScreenOff"), cfg.ScreenOff);
            _chkBorderless = UiFactory.CreateToggleSwitch(t, AppStrings.Get(lang, "OptBorderless"), cfg.Borderless);
            _chkWinNotif = UiFactory.CreateToggleSwitch(t, AppStrings.Get(lang, "OptWinNotif"), cfg.WinNotifBridge, true);
            _chkAutoClip = UiFactory.CreateToggleSwitch(t, AppStrings.Get(lang, "OptAutoClip"), cfg.AutoClipSync, true);
            _chkKillAdb = UiFactory.CreateToggleSwitch(t, AppStrings.Get(lang, "OptKillAdb"), cfg.KillAdbOnExit);
            _chkQuietLog = UiFactory.CreateToggleSwitch(t, AppStrings.Get(lang, "OptQuietLog"), cfg.QuietLog);
            opts.Children.Add(_chkMtk);
            opts.Children.Add(_chkThermal);
            opts.Children.Add(_chkIsolatedVd);
            opts.Children.Add(_chkH265);
            opts.Children.Add(_chkScreenOff);
            opts.Children.Add(_chkBorderless);
            opts.Children.Add(_chkWinNotif);
            opts.Children.Add(_chkAutoClip);
            opts.Children.Add(_chkKillAdb);
            opts.Children.Add(_chkQuietLog);

            ScrollViewer sv = new ScrollViewer { MaxHeight = 270, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = opts };
            root.Children.Add(new Border
            {
                Background = ThemeTokens.BrushOf(t.SurfaceCont),
                BorderBrush = ThemeTokens.BrushOf(t.WinBorder2),
                BorderThickness = new Thickness(0.85),
                CornerRadius = new CornerRadius(16),
                Padding = new Thickness(10, 8, 10, 8),
                Margin = new Thickness(0, 0, 0, 10),
                Child = sv
            });

            _txtMsg = new TextBlock { Foreground = ThemeTokens.BrushOf(t.Primary), FontSize = 9.6, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 6), TextWrapping = TextWrapping.Wrap };
            root.Children.Add(_txtMsg);

            Button btnSave = UiFactory.CreatePillButton("✓  " + AppStrings.Get(lang, "SaveClose"), t.Primary, t.OnPrimary, 36, 12, 11.0);
            btnSave.Click += delegate { SaveAndClose(false); };
            root.Children.Add(btnSave);

            Content = UiFactory.CreateGlassShell(t, new Thickness(18, 16, 18, 16), root);
            GlassWindowHelper.AttachGlass(this, cfg, t.CardRadius);
            Loaded += delegate { LuminaMotion.AnimateStaggeredChildren(opts, 14, 12); };
        }

        private void SaveAndClose(bool themeChanged)
        {
            _cfg.MtkAutoFix = _chkMtk.IsChecked == true;
            _cfg.ThermalGuard = _chkThermal.IsChecked == true;
            _cfg.DeskModeStyle = "Workspace";
            _cfg.DeskIsolatedVd = _chkIsolatedVd.IsChecked == true;
            _cfg.UseH265 = _chkH265.IsChecked == true;
            _cfg.ScreenOff = _chkScreenOff.IsChecked == true;
            _cfg.Borderless = _chkBorderless.IsChecked == true;
            _cfg.WinNotifBridge = _chkWinNotif.IsChecked == true;
            _cfg.AutoClipSync = _chkAutoClip.IsChecked == true;
            _cfg.KillAdbOnExit = _chkKillAdb.IsChecked == true;
            _cfg.QuietLog = _chkQuietLog.IsChecked == true;
            ConfigStore.SaveAtomic(_cfgPath, _cfg);
            ThemeChanged = themeChanged;
            Close();
        }
    }
}
