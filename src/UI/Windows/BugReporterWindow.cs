using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using SyncFrame.Core.Adb;
using SyncFrame.Core.Device;
using SyncFrame.Core.Events;
using SyncFrame.Core.Models;
using SyncFrame.Core.Scrcpy;
using SyncFrame.UI.Theme;

namespace SyncFrame.UI.Windows
{
    public class BugReporterWindow : Window
    {
        private readonly string _appVersion;
        private readonly string _baseDir;
        private readonly string _activeMode;
        private readonly AppConfig _cfg;
        private readonly DeviceCapabilities _dev;
        private readonly ScrcpyCapabilities _scCaps;
        private readonly SessionFsm _fsm;
        private readonly AdbRunner _adb;
        private readonly ScrcpySessionManager _sc;
        private readonly ThemeTokens _t;
        private readonly List<string> _selectedCats = new List<string>();
        private readonly List<Button> _catButtons = new List<Button>();
        private readonly TextBox _txtDesc;
        private readonly TextBlock _txtStatus;

        public BugReporterWindow(
            string appVersion,
            string baseDir,
            string activeMode,
            AppConfig cfg,
            DeviceCapabilities dev,
            ScrcpyCapabilities scCaps,
            SessionFsm fsm,
            AdbRunner adb,
            ScrcpySessionManager sc)
        {
            _appVersion = appVersion;
            _baseDir = baseDir;
            _activeMode = activeMode;
            _cfg = cfg;
            _dev = dev;
            _scCaps = scCaps;
            _fsm = fsm;
            _adb = adb;
            _sc = sc;
            _t = ThemeTokens.FromConfig(cfg);
            string lang = cfg.Lang;

            Title = "SyncFrame Bug Reporter";
            Width = 500;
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
            Border ic = new Border { Width = 30, Height = 30, CornerRadius = new CornerRadius(10), Background = ThemeTokens.BrushOf(_t.SurfaceHigh), Margin = new Thickness(0, 0, 8, 0), Child = VectorIcons.Create("Debug", 15, _t.Primary) };
            StackPanel tSp = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            tSp.Children.Add(new TextBlock { Text = AppStrings.Get(lang, "BugTitle"), Foreground = ThemeTokens.BrushOf(_t.OnSurface), FontSize = 13.8, FontWeight = FontWeights.Bold });
            tSp.Children.Add(new TextBlock { Text = "Mode: " + activeMode + "  •  Auto-Masked", Foreground = ThemeTokens.BrushOf(_t.Primary), FontSize = 9.2, FontWeight = FontWeights.SemiBold });
            left.Children.Add(ic);
            left.Children.Add(tSp);
            hdr.Children.Add(left);

            Button btnClose = UiFactory.CreateIconButton("Close", 11, _t.OnErrCont, _t.ErrCont, 26);
            btnClose.HorizontalAlignment = HorizontalAlignment.Right;
            btnClose.Click += delegate { Close(); };
            hdr.Children.Add(btnClose);
            root.Children.Add(hdr);

            root.Children.Add(new TextBlock { Text = AppStrings.Get(lang, "BugCatLbl"), Foreground = ThemeTokens.BrushOf(_t.OnSurfaceVar), FontSize = 9.8, FontWeight = FontWeights.SemiBold, Margin = new Thickness(2, 0, 2, 5) });

            WrapPanel catWrap = new WrapPanel { Margin = new Thickness(0, 0, 0, 6) };
            string[] cats = new string[] { "Mirror / Input", "Webcam", "Desktop / DeX", "Wireless / Pairing", "Lag / Startup", "UI / Crash" };
            string defCat = activeMode == "Webcam" ? "Webcam" : (activeMode == "Desktop" ? "Desktop / DeX" : "Mirror / Input");
            _selectedCats.Add(defCat);

            for (int i = 0; i < cats.Length; i++)
            {
                string cat = cats[i];
                Button cb = UiFactory.CreatePillButton(cat, _t.SurfaceHigh, _t.OnSurface, 26, 10, 9.5);
                cb.Tag = cat;
                cb.Margin = new Thickness(0, 0, 5, 5);
                cb.Click += delegate(object s, RoutedEventArgs e)
                {
                    ToggleCategory((string)((Button)s).Tag);
                };
                _catButtons.Add(cb);
                catWrap.Children.Add(cb);
            }
            RefreshCategoryChips();
            root.Children.Add(catWrap);

            root.Children.Add(new TextBlock { Text = AppStrings.Get(lang, "BugDescLbl"), Foreground = ThemeTokens.BrushOf(_t.OnSurfaceVar), FontSize = 9.8, FontWeight = FontWeights.SemiBold, Margin = new Thickness(2, 0, 2, 5) });

            _txtDesc = UiFactory.CreateTextBox(_t, 92, 11.4);
            _txtDesc.AcceptsReturn = true;
            _txtDesc.TextWrapping = TextWrapping.Wrap;
            _txtDesc.VerticalContentAlignment = VerticalAlignment.Top;
            _txtDesc.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            _txtDesc.Margin = new Thickness(0, 0, 0, 8);
            root.Children.Add(_txtDesc);

            string liveCtx = DiagnosticBuilder.BuildLiveContext(_appVersion, _activeMode, _dev, _fsm, _adb, _sc);
            Border ctxBox = new Border
            {
                Background = ThemeTokens.BrushOf(_t.SurfaceLow),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(9, 6, 9, 6),
                Margin = new Thickness(0, 0, 0, 10),
                Child = new TextBlock { Text = liveCtx, Foreground = ThemeTokens.BrushOf(_t.OnSurfaceVar), FontSize = 8.9, TextWrapping = TextWrapping.Wrap, Opacity = 0.88 }
            };
            root.Children.Add(ctxBox);

            Grid btns = new Grid();
            btns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.15, GridUnitType.Star) });
            btns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            btns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.0, GridUnitType.Star) });

            Button btnCopy = UiFactory.CreatePillButton(AppStrings.Get(lang, "BugCopy"), _t.Primary, _t.OnPrimary, 35, 12, 10.4);
            btnCopy.Click += delegate { ExportBundle(false); };
            Grid.SetColumn(btnCopy, 0);
            btns.Children.Add(btnCopy);

            Button btnGh = UiFactory.CreatePillButton(AppStrings.Get(lang, "BugGh"), _t.SurfaceHigh, _t.OnSurface, 35, 12, 10.2);
            btnGh.Click += delegate { ExportBundle(true); };
            Grid.SetColumn(btnGh, 2);
            btns.Children.Add(btnGh);
            root.Children.Add(btns);

            _txtStatus = new TextBlock { Foreground = ThemeTokens.BrushOf(_t.OkGreen), FontSize = 9.8, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(2, 7, 2, 0) };
            root.Children.Add(_txtStatus);

            Content = UiFactory.CreateGlassShell(_t, new Thickness(17, 15, 17, 15), root);
            GlassWindowHelper.AttachGlass(this, cfg, _t.CardRadius);
        }

        private void ToggleCategory(string cat)
        {
            if (_selectedCats.Contains(cat))
            {
                if (_selectedCats.Count > 1) _selectedCats.Remove(cat);
            }
            else
            {
                _selectedCats.Add(cat);
            }
            RefreshCategoryChips();
        }

        private void RefreshCategoryChips()
        {
            for (int i = 0; i < _catButtons.Count; i++)
            {
                Button b = _catButtons[i];
                string tag = (string)b.Tag;
                bool active = _selectedCats.Contains(tag);
                b.Content = active ? ("✓ " + tag) : tag;
                b.Background = ThemeTokens.BrushOf(active ? _t.PrimaryCont : _t.SurfaceHigh);
                b.Foreground = ThemeTokens.BrushOf(active ? _t.OnPrimaryCont : _t.OnSurface);
            }
        }

        private void ExportBundle(bool openGithub)
        {
            string md = DiagnosticBuilder.BuildMarkdownBugReport(_appVersion, _activeMode, _selectedCats, _txtDesc.Text, _cfg, _dev, _scCaps, _fsm, _adb, _sc);
            string fileName = "SyncFrame_BugReport_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".md";
            try { File.WriteAllText(Path.Combine(_baseDir, fileName), md, new UTF8Encoding(false)); } catch { }
            try { Clipboard.SetText(md); } catch { }
            _txtStatus.Text = (_cfg.Lang == "FA") ? ("✓ گزارش امن کپی و ذخیره شد: " + fileName) : ("✓ Masked report copied & saved: " + fileName);
            if (openGithub)
            {
                try { Process.Start("https://github.com/syncframe-project/SyncFrame/issues/new?template=bug_report.yml"); } catch { }
            }
        }
    }
}
