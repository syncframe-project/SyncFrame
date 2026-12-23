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
    public class AppDrawerWindow : Window
    {
        private readonly AppConfig _cfg;
        private readonly string _cfgPath;
        private readonly string _target;
        private readonly AppRegistryService _registry;
        private readonly Action<PhoneAppEntry, bool> _onLaunchApp; // (app, independentWindow)
        private readonly ThemeTokens _t;

        private readonly TextBox _txtSearch;
        private readonly StackPanel _listPanel;
        private readonly TextBlock _txtCount;
        private readonly Button _btnUser;
        private readonly Button _btnAll;
        private readonly Button _btnPin;
        private List<PhoneAppEntry> _allApps = new List<PhoneAppEntry>();
        private string _filterTab = "User";

        public AppDrawerWindow(AppConfig cfg, string cfgPath, string target, AppRegistryService registry, Action<PhoneAppEntry, bool> onLaunchApp)
        {
            _cfg = cfg;
            _cfgPath = cfgPath;
            _target = target;
            _registry = registry;
            _onLaunchApp = onLaunchApp;
            _t = ThemeTokens.FromConfig(cfg);
            bool fa = (cfg.Lang == "FA");

            Title = "SyncFrame App Drawer";
            Width = 440;
            Height = 520;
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
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            // Header
            Grid hdr = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            StackPanel left = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            left.Children.Add(new Border { Width = 28, Height = 28, CornerRadius = new CornerRadius(9), Background = ThemeTokens.BrushOf(_t.PrimaryCont), Margin = new Thickness(0, 0, 8, 0), Child = VectorIcons.Create("Apps", 14, _t.OnPrimaryCont) });
            left.Children.Add(new TextBlock { Text = AppStrings.Get(cfg.Lang, "AppDrawerTitle"), Foreground = ThemeTokens.BrushOf(_t.OnSurface), FontSize = 14, FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center });
            hdr.Children.Add(left);

            StackPanel right = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
            Button bRef = UiFactory.CreateIconButton("Refresh", 13, _t.Primary, _t.SurfaceHigh, 26, fa ? "بروزرسانی لیست اپ‌ها" : "Rescan Phone Apps");
            bRef.Margin = new Thickness(0, 0, 5, 0);
            bRef.Click += delegate { LoadApps(true); };
            Button bCl = UiFactory.CreateIconButton("Close", 11, _t.OnErrCont, _t.ErrCont, 26);
            bCl.Click += delegate { Close(); };
            right.Children.Add(bRef);
            right.Children.Add(bCl);
            hdr.Children.Add(right);
            Grid.SetRow(hdr, 0);
            root.Children.Add(hdr);

            // Search + Count
            Grid searchRow = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            searchRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            searchRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            _txtSearch = UiFactory.CreateTextBox(_t, 34, 11.8);
            _txtSearch.TextChanged += delegate { RenderFiltered(); };
            Grid.SetColumn(_txtSearch, 0);
            searchRow.Children.Add(_txtSearch);

            _txtCount = new TextBlock { Text = "...", Foreground = ThemeTokens.BrushOf(_t.Primary), FontSize = 9.5, FontWeight = FontWeights.Bold, Margin = new Thickness(8, 0, 2, 0), VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(_txtCount, 1);
            searchRow.Children.Add(_txtCount);
            Grid.SetRow(searchRow, 1);
            root.Children.Add(searchRow);

            // Filter tabs
            Grid tabGrid = new Grid();
            tabGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            tabGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(3) });
            tabGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            tabGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(3) });
            tabGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            _btnUser = UiFactory.CreatePillButton(fa ? "برنامه‌های کاربر" : "User Apps", _t.PrimaryCont, _t.OnPrimaryCont, 26, 9, 9.6);
            _btnPin = UiFactory.CreatePillButton(fa ? "پین‌شده‌ها ★" : "Pinned ★", "Transparent", _t.OnSurfaceVar, 26, 9, 9.6);
            _btnAll = UiFactory.CreatePillButton(fa ? "همه (+سیستمی)" : "All (+System)", "Transparent", _t.OnSurfaceVar, 26, 9, 9.6);
            _btnUser.Click += delegate { SwitchTab("User"); };
            _btnPin.Click += delegate { SwitchTab("Pinned"); };
            _btnAll.Click += delegate { SwitchTab("All"); };
            Grid.SetColumn(_btnUser, 0); Grid.SetColumn(_btnPin, 2); Grid.SetColumn(_btnAll, 4);
            tabGrid.Children.Add(_btnUser); tabGrid.Children.Add(_btnPin); tabGrid.Children.Add(_btnAll);
            Border tabBox = new Border { Background = ThemeTokens.BrushOf(_t.SurfaceLow), CornerRadius = new CornerRadius(11), Padding = new Thickness(2.5), Margin = new Thickness(0, 0, 0, 8), Child = tabGrid };
            Grid.SetRow(tabBox, 2);
            root.Children.Add(tabBox);

            // Scrollable App List
            _listPanel = new StackPanel();
            ScrollViewer sv = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = _listPanel };
            Border listBox = new Border { Background = ThemeTokens.BrushOf(_t.SurfaceLow), CornerRadius = new CornerRadius(14), Padding = new Thickness(6), Child = sv };
            Grid.SetRow(listBox, 3);
            root.Children.Add(listBox);

            Content = UiFactory.CreateGlassShell(_t, new Thickness(15, 14, 15, 14), root);
            GlassWindowHelper.AttachGlass(this, cfg, _t.CardRadius);

            Loaded += delegate { LoadApps(false); _txtSearch.Focus(); };
        }

        private void SwitchTab(string tab)
        {
            _filterTab = tab;
            _btnUser.Background = ThemeTokens.BrushOf(tab == "User" ? _t.PrimaryCont : "Transparent");
            _btnUser.Foreground = ThemeTokens.BrushOf(tab == "User" ? _t.OnPrimaryCont : _t.OnSurfaceVar);
            _btnPin.Background = ThemeTokens.BrushOf(tab == "Pinned" ? _t.PrimaryCont : "Transparent");
            _btnPin.Foreground = ThemeTokens.BrushOf(tab == "Pinned" ? _t.OnPrimaryCont : _t.OnSurfaceVar);
            _btnAll.Background = ThemeTokens.BrushOf(tab == "All" ? _t.PrimaryCont : "Transparent");
            _btnAll.Foreground = ThemeTokens.BrushOf(tab == "All" ? _t.OnPrimaryCont : _t.OnSurfaceVar);
            RenderFiltered();
        }

        private void LoadApps(bool force)
        {
            _txtCount.Text = (_cfg.Lang == "FA") ? "در حال اسکن..." : "Scanning...";
            ThreadPool.QueueUserWorkItem(delegate
            {
                List<PhoneAppEntry> apps = _registry.DiscoverApps(_target, _cfg.PinnedApps, force);
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    _allApps = apps;
                    RenderFiltered();
                }));
            });
        }

        private void RenderFiltered()
        {
            _listPanel.Children.Clear();
            string q = (_txtSearch.Text ?? "").Trim().ToLowerInvariant();
            bool fa = (_cfg.Lang == "FA");
            int shown = 0;

            for (int i = 0; i < _allApps.Count; i++)
            {
                PhoneAppEntry app = _allApps[i];
                if (_filterTab == "User" && app.IsSystem) continue;
                if (_filterTab == "Pinned" && !app.IsPinned) continue;
                if (q.Length > 0 && app.Name.ToLowerInvariant().IndexOf(q) < 0 && app.PackageName.ToLowerInvariant().IndexOf(q) < 0) continue;

                shown++;
                if (shown > 140) break;

                Grid row = new Grid { Margin = new Thickness(0, 2, 0, 2) };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(34) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                Border av = new Border
                {
                    Width = 30,
                    Height = 30,
                    CornerRadius = new CornerRadius(9),
                    Background = ThemeTokens.BrushOf(app.IsPinned ? _t.Primary : _t.PrimaryCont),
                    VerticalAlignment = VerticalAlignment.Center,
                    Child = new TextBlock { Text = app.Initials, Foreground = ThemeTokens.BrushOf(app.IsPinned ? _t.OnPrimary : _t.OnPrimaryCont), FontSize = 10.5, FontWeight = FontWeights.Bold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
                };
                Grid.SetColumn(av, 0);
                row.Children.Add(av);

                StackPanel info = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 6, 0) };
                info.Children.Add(new TextBlock { Text = app.Name, Foreground = ThemeTokens.BrushOf(_t.OnSurface), FontSize = 11.2, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
                info.Children.Add(new TextBlock { Text = app.PackageName, Foreground = ThemeTokens.BrushOf(_t.OnSurfaceVar), FontSize = 8.4, Opacity = 0.72, TextTrimming = TextTrimming.CharacterEllipsis });
                Grid.SetColumn(info, 1);
                row.Children.Add(info);

                StackPanel acts = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                PhoneAppEntry capApp = app;

                Button bDex = UiFactory.CreatePillButton(fa ? "▶ DeX" : "▶ DeX", _t.Primary, _t.OnPrimary, 24, 8, 8.8);
                bDex.Padding = new Thickness(8, 0, 8, 0);
                bDex.Margin = new Thickness(0, 0, 4, 0);
                bDex.ToolTip = fa ? "باز کردن داخل صفحه دسکتاپ فعلی" : "Launch inside main DeX Virtual Display";
                bDex.Click += delegate { if (_onLaunchApp != null) _onLaunchApp(capApp, false); Close(); };
                acts.Children.Add(bDex);

                Button bWin = UiFactory.CreatePillButton("❐", _t.SurfaceHigh, _t.OnSurface, 24, 8, 10.0);
                bWin.Width = 26;
                bWin.Padding = new Thickness(0);
                bWin.Margin = new Thickness(0, 0, 4, 0);
                bWin.ToolTip = fa ? "باز کردن در پنجره مستقل (Multi-App Window)" : "Launch in its own Independent Multi-App Window";
                bWin.Click += delegate { if (_onLaunchApp != null) _onLaunchApp(capApp, true); Close(); };
                acts.Children.Add(bWin);

                Button bStar = UiFactory.CreatePillButton(capApp.IsPinned ? "★" : "☆", capApp.IsPinned ? _t.PrimaryCont : "Transparent", capApp.IsPinned ? _t.OnPrimaryCont : _t.OnSurfaceVar, 24, 8, 11.0);
                bStar.Width = 24;
                bStar.Padding = new Thickness(0);
                bStar.ToolTip = fa ? "پین کردن در علاقه‌مندی‌ها" : "Pin / Unpin Favorite";
                bStar.Click += delegate
                {
                    if (_cfg.PinnedApps.Contains(capApp.PackageName)) _cfg.PinnedApps.Remove(capApp.PackageName);
                    else _cfg.PinnedApps.Add(capApp.PackageName);
                    capApp.IsPinned = !capApp.IsPinned;
                    ConfigStore.SaveAtomic(_cfgPath, _cfg);
                    RenderFiltered();
                };
                acts.Children.Add(bStar);

                Grid.SetColumn(acts, 2);
                row.Children.Add(acts);

                Border card = new Border { Background = ThemeTokens.BrushOf(_t.SurfaceCont), CornerRadius = new CornerRadius(11), Padding = new Thickness(7, 5, 7, 5), Margin = new Thickness(0, 2, 0, 2), Child = row };
                _listPanel.Children.Add(card);
            }

            _txtCount.Text = shown + (fa ? " اپ" : " apps");
        }
    }
}
