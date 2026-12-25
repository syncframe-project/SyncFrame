using System;
using System.Collections.Generic;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using SyncFrame.Core.Models;
using SyncFrame.Core.Native;
using SyncFrame.Services;
using SyncFrame.UI.Dex;
using SyncFrame.UI.Theme;

namespace SyncFrame.UI.Windows
{
    /// <summary>
    /// Lumina Frame Android-Style Multi-Column App Drawer.
    /// Displays real extracted Android app icons (lazy-loaded & disk-cached via DexAppIconService),
    /// crisp concentric squircle placeholders, staggered entrance animations, live search,
    /// left-click instant launch, and right-click quick actions (Pin to Desktop, Favorite, Force Stop).
    /// </summary>
    public class AppDrawerWindow : Window
    {
        private readonly AppConfig _cfg;
        private readonly string _cfgPath;
        private readonly string _target;
        private readonly AppRegistryService _registry;
        private readonly Action<PhoneAppEntry, bool> _onLaunchApp; // (app, independentWindow)
        private readonly Action<PhoneAppEntry> _onPinToDesktop;
        private readonly DexAppIconService _iconSvc;
        private readonly Action<PhoneAppEntry> _onForceStop;
        private ThemeTokens _t;
        private Action<ChromaticPaletteEventArgs> _chromaticHandler;

        private readonly TextBox _txtSearch;
        private readonly WrapPanel _gridPanel;
        private readonly TextBlock _txtCount;
        private readonly Button _btnUser;
        private readonly Button _btnAll;
        private readonly Button _btnPin;
        private List<PhoneAppEntry> _allApps = new List<PhoneAppEntry>();
        private string _filterTab = "User";
        private volatile bool _isClosed = false;

        public AppDrawerWindow(
            AppConfig cfg,
            string cfgPath,
            string target,
            AppRegistryService registry,
            Action<PhoneAppEntry, bool> onLaunchApp,
            Action<PhoneAppEntry> onPinToDesktop = null,
            DexAppIconService iconSvc = null,
            Action<PhoneAppEntry> onForceStop = null)
        {
            _cfg = cfg;
            _cfgPath = cfgPath;
            _target = target;
            _registry = registry;
            _onLaunchApp = onLaunchApp;
            _onPinToDesktop = onPinToDesktop;
            _iconSvc = iconSvc;
            _onForceStop = onForceStop;
            _t = ThemeTokens.FromConfig(cfg);
            bool fa = (cfg.Lang == "FA");

            Title = "SyncFrame App Drawer";
            Width = 564;
            Height = 560;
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
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            // Header
            Grid hdr = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            StackPanel left = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            left.Children.Add(new Border
            {
                Width = 30, Height = 30, CornerRadius = new CornerRadius(10),
                Background = ThemeTokens.BrushOf(_t.PrimaryCont),
                Margin = new Thickness(0, 0, 8, 0),
                Child = VectorIcons.Create("Apps", 15, _t.OnPrimaryCont)
            });
            left.Children.Add(new TextBlock
            {
                Text = fa ? "همه برنامه‌های گوشی" : "All Phone Apps",
                Foreground = ThemeTokens.BrushOf(_t.OnSurface),
                FontSize = 14.2,
                FontWeight = FontWeights.Bold,
                VerticalAlignment = VerticalAlignment.Center
            });
            hdr.Children.Add(left);

            StackPanel right = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
            Button bRef = UiFactory.CreateIconButton("Refresh", 13, _t.Primary, _t.SurfaceHigh, 28, fa ? "اسکن مجدد اپ‌ها" : "Rescan Phone Apps");
            bRef.Margin = new Thickness(0, 0, 5, 0);
            bRef.Click += delegate { LoadApps(true); };
            Button bCl = UiFactory.CreateIconButton("Close", 11, _t.OnErrCont, _t.ErrCont, 28);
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
            _txtSearch = UiFactory.CreateTextBox(_t, 36, 12.0);
            _txtSearch.TextChanged += delegate { RenderFiltered(false); };
            Grid.SetColumn(_txtSearch, 0);
            searchRow.Children.Add(_txtSearch);

            _txtCount = new TextBlock
            {
                Text = "...",
                Foreground = ThemeTokens.BrushOf(_t.Primary),
                FontSize = 9.8,
                FontWeight = FontWeights.Bold,
                Margin = new Thickness(9, 0, 3, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(_txtCount, 1);
            searchRow.Children.Add(_txtCount);
            Grid.SetRow(searchRow, 1);
            root.Children.Add(searchRow);

            // Segmented Filter Tabs
            Grid tabGrid = new Grid();
            tabGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            tabGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(4) });
            tabGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            tabGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(4) });
            tabGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            _btnUser = UiFactory.CreatePillButton(fa ? "برنامه‌های کاربر" : "User Apps", _t.PrimaryCont, _t.OnPrimaryCont, 28, 10, 9.8);
            _btnPin = UiFactory.CreatePillButton(fa ? "پین‌شده‌ها ★" : "Pinned ★", "Transparent", _t.OnSurfaceVar, 28, 10, 9.8);
            _btnAll = UiFactory.CreatePillButton(fa ? "همه (+سیستمی)" : "All (+System)", "Transparent", _t.OnSurfaceVar, 28, 10, 9.8);
            _btnUser.Click += delegate { SwitchTab("User"); };
            _btnPin.Click += delegate { SwitchTab("Pinned"); };
            _btnAll.Click += delegate { SwitchTab("All"); };
            Grid.SetColumn(_btnUser, 0); Grid.SetColumn(_btnPin, 2); Grid.SetColumn(_btnAll, 4);
            tabGrid.Children.Add(_btnUser); tabGrid.Children.Add(_btnPin); tabGrid.Children.Add(_btnAll);
            Border tabBox = new Border
            {
                Background = ThemeTokens.BrushOf(_t.SurfaceLow),
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(3),
                Margin = new Thickness(0, 0, 0, 9),
                Child = tabGrid
            };
            Grid.SetRow(tabBox, 2);
            root.Children.Add(tabBox);

            // Scrollable Android-Style Multi-Column Icon Grid!
            _gridPanel = new WrapPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
            ScrollViewer sv = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Content = _gridPanel
            };
            Border gridBox = new Border
            {
                Background = ThemeTokens.BrushOf(_t.SurfaceLow),
                CornerRadius = new CornerRadius(16),
                Padding = new Thickness(8, 10, 8, 10),
                Child = sv
            };
            Grid.SetRow(gridBox, 3);
            root.Children.Add(gridBox);

            // Footer hint
            TextBlock hint = new TextBlock
            {
                Text = fa ? "کلیک = اجرا در پنجره DeX  •  راست‌کلیک = افزودن به دسکتاپ / علاقه‌مندی" : "Click = Launch App Window  •  Right-Click = Add to Desktop / Pin / Force Stop",
                Foreground = ThemeTokens.BrushOf(_t.OnSurfaceVar),
                FontSize = 9.0,
                Opacity = 0.78,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 7, 0, 0)
            };
            Grid.SetRow(hint, 4);
            root.Children.Add(hint);

            Content = UiFactory.CreateGlassShell(_t, new Thickness(16, 14, 16, 12), root);
            GlassWindowHelper.AttachGlass(this, cfg, _t.CardRadius);

            KeyDown += delegate(object s, KeyEventArgs e) { if (e.Key == Key.Escape) Close(); };
            Loaded += delegate
            {
                _chromaticHandler = delegate(ChromaticPaletteEventArgs args)
                {
                    if (_isClosed || args == null || !_cfg.GlobalMusicColorSync) return;
                    _t = ThemeTokens.FromConfig(_cfg, args.PrimaryHex);
                    _txtCount.Foreground = ThemeTokens.BrushOf(_t.Primary);
                    SwitchTab(_filterTab);
                };
                GlobalChromaticSyncService.PaletteChanged += _chromaticHandler;
                LoadApps(false); _txtSearch.Focus();
            };
            Closed += delegate
            {
                _isClosed = true;
                if (_chromaticHandler != null) GlobalChromaticSyncService.PaletteChanged -= _chromaticHandler;
            };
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
            RenderFiltered(true);
        }

        private void LoadApps(bool force)
        {
            _txtCount.Text = (_cfg.Lang == "FA") ? "در حال اسکن..." : "Scanning...";
            ThreadPool.QueueUserWorkItem(delegate
            {
                List<PhoneAppEntry> apps = _registry.DiscoverApps(_target, _cfg.PinnedApps, force);
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (_isClosed) return;
                    _allApps = apps ?? new List<PhoneAppEntry>();
                    RenderFiltered(true);
                }));
            });
        }

        private void RenderFiltered(bool animateStagger)
        {
            _gridPanel.Children.Clear();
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
                if (shown > 160) break;

                PhoneAppEntry capApp = app;
                string accent = AppConfig.PickAppAccentHex(capApp.PackageName);

                StackPanel sp = new StackPanel { Width = 86, HorizontalAlignment = HorizontalAlignment.Center };

                // Real Icon Squircle Host (52x52) with branded fallback & concentric corner radius!
                string fbKey = DexAppIconService.GetBrandedFallbackIconKey(capApp.PackageName, capApp.Name);
                UIElement fbEl = !string.IsNullOrEmpty(fbKey)
                    ? (UIElement)VectorIcons.Create(fbKey, 23, "#FFFFFFFF", 1.85)
                    : new TextBlock
                    {
                        Text = capApp.Initials,
                        Foreground = Brushes.White,
                        FontSize = 17,
                        FontWeight = FontWeights.Bold,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center
                    };
                Grid iconGrid = new Grid { Width = 52, Height = 52, HorizontalAlignment = HorizontalAlignment.Center };
                Border squircle = new Border
                {
                    Width = 52,
                    Height = 52,
                    CornerRadius = new CornerRadius(15),
                    Background = ThemeTokens.GradientOf(accent, ColorMath.SetAlpha(accent, "BB")),
                    BorderBrush = ThemeTokens.BrushOf("#48FFFFFF"),
                    BorderThickness = new Thickness(0.9),
                    Effect = new DropShadowEffect { Color = Colors.Black, BlurRadius = 10, ShadowDepth = 2, Opacity = 0.35 },
                    Child = fbEl
                };
                iconGrid.Children.Add(squircle);

                // Star badge if pinned
                if (capApp.IsPinned)
                {
                    iconGrid.Children.Add(new Border
                    {
                        Width = 16, Height = 16, CornerRadius = new CornerRadius(8),
                        Background = ThemeTokens.BrushOf(_t.Primary),
                        HorizontalAlignment = HorizontalAlignment.Right,
                        VerticalAlignment = VerticalAlignment.Top,
                        Margin = new Thickness(0, -3, -3, 0),
                        Child = new TextBlock { Text = "★", Foreground = ThemeTokens.BrushOf(_t.OnPrimary), FontSize = 9.5, FontWeight = FontWeights.Bold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
                    });
                }

                // Lazy real Android icon extraction (0ms if already disk-cached!)
                if (_iconSvc != null)
                {
                    ImageSource cached = _iconSvc.TryGetCachedIcon(capApp.PackageName);
                    if (cached != null)
                    {
                        ApplyRealIconToSquircle(squircle, cached);
                    }
                    else
                    {
                        Border capSq = squircle;
                        _iconSvc.RequestIconAsync(_target, capApp.PackageName, delegate(ImageSource img)
                        {
                            Dispatcher.BeginInvoke(new Action(delegate
                            {
                                if (!_isClosed && img != null) ApplyRealIconToSquircle(capSq, img);
                            }));
                        });
                    }
                }

                sp.Children.Add(iconGrid);

                TextBlock lbl = new TextBlock
                {
                    Text = capApp.Name,
                    Foreground = ThemeTokens.BrushOf(_t.OnSurface),
                    FontSize = 10.2,
                    FontWeight = FontWeights.Medium,
                    TextAlignment = TextAlignment.Center,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    MaxHeight = 28,
                    Margin = new Thickness(2, 6, 2, 0)
                };
                sp.Children.Add(lbl);

                // Quick 1-click Pin-to-Desktop micro-pill (only shown on hover when _onPinToDesktop is available!)
                Button bQuickPin = null;
                if (_onPinToDesktop != null)
                {
                    bQuickPin = UiFactory.CreatePillButton(fa ? "+ دسکتاپ" : "+ Desk", _t.PrimaryCont, _t.OnPrimaryCont, 18, 7, 7.8);
                    bQuickPin.Padding = new Thickness(6, 0, 6, 0);
                    bQuickPin.Margin = new Thickness(0, 3, 0, 0);
                    bQuickPin.Opacity = 0.0;
                    bQuickPin.Click += delegate(object s, RoutedEventArgs e)
                    {
                        e.Handled = true;
                        _onPinToDesktop(capApp);
                        bQuickPin.Content = "✓";
                        bQuickPin.Background = ThemeTokens.BrushOf(_t.OkGreen);
                        bQuickPin.Foreground = ThemeTokens.BrushOf("#FF08101A");
                    };
                    sp.Children.Add(bQuickPin);
                }

                Border tile = new Border
                {
                    Width = 94,
                    Padding = new Thickness(4, 7, 4, 5),
                    Margin = new Thickness(3, 3, 3, 3),
                    CornerRadius = new CornerRadius(15),
                    Background = Brushes.Transparent,
                    Cursor = Cursors.Hand,
                    ToolTip = capApp.Name + "\n" + capApp.PackageName,
                    Child = sp
                };

                Button capPinBtn = bQuickPin;
                tile.MouseEnter += delegate
                {
                    tile.Background = ThemeTokens.BrushOf("#28FFFFFF");
                    if (capPinBtn != null) capPinBtn.Opacity = 1.0;
                };
                tile.MouseLeave += delegate
                {
                    tile.Background = Brushes.Transparent;
                    if (capPinBtn != null) capPinBtn.Opacity = 0.0;
                };
                LuminaMotion.AttachInteractiveSpring(tile, 1.04, 0.95);

                tile.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
                {
                    if (GlassWindowHelper.IsInteractiveSource(e.OriginalSource as DependencyObject)) return;
                    LuminaMotion.AnimateScalePop(squircle, 1.12, 160);
                    if (_onLaunchApp != null) _onLaunchApp(capApp, true);
                    Close();
                };

                // Right-click ContextMenu (Launch Window / Main Display / Add to Desktop / Pin / Force Stop)
                ContextMenu cm = new ContextMenu();
                MenuItem miWin = new MenuItem { Header = fa ? "❐ باز کردن در پنجره DeX" : "❐ Open in DeX Window" };
                miWin.Click += delegate { if (_onLaunchApp != null) _onLaunchApp(capApp, true); Close(); };
                cm.Items.Add(miWin);

                MenuItem miMain = new MenuItem { Header = fa ? "▶ باز کردن در نمایشگر اصلی" : "▶ Launch inside Main Display" };
                miMain.Click += delegate { if (_onLaunchApp != null) _onLaunchApp(capApp, false); Close(); };
                cm.Items.Add(miMain);

                if (_onPinToDesktop != null)
                {
                    MenuItem miDesk = new MenuItem { Header = fa ? "🖥 افزودن میانبر به صفحه دسکتاپ" : "🖥 Add Shortcut to DeX Desktop" };
                    miDesk.Click += delegate { _onPinToDesktop(capApp); };
                    cm.Items.Add(miDesk);
                }

                MenuItem miStar = new MenuItem { Header = capApp.IsPinned ? (fa ? "☆ حذف از پین‌شده‌ها" : "☆ Unpin Favorite") : (fa ? "★ پین کردن در علاقه‌مندی‌ها" : "★ Pin Favorite") };
                miStar.Click += delegate
                {
                    if (_cfg.PinnedApps.Contains(capApp.PackageName)) _cfg.PinnedApps.Remove(capApp.PackageName);
                    else _cfg.PinnedApps.Add(capApp.PackageName);
                    capApp.IsPinned = !capApp.IsPinned;
                    ConfigStore.SaveAtomic(_cfgPath, _cfg);
                    RenderFiltered(false);
                };
                cm.Items.Add(miStar);

                if (_onForceStop != null)
                {
                    MenuItem miStop = new MenuItem { Header = fa ? "✕ بستن اجباری (Force Stop)" : "✕ Force Stop App" };
                    miStop.Click += delegate { _onForceStop(capApp); };
                    cm.Items.Add(miStop);
                }
                tile.ContextMenu = cm;

                _gridPanel.Children.Add(tile);
            }

            _txtCount.Text = shown + (fa ? " اپ" : " apps");
            if (animateStagger && shown > 0) LuminaMotion.AnimateStaggeredChildren(_gridPanel, 12, 25);
        }

        private static void ApplyRealIconToSquircle(Border squircle, ImageSource img)
        {
            if (squircle == null || img == null) return;
            squircle.Child = null;
            squircle.Background = new ImageBrush
            {
                ImageSource = img,
                Stretch = Stretch.UniformToFill,
                AlignmentX = AlignmentX.Center,
                AlignmentY = AlignmentY.Center
            };
        }
    }
}
