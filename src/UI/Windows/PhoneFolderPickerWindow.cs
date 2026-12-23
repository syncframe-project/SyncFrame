using System;
using System.Collections.Generic;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using SyncFrame.Core.Models;
using SyncFrame.Services;
using SyncFrame.UI.Theme;

namespace SyncFrame.UI.Windows
{
    public class PhoneFolderPickerWindow : Window
    {
        private readonly AppConfig _cfg;
        private readonly string _target;
        private readonly AdbFileSyncService _sync;
        private readonly ThemeTokens _t;
        private readonly TextBlock _txtCurPath;
        private readonly StackPanel _dirList;
        private string _currentPath = "/sdcard";

        public string SelectedFolderPath { get; private set; }

        public PhoneFolderPickerWindow(AppConfig cfg, string target, AdbFileSyncService sync, string initialPath = "/sdcard")
        {
            _cfg = cfg;
            _target = target;
            _sync = sync;
            _t = ThemeTokens.FromConfig(cfg);
            _currentPath = (string.IsNullOrWhiteSpace(initialPath) || initialPath == "AUTO" || !initialPath.StartsWith("/")) ? "/sdcard" : initialPath.TrimEnd('/');
            bool fa = (cfg.Lang == "FA");

            Title = "Select Phone Music Folder";
            Width = 440;
            Height = 470;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            Topmost = true;
            ShowInTaskbar = false;
            FontFamily = new FontFamily("Segoe UI, Tahoma");

            Grid root = new Grid { FlowDirection = AppStrings.Dir(cfg.Lang) };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            Grid hdr = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            hdr.Children.Add(new TextBlock { Text = fa ? "📂 انتخاب پوشه مرجع موزیک (+ زیرپوشه‌ها)" : "📂 Select Music Root Folder (+ Subfolders)", Foreground = ThemeTokens.BrushOf(_t.OnSurface), FontSize = 13.0, FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center });
            Button bCl = UiFactory.CreateIconButton("Close", 11, _t.OnErrCont, _t.ErrCont, 26);
            bCl.HorizontalAlignment = HorizontalAlignment.Right;
            bCl.Click += delegate { Close(); };
            hdr.Children.Add(bCl);
            Grid.SetRow(hdr, 0);
            root.Children.Add(hdr);

            Grid nav = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            nav.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            nav.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
            nav.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            Button bUp = UiFactory.CreateIconButton("Back", 13, _t.OnSurface, _t.SurfaceHigh, 28, fa ? "پوشه بالا" : "Parent Folder");
            bUp.Click += delegate
            {
                if (_currentPath != "/sdcard" && _currentPath != "/")
                {
                    int idx = _currentPath.LastIndexOf('/');
                    string p = idx > 0 ? _currentPath.Substring(0, idx) : "/sdcard";
                    if (!p.StartsWith("/sdcard")) p = "/sdcard";
                    LoadDir(p);
                }
            };
            Grid.SetColumn(bUp, 0);
            nav.Children.Add(bUp);

            _txtCurPath = new TextBlock { Text = _currentPath, Foreground = ThemeTokens.BrushOf(_t.Primary), FontSize = 10.6, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, FlowDirection = FlowDirection.LeftToRight, TextTrimming = TextTrimming.CharacterEllipsis };
            Border pBox = new Border { Background = ThemeTokens.BrushOf(_t.SurfaceLow), CornerRadius = new CornerRadius(10), Padding = new Thickness(10, 5, 10, 5), Child = _txtCurPath };
            Grid.SetColumn(pBox, 2);
            nav.Children.Add(pBox);
            Grid.SetRow(nav, 1);
            root.Children.Add(nav);

            _dirList = new StackPanel();
            ScrollViewer sv = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = _dirList };
            Border box = new Border { Background = ThemeTokens.BrushOf(_t.SurfaceLow), CornerRadius = new CornerRadius(14), Padding = new Thickness(6), Margin = new Thickness(0, 0, 0, 10), Child = sv };
            Grid.SetRow(box, 2);
            root.Children.Add(box);

            Grid foot = new Grid();
            foot.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            foot.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
            foot.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.4, GridUnitType.Star) });

            Button bAuto = UiFactory.CreatePillButton(fa ? "🌐 همه گوشی (AUTO)" : "🌐 All Phone (AUTO)", _t.SurfaceHigh, _t.OnSurface, 33, 11, 9.6);
            bAuto.Click += delegate { SelectedFolderPath = "AUTO"; Close(); };
            Grid.SetColumn(bAuto, 0);
            foot.Children.Add(bAuto);

            Button bPick = UiFactory.CreatePillButton(fa ? "✓ انتخاب این پوشه + زیرپوشه‌ها" : "✓ Use This Folder + Subfolders", _t.Primary, _t.OnPrimary, 33, 11, 9.8);
            bPick.Click += delegate { SelectedFolderPath = _currentPath; Close(); };
            Grid.SetColumn(bPick, 2);
            foot.Children.Add(bPick);
            Grid.SetRow(foot, 3);
            root.Children.Add(foot);

            Content = UiFactory.CreateGlassShell(_t, new Thickness(15, 13, 15, 13), root);
            GlassWindowHelper.AttachGlass(this, cfg, _t.CardRadius);

            Loaded += delegate { LoadDir(_currentPath); };
        }

        private void LoadDir(string dir)
        {
            _currentPath = dir;
            _txtCurPath.Text = dir;
            _dirList.Children.Clear();
            _dirList.Children.Add(new TextBlock { Text = (_cfg.Lang == "FA") ? "در حال خواندن پوشه‌ها..." : "Loading folders...", Foreground = ThemeTokens.BrushOf(_t.Primary), FontSize = 9.8, Margin = new Thickness(6) });

            ThreadPool.QueueUserWorkItem(delegate
            {
                List<PhoneFileEntry> items = _sync.ListDirectory(_target, dir);
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    _dirList.Children.Clear();
                    int dirs = 0;
                    for (int i = 0; i < items.Count; i++)
                    {
                        if (!items[i].IsDirectory) continue;
                        dirs++;
                        PhoneFileEntry it = items[i];
                        Button rowBtn = UiFactory.CreatePillButton("📁  " + it.Name, _t.SurfaceCont, _t.OnSurface, 32, 10, 10.4);
                        rowBtn.HorizontalContentAlignment = HorizontalAlignment.Left;
                        rowBtn.Margin = new Thickness(0, 2, 0, 2);
                        string nextP = it.FullPath;
                        rowBtn.Click += delegate { LoadDir(nextP); };
                        _dirList.Children.Add(rowBtn);
                    }
                    if (dirs == 0)
                    {
                        _dirList.Children.Add(new TextBlock { Text = (_cfg.Lang == "FA") ? "زیرپوشه‌ای اینجا نیست — برای انتخاب همین پوشه دکمه پایین را بزن." : "No subfolders here — click the button below to select this folder.", Foreground = ThemeTokens.BrushOf(_t.OnSurfaceVar), FontSize = 9.6, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(8) });
                    }
                }));
            });
        }
    }
}
