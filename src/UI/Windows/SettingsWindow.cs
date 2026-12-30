using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using SyncFrame.Core.Device;
using SyncFrame.Core.Models;
using SyncFrame.Core.Native;
using SyncFrame.Services;
using SyncFrame.UI.Theme;

namespace SyncFrame.UI.Windows
{
    public class SettingsWindow : Window
    {
        private readonly AppConfig _cfg;
        private readonly string _cfgPath;
        private readonly DeviceProfiler _profiler;
        private readonly string _currentTarget;
        private readonly ThemeTokens _t;
        private readonly bool _fa;

        private readonly Button[] _tabBtns = new Button[5];
        private readonly StackPanel[] _tabPanes = new StackPanel[5];

        private readonly CheckBox _chkVdDesktop;
        private readonly CheckBox _chkIsolatedVd;
        private readonly CheckBox _chkH265;
        private readonly CheckBox _chkScreenOff;
        private readonly CheckBox _chkBorderless;
        private readonly CheckBox _chkMtk;
        private readonly CheckBox _chkThermal;
        private readonly CheckBox _chkKillAdb;

        private readonly CheckBox _chkMagicInDex;
        private readonly CheckBox _chkMagicVolSlides;
        private readonly Slider _sldMagicSens;
        private readonly TextBlock _txtMagicSens;
        private readonly CheckBox _chkGamepadUhid;

        private readonly CheckBox _chkSensClip;
        private readonly CheckBox _chkOtpAutoClear;
        private readonly CheckBox _chkWinNotif;
        private readonly CheckBox _chkAutoClip;
        private readonly CheckBox _chkQuietLog;
        private readonly CheckBox _chkAutoAppData;
        private readonly CheckBox _chkMediaHotkeys;
        private LaserOverlayWindow _testLaserWin;
        private long _lastGlassNotifyTick = 0;

        private readonly Slider _sldGlassOpacity;
        private readonly TextBlock _txtGlassOpacity;
        private readonly Slider _sldGlassBlur;
        private readonly TextBlock _txtGlassBlur;
        private readonly TextBlock _txtMsg;

        public bool ThemeChanged { get; private set; }

        public SettingsWindow(AppConfig cfg, string cfgPath, DeviceProfiler profiler, string currentTarget)
        {
            _cfg = cfg;
            _cfgPath = cfgPath;
            _profiler = profiler;
            _currentTarget = currentTarget;
            _t = ThemeTokens.FromConfig(cfg);
            string lang = cfg.Lang;
            _fa = (lang == "FA");

            Title = "SyncFrame Settings";
            Width = 536;
            SizeToContent = SizeToContent.Height;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            Topmost = true;
            ShowInTaskbar = false;
            FontFamily = new FontFamily("Segoe UI, Tahoma");

            StackPanel root = new StackPanel { FlowDirection = AppStrings.Dir(lang) };

            Grid hdr = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            StackPanel left = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            left.Children.Add(new Border
            {
                Width = 30, Height = 30, CornerRadius = new CornerRadius(10),
                Background = ThemeTokens.BrushOf(_t.SurfaceHigh), Margin = new Thickness(0, 0, 8, 0),
                Child = VectorIcons.Create("Settings", 15, _t.Primary)
            });
            left.Children.Add(new TextBlock
            {
                Text = AppStrings.Get(lang, "SettingsTitle"),
                Foreground = ThemeTokens.BrushOf(_t.OnSurface),
                FontSize = 15, FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center
            });
            hdr.Children.Add(left);

            Button btnClose = UiFactory.CreateIconButton("Close", 11, _t.OnErrCont, _t.ErrCont, 28);
            btnClose.HorizontalAlignment = HorizontalAlignment.Right;
            btnClose.Click += delegate { SaveAndClose(false); };
            hdr.Children.Add(btnClose);
            root.Children.Add(hdr);

            string[] tabLabels = _fa
                ? new string[] { "عمومی", "اتصال و DeX", "صدا و تماس", "موس و ورودی", "امنیت" }
                : new string[] { "General", "DeX & Link", "Audio & Call", "Magic Input", "Security" };

            Grid tabGrid = new Grid();
            for (int i = 0; i < 5; i++)
            {
                tabGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                if (i < 4) tabGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(4) });
                int tabIdx = i;
                Button tb = UiFactory.CreatePillButton(tabLabels[i], i == 0 ? _t.Primary : "Transparent", i == 0 ? _t.OnPrimary : _t.OnSurfaceVar, 28, 9, 9.2);
                tb.Padding = new Thickness(4, 0, 4, 0);
                tb.Click += delegate { SelectTab(tabIdx); };
                Grid.SetColumn(tb, i * 2);
                _tabBtns[i] = tb;
                tabGrid.Children.Add(tb);
            }
            root.Children.Add(new Border
            {
                Background = ThemeTokens.BrushOf(_t.SurfaceLow),
                BorderBrush = ThemeTokens.BrushOf(_t.WinBorder2),
                BorderThickness = new Thickness(0.8),
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(3),
                Margin = new Thickness(0, 0, 0, 10),
                Child = tabGrid
            });

            // TAB 0: General & Appearance
            StackPanel pGen = new StackPanel();
            pGen.Children.Add(new TextBlock { Text = AppStrings.Get(lang, "SkinLabel"), Foreground = ThemeTokens.BrushOf(_t.OnSurfaceVar), FontSize = 9.8, FontWeight = FontWeights.SemiBold, Margin = new Thickness(2, 0, 2, 5) });

            Grid skinGrid = new Grid();
            skinGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            skinGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
            skinGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            Button bGlass = UiFactory.CreatePillButton(AppStrings.Get(lang, "SkinGlass"), cfg.Theme == "Glass" ? _t.PrimaryCont : _t.SurfaceHigh, cfg.Theme == "Glass" ? _t.OnPrimaryCont : _t.OnSurfaceVar, 30, 10, 10.0);
            Button bMat = UiFactory.CreatePillButton(AppStrings.Get(lang, "SkinM3"), cfg.Theme == "Material" ? _t.Primary : _t.SurfaceHigh, cfg.Theme == "Material" ? _t.OnPrimary : _t.OnSurfaceVar, 30, 10, 10.0);
            bGlass.Click += delegate { if (_cfg.Theme != "Glass") { _cfg.Theme = "Glass"; SaveAndClose(true); } };
            bMat.Click += delegate { if (_cfg.Theme != "Material") { _cfg.Theme = "Material"; SaveAndClose(true); } };
            Grid.SetColumn(bGlass, 0); Grid.SetColumn(bMat, 2);
            skinGrid.Children.Add(bGlass); skinGrid.Children.Add(bMat);
            pGen.Children.Add(skinGrid);

            pGen.Children.Add(new TextBlock { Text = AppStrings.Get(lang, "PaletteLabel"), Foreground = ThemeTokens.BrushOf(_t.OnSurfaceVar), FontSize = 9.8, FontWeight = FontWeights.SemiBold, Margin = new Thickness(2, 10, 2, 6) });
            DockPanel palRow = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
            StackPanel palBtns = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(palBtns, Dock.Right);

            Button bWin = UiFactory.CreatePillButton(AppStrings.Get(lang, "WinAccent"), _t.SurfaceHigh, _t.OnSurface, 26, 9, 9.2);
            bWin.Margin = new Thickness(0, 0, 5, 0);
            bWin.Click += delegate
            {
                string hx = ColorMath.GetWindowsAccentHex();
                if (!string.IsNullOrEmpty(hx)) { _cfg.SeedHex = hx; SaveAndClose(true); }
                else _txtMsg.Text = _fa ? "رنگ ویندوز در دسترس نبود." : "Windows accent unavailable.";
            };
            Button bPh = UiFactory.CreatePillButton(AppStrings.Get(lang, "PhoneMonet"), _t.PrimaryCont, _t.OnPrimaryCont, 26, 9, 9.2);
            bPh.Click += delegate
            {
                _txtMsg.Text = _fa ? "در حال خواندن رنگ Monet گوشی..." : "Reading phone Monet accent...";
                bPh.IsEnabled = false;
                System.Threading.ThreadPool.QueueUserWorkItem(delegate
                {
                    string hx = _profiler != null ? _profiler.GetPhoneMonetAccentHex(_currentTarget) : null;
                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        bPh.IsEnabled = true;
                        if (!string.IsNullOrEmpty(hx)) { _cfg.SeedHex = hx; SaveAndClose(true); }
                        else _txtMsg.Text = _fa ? "رنگ Monet گوشی خوانده نشد؛ یکی از رنگ‌های آماده را بزن." : "Phone Monet color unavailable; pick a swatch.";
                    }));
                });
            };
            palBtns.Children.Add(bWin); palBtns.Children.Add(bPh);
            palRow.Children.Add(palBtns);

            StackPanel swatches = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            string[] colors = new string[] { "#6750A4", "#2979FF", "#00A859", "#E91E63", "#F59E0B" };
            for (int i = 0; i < colors.Length; i++)
            {
                string cHex = colors[i];
                Button sw = UiFactory.CreatePillButton("", "#FF" + cHex.Substring(1), "#FFFFFFFF", 24, 12, 8);
                sw.Width = 24; sw.Padding = new Thickness(0);
                sw.BorderBrush = ThemeTokens.BrushOf("#CCFFFFFF");
                sw.BorderThickness = new Thickness(1.3);
                sw.Margin = new Thickness(0, 0, 6, 0);
                sw.Click += delegate { _cfg.SeedHex = cHex; SaveAndClose(true); };
                swatches.Children.Add(sw);
            }
            palRow.Children.Add(swatches);
            pGen.Children.Add(palRow);

            pGen.Children.Add(new TextBlock
            {
                Text = _fa ? "نوع متریال شیشه‌ای پنجره‌ها (فراستی گلس)" : "Glass Backdrop Material (Windows DWM)",
                Foreground = ThemeTokens.BrushOf(_t.OnSurfaceVar), FontSize = 9.2, FontWeight = FontWeights.SemiBold, Margin = new Thickness(2, 0, 2, 4)
            });
            Grid gsGrid = new Grid { Margin = new Thickness(0, 0, 0, 7) };
            string[] gsKeys = new string[] { "Acrylic", "Blur", "Crystal", "Mica" };
            string[] gsLbls = _fa ? new string[] { "آکریلیک", "بلور", "کریستال", "میکا" } : new string[] { "Acrylic", "Blur", "Crystal", "Mica" };
            Button[] gsBtns = new Button[4];
            for (int gi = 0; gi < 4; gi++)
            {
                gsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                if (gi < 3) gsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(4) });
                int capIdx = gi;
                bool isSel = string.Equals(cfg.GlassBackdropStyle, gsKeys[gi], StringComparison.OrdinalIgnoreCase);
                Button gb = UiFactory.CreatePillButton(gsLbls[gi], isSel ? _t.Primary : _t.SurfaceHigh, isSel ? _t.OnPrimary : _t.OnSurface, 26, 9, 8.8);
                gb.Padding = new Thickness(4, 0, 4, 0);
                string[] gsTips = _fa
                    ? new string[] { "آکریلیک: شیشه مات مدرن با بلور نرم (پیشنهادی)", "بلور: محوشدگی کلاسیک ویندوز", "کریستال: شیشه شفاف‌تر با بلور خوانا", "میکا: شیشه مات مدرن هم‌رنگ تم ویندوز ۱۱" }
                    : new string[] { "Acrylic: Frosted glass blur + tint (Recommended)", "Blur: Classic Windows blur-behind", "Crystal: Clearer frosted glass with readable blur", "Mica: Frosted matte glass tinted with Windows 11 accent" };
                gb.ToolTip = gsTips[gi];
                gb.Click += delegate
                {
                    _cfg.GlassBackdropStyle = gsKeys[capIdx];
                    ConfigSyncManifest.MarkKeyUpdated(_cfg, "GlassBackdropStyle");
                    for (int k = 0; k < 4; k++)
                    {
                        bool on = (k == capIdx);
                        gsBtns[k].Background = ThemeTokens.BrushOf(on ? _t.Primary : _t.SurfaceHigh);
                        gsBtns[k].Foreground = ThemeTokens.BrushOf(on ? _t.OnPrimary : _t.OnSurface);
                    }
                    GlassWindowHelper.NotifyGlassAppearanceChanged();
                    _txtMsg.Text = (_fa ? "متریال شیشه: " : "Glass Material: ") + gsLbls[capIdx];
                };
                gsBtns[gi] = gb;
                Grid.SetColumn(gb, gi * 2);
                gsGrid.Children.Add(gb);
            }
            pGen.Children.Add(gsGrid);

            DockPanel opHdr = new DockPanel { Margin = new Thickness(2, 2, 2, 2) };
            _txtGlassOpacity = new TextBlock { Text = Math.Round(cfg.DexGlassOpacity * 100.0) + "%", Foreground = ThemeTokens.BrushOf(_t.Primary), FontSize = 9.0, FontWeight = FontWeights.Bold };
            DockPanel.SetDock(_txtGlassOpacity, Dock.Right);
            opHdr.Children.Add(_txtGlassOpacity);
            opHdr.Children.Add(new TextBlock { Text = _fa ? "میزان مات شدن و شیشه‌ای بودن (فراستی گلس)" : "Frosty Glass Opacity (Clear ↔ Matte)", Foreground = ThemeTokens.BrushOf(_t.OnSurfaceVar), FontSize = 9.2 });
            pGen.Children.Add(opHdr);

            _sldGlassOpacity = new Slider { Minimum = 0.15, Maximum = 1.0, Value = cfg.DexGlassOpacity, Style = UiFactory.BuildSlimSliderStyle(_t), Margin = new Thickness(2, 0, 2, 6) };
            _sldGlassOpacity.ValueChanged += delegate
            {
                _cfg.DexGlassOpacity = Math.Round(_sldGlassOpacity.Value, 2);
                _txtGlassOpacity.Text = Math.Round(_cfg.DexGlassOpacity * 100.0) + "%";
                ConfigSyncManifest.MarkKeyUpdated(_cfg, "DexGlassOpacity");
                long nowTick = Environment.TickCount;
                if (Math.Abs(nowTick - _lastGlassNotifyTick) >= 35)
                {
                    _lastGlassNotifyTick = nowTick;
                    GlassWindowHelper.NotifyGlassAppearanceChanged();
                }
            };
            _sldGlassOpacity.PreviewMouseLeftButtonUp += delegate { GlassWindowHelper.NotifyGlassAppearanceChanged(); };
            _sldGlassOpacity.LostMouseCapture += delegate { GlassWindowHelper.NotifyGlassAppearanceChanged(); };
            pGen.Children.Add(_sldGlassOpacity);

            DockPanel blHdr = new DockPanel { Margin = new Thickness(2, 0, 2, 2) };
            _txtGlassBlur = new TextBlock { Text = cfg.DexGlassBlurRadius + "px", Foreground = ThemeTokens.BrushOf(_t.Primary), FontSize = 9.0, FontWeight = FontWeights.Bold };
            DockPanel.SetDock(_txtGlassBlur, Dock.Right);
            blHdr.Children.Add(_txtGlassBlur);
            blHdr.Children.Add(new TextBlock { Text = _fa ? "شدت بلور پس‌زمینه پنل‌های DeX (0..36px)" : "DeX Sheet Backdrop Blur Strength (0..36px)", Foreground = ThemeTokens.BrushOf(_t.OnSurfaceVar), FontSize = 9.2 });
            pGen.Children.Add(blHdr);

            _sldGlassBlur = new Slider { Minimum = 0, Maximum = 36, Value = cfg.DexGlassBlurRadius, IsSnapToTickEnabled = true, TickFrequency = 2, Style = UiFactory.BuildSlimSliderStyle(_t), Margin = new Thickness(2, 0, 2, 10) };
            _sldGlassBlur.ValueChanged += delegate
            {
                _cfg.DexGlassBlurRadius = (int)Math.Round(_sldGlassBlur.Value);
                _txtGlassBlur.Text = _cfg.DexGlassBlurRadius + "px";
                ConfigSyncManifest.MarkKeyUpdated(_cfg, "DexGlassBlurRadius");
                long nowTick = Environment.TickCount;
                if (Math.Abs(nowTick - _lastGlassNotifyTick) >= 35)
                {
                    _lastGlassNotifyTick = nowTick;
                    GlassWindowHelper.NotifyGlassAppearanceChanged();
                }
            };
            _sldGlassBlur.PreviewMouseLeftButtonUp += delegate { GlassWindowHelper.NotifyGlassAppearanceChanged(); };
            _sldGlassBlur.LostMouseCapture += delegate { GlassWindowHelper.NotifyGlassAppearanceChanged(); };
            pGen.Children.Add(_sldGlassBlur);

            // Received Shared Files Save Location Picker (Default: Windows Downloads!)
            pGen.Children.Add(new TextBlock
            {
                Text = _fa ? "محل ذخیره فایل‌های دریافتی از گوشی (پیش‌فرض: SyncFrameData\\downloads)" : "Phone-to-PC Shared Files Folder (Default: SyncFrameData\\downloads)",
                Foreground = ThemeTokens.BrushOf(_t.OnSurfaceVar), FontSize = 9.2, FontWeight = FontWeights.SemiBold, Margin = new Thickness(2, 2, 2, 4)
            });
            Grid saveDirRow = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            saveDirRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            saveDirRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(5) });
            saveDirRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            saveDirRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(5) });
            saveDirRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            TextBlock txtSaveDir = new TextBlock
            {
                Text = string.IsNullOrWhiteSpace(cfg.SharedFilesSaveFolder) ? UserDataPaths.GetDefaultDownloadsDir() : cfg.SharedFilesSaveFolder,
                Foreground = ThemeTokens.BrushOf(_t.OnSurface), FontSize = 8.9,
                VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis
            };
            Border saveDirBox = new Border
            {
                Background = ThemeTokens.BrushOf(_t.SurfaceLow), BorderBrush = ThemeTokens.BrushOf(_t.WinBorder2),
                BorderThickness = new Thickness(0.8), CornerRadius = new CornerRadius(9),
                Padding = new Thickness(8, 5, 8, 5), Child = txtSaveDir
            };
            Button bPickDir = UiFactory.CreatePillButton(_fa ? "انتخاب..." : "Browse...", _t.PrimaryCont, _t.OnPrimaryCont, 26, 9, 8.6);
            bPickDir.Padding = new Thickness(9, 0, 9, 0);
            bPickDir.Click += delegate
            {
                try
                {
                    using (System.Windows.Forms.FolderBrowserDialog fbd = new System.Windows.Forms.FolderBrowserDialog())
                    {
                        fbd.Description = _fa ? "انتخاب پوشه ذخیره فایل‌های دریافتی از گوشی" : "Select folder to save files shared from phone";
                        fbd.SelectedPath = string.IsNullOrWhiteSpace(_cfg.SharedFilesSaveFolder) ? UserDataPaths.GetDefaultDownloadsDir() : _cfg.SharedFilesSaveFolder;
                        if (fbd.ShowDialog() == System.Windows.Forms.DialogResult.OK && !string.IsNullOrWhiteSpace(fbd.SelectedPath))
                        {
                            _cfg.SharedFilesSaveFolder = fbd.SelectedPath;
                            txtSaveDir.Text = fbd.SelectedPath;
                            CompanionBridgeService.ConfigureReceiveSaveFolder(_cfg.SharedFilesSaveFolder);
                            _txtMsg.Text = _fa ? "محل ذخیره فایل‌های دریافتی تغییر کرد." : "Shared files save folder updated.";
                        }
                    }
                }
                catch { }
            };
            Button bResetDir = UiFactory.CreatePillButton(_fa ? "پیش‌فرض" : "Default", _t.SurfaceHigh, _t.OnSurfaceVar, 26, 9, 8.4);
            bResetDir.Padding = new Thickness(8, 0, 8, 0);
            bResetDir.Click += delegate
            {
                _cfg.SharedFilesSaveFolder = "";
                txtSaveDir.Text = UserDataPaths.GetDefaultDownloadsDir();
                CompanionBridgeService.ConfigureReceiveSaveFolder("");
                _txtMsg.Text = _fa ? "محل ذخیره به پوشه Downloads ویندوز بازگشت." : "Reset to Windows Downloads folder.";
            };
            Grid.SetColumn(saveDirBox, 0); Grid.SetColumn(bPickDir, 2); Grid.SetColumn(bResetDir, 4);
            saveDirRow.Children.Add(saveDirBox); saveDirRow.Children.Add(bPickDir); saveDirRow.Children.Add(bResetDir);
            pGen.Children.Add(saveDirRow);

            Action<string, Func<string>, Action<string>, Func<string>> addCustomFolderRow = delegate(string caption, Func<string> getVal, Action<string> setVal, Func<string> getDef)
            {
                pGen.Children.Add(new TextBlock { Text = caption, Foreground = ThemeTokens.BrushOf(_t.OnSurfaceVar), FontSize = 9.0, FontWeight = FontWeights.SemiBold, Margin = new Thickness(2, 0, 2, 3) });
                Grid row = new Grid { Margin = new Thickness(0, 0, 0, 8) };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(5) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(5) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                TextBlock txtP = new TextBlock { Text = string.IsNullOrWhiteSpace(getVal()) ? getDef() : getVal(), Foreground = ThemeTokens.BrushOf(_t.OnSurface), FontSize = 8.7, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
                Border boxP = new Border { Background = ThemeTokens.BrushOf(_t.SurfaceLow), BorderBrush = ThemeTokens.BrushOf(_t.WinBorder2), BorderThickness = new Thickness(0.8), CornerRadius = new CornerRadius(9), Padding = new Thickness(8, 4, 8, 4), Child = txtP };
                Button bBr = UiFactory.CreatePillButton(_fa ? "انتخاب..." : "Browse...", _t.PrimaryCont, _t.OnPrimaryCont, 25, 9, 8.4);
                bBr.Padding = new Thickness(9, 0, 9, 0);
                bBr.Click += delegate
                {
                    try
                    {
                        using (System.Windows.Forms.FolderBrowserDialog fbd = new System.Windows.Forms.FolderBrowserDialog())
                        {
                            fbd.SelectedPath = string.IsNullOrWhiteSpace(getVal()) ? getDef() : getVal();
                            if (fbd.ShowDialog() == System.Windows.Forms.DialogResult.OK && !string.IsNullOrWhiteSpace(fbd.SelectedPath))
                            {
                                setVal(fbd.SelectedPath);
                                txtP.Text = fbd.SelectedPath;
                                CompanionBridgeService.ConfigureReceiveSaveFolders(_cfg.SharedFilesSaveFolder, _cfg.ScansSaveFolder);
                            }
                        }
                    }
                    catch { }
                };
                Button bRs = UiFactory.CreatePillButton(_fa ? "پیش‌فرض" : "Default", _t.SurfaceHigh, _t.OnSurfaceVar, 25, 9, 8.2);
                bRs.Padding = new Thickness(8, 0, 8, 0);
                bRs.Click += delegate { setVal(""); txtP.Text = getDef(); CompanionBridgeService.ConfigureReceiveSaveFolders(_cfg.SharedFilesSaveFolder, _cfg.ScansSaveFolder); };
                Grid.SetColumn(boxP, 0); Grid.SetColumn(bBr, 2); Grid.SetColumn(bRs, 4);
                row.Children.Add(boxP); row.Children.Add(bBr); row.Children.Add(bRs);
                pGen.Children.Add(row);
            };

            addCustomFolderRow(
                _fa ? "پوشه ذخیره اسکن اسناد (پیش‌فرض: SyncFrameData\\scans)" : "Scanned Documents Folder (Default: SyncFrameData\\scans)",
                delegate { return _cfg.ScansSaveFolder; },
                delegate(string v) { _cfg.ScansSaveFolder = v; },
                delegate { return UserDataPaths.GetDefaultScansDir(); });

            addCustomFolderRow(
                _fa ? "پوشه کش صوتی آفلاین (پیش‌فرض: SyncFrameData\\audio_cache)" : "Offline Audio Cache Folder (Default: SyncFrameData\\audio_cache)",
                delegate { return _cfg.AudioCacheFolder; },
                delegate(string v) { _cfg.AudioCacheFolder = v; },
                delegate { return UserDataPaths.GetDefaultAudioCacheDir(); });

            _chkAutoAppData = UiFactory.CreateToggleSwitch(_t, _fa ? "پشتیبان‌گیری خودکار تنظیمات، چیدمان و اتصال‌ها در AppData" : "Auto-Backup Settings, Connections & Layouts to AppData", cfg.AutoBackupToAppData, true);
            _chkAutoAppData.Margin = new Thickness(0, 2, 0, 5);
            pGen.Children.Add(_chkAutoAppData);

            Grid appDataRow = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            appDataRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            appDataRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
            appDataRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            Button bBackupNow = UiFactory.CreatePillButton(_fa ? "ذخیره فوری در AppData" : "Backup to AppData Now", _t.SurfaceHigh, _t.OnSurface, 27, 9, 8.6);
            bBackupNow.Click += delegate
            {
                ConfigStore.SaveAtomic(_cfgPath, _cfg);
                bool ok = UserDataPaths.BackupConfigToAppData(_cfgPath);
                _txtMsg.Text = ok ? (_fa ? "✓ تنظیمات و چیدمان در AppData ذخیره شد." : "✓ Backed up settings & layout to AppData.") : (_fa ? "خطا در ذخیره AppData." : "AppData backup failed.");
            };
            Button bRestoreAppData = UiFactory.CreatePillButton(_fa ? "بازگردانی تنظیمات از AppData" : "Load / Restore from AppData", _t.PrimaryCont, _t.OnPrimaryCont, 27, 9, 8.6);
            bRestoreAppData.Click += delegate
            {
                string src;
                if (UserDataPaths.RestoreConfigFromAppData(_cfgPath, out src))
                {
                    AppConfig reloaded = ConfigStore.Load(_cfgPath);
                    if (reloaded != null)
                    {
                        _cfg.Lang = reloaded.Lang; _cfg.Theme = reloaded.Theme; _cfg.SeedHex = reloaded.SeedHex;
                        _cfg.History = reloaded.History; _cfg.PinnedApps = reloaded.PinnedApps;
                        _cfg.DexDesktopItems = reloaded.DexDesktopItems; _cfg.DexWidgets = reloaded.DexWidgets;
                        _cfg.DexWallpaper = reloaded.DexWallpaper;
                        _cfg.MonitorCalibrationProfiles = reloaded.MonitorCalibrationProfiles;
                        _cfg.SharedFilesSaveFolder = reloaded.SharedFilesSaveFolder;
                        _cfg.ScansSaveFolder = reloaded.ScansSaveFolder;
                        _cfg.AudioCacheFolder = reloaded.AudioCacheFolder;
                    }
                    ThemeChanged = true;
                    _txtMsg.Text = _fa ? "✓ تنظیمات از AppData بازیابی شد! در حال بارگذاری مجدد..." : "✓ Restored settings from AppData! Reloading...";
                    Close();
                }
                else
                {
                    _txtMsg.Text = _fa ? "فایل پشتیبانی در AppData یافت نشد." : "No saved backup found in AppData.";
                }
            };
            Grid.SetColumn(bBackupNow, 0); Grid.SetColumn(bRestoreAppData, 2);
            appDataRow.Children.Add(bBackupNow); appDataRow.Children.Add(bRestoreAppData);
            pGen.Children.Add(appDataRow);

            StackPanel aboutSp = new StackPanel();
            aboutSp.Children.Add(new TextBlock
            {
                Text = _fa ? "درباره SyncFrame و حق امتیاز" : "About SyncFrame & Licensing",
                Foreground = ThemeTokens.BrushOf(_t.Primary), FontSize = 10.0, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 3)
            });
            aboutSp.Children.Add(new TextBlock
            {
                Text = _fa
                    ? "SyncFrame v0.5.1 • لایسنس دوگانه: GNU AGPLv3 (منبع‌باز با الزام حفظ نام سازنده) یا مجوز تجاری اختصاصی.\nهرگونه بازنشر یا استفاده از نام و لوگوی SyncFrame و Lumina بدون تایید کتبی ممنوع است (NOTICE و TRADEMARK.md)."
                    : "SyncFrame v0.5.1 • Dual License: GNU AGPLv3 (mandatory attribution & source disclosure) or Commercial License.\nRedistributing forks under SyncFrame / Lumina names or logos without written permission is prohibited (see NOTICE & TRADEMARK.md).",
                Foreground = ThemeTokens.BrushOf(_t.OnSurfaceVar), FontSize = 8.9, TextWrapping = TextWrapping.Wrap, LineHeight = 15
            });
            pGen.Children.Add(new Border
            {
                Background = ThemeTokens.BrushOf(_t.SurfaceLow),
                BorderBrush = ThemeTokens.BrushOf(_t.WinBorder2),
                BorderThickness = new Thickness(0.8),
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(10, 8, 10, 8),
                Child = aboutSp
            });
            _tabPanes[0] = pGen;

            // TAB 1: Connection & DeX
            StackPanel pDex = new StackPanel { Visibility = Visibility.Collapsed };
            string scVerStr = (_profiler != null) ? (_profiler.DetectScrcpyCapabilities(false).Version ?? "N/A") : "N/A";
            pDex.Children.Add(new Border
            {
                Background = ThemeTokens.BrushOf(_t.SurfaceLow),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(9, 5, 9, 5),
                Margin = new Thickness(0, 0, 0, 6),
                Child = new TextBlock
                {
                    Text = (_fa ? "موتور استریم فعال: scrcpy v" : "Active Streaming Core: scrcpy v") + scVerStr,
                    Foreground = ThemeTokens.BrushOf(_t.OkGreen),
                    FontSize = 9.2, FontWeight = FontWeights.Bold
                }
            });
            _chkVdDesktop = UiFactory.CreateToggleSwitch(_t, _fa ? "حالت دسکتاپ بومی اندروید (scrcpy 5.2 --vd-desktop-mode)" : "Native Android Desktop Mode (scrcpy 5.2 --vd-desktop-mode)", cfg.DeskVdDesktopMode, true);
            _chkIsolatedVd = UiFactory.CreateToggleSwitch(_t, AppStrings.Get(lang, "OptIsolatedVd"), cfg.DeskIsolatedVd, true);
            _chkH265 = UiFactory.CreateToggleSwitch(_t, AppStrings.Get(lang, "OptH265"), cfg.UseH265, true);
            _chkScreenOff = UiFactory.CreateToggleSwitch(_t, AppStrings.Get(lang, "OptScreenOff"), cfg.ScreenOff);
            _chkBorderless = UiFactory.CreateToggleSwitch(_t, AppStrings.Get(lang, "OptBorderless"), cfg.Borderless);
            _chkMtk = UiFactory.CreateToggleSwitch(_t, AppStrings.Get(lang, "OptMtk"), cfg.MtkAutoFix, true);
            _chkThermal = UiFactory.CreateToggleSwitch(_t, AppStrings.Get(lang, "OptThermal"), cfg.ThermalGuard, true);
            _chkKillAdb = UiFactory.CreateToggleSwitch(_t, AppStrings.Get(lang, "OptKillAdb"), cfg.KillAdbOnExit);
            pDex.Children.Add(_chkVdDesktop);
            pDex.Children.Add(_chkIsolatedVd);
            pDex.Children.Add(_chkH265);
            pDex.Children.Add(_chkScreenOff);
            pDex.Children.Add(_chkBorderless);
            pDex.Children.Add(_chkMtk);
            pDex.Children.Add(_chkThermal);
            pDex.Children.Add(_chkKillAdb);
            _tabPanes[1] = pDex;

            // TAB 2: Audio & Calls
            StackPanel pAud = new StackPanel { Visibility = Visibility.Collapsed };
            pAud.Children.Add(new TextBlock { Text = _fa ? "مسیر پیش‌فرض پخش صدا" : "Default Audio Output Route", Foreground = ThemeTokens.BrushOf(_t.OnSurfaceVar), FontSize = 9.6, FontWeight = FontWeights.SemiBold, Margin = new Thickness(2, 0, 0, 6) });
            Grid audRow = new Grid { Margin = new Thickness(0, 0, 0, 12) };
            string[] audKeys = new string[] { "PC", "Phone", "Both" };
            string[] audLbls = _fa ? new string[] { "کامپیوتر", "گوشی", "هر دو" } : new string[] { "PC Audio", "Phone", "Both" };
            Button[] audBtns = new Button[3];
            for (int i = 0; i < 3; i++)
            {
                audRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                if (i < 2) audRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
                int idx = i;
                bool active = string.Equals(_cfg.AudioRoute, audKeys[i], StringComparison.OrdinalIgnoreCase);
                Button ba = UiFactory.CreatePillButton(audLbls[i], active ? _t.Primary : _t.SurfaceHigh, active ? _t.OnPrimary : _t.OnSurface, 30, 10, 9.6);
                ba.Click += delegate
                {
                    _cfg.AudioRoute = audKeys[idx];
                    for (int k = 0; k < 3; k++)
                    {
                        bool on = (k == idx);
                        audBtns[k].Background = ThemeTokens.BrushOf(on ? _t.Primary : _t.SurfaceHigh);
                        audBtns[k].Foreground = ThemeTokens.BrushOf(on ? _t.OnPrimary : _t.OnSurface);
                    }
                    _txtMsg.Text = (_fa ? "مسیر صدا: " : "Audio Route: ") + audLbls[idx];
                };
                audBtns[i] = ba;
                Grid.SetColumn(ba, i * 2);
                audRow.Children.Add(ba);
            }
            pAud.Children.Add(audRow);

            pAud.Children.Add(new TextBlock { Text = _fa ? "شیوه پاسخ به تماس ورودی" : "Incoming Call Answer Mode", Foreground = ThemeTokens.BrushOf(_t.OnSurfaceVar), FontSize = 9.6, FontWeight = FontWeights.SemiBold, Margin = new Thickness(2, 0, 0, 6) });
            Grid callRow = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            callRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            callRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
            callRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            bool callOnPc = string.Equals(cfg.CallAnswerMode, "PC", StringComparison.OrdinalIgnoreCase);
            Button bCallPh = UiFactory.CreatePillButton(_fa ? "پاسخ روی گوشی" : "Answer on Phone", !callOnPc ? _t.Primary : _t.SurfaceHigh, !callOnPc ? _t.OnPrimary : _t.OnSurface, 30, 10, 9.4);
            Button bCallPc = UiFactory.CreatePillButton(_fa ? "پاسخ روی سیستم (HFP)" : "Answer on PC (HFP)", callOnPc ? _t.Primary : _t.SurfaceHigh, callOnPc ? _t.OnPrimary : _t.OnSurface, 30, 10, 9.4);
            bCallPh.Click += delegate
            {
                _cfg.CallAnswerMode = "Phone";
                bCallPh.Background = ThemeTokens.BrushOf(_t.Primary); bCallPh.Foreground = ThemeTokens.BrushOf(_t.OnPrimary);
                bCallPc.Background = ThemeTokens.BrushOf(_t.SurfaceHigh); bCallPc.Foreground = ThemeTokens.BrushOf(_t.OnSurface);
                _txtMsg.Text = _fa ? "تماس‌ها روی گوشی پاسخ داده می‌شوند." : "Calls will be answered on Phone.";
            };
            bCallPc.Click += delegate
            {
                _cfg.CallAnswerMode = "PC";
                bCallPc.Background = ThemeTokens.BrushOf(_t.Primary); bCallPc.Foreground = ThemeTokens.BrushOf(_t.OnPrimary);
                bCallPh.Background = ThemeTokens.BrushOf(_t.SurfaceHigh); bCallPh.Foreground = ThemeTokens.BrushOf(_t.OnSurface);
                _txtMsg.Text = _fa ? "تماس‌ها روی سیستم (از طریق بلوتوث HFP) پاسخ داده می‌شوند." : "Calls will route to PC (Bluetooth HFP).";
            };
            Grid.SetColumn(bCallPh, 0); Grid.SetColumn(bCallPc, 2);
            callRow.Children.Add(bCallPh); callRow.Children.Add(bCallPc);
            pAud.Children.Add(callRow);

            Button bBtOpen = UiFactory.CreatePillButton(_fa ? "باز کردن تنظیمات بلوتوث ویندوز (HFP) ↗" : "Open Windows Bluetooth Settings (HFP) ↗", _t.PrimaryCont, _t.OnPrimaryCont, 30, 10, 9.4);
            bBtOpen.Click += delegate { CallRoutingService.OpenWindowsBluetoothSettings(); };
            pAud.Children.Add(bBtOpen);
            _chkMediaHotkeys = UiFactory.CreateToggleSwitch(_t, _fa ? "کنترل موزیک با کلیدهای میانبر کیبورد (Play / Pause / Next / Prev)" : "Control Music with Hardware Media Keys (Play / Pause / Next / Prev)", cfg.EnableMediaHotkeys, true);
            _chkMediaHotkeys.Margin = new Thickness(0, 8, 0, 0);
            pAud.Children.Add(_chkMediaHotkeys);
            _tabPanes[2] = pAud;

            // TAB 3: Magic Mouse & Input
            StackPanel pInp = new StackPanel { Visibility = Visibility.Collapsed };
            _chkMagicInDex = UiFactory.CreateToggleSwitch(_t, _fa ? "فعال‌سازی موس جادویی و پرزنتر در حالت DeX (اختیاری)" : "Enable Magic Mouse & Presenter inside DeX (Optional)", cfg.MagicInputInDex, true);
            _chkMagicVolSlides = UiFactory.CreateToggleSwitch(_t, _fa ? "تغییر اسلاید ارائه با دکمه‌های ولوم گوشی" : "Use Phone Volume Keys for Next/Previous Slide", cfg.MagicVolumeSlides, true);
            _chkGamepadUhid = UiFactory.CreateToggleSwitch(_t, _fa ? "حالت گیمینگ: دسته بازی UHID (--gamepad=uhid)" : "Gaming Mode: PC Gamepad UHID (--gamepad=uhid)", cfg.GamingGamepadUhid, true);
            pInp.Children.Add(_chkMagicInDex);
            pInp.Children.Add(_chkMagicVolSlides);

            DockPanel sensHdr = new DockPanel { Margin = new Thickness(4, 6, 4, 3) };
            _txtMagicSens = new TextBlock { Text = string.Format("{0:0.0}x", cfg.MagicSensitivity), Foreground = ThemeTokens.BrushOf(_t.Primary), FontSize = 9.4, FontWeight = FontWeights.Bold };
            DockPanel.SetDock(_txtMagicSens, Dock.Right);
            sensHdr.Children.Add(_txtMagicSens);
            sensHdr.Children.Add(new TextBlock { Text = _fa ? "حساسیت موس جادویی / ژیروسکوپ" : "Magic Mouse / Gyroscope Sensitivity", Foreground = ThemeTokens.BrushOf(_t.OnSurfaceVar), FontSize = 9.4 });
            pInp.Children.Add(sensHdr);

            _sldMagicSens = new Slider { Minimum = 0.4, Maximum = 2.5, Value = cfg.MagicSensitivity, Style = UiFactory.BuildSlimSliderStyle(_t), Margin = new Thickness(4, 0, 4, 8) };
            _sldMagicSens.ValueChanged += delegate
            {
                _cfg.MagicSensitivity = Math.Round(_sldMagicSens.Value, 1);
                _txtMagicSens.Text = string.Format("{0:0.0}x", _cfg.MagicSensitivity);
            };
            pInp.Children.Add(_sldMagicSens);

            pInp.Children.Add(new TextBlock { Text = _fa ? "رنگ لیزر پوینتر پرزنتر" : "Presenter Laser Pointer Color", Foreground = ThemeTokens.BrushOf(_t.OnSurfaceVar), FontSize = 9.4, FontWeight = FontWeights.SemiBold, Margin = new Thickness(4, 2, 0, 5) });
            StackPanel laserRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(4, 0, 0, 8) };
            string[] lColors = new string[] { "#FFEF4444", "#FF38BDF8", "#FF22C55E", "#FFF59E0B", "#FFA855F7" };
            for (int i = 0; i < lColors.Length; i++)
            {
                string lc = lColors[i];
                Button lb = UiFactory.CreatePillButton("", lc, "#FFFFFFFF", 24, 12, 8);
                lb.Width = 24; lb.Padding = new Thickness(0); lb.Margin = new Thickness(0, 0, 7, 0);
                lb.BorderBrush = ThemeTokens.BrushOf(string.Equals(cfg.MagicLaserColor, lc, StringComparison.OrdinalIgnoreCase) ? "#FFFFFFFF" : "#44FFFFFF");
                lb.BorderThickness = new Thickness(string.Equals(cfg.MagicLaserColor, lc, StringComparison.OrdinalIgnoreCase) ? 2.0 : 1.0);
                lb.Click += delegate
                {
                    _cfg.MagicLaserColor = lc;
                    _txtMsg.Text = _fa ? "رنگ لیزر پوینتر انتخاب شد." : "Presenter laser color updated.";
                };
                laserRow.Children.Add(lb);
            }
            pInp.Children.Add(laserRow);
            Button bLaserToggle = UiFactory.CreatePillButton(_fa ? "🔴 تست / روشن کردن پوینتر لیزری روی صفحه" : "🔴 Toggle / Test Presenter Laser Pointer", _t.PrimaryCont, _t.OnPrimaryCont, 29, 10, 9.0);
            bLaserToggle.Margin = new Thickness(4, 0, 4, 8);
            bLaserToggle.Click += delegate
            {
                if (_testLaserWin == null)
                {
                    _testLaserWin = new LaserOverlayWindow(_cfg.MagicLaserColor);
                    _testLaserWin.SetLaserState(true);
                    bLaserToggle.Content = _fa ? "⏹ خاموش کردن پوینتر لیزری" : "⏹ Turn Off Presenter Laser Pointer";
                    _txtMsg.Text = _fa ? "پوینتر لیزری فعال شد (با بستن تنظیمات خاموش می‌شود)." : "Presenter laser pointer active.";
                }
                else
                {
                    try { _testLaserWin.SetLaserState(false); _testLaserWin.Close(); } catch { }
                    _testLaserWin = null;
                    bLaserToggle.Content = _fa ? "🔴 تست / روشن کردن پوینتر لیزری روی صفحه" : "🔴 Toggle / Test Presenter Laser Pointer";
                }
            };
            Closed += delegate { if (_testLaserWin != null) { try { _testLaserWin.SetLaserState(false); _testLaserWin.Close(); } catch { } _testLaserWin = null; } };
            pInp.Children.Add(bLaserToggle);
            pInp.Children.Add(_chkGamepadUhid);
            _tabPanes[3] = pInp;

            // TAB 4: Security & Privacy
            StackPanel pSec = new StackPanel { Visibility = Visibility.Collapsed };
            pSec.Children.Add(new TextBlock { Text = _fa ? "سطح رمزنگاری اتصال (ECDH P-256 + AES-256-HMAC)" : "Bridge Encryption Level (ECDH P-256 + AES-256-HMAC)", Foreground = ThemeTokens.BrushOf(_t.OnSurfaceVar), FontSize = 9.4, FontWeight = FontWeights.SemiBold, Margin = new Thickness(2, 0, 0, 6) });
            Grid encRow = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            encRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            encRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
            encRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            bool isStrict = string.Equals(cfg.EncryptionMode, "StrictVault", StringComparison.OrdinalIgnoreCase);
            Button bEncStd = UiFactory.CreatePillButton(_fa ? "استاندارد (رمزنگاری E2E)" : "Standard (E2E Encrypted)", !isStrict ? _t.Primary : _t.SurfaceHigh, !isStrict ? _t.OnPrimary : _t.OnSurface, 30, 10, 9.2);
            Button bEncStrict = UiFactory.CreatePillButton(_fa ? "فوق‌امن (Strict Vault • ۱۵دقیقه)" : "Strict Vault (15m Key Rotate)", isStrict ? _t.Primary : _t.SurfaceHigh, isStrict ? _t.OnPrimary : _t.OnSurface, 30, 10, 9.2);
            bEncStd.Click += delegate
            {
                _cfg.EncryptionMode = "Standard";
                bEncStd.Background = ThemeTokens.BrushOf(_t.Primary); bEncStd.Foreground = ThemeTokens.BrushOf(_t.OnPrimary);
                bEncStrict.Background = ThemeTokens.BrushOf(_t.SurfaceHigh); bEncStrict.Foreground = ThemeTokens.BrushOf(_t.OnSurface);
                _txtMsg.Text = _fa ? "رمزنگاری استاندارد E2E فعال است." : "Standard E2E encryption selected.";
            };
            bEncStrict.Click += delegate
            {
                _cfg.EncryptionMode = "StrictVault";
                bEncStrict.Background = ThemeTokens.BrushOf(_t.Primary); bEncStrict.Foreground = ThemeTokens.BrushOf(_t.OnPrimary);
                bEncStd.Background = ThemeTokens.BrushOf(_t.SurfaceHigh); bEncStd.Foreground = ThemeTokens.BrushOf(_t.OnSurface);
                _txtMsg.Text = _fa ? "حالت فوق‌امن Strict Vault (چرخش کلید ۱۵ دقیقه‌ای) فعال شد." : "Strict Vault mode (15-min key rotation) enabled.";
            };
            Grid.SetColumn(bEncStd, 0); Grid.SetColumn(bEncStrict, 2);
            encRow.Children.Add(bEncStd); encRow.Children.Add(bEncStrict);
            pSec.Children.Add(encRow);
            CompanionBridgeService activeBridge = CompanionBridgeService.Current;
            string sasText = (activeBridge != null && activeBridge.IsEncryptedChannelActive && !string.IsNullOrEmpty(activeBridge.SixDigitSas))
                ? activeBridge.SixDigitSas
                : (_fa ? "در انتظار اتصال گوشی..." : "Waiting for phone connection...");
            pSec.Children.Add(new Border
            {
                Background = ThemeTokens.BrushOf(_t.SurfaceLow),
                BorderBrush = ThemeTokens.BrushOf(_t.Primary),
                BorderThickness = new Thickness(0.9),
                CornerRadius = new CornerRadius(11),
                Padding = new Thickness(10, 7, 10, 7),
                Margin = new Thickness(0, 0, 0, 8),
                Child = new TextBlock
                {
                    Text = (_fa ? "🔐 کد تایید امنیت ۶ رقمی (SAS): " : "🔐 6-Digit Security Code (SAS): ") + sasText,
                    Foreground = ThemeTokens.BrushOf(_t.Primary),
                    FontSize = 9.8,
                    FontWeight = FontWeights.Bold
                }
            });

            _chkSensClip = UiFactory.CreateToggleSwitch(_t, _fa ? "فیلتر کلیپ‌بورد حساس (مسدودسازی رمز، کارت بانکی و توکن)" : "Sensitive Clipboard Filter (Block Passwords, Cards & Tokens)", cfg.SensitiveClipboardFilter, true);
            _chkOtpAutoClear = UiFactory.CreateToggleSwitch(_t, _fa ? "پاک‌سازی خودکار کدهای OTP از کلیپ‌بورد پس از ۶۰ ثانیه" : "Auto-Clear OTP Codes from Clipboard After 60 Seconds", cfg.OtpAutoClearSec > 0, true);
            _chkWinNotif = UiFactory.CreateToggleSwitch(_t, AppStrings.Get(lang, "OptWinNotif"), cfg.WinNotifBridge, true);
            _chkAutoClip = UiFactory.CreateToggleSwitch(_t, AppStrings.Get(lang, "OptAutoClip"), cfg.AutoClipSync, true);
            _chkQuietLog = UiFactory.CreateToggleSwitch(_t, AppStrings.Get(lang, "OptQuietLog"), cfg.QuietLog);
            pSec.Children.Add(_chkSensClip);
            pSec.Children.Add(_chkOtpAutoClear);
            pSec.Children.Add(_chkWinNotif);
            pSec.Children.Add(_chkAutoClip);
            pSec.Children.Add(_chkQuietLog);

            StackPanel cacheCard = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
            double curCacheMb = SyncFrame.Services.CacheCleanerService.MeasureTotalCacheMB(_cfg.AudioCacheFolder);
            TextBlock txtCacheInfo = new TextBlock
            {
                Text = _fa
                    ? string.Format("حجم کش‌های SyncFrame (پوشه SyncFrameData + کش‌های قدیم درایو C): {0:F1} MB", curCacheMb)
                    : string.Format("Total SyncFrame Cache (SyncFrameData + legacy Drive C): {0:F1} MB", curCacheMb),
                Foreground = ThemeTokens.BrushOf(_t.OnSurfaceVar),
                FontSize = 9.0, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 6)
            };
            Button bCleanCache = UiFactory.CreatePillButton(_fa ? "پاک‌سازی کامل کش‌های SyncFrame" : "Clean All SyncFrame Caches Now", _t.SurfaceHigh, _t.OnSurface, 30, 10, 9.2);
            bCleanCache.Click += delegate
            {
                int cnt;
                double freed = SyncFrame.Services.CacheCleanerService.CleanAllCaches(out cnt, _cfg.AudioCacheFolder);
                double rem = SyncFrame.Services.CacheCleanerService.MeasureTotalCacheMB(_cfg.AudioCacheFolder);
                txtCacheInfo.Text = _fa
                    ? string.Format("✓ {0:F1} MB آزاد شد ({1} مورد). باقیمانده: {2:F1} MB", freed, cnt, rem)
                    : string.Format("✓ Reclaimed {0:F1} MB ({1} items). Remaining: {2:F1} MB", freed, cnt, rem);
                _txtMsg.Text = txtCacheInfo.Text;
            };
            cacheCard.Children.Add(txtCacheInfo);
            Grid cacheBtnRow = new Grid();
            cacheBtnRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            cacheBtnRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
            cacheBtnRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            Button bFactoryWipe = UiFactory.CreatePillButton(_fa ? "⚠ حذف کامل دیتا (روز اول)" : "⚠ Wipe All Data (Factory Reset)", _t.ErrCont, _t.OnErrCont, 30, 10, 9.0);
            bFactoryWipe.Click += delegate
            {
                MessageBoxResult ans = MessageBox.Show(
                    _fa ? "تمامی تنظیمات، چیدمان‌ها، فایل‌های کش و پشتیبان AppData به‌طور کامل پاک می‌شوند و برنامه مانند روز اول باز می‌شود. ادامه می‌دهید؟"
                        : "ALL saved settings, layouts, caches, and AppData backups will be permanently erased so SyncFrame starts fresh. Continue?",
                    "SyncFrame Factory Reset",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Warning);
                if (ans == MessageBoxResult.Yes)
                {
                    CacheCleanerService.WipeAllDataFactoryReset(_cfg.AudioCacheFolder);
                    AppConfig fresh = new AppConfig();
                    _cfg.Lang = fresh.Lang; _cfg.Theme = fresh.Theme; _cfg.SeedHex = fresh.SeedHex;
                    _cfg.DexWallpaper = fresh.DexWallpaper; _cfg.GlassBackdropStyle = fresh.GlassBackdropStyle;
                    _cfg.DexGlassOpacity = fresh.DexGlassOpacity; _cfg.DexGlassBlurRadius = fresh.DexGlassBlurRadius;
                    _cfg.SharedFilesSaveFolder = ""; _cfg.ScansSaveFolder = ""; _cfg.AudioCacheFolder = "";
                    _cfg.DexDesktopItems = fresh.DexDesktopItems; _cfg.DexWidgets = fresh.DexWidgets;
                    ThemeChanged = true;
                    Close();
                }
            };
            Grid.SetColumn(bCleanCache, 0); Grid.SetColumn(bFactoryWipe, 2);
            cacheBtnRow.Children.Add(bCleanCache); cacheBtnRow.Children.Add(bFactoryWipe);
            cacheCard.Children.Add(cacheBtnRow);
            pSec.Children.Add(new Border
            {
                Background = ThemeTokens.BrushOf(_t.SurfaceLow),
                BorderBrush = ThemeTokens.BrushOf(_t.WinBorder2),
                BorderThickness = new Thickness(0.8),
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(10, 8, 10, 8),
                Margin = new Thickness(0, 8, 0, 0),
                Child = cacheCard
            });
            _tabPanes[4] = pSec;

            Grid bodyHost = new Grid();
            for (int i = 0; i < 5; i++) bodyHost.Children.Add(_tabPanes[i]);

            ScrollViewer sv = new ScrollViewer
            {
                MaxHeight = 340,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Content = bodyHost
            };
            root.Children.Add(new Border
            {
                Background = ThemeTokens.BrushOf(_t.SurfaceCont),
                BorderBrush = ThemeTokens.BrushOf(_t.WinBorder2),
                BorderThickness = new Thickness(0.85),
                CornerRadius = new CornerRadius(16),
                Padding = new Thickness(12, 10, 12, 10),
                Margin = new Thickness(0, 0, 0, 10),
                Child = sv
            });

            _txtMsg = new TextBlock
            {
                Foreground = ThemeTokens.BrushOf(_t.Primary),
                FontSize = 9.4, HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 6), TextWrapping = TextWrapping.Wrap
            };
            root.Children.Add(_txtMsg);

            Button btnSave = UiFactory.CreatePillButton("✓  " + AppStrings.Get(lang, "SaveClose"), _t.Primary, _t.OnPrimary, 36, 12, 11.0);
            btnSave.Click += delegate { SaveAndClose(false); };
            root.Children.Add(btnSave);

            Content = UiFactory.CreateGlassShell(_t, new Thickness(18, 16, 18, 16), root);
            GlassWindowHelper.AttachGlass(this, cfg, _t.CardRadius);
            Loaded += delegate { SelectTab(0); };
        }

        private void SelectTab(int idx)
        {
            for (int i = 0; i < 5; i++)
            {
                bool active = (i == idx);
                _tabPanes[i].Visibility = active ? Visibility.Visible : Visibility.Collapsed;
                _tabBtns[i].Background = ThemeTokens.BrushOf(active ? _t.Primary : "Transparent");
                _tabBtns[i].Foreground = ThemeTokens.BrushOf(active ? _t.OnPrimary : _t.OnSurfaceVar);
            }
            LuminaMotion.AnimateStaggeredChildren(_tabPanes[idx], 12, 10);
            GlassWindowHelper.RefreshClip(this, _t.CardRadius);
        }

        private void SaveAndClose(bool themeChanged)
        {
            _cfg.DeskVdDesktopMode = _chkVdDesktop.IsChecked == true;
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
            if (_chkAutoAppData != null) _cfg.AutoBackupToAppData = (_chkAutoAppData.IsChecked == true);
            if (_chkMediaHotkeys != null) _cfg.EnableMediaHotkeys = (_chkMediaHotkeys.IsChecked == true);

            _cfg.MagicInputInDex = _chkMagicInDex.IsChecked == true;
            _cfg.MagicVolumeSlides = _chkMagicVolSlides.IsChecked == true;
            _cfg.MagicSensitivity = Math.Round(_sldMagicSens.Value, 1);
            _cfg.GamingGamepadUhid = _chkGamepadUhid.IsChecked == true;

            _cfg.SensitiveClipboardFilter = _chkSensClip.IsChecked == true;
            _cfg.OtpAutoClearSec = (_chkOtpAutoClear.IsChecked == true) ? 60 : 0;

            ConfigSyncManifest.MarkAllSharedKeysUpdated(_cfg);
            CompanionBridgeService.ConfigureReceiveSaveFolder(_cfg.SharedFilesSaveFolder);
            ConfigStore.SaveAtomic(_cfgPath, _cfg);
            if (CompanionBridgeService.Current != null && CompanionBridgeService.Current.IsConnected) CompanionBridgeService.Current.SendConfigPatchAll(_cfg);
            ThemeChanged = themeChanged;
            Close();
        }
    }
}
