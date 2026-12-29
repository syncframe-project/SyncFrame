using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using SyncFrame.Core.Models;
using SyncFrame.Core.Native;
using SyncFrame.Services;
using SyncFrame.UI.Theme;

namespace SyncFrame.UI.Windows
{
    public class FileExplorerWindow : Window
    {
        private readonly AppConfig _cfg;
        private readonly string _target;
        private readonly AdbFileSyncService _sync;
        private readonly Func<List<ChildAppWindowInfo>> _getOpenApps;
        private ThemeTokens _t;
        private Action<ChromaticPaletteEventArgs> _chromaticHandler;
        private volatile bool _isClosed = false;
        private readonly string _localSyncDir;

        private readonly TextBlock _txtPath;
        private readonly TextBox _txtSearch;
        private readonly ListBox _lstFiles;
        private readonly ProgressBar _prgTransfer;
        private readonly TextBlock _txtStatus;
        private readonly Button _btnCancel;

        private string _currentDir = "/sdcard";
        private List<PhoneFileEntry> _entries = new List<PhoneFileEntry>();
        private volatile bool _busy = false;
        private volatile bool _cancelRequested = false;
        private bool _pinned = false;
        private Button _btnPin;
        private bool _dragOutReady = false;
        private Point _dragOutStart;
        private ListBoxItem _deferredSingleSelectItem = null;
        private readonly System.Windows.Threading.DispatcherTimer _dragProgTimer;
        private readonly System.Windows.Threading.DispatcherTimer _searchDebounce;
        private Window _sharePopupWin;
        private Window _quickLookWin;
        private readonly Dictionary<string, Border> _thumbSlots = new Dictionary<string, Border>(StringComparer.OrdinalIgnoreCase);
        private Action<Dictionary<string, byte[]>> _thumbBatchHandler;
        private Action<List<PhoneRecentPhotoItem>> _recentPhotosHandler;
        private Border _recentStripHost;
        private WrapPanel _recentStripPanel;
        private bool _showingRecentPhotos = false;

        public FileExplorerWindow(AppConfig cfg, string target, AdbFileSyncService sync, Func<List<ChildAppWindowInfo>> getOpenApps = null)
        {
            _cfg = cfg;
            _target = target;
            _sync = sync;
            _getOpenApps = getOpenApps;
            _t = ThemeTokens.FromConfig(cfg);
            _localSyncDir = Path.Combine(Win32Native.GetDownloadsPath(), "SyncFrameSync");
            ThumbnailCacheService.ConfigureCacheDirectory(AppDomain.CurrentDomain.BaseDirectory);
            bool fa = (cfg.Lang == "FA");

            Title = "SyncFrame File Explorer";
            Width = 620;
            Height = 520;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            AllowDrop = true;
            Topmost = false;
            ShowInTaskbar = true;
            FontFamily = new FontFamily("Segoe UI, Tahoma");

            Grid root = new Grid { FlowDirection = AppStrings.Dir(cfg.Lang) };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            // Header
            Grid hdr = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            StackPanel left = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            Border fHdrIco = new Border { Width = 30, Height = 30, CornerRadius = new CornerRadius(10), Background = ThemeTokens.BrushOf(_t.PrimaryCont), Margin = new Thickness(0, 0, 8, 0), Child = VectorIcons.Create("Folder", 15, _t.OnPrimaryCont) };
            GlobalChromaticSyncService.RegisterAccentElement(fHdrIco, "PrimaryContBg");
            left.Children.Add(fHdrIco);
            left.Children.Add(new TextBlock { Text = AppStrings.Get(cfg.Lang, "FilesTitle"), Foreground = ThemeTokens.BrushOf(_t.OnSurface), FontSize = 13.8, FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center });
            hdr.Children.Add(left);

            StackPanel hdrActs = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            _btnPin = UiFactory.CreateIconButton("Pin", 13, _t.OnSurfaceVar, _t.SurfaceHigh, 26, fa ? "سنجاق روی همه پنجره‌ها (Pin on Top)" : "Pin Always on Top");
            _btnPin.Margin = new Thickness(0, 0, 4, 0);
            _btnPin.Click += delegate
            {
                _pinned = !_pinned;
                Topmost = _pinned;
                _btnPin.Background = ThemeTokens.BrushOf(_pinned ? _t.PrimaryCont : _t.SurfaceHigh);
                _btnPin.Content = VectorIcons.Create("Pin", 13, _pinned ? _t.OnPrimaryCont : _t.OnSurfaceVar);
            };
            Button bMin = UiFactory.CreateIconButton("Minimize", 12, _t.OnSurface, _t.SurfaceHigh, 26, fa ? "کوچک کردن در تسک‌بار" : "Minimize");
            bMin.Margin = new Thickness(0, 0, 4, 0);
            bMin.Click += delegate { WindowState = WindowState.Minimized; };
            Button bCl = UiFactory.CreateIconButton("Close", 11, _t.OnErrCont, _t.ErrCont, 26);
            bCl.Click += delegate { _cancelRequested = true; Close(); };
            hdrActs.Children.Add(_btnPin); hdrActs.Children.Add(bMin); hdrActs.Children.Add(bCl);
            hdr.Children.Add(hdrActs);
            Grid.SetRow(hdr, 0);
            root.Children.Add(hdr);

            // Quick shortcuts + Navigation + Search
            StackPanel navRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 7) };
            Button bUp = UiFactory.CreateIconButton("Back", 13, _t.OnSurface, _t.SurfaceHigh, 28, fa ? "پوشه قبلی" : "Up");
            bUp.Margin = new Thickness(0, 0, 5, 0);
            bUp.Click += delegate { GoUp(); };
            navRow.Children.Add(bUp);
            Button btnPhotos = UiFactory.CreateIconButton("Photo", 13, _t.Primary, _t.SurfaceHigh, 28, fa ? "عکس‌های اخیر گوشی (پیش‌نمایش سریع)" : "Quick Recent Photos Strip");
            btnPhotos.Margin = new Thickness(0, 0, 5, 0);
            btnPhotos.Click += delegate { ToggleRecentPhotosStrip(); };
            navRow.Children.Add(btnPhotos);

            string[,] quickDirs = new string[,] { { "SDCard", "/sdcard" }, { "Download", "/sdcard/Download" }, { "Camera", "/sdcard/DCIM/Camera" }, { "Music", "/sdcard/Music" } };
            for (int i = 0; i < quickDirs.GetLength(0); i++)
            {
                string lbl = quickDirs[i, 0];
                string p = quickDirs[i, 1];
                Button qb = UiFactory.CreatePillButton(lbl, _t.SurfaceHigh, _t.OnSurface, 26, 9, 9.2);
                qb.Margin = new Thickness(0, 0, 4, 0);
                qb.Padding = new Thickness(8, 0, 8, 0);
                qb.Click += delegate { Navigate(p); };
                navRow.Children.Add(qb);
            }

            Button bRef = UiFactory.CreateIconButton("Refresh", 12, _t.Primary, _t.SurfaceHigh, 26, fa ? "تازه‌سازی" : "Refresh");
            bRef.Margin = new Thickness(4, 0, 0, 0);
            bRef.Click += delegate { Navigate(_currentDir); };
            navRow.Children.Add(bRef);
            Grid.SetRow(navRow, 1);
            root.Children.Add(navRow);

            // Path bar + Search box
            Grid pathRow = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            pathRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.4, GridUnitType.Star) });
            pathRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            pathRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            _txtPath = new TextBlock { Text = _currentDir, Foreground = ThemeTokens.BrushOf(_t.Primary), FontSize = 10.6, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, FlowDirection = FlowDirection.LeftToRight, TextTrimming = TextTrimming.CharacterEllipsis };
            GlobalChromaticSyncService.RegisterAccentElement(_txtPath, "AccentText");
            Border pathBox = new Border { Background = ThemeTokens.BrushOf(_t.SurfaceLow), CornerRadius = new CornerRadius(10), Padding = new Thickness(10, 6, 10, 6), Child = _txtPath };
            Grid.SetColumn(pathBox, 0);
            pathRow.Children.Add(pathBox);

            _txtSearch = UiFactory.CreateTextBox(_t, 32, 11.0);
            _txtSearch.ToolTip = fa ? "جستجو در این پوشه..." : "Filter current folder...";
            _searchDebounce = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) };
            _searchDebounce.Tick += delegate { _searchDebounce.Stop(); if (!_isClosed) RenderEntries(); };
            _txtSearch.TextChanged += delegate { _searchDebounce.Stop(); _searchDebounce.Start(); };
            Grid.SetColumn(_txtSearch, 2);
            pathRow.Children.Add(_txtSearch);
            Grid.SetRow(pathRow, 2);
            root.Children.Add(pathRow);

            // File List
            _lstFiles = new ListBox
            {
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                AllowDrop = true,
                SelectionMode = SelectionMode.Extended,
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                Foreground = ThemeTokens.BrushOf(_t.OnSurface)
            };
            ScrollViewer.SetHorizontalScrollBarVisibility(_lstFiles, ScrollBarVisibility.Disabled);
            ScrollViewer.SetVerticalScrollBarVisibility(_lstFiles, ScrollBarVisibility.Auto);
            ScrollViewer.SetCanContentScroll(_lstFiles, true);
            VirtualizingStackPanel.SetIsVirtualizing(_lstFiles, true);
            VirtualizingStackPanel.SetVirtualizationMode(_lstFiles, VirtualizationMode.Recycling);
            // Item double-click is handled cleanly on each ListBoxItem row below.

            _recentStripPanel = new WrapPanel { Orientation = Orientation.Horizontal };
            _recentStripHost = new Border
            {
                Visibility = Visibility.Collapsed,
                Background = ThemeTokens.BrushOf(_t.SurfaceCont),
                BorderBrush = ThemeTokens.BrushOf(_t.WinBorder2),
                BorderThickness = new Thickness(0.8),
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(6, 5, 6, 5),
                Margin = new Thickness(0, 0, 0, 6),
                MaxHeight = 98,
                Child = new ScrollViewer { HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = _recentStripPanel }
            };

            DockPanel listDock = new DockPanel();
            DockPanel.SetDock(_recentStripHost, Dock.Top);
            listDock.Children.Add(_recentStripHost);
            listDock.Children.Add(_lstFiles);

            Border listWrap = new Border { Background = ThemeTokens.BrushOf(_t.SurfaceLow), CornerRadius = new CornerRadius(14), Padding = new Thickness(5), Margin = new Thickness(0, 0, 0, 8), Child = listDock };
            Grid.SetRow(listWrap, 3);
            root.Children.Add(listWrap);

            // Action Toolbar
            StackPanel bar = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) };
            Button bDl = UiFactory.CreatePillButton(fa ? "⬇ دانلود به PC" : "⬇ Download to PC", _t.Primary, _t.OnPrimary, 30, 10, 9.8);
            GlobalChromaticSyncService.RegisterAccentElement(bDl, "PrimaryBg");
            bDl.Margin = new Thickness(0, 0, 5, 0);
            bDl.Click += delegate { DownloadSelected(); };
            bar.Children.Add(bDl);

            Button bUl = UiFactory.CreatePillButton(fa ? "⬆ آپلود فایل" : "⬆ Upload Files", _t.PrimaryCont, _t.OnPrimaryCont, 30, 10, 9.8);
            GlobalChromaticSyncService.RegisterAccentElement(bUl, "PrimaryContBg");
            bUl.Margin = new Thickness(0, 0, 5, 0);
            bUl.Click += delegate { UploadPicker(); };
            bar.Children.Add(bUl);

            Button bMkdir = UiFactory.CreatePillButton(fa ? "+ پوشه جدید" : "+ New Folder", _t.SurfaceHigh, _t.OnSurface, 30, 10, 9.6);
            bMkdir.Margin = new Thickness(0, 0, 5, 0);
            bMkdir.Click += delegate { CreateNewFolder(); };
            bar.Children.Add(bMkdir);

            Button bDel = UiFactory.CreatePillButton(fa ? "حذف" : "Delete", _t.ErrCont, _t.OnErrCont, 30, 10, 9.6);
            bDel.Margin = new Thickness(0, 0, 5, 0);
            bDel.Click += delegate { DeleteSelected(); };
            bar.Children.Add(bDel);

            Button bOpenLocal = UiFactory.CreatePillButton(fa ? "پوشه PC" : "PC Folder", _t.SurfaceHigh, _t.OnSurface, 30, 10, 9.6);
            bOpenLocal.Click += delegate
            {
                try { if (!Directory.Exists(_localSyncDir)) Directory.CreateDirectory(_localSyncDir); Process.Start("explorer.exe", _localSyncDir); } catch { }
            };
            bar.Children.Add(bOpenLocal);
            Grid.SetRow(bar, 4);
            root.Children.Add(bar);

            // Progress & Status Bar
            Grid foot = new Grid();
            foot.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            foot.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            StackPanel stSp = new StackPanel();
            _prgTransfer = new ProgressBar { Minimum = 0, Maximum = 100, Value = 0, Height = 5, Background = ThemeTokens.BrushOf(_t.SurfaceHigh), Foreground = ThemeTokens.BrushOf(_t.Primary), BorderThickness = new Thickness(0), Margin = new Thickness(0, 0, 0, 4) };
            _txtStatus = new TextBlock { Text = fa ? "درگ اند دراپ دوطرفه فعال است: فایل را از ویندوز بکش اینجا یا از اینجا روی دسکتاپ/پوشه ویندوز بکش!" : "Two-way Drag & Drop ready: drag files from Windows here OR drag phone files out to Desktop/Explorer!", Foreground = ThemeTokens.BrushOf(_t.OnSurfaceVar), FontSize = 9.4 };
            stSp.Children.Add(_prgTransfer);
            stSp.Children.Add(_txtStatus);
            Grid.SetColumn(stSp, 0);
            foot.Children.Add(stSp);

            _btnCancel = UiFactory.CreatePillButton(fa ? "لغو" : "Cancel", _t.ErrCont, _t.OnErrCont, 26, 9, 9.2);
            _btnCancel.Margin = new Thickness(8, 0, 0, 0);
            _btnCancel.Visibility = Visibility.Collapsed;
            _btnCancel.Click += delegate { _cancelRequested = true; VirtualDragOutService.CancelAll(); };
            Grid.SetColumn(_btnCancel, 1);
            foot.Children.Add(_btnCancel);
            Border appShareDropBar = new Border
            {
                AllowDrop = true,
                Background = ThemeTokens.BrushOf(_t.SurfaceLow),
                BorderBrush = ThemeTokens.BrushOf(_t.Primary),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(11),
                Padding = new Thickness(10, 6, 10, 6),
                Margin = new Thickness(0, 6, 0, 2),
                Child = new TextBlock
                {
                    Text = fa ? "📤 فایل را از ویندوز اینجا بینداز تا مستقیم در اپ باز (تلگرام/واتساپ/...) ارسال شود" : "📤 Drop a PC file here to share directly into the active open app (Telegram, WhatsApp, ...)",
                    Foreground = ThemeTokens.BrushOf(_t.Primary),
                    FontSize = 9.0, FontWeight = FontWeights.SemiBold, TextAlignment = TextAlignment.Center
                }
            };
            appShareDropBar.PreviewDragEnter += delegate(object s, DragEventArgs e)
            {
                if (!_busy && e.Data.GetDataPresent(DataFormats.FileDrop))
                {
                    e.Effects = DragDropEffects.Copy;
                    appShareDropBar.Background = ThemeTokens.BrushOf(_t.PrimaryCont);
                    _txtStatus.Text = fa ? "📤 رها کن تا مستقیم در اپ باز ارسال شود..." : "📤 Drop now to share directly into active open app...";
                }
                else e.Effects = DragDropEffects.None;
                e.Handled = true;
            };
            appShareDropBar.PreviewDragOver += delegate(object s, DragEventArgs e)
            {
                if (!_busy && e.Data.GetDataPresent(DataFormats.FileDrop))
                {
                    e.Effects = DragDropEffects.Copy;
                    appShareDropBar.Background = ThemeTokens.BrushOf(_t.PrimaryCont);
                }
                else e.Effects = DragDropEffects.None;
                e.Handled = true;
            };
            appShareDropBar.PreviewDragLeave += delegate { appShareDropBar.Background = ThemeTokens.BrushOf(_t.SurfaceLow); };
            appShareDropBar.PreviewDrop += delegate(object s, DragEventArgs e)
            {
                appShareDropBar.Background = ThemeTokens.BrushOf(_t.SurfaceLow);
                if (_busy) return;
                if (e.Data.GetDataPresent(DataFormats.FileDrop))
                {
                    e.Handled = true;
                    string[] dropped = e.Data.GetData(DataFormats.FileDrop) as string[];
                    if (dropped != null && dropped.Length > 0) UploadAndShareToActiveAppAsync(dropped[0]);
                }
            };
            Grid.SetRow(appShareDropBar, 5);
            root.Children.Add(appShareDropBar);

            Grid.SetRow(foot, 6);
            root.Children.Add(foot);

            // Bulletproof Drag & Drop (Window + ListBox PreviewDragEnter / PreviewDragOver / PreviewDrop + Visual Drop-Zone Glow!)
            DragEventHandler onDragOver = delegate(object s, DragEventArgs e)
            {
                if (!_busy && e.Data.GetDataPresent(DataFormats.FileDrop))
                {
                    e.Effects = DragDropEffects.Copy;
                    listWrap.BorderBrush = ThemeTokens.BrushOf(_t.Primary);
                    listWrap.BorderThickness = new Thickness(1.8);
                    _txtStatus.Text = fa ? "⬇ رها کن تا در " + _currentDir + " آپلود شود..." : "⬇ Drop to upload into " + _currentDir + "...";
                }
                else
                {
                    e.Effects = DragDropEffects.None;
                }
                e.Handled = true;
            };
            DragEventHandler onDragLeave = delegate(object s, DragEventArgs e)
            {
                listWrap.BorderThickness = new Thickness(0);
            };
            DragEventHandler onDrop = delegate(object s, DragEventArgs e)
            {
                listWrap.BorderThickness = new Thickness(0);
                if (_busy) return;
                if (e.Data.GetDataPresent(DataFormats.FileDrop))
                {
                    e.Handled = true;
                    string[] dropped = e.Data.GetData(DataFormats.FileDrop) as string[];
                    if (dropped != null && dropped.Length > 0) UploadFilesAsync(dropped);
                }
            };
            listWrap.AllowDrop = true;
            listWrap.PreviewDragEnter += onDragOver;
            listWrap.PreviewDragOver += onDragOver;
            listWrap.PreviewDragLeave += onDragLeave;
            listWrap.PreviewDrop += onDrop;
            _lstFiles.PreviewDragEnter += onDragOver;
            _lstFiles.PreviewDragOver += onDragOver;
            _lstFiles.PreviewDrop += onDrop;

            // Phone -> PC Outbound Virtual Drag & Drop (0ms async streaming directly to Windows Desktop / Explorer!)
            _lstFiles.PreviewMouseLeftButtonDown += delegate(object s, System.Windows.Input.MouseButtonEventArgs e)
            {
                _dragOutReady = false;
                _deferredSingleSelectItem = null;
                DependencyObject cur = e.OriginalSource as DependencyObject;
                ListBoxItem hitItem = null;
                while (cur != null)
                {
                    if (cur is System.Windows.Controls.Primitives.ScrollBar || cur is System.Windows.Controls.Primitives.Thumb) return;
                    if (cur is ListBoxItem) { hitItem = (ListBoxItem)cur; break; }
                    cur = (cur is Visual) ? VisualTreeHelper.GetParent(cur) : LogicalTreeHelper.GetParent(cur);
                }
                if (hitItem != null)
                {
                    _dragOutStart = e.GetPosition(_lstFiles);
                    _dragOutReady = true;
                    System.Windows.Input.ModifierKeys mods = System.Windows.Input.Keyboard.Modifiers;
                    bool modHeld = ((mods & (System.Windows.Input.ModifierKeys.Control | System.Windows.Input.ModifierKeys.Shift)) != 0);
                    if (!modHeld && hitItem.IsSelected && _lstFiles.SelectedItems.Count > 1 && e.ClickCount == 1)
                    {
                        _deferredSingleSelectItem = hitItem;
                        e.Handled = true;
                    }
                }
            };
            _lstFiles.PreviewMouseLeftButtonUp += delegate
            {
                _dragOutReady = false;
                if (_deferredSingleSelectItem != null)
                {
                    ListBoxItem targetItem = _deferredSingleSelectItem;
                    _deferredSingleSelectItem = null;
                    _lstFiles.SelectedItems.Clear();
                    targetItem.IsSelected = true;
                    targetItem.Focus();
                }
            };
            _lstFiles.PreviewMouseMove += delegate(object s, System.Windows.Input.MouseEventArgs e)
            {
                if (!_dragOutReady || _busy || e.LeftButton != System.Windows.Input.MouseButtonState.Pressed) return;
                Point pt = e.GetPosition(_lstFiles);
                if (Math.Abs(pt.X - _dragOutStart.X) < 12 && Math.Abs(pt.Y - _dragOutStart.Y) < 12) return;
                _dragOutReady = false;
                _deferredSingleSelectItem = null;

                List<PhoneFileEntry> sel = GetSelectedEntries();
                if (sel.Count == 0) return;

                List<PhoneFileEntry> filesOnly = new List<PhoneFileEntry>();
                for (int i = 0; i < sel.Count; i++) if (!sel[i].IsDirectory) filesOnly.Add(sel[i]);

                if (filesOnly.Count == 0)
                {
                    _txtStatus.Text = fa ? "برای کشیدن به ویندوز، فایل انتخاب کن (برای پوشه روی دانلود بزن)." : "Select one or more files to drag out to Windows Explorer.";
                    return;
                }

                string[] names = new string[filesOnly.Count];
                string[] rPaths = new string[filesOnly.Count];
                long[] sizes = new long[filesOnly.Count];
                for (int i = 0; i < filesOnly.Count; i++)
                {
                    names[i] = filesOnly[i].Name;
                    rPaths[i] = filesOnly[i].FullPath;
                    sizes[i] = filesOnly[i].SizeBytes;
                }

                _txtStatus.Text = fa ? ("در حال کشیدن " + filesOnly.Count + " فایل — روی دسکتاپ یا پوشه ویندوز رها کن...") : ("Dragging " + filesOnly.Count + " file(s) — drop onto Desktop or any Windows folder...");
                try
                {
                    int hr = VirtualDragOutService.StartAsyncDrag(_sync.AdbPath, _target, names, rPaths, sizes);
                    if (hr == 0x00040100)
                    {
                        _txtStatus.Text = fa ? ("⬇ در حال انتقال مستقیم " + filesOnly.Count + " فایل به ویندوز...") : ("⬇ Streaming " + filesOnly.Count + " file(s) directly to Windows...");
                    }
                }
                catch (Exception ex)
                {
                    _txtStatus.Text = "Drag error: " + ex.Message;
                }
            };

            _dragProgTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(220) };
            _dragProgTimer.Tick += delegate
            {
                if (_busy) return;
                int dpct; double dmbps; string dfn;
                if (VirtualDragOutService.TryGetProgress(out dpct, out dmbps, out dfn))
                {
                    _prgTransfer.Value = dpct;
                    _btnCancel.Visibility = Visibility.Visible;
                    _txtStatus.Text = string.Format("⬇ {0} — {1}% ({2:F1} MB/s)", dfn, dpct, dmbps);
                }
                else if (_btnCancel.Visibility == Visibility.Visible)
                {
                    _prgTransfer.Value = 0;
                    _btnCancel.Visibility = Visibility.Collapsed;
                    _txtStatus.Text = fa ? "✓ انتقال فایل به ویندوز کامل شد!" : "✓ Drag-out transfer to Windows complete!";
                }
            };
            PreviewKeyDown += delegate(object s, System.Windows.Input.KeyEventArgs e)
            {
                if (e.Key == System.Windows.Input.Key.Enter && !(_txtSearch.IsKeyboardFocused))
                {
                    List<PhoneFileEntry> sel = GetSelectedEntries();
                    if (sel.Count > 0)
                    {
                        e.Handled = true;
                        if (sel[0].IsDirectory) Navigate(sel[0].FullPath);
                        else if (ThumbnailCacheService.IsImageFileName(sel[0].Name)) OpenQuickLookImage(sel[0]);
                    }
                }
                else if (e.Key == System.Windows.Input.Key.Escape)
                {
                    CloseSharePopup();
                    CloseQuickLook();
                }
            };

            Closed += delegate
            {
                _isClosed = true;
                CloseSharePopup();
                CloseQuickLook();
                if (_chromaticHandler != null) GlobalChromaticSyncService.PaletteChanged -= _chromaticHandler;
                if (CompanionBridgeService.Current != null)
                {
                    if (_thumbBatchHandler != null) CompanionBridgeService.Current.ThumbnailBatchReceived -= _thumbBatchHandler;
                    if (_recentPhotosHandler != null) CompanionBridgeService.Current.RecentPhotosReceived -= _recentPhotosHandler;
                }
                _searchDebounce.Stop();
                _dragProgTimer.Stop();
            };

            Content = UiFactory.CreateGlassShell(_t, new Thickness(16, 14, 16, 14), root);
            GlassWindowHelper.AttachGlass(this, cfg, _t.CardRadius);

            Loaded += delegate
            {
                _chromaticHandler = delegate(ChromaticPaletteEventArgs args)
                {
                    if (_isClosed || args == null || !_cfg.GlobalMusicColorSync) return;
                    _t = ThemeTokens.FromConfig(_cfg, args.PrimaryHex);
                    _prgTransfer.Foreground = ThemeTokens.BrushOf(_t.Primary);
                };
                GlobalChromaticSyncService.PaletteChanged += _chromaticHandler;
                _thumbBatchHandler = OnThumbBatchArrived;
                _recentPhotosHandler = OnRecentPhotosArrived;
                if (CompanionBridgeService.Current != null)
                {
                    CompanionBridgeService.Current.ThumbnailBatchReceived += _thumbBatchHandler;
                    CompanionBridgeService.Current.RecentPhotosReceived += _recentPhotosHandler;
                }
                _dragProgTimer.Start(); Navigate("/sdcard");
            };
        }

        private void GoUp()
        {
            if (_currentDir == "/sdcard" || _currentDir == "/") return;
            int idx = _currentDir.LastIndexOf('/');
            string parent = idx > 0 ? _currentDir.Substring(0, idx) : "/sdcard";
            if (!parent.StartsWith("/sdcard")) parent = "/sdcard";
            Navigate(parent);
        }

        private void Navigate(string dir)
        {
            _currentDir = dir.TrimEnd('/');
            if (string.IsNullOrEmpty(_currentDir)) _currentDir = "/sdcard";
            _txtPath.Text = _currentDir;
            _txtStatus.Text = (_cfg.Lang == "FA") ? "در حال خواندن پوشه با سوکت مستقیم ADB..." : "Listing directory via Direct ADB sync...";
            ThreadPool.QueueUserWorkItem(delegate
            {
                List<PhoneFileEntry> items = _sync.ListDirectory(_target, _currentDir);
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    _entries = items;
                    RenderEntries();
                    _txtStatus.Text = items.Count + ((_cfg.Lang == "FA") ? " مورد در " : " items in ") + _currentDir;
                }));
            });
        }

        private void RenderEntries()
        {
            _lstFiles.Items.Clear();
            _thumbSlots.Clear();
            ThumbnailCacheService.ClearInFlight();
            string q = (_txtSearch.Text ?? "").Trim().ToLowerInvariant();
            List<string> missingThumbs = new List<string>();

            for (int i = 0; i < _entries.Count; i++)
            {
                PhoneFileEntry it = _entries[i];
                if (q.Length > 0 && it.Name.ToLowerInvariant().IndexOf(q) < 0) continue;

                bool isImg = !it.IsDirectory && ThumbnailCacheService.IsImageFileName(it.Name);
                Grid row = new Grid { HorizontalAlignment = HorizontalAlignment.Stretch };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(isImg ? 34 : 26) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(72) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(isImg ? 58 : 30) });

                if (isImg)
                {
                    Border thumbBox = new Border
                    {
                        Width = 28, Height = 28, CornerRadius = new CornerRadius(7),
                        Background = ThemeTokens.BrushOf(_t.SurfaceHigh),
                        BorderBrush = ThemeTokens.BrushOf(_t.WinBorder2),
                        BorderThickness = new Thickness(0.6),
                        VerticalAlignment = VerticalAlignment.Center,
                        HorizontalAlignment = HorizontalAlignment.Left,
                        ClipToBounds = true
                    };
                    System.Windows.Media.Imaging.BitmapSource cached = ThumbnailCacheService.TryGetCached(it.FullPath);
                    if (cached != null)
                    {
                        ImageBrush ib = new ImageBrush { ImageSource = cached, Stretch = Stretch.UniformToFill };
                        if (ib.CanFreeze) ib.Freeze();
                        thumbBox.Background = ib;
                    }
                    else
                    {
                        thumbBox.Child = VectorIcons.Create("Photo", 13, _t.Primary);
                        if (missingThumbs.Count < 24 && ThumbnailCacheService.MarkInFlightIfNeeded(it.FullPath))
                            missingThumbs.Add(it.FullPath);
                    }
                    _thumbSlots[it.FullPath] = thumbBox;
                    row.Children.Add(thumbBox);
                }
                else
                {
                    string icoKey = it.IsDirectory ? "Folder" : ResolveFileTypeIcon(it.Name);
                    string icoHex = it.IsDirectory ? _t.Primary : ResolveFileTypeColor(it.Name);
                    row.Children.Add(VectorIcons.Create(icoKey, 14, icoHex));
                }
                TextBlock nm = new TextBlock { Text = it.Name, Foreground = ThemeTokens.BrushOf(_t.OnSurface), FontSize = 10.8, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
                Grid.SetColumn(nm, 1); row.Children.Add(nm);
                TextBlock sz = new TextBlock { Text = it.SizeText, Foreground = ThemeTokens.BrushOf(it.IsDirectory ? _t.Primary : _t.OnSurfaceVar), FontSize = 9.2, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) };
                Grid.SetColumn(sz, 2); row.Children.Add(sz);

                if (!it.IsDirectory)
                {
                    PhoneFileEntry capFile = it;
                    StackPanel rowActs = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
                    if (isImg)
                    {
                        Button bEye = UiFactory.CreateIconButton("Eye", 11.5, _t.OnSurface, "#1EFFFFFF", 24, (_cfg.Lang == "FA") ? "پیش‌نمایش سریع تصویر (Enter)" : "Quick Look Image Preview (Enter)");
                        bEye.Margin = new Thickness(0, 0, 4, 0);
                        bEye.PreviewMouseLeftButtonDown += delegate(object s, System.Windows.Input.MouseButtonEventArgs e) { e.Handled = true; };
                        bEye.PreviewMouseLeftButtonUp += delegate(object s, System.Windows.Input.MouseButtonEventArgs e)
                        {
                            e.Handled = true;
                            OpenQuickLookImage(capFile);
                        };
                        rowActs.Children.Add(bEye);
                    }
                    Button bShare = UiFactory.CreateIconButton("Share", 11.5, _t.Primary, "#1EFFFFFF", 24, (_cfg.Lang == "FA") ? "اشتراک‌گذاری در تلگرام / اپ‌های دیگر" : "Share to Telegram / Apps");
                    bShare.PreviewMouseLeftButtonDown += delegate(object s, System.Windows.Input.MouseButtonEventArgs e) { e.Handled = true; };
                    bShare.PreviewMouseLeftButtonUp += delegate(object s, System.Windows.Input.MouseButtonEventArgs e)
                    {
                        e.Handled = true;
                        OpenShareMenuForPhoneFile(capFile, bShare);
                    };
                    rowActs.Children.Add(bShare);
                    Grid.SetColumn(rowActs, 3);
                    row.Children.Add(rowActs);
                }

                ListBoxItem lbi = new ListBoxItem { Content = row, Tag = it, HorizontalContentAlignment = HorizontalAlignment.Stretch, Padding = new Thickness(6, 4, 6, 4) };
                lbi.MouseDoubleClick += delegate(object s, System.Windows.Input.MouseButtonEventArgs e)
                {
                    PhoneFileEntry f = ((ListBoxItem)s).Tag as PhoneFileEntry;
                    if (f == null) return;
                    if (f.IsDirectory) Navigate(f.FullPath);
                    else DownloadFilesAsync(new List<PhoneFileEntry> { f });
                };
                _lstFiles.Items.Add(lbi);
            }

            if (missingThumbs.Count > 0)
            {
                CompanionBridgeService comp = CompanionBridgeService.Current;
                if (comp != null && comp.IsConnected && comp.HasGalleryPermission)
                {
                    comp.RequestThumbnailsBatch(missingThumbs);
                }
                else
                {
                    if (comp != null && comp.IsConnected) comp.RequestThumbnailsBatch(missingThumbs);
                    FetchAdbFallbackThumbnailsAsync(missingThumbs);
                }
            }
        }

        private string ResolveFileTypeIcon(string fileName)
        {
            string ext = Path.GetExtension(fileName ?? "").ToLowerInvariant();
            if (ext == ".mp4" || ext == ".mkv" || ext == ".mov" || ext == ".webm" || ext == ".avi") return "Play";
            if (ext == ".mp3" || ext == ".flac" || ext == ".wav" || ext == ".m4a" || ext == ".ogg") return "Audio";
            if (ext == ".apk" || ext == ".zip" || ext == ".rar" || ext == ".7z") return "Layers";
            return "Notes";
        }

        private string ResolveFileTypeColor(string fileName)
        {
            string ext = Path.GetExtension(fileName ?? "").ToLowerInvariant();
            if (ext == ".mp4" || ext == ".mkv" || ext == ".mov" || ext == ".webm" || ext == ".avi") return "#FFF472B6";
            if (ext == ".mp3" || ext == ".flac" || ext == ".wav" || ext == ".m4a" || ext == ".ogg") return "#FF38BDF8";
            if (ext == ".apk" || ext == ".zip" || ext == ".rar" || ext == ".7z") return "#FFFBBF24";
            if (ext == ".pdf") return "#FFFB7185";
            return _t.OnSurfaceVar;
        }

        private void FetchAdbFallbackThumbnailsAsync(List<string> paths)
        {
            if (paths == null || paths.Count == 0) return;
            string dirSnap = _currentDir;
            List<string> batch = new List<string>();
            for (int i = 0; i < paths.Count && batch.Count < 10; i++) batch.Add(paths[i]);
            ThreadPool.QueueUserWorkItem(delegate
            {
                string tmpDir = Path.Combine(Path.GetTempPath(), "SyncFrame_ThumbFb");
                try { if (!Directory.Exists(tmpDir)) Directory.CreateDirectory(tmpDir); } catch { }
                Dictionary<string, byte[]> found = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < batch.Count; i++)
                {
                    if (_isClosed || _currentDir != dirSnap) break;
                    string rp = batch[i];
                    if (ThumbnailCacheService.TryGetCached(rp) != null) continue;
                    string tmp = Path.Combine(tmpDir, "th_" + Math.Abs(rp.GetHashCode()) + Path.GetExtension(rp));
                    string err;
                    if (_sync.DownloadFile(_target, rp, tmp, 0, delegate { return _isClosed || _currentDir != dirSnap; }, null, out err) && File.Exists(tmp))
                    {
                        try
                        {
                            FileInfo fi = new FileInfo(tmp);
                            if (fi.Length > 48 && fi.Length < 12 * 1024 * 1024)
                            {
                                byte[] raw = File.ReadAllBytes(tmp);
                                if (ThumbnailCacheService.StoreThumbnailBytes(rp, raw) != null) found[rp] = raw;
                            }
                            File.Delete(tmp);
                        }
                        catch { }
                    }
                }
                if (found.Count > 0) OnThumbBatchArrived(found);
            });
        }

        private void OnThumbBatchArrived(Dictionary<string, byte[]> decoded)
        {
            if (_isClosed || decoded == null || decoded.Count == 0) return;
            Dispatcher.BeginInvoke(new Action(delegate
            {
                if (_isClosed) return;
                foreach (KeyValuePair<string, byte[]> kv in decoded)
                {
                    Border slot;
                    if (_thumbSlots.TryGetValue(kv.Key, out slot) && slot != null)
                    {
                        System.Windows.Media.Imaging.BitmapSource bmp = ThumbnailCacheService.TryGetCached(kv.Key);
                        if (bmp != null)
                        {
                            slot.Child = null;
                            ImageBrush ib = new ImageBrush { ImageSource = bmp, Stretch = Stretch.UniformToFill };
                            if (ib.CanFreeze) ib.Freeze();
                            slot.Background = ib;
                        }
                    }
                }
            }));
        }

        private void ToggleRecentPhotosStrip()
        {
            _showingRecentPhotos = !_showingRecentPhotos;
            _recentStripHost.Visibility = _showingRecentPhotos ? Visibility.Visible : Visibility.Collapsed;
            if (_showingRecentPhotos && CompanionBridgeService.Current != null && CompanionBridgeService.Current.IsConnected)
            {
                _recentStripPanel.Children.Clear();
                _recentStripPanel.Children.Add(new TextBlock { Text = (_cfg.Lang == "FA") ? "در حال دریافت عکس‌های اخیر..." : "Loading recent photos...", Foreground = ThemeTokens.BrushOf(_t.OnSurfaceVar), FontSize = 9.0, Margin = new Thickness(6) });
                CompanionBridgeService.Current.RequestRecentPhotos(20);
            }
        }

        private void OnRecentPhotosArrived(List<PhoneRecentPhotoItem> photos)
        {
            if (_isClosed || photos == null) return;
            Dispatcher.BeginInvoke(new Action(delegate
            {
                if (_isClosed) return;
                _recentStripPanel.Children.Clear();
                for (int i = 0; i < photos.Count; i++)
                {
                    PhoneRecentPhotoItem p = photos[i];
                    Border card = new Border
                    {
                        Width = 64, Height = 64, CornerRadius = new CornerRadius(10),
                        Margin = new Thickness(3), Background = ThemeTokens.BrushOf(_t.SurfaceHigh),
                        BorderBrush = ThemeTokens.BrushOf(_t.WinBorder2), BorderThickness = new Thickness(0.8),
                        Cursor = System.Windows.Input.Cursors.Hand, ToolTip = p.Name, ClipToBounds = true
                    };
                    System.Windows.Media.Imaging.BitmapSource bmp = ThumbnailCacheService.TryGetCached(p.Path);
                    if (bmp != null)
                    {
                        ImageBrush ib = new ImageBrush { ImageSource = bmp, Stretch = Stretch.UniformToFill };
                        if (ib.CanFreeze) ib.Freeze();
                        card.Background = ib;
                    }
                    PhoneRecentPhotoItem cap = p;
                    card.MouseLeftButtonUp += delegate
                    {
                        PhoneFileEntry entry = new PhoneFileEntry { Name = cap.Name, FullPath = cap.Path, SizeBytes = cap.SizeBytes, IsDirectory = false };
                        OpenQuickLookImage(entry);
                    };
                    _recentStripPanel.Children.Add(card);
                }
            }));
        }

        private void OpenQuickLookImage(PhoneFileEntry file)
        {
            CloseQuickLook();
            if (file == null || file.IsDirectory) return;
            bool fa = (_cfg.Lang == "FA");
            _txtStatus.Text = (fa ? "پیش‌نمایش تصویر: " : "Quick Look: ") + file.Name;

            Image imgView = new Image { MaxWidth = 520, MaxHeight = 390, Stretch = Stretch.Uniform };
            System.Windows.Media.Imaging.BitmapSource thumb = ThumbnailCacheService.TryGetCached(file.FullPath);
            if (thumb != null) imgView.Source = thumb;

            StackPanel sp = new StackPanel { FlowDirection = AppStrings.Dir(_cfg.Lang) };
            DockPanel hdr = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
            Button bCls = UiFactory.CreateIconButton("Close", 10, _t.OnErrCont, _t.ErrCont, 24);
            bCls.Click += delegate { CloseQuickLook(); };
            DockPanel.SetDock(bCls, Dock.Right);
            hdr.Children.Add(bCls);
            hdr.Children.Add(new TextBlock { Text = file.Name + "  (" + file.SizeText + ")", Foreground = ThemeTokens.BrushOf(_t.OnSurface), FontSize = 11.0, FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
            sp.Children.Add(hdr);
            sp.Children.Add(new Border { CornerRadius = new CornerRadius(12), ClipToBounds = true, Background = Brushes.Black, Child = imgView });

            Window ql = new Window
            {
                SizeToContent = SizeToContent.WidthAndHeight,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Owner = this,
                WindowStyle = WindowStyle.None, AllowsTransparency = true,
                Background = Brushes.Transparent, Topmost = true, ShowInTaskbar = false,
                Tag = "NoEntranceAnim", FontFamily = new FontFamily("Segoe UI, Tahoma")
            };
            ql.Content = UiFactory.CreateHighContrastPopupShell(_t, new Thickness(12), sp, 18.0);
            ql.KeyDown += delegate(object s, System.Windows.Input.KeyEventArgs e) { if (e.Key == System.Windows.Input.Key.Escape || e.Key == System.Windows.Input.Key.Space) CloseQuickLook(); };
            ql.Deactivated += delegate { CloseQuickLook(); };
            _quickLookWin = ql;
            ql.Show();

            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    string tmpDir = Path.Combine(Path.GetTempPath(), "SyncFrame_QuickLook");
                    if (!Directory.Exists(tmpDir)) Directory.CreateDirectory(tmpDir);
                    string tmpPath = Path.Combine(tmpDir, file.Name);
                    string err;
                    if (_sync.DownloadFile(_target, file.FullPath, tmpPath, file.SizeBytes, delegate { return _quickLookWin != ql; }, null, out err) && File.Exists(tmpPath))
                    {
                        byte[] raw = File.ReadAllBytes(tmpPath);
                        System.Windows.Media.Imaging.BitmapSource full = ThumbnailCacheService.DecodeFrozenThumb(raw, 720);
                        if (full != null)
                        {
                            Dispatcher.BeginInvoke(new Action(delegate
                            {
                                if (_quickLookWin == ql) imgView.Source = full;
                            }));
                        }
                    }
                }
                catch { }
            });
        }

        private void CloseQuickLook()
        {
            if (_quickLookWin != null) { Window w = _quickLookWin; _quickLookWin = null; try { w.Close(); } catch { } }
        }

        private void CloseSharePopup()
        {
            if (_sharePopupWin != null) { Window w = _sharePopupWin; _sharePopupWin = null; try { w.Close(); } catch { } }
        }

        private void OpenShareMenuForPhoneFile(PhoneFileEntry file, Button anchor)
        {
            if (file == null || file.IsDirectory) return;
            CloseSharePopup();
            bool fa = (_cfg.Lang == "FA");

            StackPanel sp = new StackPanel { Width = 278, FlowDirection = AppStrings.Dir(_cfg.Lang) };
            sp.Children.Add(UiFactory.CreateMenuHeader(_t, "Share", fa ? "اشتراک‌گذاری فایل" : "Share File", file.Name));

            List<ChildAppWindowInfo> openApps = (_getOpenApps != null) ? _getOpenApps() : null;
            if (openApps != null && openApps.Count > 0)
            {
                for (int i = 0; i < openApps.Count && i < 5; i++)
                {
                    ChildAppWindowInfo app = openApps[i];
                    string pkg = app.PackageName;
                    string lbl = app.Label;
                    sp.Children.Add(UiFactory.CreateMenuItemButton(_t, "Share", (fa ? "ارسال مستقیم به " : "Send directly to ") + lbl, delegate
                    {
                        CloseSharePopup();
                        ShareRemotePathToAndroidApp(file.FullPath, pkg, lbl);
                    }, fa ? "باز" : "Open"));
                }
                sp.Children.Add(UiFactory.CreateMenuDivider(_t));
            }

            sp.Children.Add(UiFactory.CreateMenuItemButton(_t, "Apps", fa ? "اشتراک‌گذاری در اپ‌های گوشی (تلگرام، واتساپ...)" : "Share via Phone Apps (Telegram, WhatsApp...)", delegate
            {
                CloseSharePopup();
                ShareRemotePathToAndroidApp(file.FullPath, "", fa ? "منوی اشتراک" : "Share Sheet");
            }));

            if (ThumbnailCacheService.IsImageFileName(file.Name))
            {
                sp.Children.Add(UiFactory.CreateMenuItemButton(_t, "Eye", fa ? "پیش‌نمایش سریع تصویر (Enter)" : "Quick Look Preview (Enter)", delegate
                {
                    CloseSharePopup();
                    OpenQuickLookImage(file);
                }, "Enter"));
            }

            sp.Children.Add(UiFactory.CreateMenuItemButton(_t, "Clipboard", fa ? "کپی فایل در کلیپ‌بورد ویندوز (Ctrl+V)" : "Copy File to Windows Clipboard (Ctrl+V)", delegate
            {
                CloseSharePopup();
                DownloadAndCopyToPcClipboardAsync(file);
            }, "Ctrl+V"));

            double popRad = _t.IsGlass ? 18.0 : 22.0;
            Border shell = UiFactory.CreateHighContrastPopupShell(_t, new Thickness(9, 8, 9, 8), sp, popRad);
            Window pop = new Window
            {
                SizeToContent = SizeToContent.WidthAndHeight,
                WindowStyle = WindowStyle.None, AllowsTransparency = true,
                Background = Brushes.Transparent, Topmost = true, ShowInTaskbar = false,
                Tag = "NoEntranceAnim", FontFamily = new FontFamily("Segoe UI, Tahoma"),
                Content = shell
            };
            Point pt = anchor.PointToScreen(new Point(0, anchor.ActualHeight + 4));
            PresentationSource ps = PresentationSource.FromVisual(this);
            double sx = (ps != null && ps.CompositionTarget != null) ? ps.CompositionTarget.TransformFromDevice.M11 : 1.0;
            double sy = (ps != null && ps.CompositionTarget != null) ? ps.CompositionTarget.TransformFromDevice.M22 : 1.0;
            pop.Left = Math.Max(8, Math.Min(SystemParameters.WorkArea.Right - 304, pt.X * sx - 240));
            pop.Top = Math.Max(8, Math.Min(SystemParameters.WorkArea.Bottom - 260, pt.Y * sy));
            pop.Loaded += delegate { LuminaMotion.AnimateMenuOpen(shell, 8.0, 175); };
            pop.Deactivated += delegate { CloseSharePopup(); };
            pop.KeyDown += delegate(object s, System.Windows.Input.KeyEventArgs e) { if (e.Key == System.Windows.Input.Key.Escape) CloseSharePopup(); };
            _sharePopupWin = pop;
            pop.Show();
        }

        private void ShareRemotePathToAndroidApp(string remotePath, string targetPkg, string appLabel)
        {
            bool fa = (_cfg.Lang == "FA");
            _txtStatus.Text = (fa ? "در حال باز کردن اشتراک‌گذاری در " : "Dispatching share to ") + appLabel + "...";
            ThreadPool.QueueUserWorkItem(delegate
            {
                CompanionBridgeService comp = CompanionBridgeService.Current;
                bool ok = (comp != null && comp.DispatchShareFileToApp(remotePath, targetPkg));
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (_isClosed) return;
                    _txtStatus.Text = ok
                        ? (fa ? ("✓ فایل در " + appLabel + " برای ارسال باز شد") : ("✓ Opened share sheet in " + appLabel))
                        : (fa ? "برای اشتراک‌گذاری مستقیم، اپ SyncFrame Link روی گوشی نصب و متصل باشد." : "Install & connect SyncFrame Link on phone for 1-click app sharing.");
                }));
            });
        }

        private void DownloadAndCopyToPcClipboardAsync(PhoneFileEntry file)
        {
            if (_busy || file == null) return;
            bool fa = (_cfg.Lang == "FA");
            _busy = true;
            _txtStatus.Text = (fa ? "در حال آماده‌سازی فایل برای کپی: " : "Preparing file for Windows clipboard: ") + file.Name;
            ThreadPool.QueueUserWorkItem(delegate
            {
                string tmpDir = Path.Combine(Path.GetTempPath(), "SyncFrame_ShareClip");
                try { if (!Directory.Exists(tmpDir)) Directory.CreateDirectory(tmpDir); } catch { }
                string dst = Path.Combine(tmpDir, file.Name);
                string dlErr;
                bool ok = _sync.DownloadFile(_target, file.FullPath, dst, file.SizeBytes, delegate { return _cancelRequested; }, null, out dlErr);
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    _busy = false;
                    if (ok && File.Exists(dst))
                    {
                        try
                        {
                            System.Collections.Specialized.StringCollection sc = new System.Collections.Specialized.StringCollection();
                            sc.Add(dst);
                            Clipboard.SetFileDropList(sc);
                            _txtStatus.Text = fa ? ("✓ فایل در کلیپ‌بورد کپی شد (با Ctrl+V در هر اپ ویندوز ارسال کن): " + file.Name) : ("✓ Copied file to PC Clipboard (Ctrl+V in any app): " + file.Name);
                        }
                        catch { _txtStatus.Text = "Clipboard error."; }
                    }
                    else _txtStatus.Text = "Share download failed: " + dlErr;
                }));
            });
        }

        private void UploadAndShareToActiveAppAsync(string localFile)
        {
            if (_busy || string.IsNullOrEmpty(localFile) || !File.Exists(localFile)) return;
            bool fa = (_cfg.Lang == "FA");
            _busy = true;
            _prgTransfer.Value = 0;
            string fname = Path.GetFileName(localFile);
            string targetPkg = "";
            string targetLbl = fa ? "منوی اشتراک گوشی" : "Phone Share Sheet";
            List<ChildAppWindowInfo> openApps = (_getOpenApps != null) ? _getOpenApps() : null;
            if (openApps != null && openApps.Count > 0)
            {
                targetPkg = openApps[0].PackageName;
                targetLbl = openApps[0].Label;
            }
            _txtStatus.Text = (fa ? "در حال ارسال به " : "Sending to ") + targetLbl + ": " + fname;

            ThreadPool.QueueUserWorkItem(delegate
            {
                string remoteDir = CompanionBridgeService.SharedExtFilesDir;
                _sync.EnsureRemoteDirectory(_target, remoteDir);
                string remotePath = remoteDir + "/" + fname;
                string upErr;
                bool ok = _sync.UploadFile(_target, localFile, remoteDir, delegate { return _cancelRequested; }, delegate(int pct, double mbps)
                {
                    Dispatcher.BeginInvoke(new Action(delegate { _prgTransfer.Value = pct; }));
                }, out upErr);

                Dispatcher.BeginInvoke(new Action(delegate
                {
                    _busy = false;
                    _prgTransfer.Value = ok ? 100 : 0;
                    if (ok) ShareRemotePathToAndroidApp(remotePath, targetPkg, targetLbl);
                    else _txtStatus.Text = "Upload failed: " + upErr;
                }));
            });
        }

        private List<PhoneFileEntry> GetSelectedEntries()
        {
            List<PhoneFileEntry> sel = new List<PhoneFileEntry>();
            foreach (object obj in _lstFiles.SelectedItems)
            {
                ListBoxItem lbi = obj as ListBoxItem;
                if (lbi != null && lbi.Tag is PhoneFileEntry) sel.Add((PhoneFileEntry)lbi.Tag);
            }
            return sel;
        }

        private void DownloadSelected()
        {
            List<PhoneFileEntry> sel = GetSelectedEntries();
            List<PhoneFileEntry> files = new List<PhoneFileEntry>();
            for (int i = 0; i < sel.Count; i++) if (!sel[i].IsDirectory) files.Add(sel[i]);
            if (files.Count == 0) { _txtStatus.Text = (_cfg.Lang == "FA") ? "یک یا چند فایل انتخاب کن." : "Select one or more files to download."; return; }
            DownloadFilesAsync(files);
        }

        private void DownloadFilesAsync(List<PhoneFileEntry> files)
        {
            if (_busy) return;
            _busy = true;
            _cancelRequested = false;
            _btnCancel.Visibility = Visibility.Visible;

            ThreadPool.QueueUserWorkItem(delegate
            {
                int okCount = 0;
                string lastErr = "";
                for (int i = 0; i < files.Count; i++)
                {
                    if (_cancelRequested) break;
                    PhoneFileEntry f = files[i];
                    string dst = Path.Combine(_localSyncDir, f.Name);
                    string err;
                    bool ok = _sync.DownloadFile(_target, f.FullPath, dst, f.SizeBytes, delegate { return _cancelRequested; }, delegate(int pct, double mbps)
                    {
                        Dispatcher.BeginInvoke(new Action(delegate
                        {
                            _prgTransfer.Value = pct;
                            _txtStatus.Text = string.Format("⬇ {0} — {1}% ({2:F1} MB/s)", f.Name, pct, mbps);
                        }));
                    }, out err);
                    if (ok) okCount++; else lastErr = err;
                }
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    _busy = false;
                    _btnCancel.Visibility = Visibility.Collapsed;
                    _prgTransfer.Value = 0;
                    _txtStatus.Text = _cancelRequested
                        ? "Transfer cancelled."
                        : (okCount == files.Count ? ("✓ Downloaded " + okCount + " file(s) to Downloads\\SyncFrameSync") : ("Downloaded " + okCount + "/" + files.Count + " | " + lastErr));
                }));
            });
        }

        private void UploadPicker()
        {
            if (_busy) return;
            Microsoft.Win32.OpenFileDialog dlg = new Microsoft.Win32.OpenFileDialog { Multiselect = true, Title = "Select files to upload to " + _currentDir };
            if (dlg.ShowDialog() == true && dlg.FileNames.Length > 0) UploadFilesAsync(dlg.FileNames);
        }

        private void UploadFilesAsync(string[] localFiles)
        {
            if (_busy) return;
            _busy = true;
            _cancelRequested = false;
            _btnCancel.Visibility = Visibility.Visible;

            ThreadPool.QueueUserWorkItem(delegate
            {
                // Expand dropped files & folders cleanly!
                List<KeyValuePair<string, string>> queue = new List<KeyValuePair<string, string>>();
                for (int i = 0; i < localFiles.Length; i++)
                {
                    string p = localFiles[i];
                    if (File.Exists(p)) queue.Add(new KeyValuePair<string, string>(p, _currentDir));
                    else if (Directory.Exists(p))
                    {
                        string baseDirName = Path.GetFileName(p.TrimEnd('\\', '/'));
                        string rootDst = _currentDir.TrimEnd('/') + "/" + baseDirName;
                        _sync.CreateFolder(_target, _currentDir, baseDirName);
                        foreach (string subFile in Directory.GetFiles(p, "*", SearchOption.AllDirectories))
                        {
                            string rel = subFile.Substring(p.Length).TrimStart('\\', '/');
                            string relDir = Path.GetDirectoryName(rel) ?? "";
                            string dstSub = string.IsNullOrEmpty(relDir) ? rootDst : (rootDst + "/" + relDir.Replace('\\', '/'));
                            if (!string.IsNullOrEmpty(relDir)) _sync.CreateFolder(_target, rootDst, relDir.Replace('\\', '/'));
                            queue.Add(new KeyValuePair<string, string>(subFile, dstSub));
                        }
                    }
                }

                int okCount = 0;
                string lastErr = "";
                for (int i = 0; i < queue.Count; i++)
                {
                    if (_cancelRequested) break;
                    string fp = queue[i].Key;
                    string dstDir = queue[i].Value;
                    string fn = Path.GetFileName(fp);
                    int idx1 = i + 1;
                    int tot = queue.Count;
                    string err;
                    bool ok = _sync.UploadFile(_target, fp, dstDir, delegate { return _cancelRequested; }, delegate(int pct, double mbps)
                    {
                        Dispatcher.BeginInvoke(new Action(delegate
                        {
                            _prgTransfer.Value = pct;
                            _txtStatus.Text = string.Format("⬆ ({0}/{1}) {2} — {3}% ({4:F1} MB/s)", idx1, tot, fn, pct, mbps);
                        }));
                    }, out err);
                    if (ok) okCount++; else lastErr = err;
                }
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    _busy = false;
                    _btnCancel.Visibility = Visibility.Collapsed;
                    _prgTransfer.Value = 0;
                    Navigate(_currentDir);
                    _txtStatus.Text = _cancelRequested ? "Upload cancelled." : ("✓ Uploaded " + okCount + " file(s)" + (string.IsNullOrEmpty(lastErr) ? "" : (" | " + lastErr)));
                }));
            });
        }

        private void CreateNewFolder()
        {
            if (_busy) return;
            string name = "NewFolder_" + DateTime.Now.ToString("HHmmss");
            string dir = _currentDir;
            _txtStatus.Text = (_cfg.Lang == "FA") ? "در حال ساخت پوشه..." : "Creating folder...";
            ThreadPool.QueueUserWorkItem(delegate
            {
                bool ok = _sync.CreateFolder(_target, dir, name);
                Dispatcher.BeginInvoke(new Action(delegate { if (ok) Navigate(dir); }));
            });
        }

        private void DeleteSelected()
        {
            if (_busy) return;
            List<PhoneFileEntry> sel = GetSelectedEntries();
            if (sel.Count == 0) return;
            bool isFaDel = (_cfg.Lang == "FA");
            string delMsg = isFaDel ? ("آیا از حذف " + sel.Count + " مورد انتخاب‌شده روی گوشی مطمئن هستید؟") : ("Delete " + sel.Count + " selected item(s) on phone?");
            if (!UiFactory.ShowConfirmDialog(this, _cfg, _t, isFaDel ? "حذف فایل" : "Delete Files", delMsg, isFaDel ? "حذف" : "Delete", isFaDel ? "انصراف" : "Cancel")) return;
            _busy = true;
            string dir = _currentDir;
            _txtStatus.Text = (_cfg.Lang == "FA") ? "در حال حذف..." : "Deleting selected item(s)...";
            ThreadPool.QueueUserWorkItem(delegate
            {
                for (int i = 0; i < sel.Count; i++) _sync.DeletePath(_target, sel[i].FullPath);
                Dispatcher.BeginInvoke(new Action(delegate { _busy = false; Navigate(dir); }));
            });
        }
    }
}
