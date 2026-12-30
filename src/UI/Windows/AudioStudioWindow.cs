using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using SyncFrame.Audio;
using SyncFrame.Core.Adb;
using SyncFrame.Core.Events;
using SyncFrame.Core.Models;
using SyncFrame.Core.Scrcpy;
using SyncFrame.Services;
using SyncFrame.UI.Theme;

namespace SyncFrame.UI.Windows
{
    public class AudioStudioWindow : Window
    {
        private readonly string _appVersion;
        private readonly string _baseDir;
        private readonly string _cfgPath;
        private readonly AppConfig _cfg;
        private readonly string _target;
        private readonly DeviceCapabilities _dev;
        private readonly ScrcpyCapabilities _scCaps;
        private readonly SessionFsm _fsm;
        private readonly AdbRunner _adb;
        private readonly ScrcpySessionManager _sc;
        private readonly AdbFileSyncService _fileSvc;
        private readonly AudioLibraryService _lib;
        private readonly PhoneQuickControlService _qsSvc;
        private ThemeTokens _t;
        private int _savedPhoneVol = -1;
        private int _phoneVolMax = 15;
        private int _phoneVolCur = 15;
        private bool _isOnlineServiceTrack = false;
        private readonly Border _onlineVizHost;
        private readonly Border[] _vizBars = new Border[9];
        private int _vizTick = 0;

        private readonly MediaPlayer _player = new MediaPlayer();
        private System.Windows.Interop.HwndSource _audHotkeySrc;
        private bool _audHotkeysReg;
        private readonly DispatcherTimer _tickTimer;
        private readonly DispatcherTimer _searchDebounce;

        private Border _shellRoot;
        private readonly Border _brandIconBox;
        private readonly Border _viewSegBox;
        private readonly Button _btnViewPro;
        private readonly Button _btnViewComp;
        private readonly Button _btnViewCov;
        private readonly Button _btnToggleLib;
        private readonly Button _btnToggleLyrics;
        private readonly Button _btnCoverSync;
        private readonly StackPanel _centerTools;
        private readonly Button _btnFav;

        private readonly ColumnDefinition _colDefLib;
        private readonly ColumnDefinition _colDefGap1;
        private readonly ColumnDefinition _colDefGap2;
        private readonly ColumnDefinition _colDefLyrics;
        private readonly Border _col1Card;
        private readonly Border _col2Card;
        private readonly Border _col3Card;
        private readonly Border _libTabBox;
        private readonly Border _leftWrap;
        private readonly Border _lyrBox;
        private readonly Border _fmtPill;

        private readonly Button _btnRootScope;
        private readonly Button _btnScan;
        private readonly TextBox _txtSearch;
        private readonly TextBlock _txtSearchPlaceholder;
        private readonly Button _tabFolders;
        private readonly Button _tabTracks;
        private readonly Button _tabPlaylists;
        private readonly StackPanel _leftList;
        private readonly TextBlock _txtLibStatus;
        private readonly Button _btnClearCache;

        private readonly Border _coverGlow;
        private readonly Border _coverArtBorder;
        private readonly Border _coverFallback;
        private readonly Border _volHud;
        private readonly TextBlock _txtVolHud;
        private readonly TextBlock _txtTrackTitle;
        private readonly TextBlock _txtTrackArtist;
        private readonly TextBlock _txtFormatBadge;
        private readonly Slider _sldSeek;
        private readonly TextBlock _txtCurTime;
        private readonly TextBlock _txtTotTime;
        private readonly Button _btnPrev;
        private readonly Button _btnPlayPause;
        private readonly Button _btnNext;
        private readonly Button _btnShuffle;
        private readonly Button _btnRepeat;
        private readonly Button _btnEngine;
        private readonly Button _btnPlayerPick;
        private readonly Button _btnDac;

        private readonly ScrollViewer _lyricsScroll;
        private readonly StackPanel _lyricsPanel;
        private readonly TextBlock _txtLyricsHeader;

        private List<AudioTrack> _allTracks = new List<AudioTrack>();
        private List<AudioFolder> _folders = new List<AudioFolder>();
        private List<AudioTrack> _queue = new List<AudioTrack>();
        private int _queueIndex = -1;
        private string _leftTab = "Folders";
        private int _selectedPlaylistIdx = 0;

        private bool _isPlaying = false;
        private bool _pendingAutoPlay = false;
        private int _streamWatchTick = 0;
        private volatile bool _isClosed = false;
        private readonly bool _embeddedInDex;
        private volatile bool _streamStarting = false;
        private Action<CompanionMediaState> _companionMediaHandler;
        private Action<int, int> _companionVolHandler;
        private Action<string> _companionDiscHandler;
        private Action<ChromaticPaletteEventArgs> _chromaticHandler;
        private Action<int> _unifiedVolHandler;
        private volatile bool _phonePollInFlight = false;
        private int _phonePollCounter = 0;
        private string _lastPhoneTitle = "";
        private string _lastAppliedAccentHex = "";
        private double _phonePosSec = 0.0;
        private double _phoneDurSec = 0.0;
        private bool _isSeeking = false;
        private bool _shuffle = false;
        private bool _repeatOne = false;
        private List<LrcLine> _lyrics = new List<LrcLine>();
        private List<Border> _lyricRowBorders = new List<Border>();
        private int _activeLyricIdx = -1;
        private DateTime _manualScrollPauseUntil = DateTime.MinValue;
        private DateTime _volHudHideAt = DateTime.MinValue;
        private ImageSource _currentCoverSource;
        private AudioCapsuleWindow _capsule;
        private AudioCoverWindow _coverWin;
        private bool _switchingMiniMode = false;
        private bool _prevLibOpen = true;
        private bool _recentExpanded = false;
        private int _playRequestSeq = 0;
        private int _phoneMetaSeq = 0;
        private AudioTrack _activePhoneMatchedTrack = null;
        private double _pendingSeekSec = -1.0;
        private List<AudioPlayerChoice> _cachedPhoneApps = new List<AudioPlayerChoice>();
        private volatile bool _phoneAppsLoaded = false;
        private readonly Random _rng = new Random();

        public string NextAction { get; private set; }

        public AudioStudioWindow(
            string appVersion,
            string baseDir,
            string cfgPath,
            AppConfig cfg,
            string target,
            DeviceCapabilities dev,
            ScrcpyCapabilities scCaps,
            SessionFsm fsm,
            AdbRunner adb,
            ScrcpySessionManager sc,
            bool embeddedInDex = false)
        {
            _appVersion = appVersion;
            _baseDir = baseDir;
            _cfgPath = cfgPath;
            _cfg = cfg;
            _target = target;
            _dev = dev;
            _scCaps = scCaps;
            _fsm = fsm;
            _adb = adb;
            _sc = sc;
            _embeddedInDex = embeddedInDex;
            _fileSvc = new AdbFileSyncService(adb);
            _lib = new AudioLibraryService(adb, _fileSvc, baseDir, cfg.AudioCacheFolder);
            _qsSvc = new PhoneQuickControlService(adb);
            _t = ThemeTokens.FromConfig(cfg);
            NextAction = "Exit";
            bool fa = (cfg.Lang == "FA");

            Title = "SyncFrame — Audio";
            Width = 1020;
            Height = 640;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ShowInTaskbar = true;
            FontFamily = new FontFamily("Segoe UI, Tahoma");

            _player.Volume = cfg.AudioVolume;
            _player.MediaOpened += delegate
            {
                if (_isClosed) return;
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (_isClosed || !_cfg.AudioPlayOnPc) return;
                    _player.IsMuted = false;
                    _player.Volume = _cfg.AudioVolume;
                    if (_pendingAutoPlay)
                    {
                        _pendingAutoPlay = false;
                        if (_pendingSeekSec > 0.5)
                        {
                            _player.Position = TimeSpan.FromSeconds(_pendingSeekSec);
                            _pendingSeekSec = -1.0;
                        }
                        else
                        {
                            _player.Position = TimeSpan.Zero;
                        }
                        _player.Play();
                        _isPlaying = true;
                        _btnPlayPause.Content = VectorIcons.Create("Pause", 20, _t.OnPrimary);
                    }
                }));
            };
            _player.MediaEnded += delegate
            {
                if (_isClosed) return;
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (_isClosed) return;
                    if (_repeatOne && _queueIndex >= 0) { _player.Position = TimeSpan.Zero; _player.Play(); }
                    else PlayNext();
                }));
            };
            _player.MediaFailed += delegate(object s, ExceptionEventArgs e)
            {
                if (_isClosed) return;
                string err = (e != null && e.ErrorException != null) ? e.ErrorException.Message : "Codec unsupported";
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    _isPlaying = false;
                    _btnPlayPause.Content = VectorIcons.Create("Play", 20, _t.OnPrimary);
                    _txtFormatBadge.Text = "AUDIO ERR: " + (err.Length > 38 ? err.Substring(0, 38) : err);
                }));
            };

            Grid master = new Grid();
            master.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            master.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            // ==================== SMART ADAPTIVE 1/2-ROW HEADER BAR (ZERO OVERLAP!) ====================
            Grid topBar = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            topBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            topBar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            topBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            topBar.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            topBar.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            StackPanel brand = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _brandIconBox = new Border { Width = 30, Height = 30, CornerRadius = new CornerRadius(10), Background = ThemeTokens.BrushOf(_t.PrimaryCont), Margin = new Thickness(0, 0, 8, 0), Child = VectorIcons.Create("Audio", 15, _t.OnPrimaryCont) };
            brand.Children.Add(_brandIconBox);
            brand.Children.Add(new TextBlock { Text = AppStrings.Get(cfg.Lang, "AudioTitle"), Foreground = ThemeTokens.BrushOf(_t.OnSurface), FontSize = 13.4, FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center });
            Grid.SetColumn(brand, 0);
            topBar.Children.Add(brand);

            // Center: 3-Way View Switcher (Pro | Compact | Cover) + Panel Toggles (Library | Lyrics | Cover Sync)
            _centerTools = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };

            StackPanel viewSeg = new StackPanel { Orientation = Orientation.Horizontal };
            _btnViewPro = UiFactory.CreatePillButton(fa ? "استودیو" : "Pro", _t.Primary, _t.OnPrimary, 26, 9, 9.2);
            _btnViewPro.Padding = new Thickness(10, 0, 10, 0);
            _btnViewComp = UiFactory.CreatePillButton(fa ? "کامپکت" : "Compact", "Transparent", _t.OnSurfaceVar, 26, 9, 9.2);
            _btnViewComp.Padding = new Thickness(10, 0, 10, 0);
            _btnViewComp.ToolTip = fa ? "نوار شناور موزیک (Compact Dynamic Bar)" : "Switch to Compact Music Dynamic Bar";
            _btnViewComp.Click += delegate { EnterCompactMode(); };
            _btnViewCov = UiFactory.CreatePillButton(fa ? "کاور" : "Cover", "Transparent", _t.OnSurfaceVar, 26, 9, 9.2);
            _btnViewCov.Padding = new Thickness(10, 0, 10, 0);
            _btnViewCov.ToolTip = fa ? "پلیر تمام‌کاور شناور (Cover Player)" : "Switch to Art-First Floating Cover Player";
            _btnViewCov.Click += delegate { EnterCoverMode(); };
            viewSeg.Children.Add(_btnViewPro); viewSeg.Children.Add(_btnViewComp); viewSeg.Children.Add(_btnViewCov);
            _viewSegBox = new Border { Background = ThemeTokens.BrushOf(_t.SurfaceLow), CornerRadius = new CornerRadius(11), Padding = new Thickness(2.5), Margin = new Thickness(0, 0, 8, 0), Child = viewSeg };
            _centerTools.Children.Add(_viewSegBox);

            _btnToggleLib = UiFactory.CreatePillButton(fa ? "📁 پوشه‌ها" : "📁 Library", _cfg.AudioLibOpen ? _t.PrimaryCont : _t.SurfaceHigh, _cfg.AudioLibOpen ? _t.OnPrimaryCont : _t.OnSurfaceVar, 26, 9, 9.0);
            _btnToggleLib.Padding = new Thickness(8, 0, 8, 0); _btnToggleLib.Margin = new Thickness(0, 0, 4, 0);
            _btnToggleLib.ToolTip = fa ? "باز و بسته کردن پنل پوشه‌ها و پلی‌لیست" : "Show / Hide Left Library Panel";
            _btnToggleLib.Click += delegate { _cfg.AudioLibOpen = !_cfg.AudioLibOpen; ConfigStore.SaveAtomic(_cfgPath, _cfg); ApplyColumnVisibility(true); };

            _btnToggleLyrics = UiFactory.CreatePillButton(fa ? "💬 لایریکس" : "💬 Lyrics", _cfg.AudioLyricsOpen ? _t.PrimaryCont : _t.SurfaceHigh, _cfg.AudioLyricsOpen ? _t.OnPrimaryCont : _t.OnSurfaceVar, 26, 9, 9.0);
            _btnToggleLyrics.Padding = new Thickness(8, 0, 8, 0); _btnToggleLyrics.Margin = new Thickness(0, 0, 4, 0);
            _btnToggleLyrics.ToolTip = fa ? "باز و بسته کردن پنل متن آهنگ" : "Show / Hide Right Lyrics Panel";
            _btnToggleLyrics.Click += delegate { _cfg.AudioLyricsOpen = !_cfg.AudioLyricsOpen; ConfigStore.SaveAtomic(_cfgPath, _cfg); ApplyColumnVisibility(true); };

            _btnCoverSync = UiFactory.CreatePillButton("🎨", _cfg.AudioDynamicCoverTheme ? _t.PrimaryCont : _t.SurfaceHigh, _cfg.AudioDynamicCoverTheme ? _t.OnPrimaryCont : _t.OnSurfaceVar, 26, 9, 10.0);
            _btnCoverSync.Width = 28; _btnCoverSync.Padding = new Thickness(0);
            _btnCoverSync.ToolTip = fa ? "تطبیق کامل رنگ کل پلیر با کاور آهنگ" : "Full-UI Dynamic Album-Cover Theme Color Sync";
            _btnCoverSync.Click += delegate
            {
                _cfg.AudioDynamicCoverTheme = !_cfg.AudioDynamicCoverTheme;
                ConfigStore.SaveAtomic(_cfgPath, _cfg);
                if (!_cfg.AudioDynamicCoverTheme) ApplyAccentColor(_cfg.SeedHex);
                else { _btnCoverSync.Background = ThemeTokens.BrushOf(_t.PrimaryCont); _btnCoverSync.Foreground = ThemeTokens.BrushOf(_t.OnPrimaryCont); }
            };
            _centerTools.Children.Add(_btnToggleLib); _centerTools.Children.Add(_btnToggleLyrics); _centerTools.Children.Add(_btnCoverSync);
            Grid.SetRow(_centerTools, 0); Grid.SetColumn(_centerTools, 1);
            topBar.Children.Add(_centerTools);

            StackPanel topRight = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
            Button bBug = UiFactory.CreateIconButton("Debug", 13, _t.WarnAmber, _t.SurfaceHigh, 28, AppStrings.Get(cfg.Lang, "BugTitle"));
            bBug.Margin = new Thickness(0, 0, 4, 0);
            bBug.Click += delegate { new BugReporterWindow(_appVersion, _baseDir, "Audio", _cfg, _dev, _scCaps, _fsm, _adb, _sc).ShowDialog(); };

            Button bBack = UiFactory.CreateIconButton("Refresh", 12, _t.OnSurface, _t.SurfaceHigh, 28, fa ? "بازگشت به لانچر" : "Back to Launcher");
            bBack.Margin = new Thickness(0, 0, 4, 0);
            bBack.Click += delegate { NextAction = "Reconnect"; Close(); };

            Button bMin = UiFactory.CreateIconButton("Minimize", 12, _t.OnSurface, _t.SurfaceHigh, 28, fa ? "کوچک کردن در تسک‌بار" : "Minimize to Taskbar");
            bMin.Margin = new Thickness(0, 0, 4, 0);
            bMin.Click += delegate { WindowState = WindowState.Minimized; };

            Button bClose = UiFactory.CreateIconButton("Close", 11, _t.OnErrCont, _t.ErrCont, 28, fa ? "خروج" : "Exit");
            bClose.Click += delegate { NextAction = "Exit"; Close(); };

            topRight.Children.Add(bBug); topRight.Children.Add(bBack); topRight.Children.Add(bMin); topRight.Children.Add(bClose);
            Grid.SetColumn(topRight, 2);
            topBar.Children.Add(topRight);

            Grid.SetRow(topBar, 0);
            master.Children.Add(topBar);

            // ==================== 3-COLUMN COLLAPSIBLE STUDIO GRID ====================
            Grid cols = new Grid();
            _colDefLib = new ColumnDefinition { Width = new GridLength(1.04, GridUnitType.Star) };
            _colDefGap1 = new ColumnDefinition { Width = new GridLength(12) };
            ColumnDefinition colDefCenter = new ColumnDefinition { Width = new GridLength(1.22, GridUnitType.Star) };
            _colDefGap2 = new ColumnDefinition { Width = new GridLength(12) };
            _colDefLyrics = new ColumnDefinition { Width = new GridLength(1.06, GridUnitType.Star) };
            cols.ColumnDefinitions.Add(_colDefLib);
            cols.ColumnDefinitions.Add(_colDefGap1);
            cols.ColumnDefinitions.Add(colDefCenter);
            cols.ColumnDefinitions.Add(_colDefGap2);
            cols.ColumnDefinitions.Add(_colDefLyrics);

            // ========== COLUMN 1: LIBRARY + FOLDER SCOPE PICKER + SMART SEARCH + CACHE MANAGER ==========
            Grid col1 = new Grid();
            col1.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            col1.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            col1.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            col1.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            col1.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            // Folder Scope Picker Row (Choose specific folder + subfolders OR All Phone AUTO!)
            Grid rootRow = new Grid { Margin = new Thickness(0, 0, 0, 7) };
            rootRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            rootRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(5) });
            rootRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _btnRootScope = UiFactory.CreatePillButton(FormatScopeLabel(_cfg.AudioMusicRoot), _t.SurfaceHigh, _t.OnSurface, 30, 10, 9.4);
            _btnRootScope.HorizontalContentAlignment = HorizontalAlignment.Left;
            _btnRootScope.ToolTip = fa ? "انتخاب پوشه مرجع (نمایش فقط موزیک‌های یک پوشه خاص + زیرپوشه‌هایش یا کل گوشی)" : "Select Music Scope (Show ONLY tracks inside a specific folder + subfolders, or All Phone)";
            _btnRootScope.Click += delegate { OpenScopeDropdown(); };
            Grid.SetColumn(_btnRootScope, 0);
            rootRow.Children.Add(_btnRootScope);

            _btnScan = UiFactory.CreateIconButton("Refresh", 13, _t.OnPrimary, _t.Primary, 30, fa ? "اسکن مجدد پوشه انتخابی" : "Rescan Selected Music Scope");
            _btnScan.Click += delegate { ScanLibrary(); };
            Grid.SetColumn(_btnScan, 2);
            rootRow.Children.Add(_btnScan);
            Grid.SetRow(rootRow, 0);
            col1.Children.Add(rootRow);

            // Tabs
            Grid libTabs = new Grid();
            libTabs.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            libTabs.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(3) });
            libTabs.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            libTabs.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(3) });
            libTabs.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            _tabFolders = UiFactory.CreatePillButton(fa ? "پوشه‌ها" : "Folders", _t.PrimaryCont, _t.OnPrimaryCont, 25, 9, 9.2);
            _tabTracks = UiFactory.CreatePillButton(fa ? "آهنگ‌ها" : "Tracks", "Transparent", _t.OnSurfaceVar, 25, 9, 9.2);
            _tabPlaylists = UiFactory.CreatePillButton(fa ? "پلی‌لیست" : "Playlists", "Transparent", _t.OnSurfaceVar, 25, 9, 9.2);
            _tabFolders.Click += delegate { SwitchLeftTab("Folders"); };
            _tabTracks.Click += delegate { SwitchLeftTab("Tracks"); };
            _tabPlaylists.Click += delegate { SwitchLeftTab("Playlists"); };
            Grid.SetColumn(_tabFolders, 0); Grid.SetColumn(_tabTracks, 2); Grid.SetColumn(_tabPlaylists, 4);
            libTabs.Children.Add(_tabFolders); libTabs.Children.Add(_tabTracks); libTabs.Children.Add(_tabPlaylists);
            _libTabBox = new Border { Background = ThemeTokens.BrushOf(_t.SurfaceLow), CornerRadius = new CornerRadius(11), Padding = new Thickness(2.5), Margin = new Thickness(0, 0, 0, 7), Child = libTabs };
            Grid.SetRow(_libTabBox, 1);
            col1.Children.Add(_libTabBox);

            // Smart Search Box with visible placeholder & 120ms debounce!
            Grid searchHost = new Grid { Margin = new Thickness(0, 0, 0, 7) };
            _txtSearch = UiFactory.CreateTextBox(_t, 30, 10.4);
            _txtSearchPlaceholder = new TextBlock
            {
                Text = fa ? "🔍 جستجوی پوشه، آهنگ یا خواننده..." : "🔍 Search folders, tracks, artists...",
                Foreground = ThemeTokens.BrushOf(_t.OnSurfaceVar),
                Opacity = 0.60,
                FontSize = 9.8,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(12, 0, 12, 0),
                IsHitTestVisible = false
            };
            _searchDebounce = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) };
            _searchDebounce.Tick += delegate { _searchDebounce.Stop(); RenderLeftList(); };
            _txtSearch.TextChanged += delegate
            {
                _txtSearchPlaceholder.Visibility = string.IsNullOrEmpty(_txtSearch.Text) ? Visibility.Visible : Visibility.Collapsed;
                _searchDebounce.Stop();
                _searchDebounce.Start();
            };
            searchHost.Children.Add(_txtSearch);
            searchHost.Children.Add(_txtSearchPlaceholder);
            Grid.SetRow(searchHost, 2);
            col1.Children.Add(searchHost);

            _leftList = new StackPanel();
            ScrollViewer svLeft = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = _leftList };
            _leftWrap = new Border { Background = ThemeTokens.BrushOf(_t.SurfaceLow), CornerRadius = new CornerRadius(14), Padding = new Thickness(5), Child = svLeft };
            Grid.SetRow(_leftWrap, 3);
            col1.Children.Add(_leftWrap);

            // Footer: Track/Folder count + Live Cache Size & 1-Click Clear Cache!
            DockPanel libFooter = new DockPanel { Margin = new Thickness(2, 6, 2, 0) };
            _btnClearCache = UiFactory.CreatePillButton("🗑 0 MB", _t.SurfaceHigh, _t.OnSurfaceVar, 22, 8, 8.4);
            _btnClearCache.Padding = new Thickness(7, 0, 7, 0);
            _btnClearCache.ToolTip = (fa ? "مدیریت کش صوتی — مسیر ذخیره: " : "Audio Cache Manager — Folder: ") + _lib.CacheDir;
            _btnClearCache.Click += delegate { OpenCacheManagerMenu(); };
            DockPanel.SetDock(_btnClearCache, Dock.Right);
            libFooter.Children.Add(_btnClearCache);

            _txtLibStatus = new TextBlock { Text = fa ? "در حال اسکن کتابخانه..." : "Scanning library...", Foreground = ThemeTokens.BrushOf(_t.OnSurfaceVar), FontSize = 8.9, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
            libFooter.Children.Add(_txtLibStatus);
            Grid.SetRow(libFooter, 4);
            col1.Children.Add(libFooter);

            _col1Card = new Border { Background = ThemeTokens.BrushOf(_t.SurfaceCont), BorderBrush = ThemeTokens.BrushOf(_t.WinBorder2), BorderThickness = new Thickness(0.9), CornerRadius = new CornerRadius(18), Padding = new Thickness(10), Child = col1 };
            Grid.SetColumn(_col1Card, 0);
            cols.Children.Add(_col1Card);

            // ========== COLUMN 2: FLUSH TOP/LEFT/RIGHT EDGE-FADED HERO COVER + SLEEK SEEKBAR + SMART DOCK ==========
            Grid col2Outer = new Grid();
            col2Outer.RowDefinitions.Add(new RowDefinition { Height = new GridLength(308) });
            col2Outer.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            // Flush to TOP, LEFT, and RIGHT edges of center card with soft feathered edge fade & deep bottom melt!
            Grid coverWrap = new Grid { HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch, Cursor = Cursors.Hand, ClipToBounds = true };
            coverWrap.ToolTip = fa ? "اسکرول موس = تغییر ولوم | کلیک = حالت Cover Card" : "Mouse wheel = Volume | Click = Switch to Cover Card";

            _coverGlow = new Border
            {
                Height = 250,
                Margin = new Thickness(16, 12, 16, 20),
                CornerRadius = new CornerRadius(28),
                Background = ThemeTokens.BrushOf(_t.Primary),
                Opacity = 0.22,
                Effect = new BlurEffect { Radius = 36 },
                IsHitTestVisible = false
            };

            _coverFallback = new Border
            {
                CornerRadius = new CornerRadius(18, 18, 0, 0),
                Background = ThemeTokens.GradientOf(_t.PrimaryCont, _t.SurfaceHigh),
                Child = VectorIcons.Create("Audio", 68, _t.OnPrimaryCont, 1.5)
            };

            LinearGradientBrush vertFade = new LinearGradientBrush { StartPoint = new Point(0.5, 0.0), EndPoint = new Point(0.5, 1.0) };
            vertFade.GradientStops.Add(new GradientStop(Color.FromArgb(190, 255, 255, 255), 0.0));
            vertFade.GradientStops.Add(new GradientStop(Color.FromArgb(255, 255, 255, 255), 0.07));
            vertFade.GradientStops.Add(new GradientStop(Color.FromArgb(255, 255, 255, 255), 0.70));
            vertFade.GradientStops.Add(new GradientStop(Color.FromArgb(115, 255, 255, 255), 0.88));
            vertFade.GradientStops.Add(new GradientStop(Color.FromArgb(0, 255, 255, 255), 1.0));
            vertFade.Freeze();

            LinearGradientBrush horizFade = new LinearGradientBrush { StartPoint = new Point(0.0, 0.5), EndPoint = new Point(1.0, 0.5) };
            horizFade.GradientStops.Add(new GradientStop(Color.FromArgb(145, 255, 255, 255), 0.0));
            horizFade.GradientStops.Add(new GradientStop(Color.FromArgb(255, 255, 255, 255), 0.07));
            horizFade.GradientStops.Add(new GradientStop(Color.FromArgb(255, 255, 255, 255), 0.93));
            horizFade.GradientStops.Add(new GradientStop(Color.FromArgb(145, 255, 255, 255), 1.0));
            horizFade.Freeze();

            // Rounded Top-Left & Top-Right (17.5px) Border painted with dead-center ImageBrush + soft edge fade!
            _coverArtBorder = new Border { CornerRadius = new CornerRadius(17.5, 17.5, 0, 0), Visibility = Visibility.Collapsed, OpacityMask = horizFade };
            Border imgFadeHost = new Border { CornerRadius = new CornerRadius(17.5, 17.5, 0, 0), OpacityMask = vertFade, Child = _coverArtBorder };

            _txtVolHud = new TextBlock { Text = "🔊 78%", Foreground = Brushes.White, FontSize = 13, FontWeight = FontWeights.Bold };
            _volHud = new Border
            {
                Background = ThemeTokens.BrushOf(_t.GlassCapsuleBg),
                CornerRadius = new CornerRadius(14),
                Padding = new Thickness(14, 7, 14, 7),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Visibility = Visibility.Collapsed,
                IsHitTestVisible = false,
                Child = _txtVolHud
            };
            // Simple Animated 9-Bar Equalizer Visualizer (shown ONLY for Online Streaming Services when cover art is unavailable!)
            StackPanel vizRow = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Height = 124 };
            double[] baseH = new double[] { 24, 48, 72, 96, 110, 88, 64, 44, 26 };
            for (int vi = 0; vi < _vizBars.Length; vi++)
            {
                Border bar = new Border
                {
                    Width = 9,
                    Height = baseH[vi],
                    CornerRadius = new CornerRadius(4.5),
                    Margin = new Thickness(4, 0, 4, 0),
                    VerticalAlignment = VerticalAlignment.Center,
                    Background = ThemeTokens.BrushOf(_t.Primary),
                    Opacity = 0.88
                };
                _vizBars[vi] = bar;
                vizRow.Children.Add(bar);
            }
            _onlineVizHost = new Border
            {
                CornerRadius = new CornerRadius(17.5, 17.5, 0, 0),
                Background = ThemeTokens.GradientOf(_t.PrimaryCont, _t.SurfaceLow),
                Visibility = Visibility.Collapsed,
                OpacityMask = vertFade,
                Child = vizRow
            };

            // Heart (♥) Favorite Button anchored cleanly at the TOP-LEFT corner of the Cover!
            _btnFav = UiFactory.CreateIconButton("Heart", 14, "#FFFFFFFF", "#960A0E1A", 32, fa ? "افزودن / حذف از پلی‌لیست فعال" : "Add / Remove from Active Playlist");
            _btnFav.HorizontalAlignment = HorizontalAlignment.Left;
            _btnFav.VerticalAlignment = VerticalAlignment.Top;
            _btnFav.Margin = new Thickness(11, 11, 0, 0);
            _btnFav.Click += delegate(object s, RoutedEventArgs e) { e.Handled = true; LuminaMotion.AnimateScalePop(_btnFav, 1.20, 180); ToggleCurrentTrackFavorite(); };

            coverWrap.Children.Add(_coverGlow);
            coverWrap.Children.Add(_coverFallback);
            coverWrap.Children.Add(_onlineVizHost);
            coverWrap.Children.Add(imgFadeHost);
            coverWrap.Children.Add(_btnFav);
            coverWrap.Children.Add(_volHud);
            coverWrap.MouseWheel += delegate(object s, MouseWheelEventArgs e) { AdjustVolume(e.Delta); };
            coverWrap.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                if (!GlassWindowHelper.IsInteractiveSource(e.OriginalSource as DependencyObject)) EnterCoverMode();
            };
            Grid.SetRow(coverWrap, 0);
            col2Outer.Children.Add(coverWrap);

            StackPanel col2 = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 2, 12, 12) };

            _txtTrackTitle = new TextBlock { Text = fa ? "یک پوشه یا آهنگ انتخاب کن" : "Select a folder or track", Foreground = ThemeTokens.BrushOf(_t.OnSurface), FontSize = 15.8, FontWeight = FontWeights.Bold, TextAlignment = TextAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(8, 0, 8, 2) };
            _txtTrackArtist = new TextBlock { Text = "SyncFrame Native Audio Engine", Foreground = ThemeTokens.BrushOf(_t.OnSurfaceVar), FontSize = 10.8, TextAlignment = TextAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(8, 0, 8, 6) };
            _txtFormatBadge = new TextBlock { Text = "READY • HI-RES LOSSLESS", Foreground = ThemeTokens.BrushOf(_t.Primary), FontSize = 8.4, FontWeight = FontWeights.Bold };
            _fmtPill = new Border { HorizontalAlignment = HorizontalAlignment.Center, Background = ThemeTokens.BrushOf(_t.SurfaceLow), CornerRadius = new CornerRadius(8), Padding = new Thickness(10, 2.5, 10, 2.5), Margin = new Thickness(0, 0, 0, 10), Child = _txtFormatBadge };
            col2.Children.Add(_txtTrackTitle);
            col2.Children.Add(_txtTrackArtist);
            col2.Children.Add(_fmtPill);

            // Sleek Custom Slim SeekBar!
            _sldSeek = new Slider { Minimum = 0, Maximum = 100, Value = 0, Margin = new Thickness(10, 0, 10, 1), Style = UiFactory.BuildSlimSliderStyle(_t) };
            _sldSeek.PreviewMouseLeftButtonDown += delegate { _isSeeking = true; };
            _sldSeek.PreviewMouseLeftButtonUp += delegate
            {
                _isSeeking = false;
                if (_cfg.AudioPlayOnPc && _player.NaturalDuration.HasTimeSpan)
                {
                    _player.Position = TimeSpan.FromSeconds(_sldSeek.Value);
                }
                else if (!_cfg.AudioPlayOnPc && _phoneDurSec > 1.0)
                {
                    double targetSec = Math.Max(0.0, Math.Min(_phoneDurSec, _sldSeek.Value));
                    _phonePosSec = targetSec;
                    _txtCurTime.Text = FormatTime(targetSec);
                    CompanionBridgeService comp = CompanionBridgeService.Current;
                    if (comp != null && comp.IsConnected)
                    {
                        comp.SeekMedia((long)(targetSec * 1000.0));
                    }
                    else
                    {
                        _txtLibStatus.Text = (_cfg.Lang == "FA") ? "برای جابه‌جایی سیک‌بار گوشی، SyncFrame Link را وصل کنید" : "Connect SyncFrame Link companion for live Phone SeekBar";
                    }
                }
            };
            col2.Children.Add(_sldSeek);

            Grid timeRow = new Grid { Margin = new Thickness(12, 0, 12, 10) };
            _txtCurTime = new TextBlock { Text = "00:00", Foreground = ThemeTokens.BrushOf(_t.OnSurfaceVar), FontSize = 9.4, HorizontalAlignment = HorizontalAlignment.Left };
            _txtTotTime = new TextBlock { Text = "00:00", Foreground = ThemeTokens.BrushOf(_t.OnSurfaceVar), FontSize = 9.4, HorizontalAlignment = HorizontalAlignment.Right };
            timeRow.Children.Add(_txtCurTime);
            timeRow.Children.Add(_txtTotTime);
            col2.Children.Add(timeRow);

            // Primary Transport Row
            StackPanel transport = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 13) };
            _btnShuffle = UiFactory.CreateIconButton("Shuffle", 14, _t.OnSurfaceVar, "Transparent", 34, fa ? "پخش تصادفی" : "Shuffle");
            _btnShuffle.Click += delegate { _shuffle = !_shuffle; _btnShuffle.Background = ThemeTokens.BrushOf(_shuffle ? _t.PrimaryCont : "Transparent"); };

            _btnPrev = UiFactory.CreateIconButton("Prev", 17, _t.OnSurface, _t.SurfaceHigh, 38, fa ? "آهنگ قبلی" : "Previous");
            _btnPrev.Margin = new Thickness(8, 0, 8, 0);
            _btnPrev.Click += delegate { PlayPrev(); };

            _btnPlayPause = UiFactory.CreateIconButton("Play", 20, _t.OnPrimary, _t.Primary, 48, fa ? "پخش / مکث" : "Play / Pause");
            _btnPlayPause.Click += delegate { TogglePlayPause(); };

            _btnNext = UiFactory.CreateIconButton("Next", 17, _t.OnSurface, _t.SurfaceHigh, 38, fa ? "آهنگ بعدی" : "Next");
            _btnNext.Margin = new Thickness(8, 0, 8, 0);
            _btnNext.Click += delegate { PlayNext(); };

            _btnRepeat = UiFactory.CreateIconButton("Repeat", 14, _t.OnSurfaceVar, "Transparent", 34, fa ? "تکرار تک‌آهنگ" : "Repeat One");
            _btnRepeat.Click += delegate { _repeatOne = !_repeatOne; _btnRepeat.Background = ThemeTokens.BrushOf(_repeatOne ? _t.PrimaryCont : "Transparent"); };

            transport.Children.Add(_btnShuffle);
            transport.Children.Add(_btnPrev);
            transport.Children.Add(_btnPlayPause);
            transport.Children.Add(_btnNext);
            transport.Children.Add(_btnRepeat);
            col2.Children.Add(transport);

            // Smart 3-Pill Bottom Utility Dock: [PC/Phone Mode] | [Player Picker] | [DAC Output]
            Grid utilDock = new Grid { Margin = new Thickness(4, 0, 4, 0) };
            utilDock.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            utilDock.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(5) });
            utilDock.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            utilDock.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(5) });
            utilDock.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.95, GridUnitType.Star) });

            _btnEngine = UiFactory.CreatePillButton(_cfg.AudioPlayOnPc ? (fa ? "💻 پخش PC" : "💻 PC Mode") : (fa ? "📱 پخش گوشی" : "📱 Phone Live"), _t.PrimaryCont, _t.OnPrimaryCont, 30, 11, 9.0);
            _btnEngine.Padding = new Thickness(6, 0, 6, 0);
            _btnEngine.ToolTip = fa ? "جابه‌جایی بین پخش محلی FLAC روی سیستم و استریم زنده گوشی" : "Switch between PC Local FLAC Engine and Live Phone Stream";
            _btnEngine.Click += delegate { ToggleAudioEngine(); };
            Grid.SetColumn(_btnEngine, 0);
            utilDock.Children.Add(_btnEngine);

            _btnPlayerPick = UiFactory.CreatePillButton(fa ? "▶ پلیر ▾" : "▶ Player ▾", _t.SurfaceHigh, _t.OnSurface, 30, 11, 9.0);
            _btnPlayerPick.Padding = new Thickness(6, 0, 6, 0);
            _btnPlayerPick.ToolTip = fa ? "انتخاب برنامه پخش (موتور داخلی، foobar2000، AIMP، VLC یا اپلیکیشن موزیک روی گوشی)" : "Choose Playback App (Built-in, foobar2000, AIMP, VLC, or Phone Music Apps)";
            _btnPlayerPick.Click += delegate { OpenPlayerPicker(); };
            Grid.SetColumn(_btnPlayerPick, 2);
            utilDock.Children.Add(_btnPlayerPick);

            _btnDac = UiFactory.CreatePillButton(fa ? "🎧 DAC ▾" : "🎧 DAC ▾", _t.SurfaceHigh, _t.OnSurface, 30, 11, 9.0);
            _btnDac.Padding = new Thickness(6, 0, 6, 0);
            _btnDac.ToolTip = fa ? "انتخاب کارت صدا / DAC خروجی ویندوز" : "Select Windows Audio Output / USB DAC";
            _btnDac.Click += delegate { OpenDacPicker(); };
            Grid.SetColumn(_btnDac, 4);
            utilDock.Children.Add(_btnDac);
            col2.Children.Add(utilDock);

            Grid.SetRow(col2, 1);
            col2Outer.Children.Add(col2);
            _col2Card = new Border { Background = ThemeTokens.BrushOf(_t.SurfaceCont), BorderBrush = ThemeTokens.BrushOf(_t.WinBorder2), BorderThickness = new Thickness(0.9), CornerRadius = new CornerRadius(18), Padding = new Thickness(0), ClipToBounds = true, Child = col2Outer };
            Grid.SetColumn(_col2Card, 2);
            cols.Children.Add(_col2Card);

            // ========== COLUMN 3: COLLAPSIBLE CENTERED BILINGUAL LYRICS ==========
            Grid col3 = new Grid();
            col3.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            col3.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            _txtLyricsHeader = new TextBlock { Text = fa ? "متن آهنگ دوزبانه (کلیک برای پرش)" : "Dual-Language Lyrics (Click to Seek)", Foreground = ThemeTokens.BrushOf(_t.Primary), FontSize = 10.6, FontWeight = FontWeights.Bold, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 8) };
            Grid.SetRow(_txtLyricsHeader, 0);
            col3.Children.Add(_txtLyricsHeader);

            _lyricsPanel = new StackPanel { Margin = new Thickness(4, 30, 4, 80) };
            _lyricsScroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = _lyricsPanel };
            _lyricsScroll.PreviewMouseWheel += delegate { _manualScrollPauseUntil = DateTime.Now.AddSeconds(4.5); };
            _lyrBox = new Border { Background = ThemeTokens.BrushOf(_t.SurfaceLow), CornerRadius = new CornerRadius(14), Padding = new Thickness(6), Child = _lyricsScroll };
            Grid.SetRow(_lyrBox, 1);
            col3.Children.Add(_lyrBox);

            _col3Card = new Border { Background = ThemeTokens.BrushOf(_t.SurfaceCont), BorderBrush = ThemeTokens.BrushOf(_t.WinBorder2), BorderThickness = new Thickness(0.9), CornerRadius = new CornerRadius(18), Padding = new Thickness(10), Child = col3 };
            Grid.SetColumn(_col3Card, 4);
            cols.Children.Add(_col3Card);

            Grid.SetRow(cols, 1);
            master.Children.Add(cols);

            _shellRoot = UiFactory.CreateGlassShell(_t, new Thickness(16, 14, 16, 14), master, -1, false);
            Content = _shellRoot;
            GlassWindowHelper.AttachGlass(this, cfg, _t.CardRadius);

            _prevLibOpen = _cfg.AudioLibOpen;
            ApplyColumnVisibility(false);

            PreviewKeyDown += delegate(object s, KeyEventArgs e)
            {
                if (Keyboard.Modifiers == ModifierKeys.None && e.Key == Key.Space)
                {
                    DependencyObject foc = Keyboard.FocusedElement as DependencyObject;
                    if (!(foc is System.Windows.Controls.Primitives.TextBoxBase))
                    {
                        e.Handled = true;
                        if (e.IsRepeat) return;
                        TogglePlayPause();
                    }
                }
            };
            _tickTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
            _tickTimer.Tick += OnPlaybackTick;

            Loaded += delegate
            {
                _tickTimer.Start();
                UpdateCacheBadge();
                // Non-blocking background load of library_index.json so Audio Studio paints in <30ms with 0ms UI freeze!
                ThreadPool.QueueUserWorkItem(delegate
                {
                    try
                    {
                        List<AudioTrack> cached = _lib.LoadLibraryIndex(_cfg.AudioMusicRoot);
                        List<AudioFolderSummary> grouped = (cached != null && cached.Count > 0) ? AudioLibraryService.GroupFolders(cached) : null;
                        Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(delegate
                        {
                            if (_isClosed) return;
                            if (cached != null && cached.Count > 0)
                            {
                                _allTracks = cached;
                                _folders = grouped;
                                if (_queue.Count == 0) _queue = new List<AudioTrack>(cached);
                                RenderLeftList();
                                _txtLibStatus.Text = string.Format("{0} {1} • {2} {3} ⚡",
                                    _allTracks.Count, _cfg.Lang == "FA" ? "آهنگ" : "tracks",
                                    _folders.Count, _cfg.Lang == "FA" ? "پوشه" : "folders");
                            }
                            else
                            {
                                ScanLibrary();
                            }
                        }));
                    }
                    catch { }
                });
                _companionMediaHandler = OnCompanionMediaState;
                _companionVolHandler = OnCompanionPhoneVolumeChanged;
                _companionDiscHandler = delegate(string reason)
                {
                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        if (_isClosed) return;
                        NextAction = "Launcher";
                        Close();
                    }));
                };
                UnifiedVolumeService.Initialize(_cfg);
                _unifiedVolHandler = delegate(int pct)
                {
                    if (_isClosed) return;
                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        if (_isClosed) return;
                        _txtVolHud.Text = (pct == 0 ? "🔇 " : "🔊 ") + pct + "%";
                        _volHud.Visibility = Visibility.Visible;
                        if (_coverWin != null && _coverWin.IsVisible) _coverWin.ShowVolumeHud(pct);
                        if (_capsule != null && _capsule.IsVisible) _capsule.ShowVolumeHud(pct);
                        _volHudHideAt = DateTime.Now.AddSeconds(1.4);
                    }));
                };
                UnifiedVolumeService.VolumeChangedPercent += _unifiedVolHandler;
                if (CompanionBridgeService.Current != null)
                {
                    CompanionBridgeService.Current.MediaStateReceived += _companionMediaHandler;
                    CompanionBridgeService.Current.PhoneVolumeChanged += _companionVolHandler;
                    if (!_embeddedInDex) CompanionBridgeService.Current.DisconnectRequested += _companionDiscHandler;
                    if (!CompanionBridgeService.Current.IsConnected) CompanionBridgeService.Current.StartBridgeAndWakeCompanion();
                    CompanionMediaState snap = CompanionBridgeService.Current.LastMediaState;
                    if (snap != null && snap.Active) OnCompanionMediaState(snap);
                }
                _chromaticHandler = delegate(ChromaticPaletteEventArgs args)
                {
                    if (_isClosed || args == null || !_cfg.GlobalMusicColorSync) return;
                    ApplyAccentColor(args.PrimaryHex);
                };
                GlobalChromaticSyncService.PaletteChanged += _chromaticHandler;
                KeyDown += OnAudioWindowKeyDown;
                if (!_cfg.AudioPlayOnPc && !_embeddedInDex) StartPhoneAudioStream();
                PollPhoneNowPlayingOnce();
                // Pre-cache phone music apps asynchronously so ▶ Player ▾ opens in 0ms without freezing UI!
                ThreadPool.QueueUserWorkItem(delegate
                {
                    try
                    {
                        List<AudioPlayerChoice> apps = PlayerPickerService.DetectPhoneMusicApps(_adb, _target);
                        if (apps != null) { _cachedPhoneApps = apps; _phoneAppsLoaded = true; }
                    }
                    catch { }
                });
            };

            SourceInitialized += delegate
            {
                if (_cfg != null && _cfg.EnableMediaHotkeys && !_audHotkeysReg)
                {
                    try
                    {
                        IntPtr h = new System.Windows.Interop.WindowInteropHelper(this).Handle;
                        if (h != IntPtr.Zero)
                        {
                            _audHotkeySrc = System.Windows.Interop.HwndSource.FromHwnd(h);
                            if (_audHotkeySrc != null) _audHotkeySrc.AddHook(AudioMediaHotkeyHook);
                            SyncFrame.Core.Native.Win32Native.RegisterHotKey(h, 9201, 0, SyncFrame.Core.Native.Win32Native.VK_MEDIA_PLAY_PAUSE);
                            SyncFrame.Core.Native.Win32Native.RegisterHotKey(h, 9202, 0, SyncFrame.Core.Native.Win32Native.VK_MEDIA_NEXT_TRACK);
                            SyncFrame.Core.Native.Win32Native.RegisterHotKey(h, 9203, 0, SyncFrame.Core.Native.Win32Native.VK_MEDIA_PREV_TRACK);
                            _audHotkeysReg = true;
                        }
                    }
                    catch { }
                }
            };
            Closed += delegate
            {
                if (_audHotkeysReg)
                {
                    _audHotkeysReg = false;
                    try
                    {
                        IntPtr h = new System.Windows.Interop.WindowInteropHelper(this).Handle;
                        if (h != IntPtr.Zero)
                        {
                            SyncFrame.Core.Native.Win32Native.UnregisterHotKey(h, 9201);
                            SyncFrame.Core.Native.Win32Native.UnregisterHotKey(h, 9202);
                            SyncFrame.Core.Native.Win32Native.UnregisterHotKey(h, 9203);
                        }
                        if (_audHotkeySrc != null) { _audHotkeySrc.RemoveHook(AudioMediaHotkeyHook); _audHotkeySrc = null; }
                    }
                    catch { }
                }
                _isClosed = true;
                if (_chromaticHandler != null) GlobalChromaticSyncService.PaletteChanged -= _chromaticHandler;
                if (_unifiedVolHandler != null) UnifiedVolumeService.VolumeChangedPercent -= _unifiedVolHandler;
                if (CompanionBridgeService.Current != null)
                {
                    if (_companionMediaHandler != null) CompanionBridgeService.Current.MediaStateReceived -= _companionMediaHandler;
                    if (_companionVolHandler != null) CompanionBridgeService.Current.PhoneVolumeChanged -= _companionVolHandler;
                    if (!_embeddedInDex && _companionDiscHandler != null) CompanionBridgeService.Current.DisconnectRequested -= _companionDiscHandler;
                }
                _tickTimer.Stop();
                if (_searchDebounce != null) _searchDebounce.Stop();
                CloseMiniWindows();
                try { _player.Stop(); _player.Close(); } catch { }
                if (!_cfg.AudioPlayOnPc && !_embeddedInDex) _sc.Stop(true);
                RestorePhoneVolumeIfBoosted();
            };
        }

        private string FormatScopeLabel(string root)
        {
            bool fa = (_cfg.Lang == "FA");
            if (string.IsNullOrWhiteSpace(root) || string.Equals(root, "AUTO", StringComparison.OrdinalIgnoreCase))
            {
                return fa ? "🌐 همه موزیک‌های گوشی (AUTO) ▾" : "🌐 All Phone Music (AUTO) ▾";
            }
            string clean = root.TrimEnd('/');
            int sl = clean.LastIndexOf('/');
            string tail = sl >= 0 ? clean.Substring(sl + 1) : clean;
            return "📂 " + tail + " (+Sub) ▾";
        }

        private void OpenScopeDropdown()
        {
            bool fa = (_cfg.Lang == "FA");
            List<UiFactory.DropdownChoice> menu = new List<UiFactory.DropdownChoice>
            {
                new UiFactory.DropdownChoice { Value = "AUTO", Label = fa ? "🌐 همه موزیک‌های گوشی (AUTO)" : "🌐 All Phone Music (AUTO)", Selected = string.Equals(_cfg.AudioMusicRoot, "AUTO", StringComparison.OrdinalIgnoreCase) },
                new UiFactory.DropdownChoice { Value = "/sdcard/Music", Label = "📁 /sdcard/Music (+Subfolders)", Selected = string.Equals(_cfg.AudioMusicRoot, "/sdcard/Music", StringComparison.OrdinalIgnoreCase) },
                new UiFactory.DropdownChoice { Value = "/sdcard/Download", Label = "📁 /sdcard/Download (+Subfolders)", Selected = string.Equals(_cfg.AudioMusicRoot, "/sdcard/Download", StringComparison.OrdinalIgnoreCase) },
                new UiFactory.DropdownChoice { Value = "BROWSE", Label = fa ? "📂 انتخاب پوشه دلخواه از حافظه گوشی..." : "📂 Browse Specific Phone Folder (+Subfolders)..." }
            };

            UiFactory.ShowDropdownMenu(this, _btnRootScope, _cfg, menu, delegate(string val)
            {
                if (val == "BROWSE")
                {
                    PhoneFolderPickerWindow pfp = new PhoneFolderPickerWindow(_cfg, _target, _fileSvc, _cfg.AudioMusicRoot);
                    pfp.ShowDialog();
                    if (!string.IsNullOrEmpty(pfp.SelectedFolderPath))
                    {
                        _cfg.AudioMusicRoot = pfp.SelectedFolderPath;
                        _btnRootScope.Content = FormatScopeLabel(_cfg.AudioMusicRoot);
                        ConfigStore.SaveAtomic(_cfgPath, _cfg);
                        ScanLibrary();
                    }
                    return;
                }
                _cfg.AudioMusicRoot = val;
                _btnRootScope.Content = FormatScopeLabel(_cfg.AudioMusicRoot);
                ConfigStore.SaveAtomic(_cfgPath, _cfg);
                ScanLibrary();
            });
        }

        private void UpdateCacheBadge()
        {
            int maxMb = _cfg.AudioCacheMaxMB;
            ThreadPool.QueueUserWorkItem(delegate
            {
                double mb = _lib.GetCacheSizeMB();
                string lim = maxMb > 0 ? ("/" + (maxMb >= 1024 ? ((maxMb / 1024) + "G") : (maxMb + "M"))) : "";
                string txt = string.Format("💾 {0:0.#}M{1} ▾", mb, lim);
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (!_isClosed) _btnClearCache.Content = txt;
                }));
            });
        }

        private void OpenCacheManagerMenu()
        {
            bool fa = (_cfg.Lang == "FA");
            double mb = _lib.GetCacheSizeMB();
            List<UiFactory.DropdownChoice> menu = new List<UiFactory.DropdownChoice>
            {
                new UiFactory.DropdownChoice { Value = "BITPERFECT", Label = fa ? (_cfg.AudioBitPerfectMode ? "✓ حالت خروجی خالص (ولوم ۱۰۰٪ بدون DSP): روشن" : "حالت خروجی خالص (ولوم ۱۰۰٪ بدون DSP): خاموش") : (_cfg.AudioBitPerfectMode ? "✓ Pure Unity-Gain Mode (100% Digital, Zero DSP): ON" : "Pure Unity-Gain Mode (100% Digital, Zero DSP): OFF"), Selected = _cfg.AudioBitPerfectMode },
                new UiFactory.DropdownChoice { Value = "OPEN", Label = fa ? ("📂 باز کردن پوشه فایل‌های کش (" + mb.ToString("0.#") + " MB)") : ("📂 Open Cache Folder (" + mb.ToString("0.#") + " MB)") },
                new UiFactory.DropdownChoice { Value = "LIM_250", Label = fa ? "حد مجاز کش: 250 MB" : "Cache Limit: 250 MB", Selected = (_cfg.AudioCacheMaxMB == 250) },
                new UiFactory.DropdownChoice { Value = "LIM_500", Label = fa ? "حد مجاز کش: 500 MB" : "Cache Limit: 500 MB", Selected = (_cfg.AudioCacheMaxMB == 500) },
                new UiFactory.DropdownChoice { Value = "LIM_1024", Label = fa ? "حد مجاز کش: 1 GB" : "Cache Limit: 1 GB", Selected = (_cfg.AudioCacheMaxMB == 1024) },
                new UiFactory.DropdownChoice { Value = "LIM_2048", Label = fa ? "حد مجاز کش: 2 GB" : "Cache Limit: 2 GB", Selected = (_cfg.AudioCacheMaxMB == 2048) },
                new UiFactory.DropdownChoice { Value = "LIM_0", Label = fa ? "حد مجاز کش: نامحدود" : "Cache Limit: Unlimited", Selected = (_cfg.AudioCacheMaxMB == 0) },
                new UiFactory.DropdownChoice { Value = "CLEAR", Label = fa ? "🗑 پاکسازی کل فایل‌های کش" : "🗑 Clear All Cached Audio" }
            };
            UiFactory.ShowDropdownMenu(this, _btnClearCache, _cfg, menu, delegate(string val)
            {
                if (val == "BITPERFECT")
                {
                    _cfg.AudioBitPerfectMode = !_cfg.AudioBitPerfectMode;
                    ConfigStore.SaveAtomic(_cfgPath, _cfg);
                    if (_cfg.AudioBitPerfectMode)
                    {
                        try { _player.Volume = 1.0; } catch { }
                        _txtLibStatus.Text = fa ? "✓ حالت Bit-Perfect فعال شد (ولوم دیجیتال ۱۰۰٪ — بدون تغییر صدا)" : "✓ Bit-Perfect Mode ON (100% unity digital gain — zero DSP)";
                    }
                    else
                    {
                        try { _player.Volume = Math.Max(0.0, Math.Min(1.0, _cfg.AudioVolume)); } catch { }
                        _txtLibStatus.Text = fa ? "حالت استاندارد ویندوز فعال شد." : "Standard Windows mixer volume restored.";
                    }
                    return;
                }
                if (val == "OPEN")
                {
                    try { if (!Directory.Exists(_lib.CacheDir)) Directory.CreateDirectory(_lib.CacheDir); System.Diagnostics.Process.Start("explorer.exe", _lib.CacheDir); } catch { }
                    return;
                }
                if (val.StartsWith("LIM_"))
                {
                    int lim;
                    if (int.TryParse(val.Substring(4), out lim))
                    {
                        _cfg.AudioCacheMaxMB = lim;
                        ConfigStore.SaveAtomic(_cfgPath, _cfg);
                        if (lim > 0) _lib.EnforceCacheLimit(lim);
                        UpdateCacheBadge();
                        _txtLibStatus.Text = fa ? ("✓ سقف حجم کش تنظیم شد: " + (lim == 0 ? "نامحدود" : (lim + " MB"))) : ("✓ Cache limit set: " + (lim == 0 ? "Unlimited" : (lim + " MB")));
                    }
                    return;
                }
                if (val == "CLEAR")
                {
                    try { _player.Stop(); _player.Close(); _isPlaying = false; } catch { }
                    int n = _lib.ClearCache();
                    UpdateCacheBadge();
                    _txtLibStatus.Text = fa ? ("✓ کش پاک شد (" + n + " فایل)") : ("✓ Cleared " + n + " cached file(s)");
                }
            });
        }

        private void ApplyColumnVisibility(bool preserveCenterPosition)
        {
            bool lib = _cfg.AudioLibOpen;
            bool lyr = _cfg.AudioLyricsOpen;
            const double libPanelPx = 304.0;
            const double lyrPanelPx = 304.0;
            const double centerBasePx = 438.0;

            double newW = centerBasePx + (lib ? libPanelPx : 0.0) + (lyr ? lyrPanelPx : 0.0);
            bool fa = (_cfg.Lang == "FA");
            bool compactHdr = (!lib && !lyr);
            if (compactHdr)
            {
                // Clean 2-row header when collapsed: ZERO overlap between Brand, View Switcher, Toggles & Window Controls!
                Grid.SetRow(_centerTools, 1);
                Grid.SetColumn(_centerTools, 0);
                Grid.SetColumnSpan(_centerTools, 3);
                _centerTools.Margin = new Thickness(0, 8, 0, 0);
                _btnToggleLib.Content = fa ? "📁 پوشه" : "📁 Lib";
                _btnToggleLyrics.Content = fa ? "💬 متن" : "💬 Lyr";
            }
            else
            {
                Grid.SetRow(_centerTools, 0);
                Grid.SetColumn(_centerTools, 1);
                Grid.SetColumnSpan(_centerTools, 1);
                _centerTools.Margin = new Thickness(0);
                _btnToggleLib.Content = fa ? "📁 پوشه‌ها" : "📁 Library";
                _btnToggleLyrics.Content = fa ? "💬 لایریکس" : "💬 Lyrics";
            }
            _btnToggleLib.Padding = new Thickness(8, 0, 8, 0);
            _btnToggleLyrics.Padding = new Thickness(8, 0, 8, 0);

            // Pixel-lock the center player on screen when Library panel opens/closes!
            if (preserveCenterPosition && IsLoaded && lib != _prevLibOpen)
            {
                double nextLeft = Left + (lib ? -libPanelPx : libPanelPx);
                Rect wa = SystemParameters.WorkArea;
                Left = Math.Max(wa.Left + 4, Math.Min(wa.Right - newW - 4, nextLeft));
            }
            _prevLibOpen = lib;

            _col1Card.Visibility = lib ? Visibility.Visible : Visibility.Collapsed;
            if (lib) LuminaMotion.AnimateCrossFade(_col1Card, 190);
            _colDefLib.Width = lib ? new GridLength(libPanelPx - 12.0) : new GridLength(0);
            _colDefGap1.Width = lib ? new GridLength(12) : new GridLength(0);

            _col3Card.Visibility = lyr ? Visibility.Visible : Visibility.Collapsed;
            if (lyr) LuminaMotion.AnimateCrossFade(_col3Card, 190);
            _colDefLyrics.Width = lyr ? new GridLength(lyrPanelPx - 12.0) : new GridLength(0);
            _colDefGap2.Width = lyr ? new GridLength(12) : new GridLength(0);

            _btnToggleLib.Background = ThemeTokens.BrushOf(lib ? _t.PrimaryCont : _t.SurfaceHigh);
            _btnToggleLib.Foreground = ThemeTokens.BrushOf(lib ? _t.OnPrimaryCont : _t.OnSurfaceVar);
            _btnToggleLyrics.Background = ThemeTokens.BrushOf(lyr ? _t.PrimaryCont : _t.SurfaceHigh);
            _btnToggleLyrics.Foreground = ThemeTokens.BrushOf(lyr ? _t.OnPrimaryCont : _t.OnSurfaceVar);

            Width = newW;
            GlassWindowHelper.RefreshClip(this, _t.CardRadius);
        }

        private void ScanLibrary()
        {
            string root = (_cfg.AudioMusicRoot ?? "AUTO").Trim();
            if (string.IsNullOrWhiteSpace(root)) root = "AUTO";
            _btnRootScope.Content = FormatScopeLabel(root);
            _txtLibStatus.Text = (_cfg.Lang == "FA") ? "در حال اسکن موزیک‌ها..." : "Scanning phone music...";

            ThreadPool.QueueUserWorkItem(delegate
            {
                List<AudioTrack> tracks = _lib.ScanPhoneRoot(_target, root);
                if (tracks.Count > 0) _lib.SaveLibraryIndex(root, tracks);
                List<AudioFolder> folders = AudioLibraryService.GroupFolders(tracks);
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (_isClosed) return;
                    _allTracks = tracks;
                    _folders = folders;
                    if (_queue.Count == 0 && tracks.Count > 0) _queue = new List<AudioTrack>(tracks);
                    RenderLeftList();
                    _txtLibStatus.Text = string.Format("{0} {1} • {2} {3}",
                        tracks.Count, _cfg.Lang == "FA" ? "آهنگ" : "tracks",
                        folders.Count, _cfg.Lang == "FA" ? "پوشه" : "folders");
                    if (!_isPlaying) PollPhoneNowPlayingOnce();
                }));
            });
        }

        private static string NormalizeTrackTitleKey(string title)
        {
            return string.IsNullOrWhiteSpace(title) ? "" : title.Trim().ToLowerInvariant();
        }

        private void OnAudioWindowKeyDown(object sender, KeyEventArgs e)
        {
            if (Keyboard.FocusedElement is TextBox) return;
            if (e.Key == Key.Space)
            {
                e.Handled = true;
                TogglePlayPause();
            }
            else if (e.Key == Key.Right || e.Key == Key.Left)
            {
                e.Handled = true;
                double delta = (e.Key == Key.Right) ? 5.0 : -5.0;
                if (_cfg.AudioPlayOnPc && _player.NaturalDuration.HasTimeSpan)
                {
                    double next = Math.Max(0.0, Math.Min(_player.NaturalDuration.TimeSpan.TotalSeconds, _player.Position.TotalSeconds + delta));
                    _player.Position = TimeSpan.FromSeconds(next);
                }
                else if (!_cfg.AudioPlayOnPc && _phoneDurSec > 1.0)
                {
                    double next = Math.Max(0.0, Math.Min(_phoneDurSec, _phonePosSec + delta));
                    SeekPhoneLiveToSeconds(next);
                }
            }
        }

        private void SeekPhoneLiveToSeconds(double targetSec)
        {
            double clamped = Math.Max(0.0, Math.Min(_phoneDurSec > 1.0 ? _phoneDurSec : targetSec + 10.0, targetSec));
            _phonePosSec = clamped;
            if (!_isSeeking && _sldSeek != null && clamped <= _sldSeek.Maximum) _sldSeek.Value = clamped;
            _txtCurTime.Text = FormatTime(clamped);
            _manualScrollPauseUntil = DateTime.MinValue;

            CompanionBridgeService comp = CompanionBridgeService.Current;
            if (comp != null && comp.IsConnected)
            {
                comp.SeekMedia((long)(clamped * 1000.0));
            }
            else
            {
                _txtLibStatus.Text = (_cfg.Lang == "FA") ? "برای جابه‌جایی سیک‌بار، SyncFrame Link را وصل کنید" : "Connect SyncFrame Link companion for live Phone SeekBar";
            }
        }

        private void PollPhoneNowPlayingOnce()
        {
            if (_phonePollInFlight || _isClosed) return;
            // CRITICAL ANTI-FLICKER: When SyncFrame Link Companion is delivering live MediaSession data,
            // it is the SINGLE source of truth — do NOT race with ADB dumpsys (which resets Cover & Lyrics)!
            CompanionBridgeService comp = CompanionBridgeService.Current;
            if (comp != null && comp.IsConnected && comp.HasMediaSessionAccess &&
                (DateTime.UtcNow - comp.LastMediaReceivedUtc).TotalSeconds < 12.0)
            {
                return;
            }
            _phonePollInFlight = true;
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    PhoneNowPlaying np = _lib.ReadPhoneNowPlaying(_target);
                    if (!np.Active || string.IsNullOrWhiteSpace(np.Title)) return;

                    bool trackChanged = !string.Equals(NormalizeTrackTitleKey(_lastPhoneTitle), NormalizeTrackTitleKey(np.Title), StringComparison.Ordinal);
                    AudioTrack matched = AudioLibraryService.MatchTrackByTitleArtist(_allTracks, np.Title, np.Artist);
                    string svcTag = string.IsNullOrEmpty(np.ServiceLabel) ? "PHONE LIVE" : (np.ServiceLabel + " • LIVE");

                    // 1. Immediately update SeekBar, Play state, Title & Artist in <100ms (NEVER blocked by cover/lyrics HTTP!)
                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        if (_isClosed) return;
                        if (_cfg.AudioPlayOnPc && _isPlaying) return;

                        _phonePosSec = np.PositionMs / 1000.0;
                        long effDurMs = np.DurationMs > 1000 ? np.DurationMs : (matched != null && matched.DurationMs > 1000 ? matched.DurationMs : 0);
                        if (effDurMs > 1000) _phoneDurSec = effDurMs / 1000.0;
                        else if (_phonePosSec > _phoneDurSec) _phoneDurSec = _phonePosSec + 30.0;
                        _isPlaying = np.IsPlaying;
                        _btnPlayPause.Content = VectorIcons.Create(_isPlaying ? "Pause" : "Play", 20, _t.OnPrimary);

                        _activePhoneMatchedTrack = matched;
                        if (trackChanged)
                        {
                            _lastPhoneTitle = np.Title;
                            _isOnlineServiceTrack = IsOnlineStreamingService(np.ServiceLabel);
                            _txtTrackTitle.Text = np.Title;
                            _txtTrackArtist.Text = string.IsNullOrEmpty(np.Artist) ? "Phone Player" : np.Artist;
                            _txtFormatBadge.Text = svcTag;
                            SetFallbackCover(_isOnlineServiceTrack);
                            BuildLyricsUi(null);
                        }
                    }));

                    // 2. 6-Channel Guaranteed Cover Art & Bilingual Lyrics Resolution (Notification/MediaSession content:// + MediaStore AlbumArt + 4MB FLAC/M4A Probe + Online Cascade!)
                    if (trackChanged)
                    {
                        int metaReq = Interlocked.Increment(ref _phoneMetaSeq);
                        ThreadPool.QueueUserWorkItem(delegate
                        {
                            try
                            {
                                AudioLibraryService.StreamResolvedMedia resolved = _lib.ResolveStreamCoverAndLyrics(_target, np, _allTracks);
                                if (metaReq != _phoneMetaSeq || _isClosed) return;

                                Dispatcher.BeginInvoke(new Action(delegate
                                {
                                    if (metaReq != _phoneMetaSeq || _isClosed) return;
                                    if (_cfg.AudioPlayOnPc && _isPlaying) return;
                                    if (resolved.MatchedTrack != null)
                                    {
                                        _activePhoneMatchedTrack = resolved.MatchedTrack;
                                        _cfg.RememberRecentTrack(resolved.MatchedTrack.FullRemotePath);
                                        if (_phoneDurSec < 1.0 && resolved.MatchedTrack.DurationMs > 1000) _phoneDurSec = resolved.MatchedTrack.DurationMs / 1000.0;
                                        RefreshHeartButton();
                                    }
                                    bool hasLrc = (resolved.Lyrics != null && resolved.Lyrics.Count > 0);
                                    _txtFormatBadge.Text = (resolved.SpecsBadge ?? svcTag) + (hasLrc ? " • LRC" : "");
                                    if (resolved.CoverBytes != null && resolved.CoverBytes.Length > 256)
                                    {
                                        ApplyCoverBytes(resolved.CoverBytes);
                                        GlobalChromaticSyncService.ApplyCoverBytes(resolved.CoverBytes, np.Title, np.IsPlaying);
                                    }
                                    if (_cfg.AudioDynamicCoverTheme && !string.IsNullOrEmpty(resolved.DominantAccentHex)) ApplyAccentColor(resolved.DominantAccentHex);
                                    if (hasLrc) BuildLyricsUi(resolved.Lyrics);
                                }));
                            }
                            catch { }
                        });
                    }
                }
                finally { _phonePollInFlight = false; }
            });
        }

        private void SwitchLeftTab(string tab)
        {
            _leftTab = tab;
            RefreshLeftTabButtons();
            RenderLeftList();
        }

        private void RefreshLeftTabButtons()
        {
            _tabFolders.Background = ThemeTokens.BrushOf(_leftTab == "Folders" ? _t.PrimaryCont : "Transparent");
            _tabFolders.Foreground = ThemeTokens.BrushOf(_leftTab == "Folders" ? _t.OnPrimaryCont : _t.OnSurfaceVar);
            _tabTracks.Background = ThemeTokens.BrushOf(_leftTab == "Tracks" ? _t.PrimaryCont : "Transparent");
            _tabTracks.Foreground = ThemeTokens.BrushOf(_leftTab == "Tracks" ? _t.OnPrimaryCont : _t.OnSurfaceVar);
            _tabPlaylists.Background = ThemeTokens.BrushOf(_leftTab == "Playlists" ? _t.PrimaryCont : "Transparent");
            _tabPlaylists.Foreground = ThemeTokens.BrushOf(_leftTab == "Playlists" ? _t.OnPrimaryCont : _t.OnSurfaceVar);
        }

        private void RenderLeftList()
        {
            _leftList.Children.Clear();
            string q = (_txtSearch.Text ?? "").Trim().ToLowerInvariant();
            bool fa = (_cfg.Lang == "FA");

            if (_leftTab == "Folders")
            {
                // Recently Played 10 Tracks Section right at the top of Folders!
                if (q.Length == 0)
                {
                    List<AudioTrack> recents = ResolveRecentTracks();
                    Grid recHdr = new Grid();
                    recHdr.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                    recHdr.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                    StackPanel recInfo = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(3, 0, 4, 0), Cursor = Cursors.Hand };
                    recInfo.Children.Add(new TextBlock
                    {
                        Text = (fa ? "🕒 ۱۰ آهنگ اخیر" : "🕒 Recently Played") + " (" + recents.Count + ")",
                        Foreground = ThemeTokens.BrushOf(_t.Primary),
                        FontSize = 10.6,
                        FontWeight = FontWeights.Bold
                    });
                    recInfo.Children.Add(new TextBlock
                    {
                        Text = _recentExpanded ? (fa ? "کلیک برای بستن لیست" : "Click to collapse") : (fa ? "کلیک برای نمایش ۱۰ آهنگ اخیر" : "Click to view last 10 played tracks"),
                        Foreground = ThemeTokens.BrushOf(_t.OnSurfaceVar),
                        FontSize = 8.2,
                        Opacity = 0.80
                    });
                    recInfo.MouseLeftButtonUp += delegate { _recentExpanded = !_recentExpanded; RenderLeftList(); };
                    Grid.SetColumn(recInfo, 0);
                    recHdr.Children.Add(recInfo);

                    Button bPlayRec = UiFactory.CreatePillButton("▶", _t.Primary, _t.OnPrimary, 23, 8, 9.0);
                    bPlayRec.Width = 26; bPlayRec.Padding = new Thickness(0);
                    bPlayRec.ToolTip = fa ? "پخش ۱۰ آهنگ اخیر" : "Play Recently Played";
                    bPlayRec.Click += delegate { if (recents.Count > 0) { _queue = new List<AudioTrack>(recents); PlayQueueIndex(0); } };
                    Grid.SetColumn(bPlayRec, 1);
                    recHdr.Children.Add(bPlayRec);

                    _leftList.Children.Add(new Border
                    {
                        Background = ThemeTokens.BrushOf(_t.SurfaceHigh),
                        BorderBrush = ThemeTokens.BrushOf(_t.PrimaryCont),
                        BorderThickness = new Thickness(0.85),
                        CornerRadius = new CornerRadius(11),
                        Padding = new Thickness(7, 5, 7, 5),
                        Margin = new Thickness(0, 2, 0, 4),
                        Child = recHdr
                    });

                    if (_recentExpanded)
                    {
                        if (recents.Count == 0)
                        {
                            _leftList.Children.Add(new TextBlock { Text = fa ? "هنوز آهنگی پخش نشده است." : "No tracks played yet.", Foreground = ThemeTokens.BrushOf(_t.OnSurfaceVar), FontSize = 8.8, Margin = new Thickness(10, 2, 10, 6) });
                        }
                        else
                        {
                            for (int ri = 0; ri < recents.Count; ri++)
                            {
                                Border rRow = BuildTrackRow(recents[ri], recents, ri, true);
                                rRow.Margin = new Thickness(10, 1.5, 2, 1.5);
                                _leftList.Children.Add(rRow);
                            }
                        }
                    }
                }

                // Cross-tab smart search: match folders by name OR containing tracks, AND show matching tracks below!
                int folderHits = 0;
                for (int i = 0; i < _folders.Count; i++)
                {
                    AudioFolder f = _folders[i];
                    if (q.Length > 0 && f.DisplayName.ToLowerInvariant().IndexOf(q) < 0) continue;
                    folderHits++;

                    Grid row = new Grid();
                    row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                    row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                    StackPanel info = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(3, 0, 4, 0), Cursor = Cursors.Hand };
                    info.Children.Add(new TextBlock { Text = "📁 " + f.DisplayName, Foreground = ThemeTokens.BrushOf(_t.OnSurface), FontSize = 10.6, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
                    info.Children.Add(new TextBlock { Text = f.TrackCount + (fa ? " آهنگ" : " tracks"), Foreground = ThemeTokens.BrushOf(_t.OnSurfaceVar), FontSize = 8.4, Opacity = 0.78 });
                    AudioFolder capF = f;
                    info.MouseLeftButtonUp += delegate { PlayFolder(capF.FolderPath); };
                    Grid.SetColumn(info, 0);
                    row.Children.Add(info);

                    StackPanel acts = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                    Button bPlayF = UiFactory.CreatePillButton("▶", _t.Primary, _t.OnPrimary, 23, 8, 9.0);
                    bPlayF.Width = 26; bPlayF.Padding = new Thickness(0); bPlayF.Margin = new Thickness(0, 0, 3, 0);
                    bPlayF.ToolTip = fa ? "پخش این پوشه" : "Play Folder";
                    bPlayF.Click += delegate { PlayFolder(capF.FolderPath); };

                    Button bAddPl = UiFactory.CreatePillButton("+♥", _t.SurfaceHigh, _t.Primary, 23, 8, 8.8);
                    bAddPl.Width = 28; bAddPl.Padding = new Thickness(0);
                    bAddPl.ToolTip = fa ? "افزودن کل پوشه به پلی‌لیست" : "Add Folder to Active Playlist";
                    bAddPl.Click += delegate { AddFolderToActivePlaylist(capF.FolderPath); };
                    acts.Children.Add(bPlayF); acts.Children.Add(bAddPl);
                    Grid.SetColumn(acts, 1);
                    row.Children.Add(acts);

                    _leftList.Children.Add(new Border { Background = ThemeTokens.BrushOf(_t.SurfaceCont), CornerRadius = new CornerRadius(10), Padding = new Thickness(7, 5, 7, 5), Margin = new Thickness(0, 2, 0, 2), Child = row });
                    if (folderHits >= 160) break;
                }

                // When searching in Folders tab, also show matching songs right below so search ALWAYS finds tracks!
                if (q.Length > 0)
                {
                    int trackHits = 0;
                    for (int i = 0; i < _allTracks.Count && trackHits < 50; i++)
                    {
                        AudioTrack tr = _allTracks[i];
                        if (TrackMatchesQuery(tr, q))
                        {
                            if (trackHits == 0)
                            {
                                _leftList.Children.Add(new TextBlock { Text = fa ? "نتایج آهنگ‌ها:" : "Matching Tracks:", Foreground = ThemeTokens.BrushOf(_t.Primary), FontSize = 9.2, FontWeight = FontWeights.Bold, Margin = new Thickness(5, 6, 5, 2) });
                            }
                            trackHits++;
                            _leftList.Children.Add(BuildTrackRow(tr, _allTracks, i, true));
                        }
                    }
                    if (folderHits == 0 && trackHits == 0)
                    {
                        _leftList.Children.Add(new TextBlock { Text = fa ? "موردی با این عبارت پیدا نشد." : "No matching folders or tracks.", Foreground = ThemeTokens.BrushOf(_t.OnSurfaceVar), FontSize = 9.4, Margin = new Thickness(6) });
                    }
                }
                else if (folderHits == 0)
                {
                    _leftList.Children.Add(new TextBlock { Text = fa ? "پوشه موزیکی در این مسیر پیدا نشد — پوشه مرجع را تغییر بده." : "No music folders in this scope — change Root Scope above.", Foreground = ThemeTokens.BrushOf(_t.OnSurfaceVar), FontSize = 9.4, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(6) });
                }
            }
            else if (_leftTab == "Tracks")
            {
                int count = 0;
                for (int i = 0; i < _allTracks.Count && count < 200; i++)
                {
                    AudioTrack tr = _allTracks[i];
                    if (q.Length > 0 && !TrackMatchesQuery(tr, q)) continue;
                    count++;
                    _leftList.Children.Add(BuildTrackRow(tr, _allTracks, i, true));
                }
                if (count == 0)
                {
                    _leftList.Children.Add(new TextBlock { Text = fa ? "آهنگی با این جستجو پیدا نشد." : "No matching tracks found.", Foreground = ThemeTokens.BrushOf(_t.OnSurfaceVar), FontSize = 9.4, Margin = new Thickness(6) });
                }
            }
            else
            {
                WrapPanel plBar = new WrapPanel { Margin = new Thickness(2, 2, 2, 6) };
                for (int p = 0; p < _cfg.AudioPlaylists.Count; p++)
                {
                    int pi = p;
                    SavedPlaylist pl = _cfg.AudioPlaylists[p];
                    bool active = (p == _selectedPlaylistIdx);
                    Button pb = UiFactory.CreatePillButton(pl.Name + " (" + pl.TrackPaths.Count + ")", active ? _t.Primary : _t.SurfaceHigh, active ? _t.OnPrimary : _t.OnSurface, 24, 9, 8.8);
                    pb.Margin = new Thickness(0, 0, 4, 4);
                    pb.Padding = new Thickness(8, 0, 8, 0);
                    pb.Click += delegate { _selectedPlaylistIdx = pi; RenderLeftList(); };
                    plBar.Children.Add(pb);
                }
                Button bNewPl = UiFactory.CreatePillButton("+ New", _t.PrimaryCont, _t.OnPrimaryCont, 24, 9, 8.8);
                bNewPl.Padding = new Thickness(8, 0, 8, 0);
                bNewPl.Margin = new Thickness(0, 0, 0, 4);
                bNewPl.Click += delegate
                {
                    _cfg.AudioPlaylists.Add(new SavedPlaylist { Name = "Mix " + (_cfg.AudioPlaylists.Count + 1) });
                    _selectedPlaylistIdx = _cfg.AudioPlaylists.Count - 1;
                    ConfigStore.SaveAtomic(_cfgPath, _cfg);
                    RenderLeftList();
                };
                plBar.Children.Add(bNewPl);
                _leftList.Children.Add(plBar);

                if (_selectedPlaylistIdx >= 0 && _selectedPlaylistIdx < _cfg.AudioPlaylists.Count)
                {
                    SavedPlaylist curPl = _cfg.AudioPlaylists[_selectedPlaylistIdx];
                    List<AudioTrack> plTracks = ResolvePlaylistTracks(curPl);
                    if (plTracks.Count == 0)
                    {
                        _leftList.Children.Add(new TextBlock { Text = fa ? "پلی‌لیست خالی است — از تب پوشه‌ها یا آهنگ‌ها با +♥ اضافه کن." : "Playlist is empty — click +♥ on any folder or track.", Foreground = ThemeTokens.BrushOf(_t.OnSurfaceVar), FontSize = 9.4, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(6) });
                    }
                    else
                    {
                        for (int i = 0; i < plTracks.Count; i++)
                        {
                            if (q.Length > 0 && !TrackMatchesQuery(plTracks[i], q)) continue;
                            _leftList.Children.Add(BuildTrackRow(plTracks[i], plTracks, i, false));
                        }
                    }
                }
            }
        }

        private static bool TrackMatchesQuery(AudioTrack tr, string q)
        {
            if (string.IsNullOrEmpty(q)) return true;
            return (tr.Title != null && tr.Title.ToLowerInvariant().IndexOf(q) >= 0) ||
                   (tr.Artist != null && tr.Artist.ToLowerInvariant().IndexOf(q) >= 0) ||
                   (tr.Album != null && tr.Album.ToLowerInvariant().IndexOf(q) >= 0) ||
                   (tr.FileName != null && tr.FileName.ToLowerInvariant().IndexOf(q) >= 0) ||
                   (tr.FolderName != null && tr.FolderName.ToLowerInvariant().IndexOf(q) >= 0);
        }

        private Border BuildTrackRow(AudioTrack tr, List<AudioTrack> listRef, int idx, bool showAddHeart)
        {
            Grid row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel info = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(3, 0, 4, 0), Cursor = Cursors.Hand };
            info.Children.Add(new TextBlock { Text = tr.Title, Foreground = ThemeTokens.BrushOf(_t.OnSurface), FontSize = 10.4, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
            info.Children.Add(new TextBlock { Text = tr.Artist + " • " + tr.Format + (tr.HasLrc ? " • LRC" : ""), Foreground = ThemeTokens.BrushOf(tr.HasLrc ? _t.Primary : _t.OnSurfaceVar), FontSize = 8.4, TextTrimming = TextTrimming.CharacterEllipsis });
            info.MouseLeftButtonUp += delegate { _queue = new List<AudioTrack>(listRef); PlayQueueIndex(idx); };
            Grid.SetColumn(info, 0);
            row.Children.Add(info);

            AudioTrack capTr = tr;
            Button bAct = UiFactory.CreatePillButton(showAddHeart ? "+♥" : "✕", _t.SurfaceHigh, showAddHeart ? _t.Primary : _t.OnErrCont, 22, 8, 8.6);
            bAct.Width = 26; bAct.Padding = new Thickness(0);
            bAct.Click += delegate
            {
                if (_selectedPlaylistIdx < 0 || _selectedPlaylistIdx >= _cfg.AudioPlaylists.Count) _selectedPlaylistIdx = 0;
                SavedPlaylist pl = _cfg.AudioPlaylists[_selectedPlaylistIdx];
                if (showAddHeart)
                {
                    if (!pl.TrackPaths.Contains(capTr.FullRemotePath)) pl.TrackPaths.Add(capTr.FullRemotePath);
                    _txtLibStatus.Text = "✓ Added to " + pl.Name;
                }
                else
                {
                    pl.TrackPaths.Remove(capTr.FullRemotePath);
                    RenderLeftList();
                }
                ConfigStore.SaveAtomic(_cfgPath, _cfg);
            };
            Grid.SetColumn(bAct, 1);
            row.Children.Add(bAct);

            return new Border { Background = ThemeTokens.BrushOf(_t.SurfaceCont), CornerRadius = new CornerRadius(10), Padding = new Thickness(7, 4, 7, 4), Margin = new Thickness(0, 2, 0, 2), Child = row };
        }

        private List<AudioTrack> ResolveRecentTracks()
        {
            List<AudioTrack> res = new List<AudioTrack>();
            if (_cfg.AudioRecentTracks == null || _cfg.AudioRecentTracks.Count == 0 || _allTracks == null) return res;
            Dictionary<string, AudioTrack> map = new Dictionary<string, AudioTrack>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < _allTracks.Count; i++) map[_allTracks[i].FullRemotePath] = _allTracks[i];
            for (int i = 0; i < _cfg.AudioRecentTracks.Count && res.Count < 10; i++)
            {
                AudioTrack t;
                if (map.TryGetValue(_cfg.AudioRecentTracks[i], out t)) res.Add(t);
            }
            return res;
        }

        private AudioTrack GetCurrentActiveTrack()
        {
            if (_cfg.AudioPlayOnPc && _queue != null && _queueIndex >= 0 && _queueIndex < _queue.Count) return _queue[_queueIndex];
            if (!_cfg.AudioPlayOnPc && _activePhoneMatchedTrack != null) return _activePhoneMatchedTrack;
            return null;
        }

        private bool IsCurrentTrackFavorited()
        {
            AudioTrack cur = GetCurrentActiveTrack();
            if (cur == null || _cfg.AudioPlaylists == null || _cfg.AudioPlaylists.Count == 0) return false;
            int idx = (_selectedPlaylistIdx >= 0 && _selectedPlaylistIdx < _cfg.AudioPlaylists.Count) ? _selectedPlaylistIdx : 0;
            return _cfg.AudioPlaylists[idx].TrackPaths.Contains(cur.FullRemotePath);
        }

        private void RefreshHeartButton()
        {
            bool fav = IsCurrentTrackFavorited();
            if (_btnFav != null)
            {
                _btnFav.Background = ThemeTokens.BrushOf(fav ? "#CCBE123C" : _t.SurfaceElevated);
                _btnFav.Content = VectorIcons.Create("Heart", 14, fav ? "#FFFFE4E6" : "#FFFFFFFF");
            }
        }

        private void ToggleCurrentTrackFavorite()
        {
            bool fa = (_cfg.Lang == "FA");
            AudioTrack cur = GetCurrentActiveTrack();
            if (cur == null)
            {
                _txtLibStatus.Text = fa ? "ابتدا یک آهنگ پخش کن تا به پلی‌لیست اضافه شود." : "Play a track first to add it to a playlist.";
                return;
            }
            if (_cfg.AudioPlaylists == null || _cfg.AudioPlaylists.Count == 0) _cfg.AudioPlaylists = new List<SavedPlaylist> { new SavedPlaylist { Name = "Favorites" } };
            int idx = (_selectedPlaylistIdx >= 0 && _selectedPlaylistIdx < _cfg.AudioPlaylists.Count) ? _selectedPlaylistIdx : 0;
            SavedPlaylist pl = _cfg.AudioPlaylists[idx];
            if (pl.TrackPaths.Contains(cur.FullRemotePath))
            {
                pl.TrackPaths.Remove(cur.FullRemotePath);
                _txtLibStatus.Text = (fa ? "از پلی‌لیست حذف شد: " : "Removed from ") + pl.Name;
            }
            else
            {
                pl.TrackPaths.Add(cur.FullRemotePath);
                _txtLibStatus.Text = (fa ? "♥ به پلی‌لیست اضافه شد: " : "♥ Added to ") + pl.Name;
            }
            ConfigStore.SaveAtomic(_cfgPath, _cfg);
            RefreshHeartButton();
            if (_leftTab == "Playlists") RenderLeftList();
        }

        private List<AudioTrack> ResolvePlaylistTracks(SavedPlaylist pl)
        {
            Dictionary<string, AudioTrack> map = new Dictionary<string, AudioTrack>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < _allTracks.Count; i++) map[_allTracks[i].FullRemotePath] = _allTracks[i];
            List<AudioTrack> res = new List<AudioTrack>();
            for (int i = 0; i < pl.TrackPaths.Count; i++)
            {
                AudioTrack t;
                if (map.TryGetValue(pl.TrackPaths[i], out t)) res.Add(t);
            }
            return res;
        }

        private void PlayFolder(string folderPath)
        {
            List<AudioTrack> subset = new List<AudioTrack>();
            for (int i = 0; i < _allTracks.Count; i++)
            {
                if (string.Equals(_allTracks[i].FolderPath, folderPath, StringComparison.OrdinalIgnoreCase)) subset.Add(_allTracks[i]);
            }
            if (subset.Count > 0) { _queue = subset; PlayQueueIndex(0); }
        }

        private void AddFolderToActivePlaylist(string folderPath)
        {
            if (_selectedPlaylistIdx < 0 || _selectedPlaylistIdx >= _cfg.AudioPlaylists.Count) _selectedPlaylistIdx = 0;
            SavedPlaylist pl = _cfg.AudioPlaylists[_selectedPlaylistIdx];
            int added = 0;
            for (int i = 0; i < _allTracks.Count; i++)
            {
                if (string.Equals(_allTracks[i].FolderPath, folderPath, StringComparison.OrdinalIgnoreCase))
                {
                    if (!pl.TrackPaths.Contains(_allTracks[i].FullRemotePath)) { pl.TrackPaths.Add(_allTracks[i].FullRemotePath); added++; }
                }
            }
            ConfigStore.SaveAtomic(_cfgPath, _cfg);
            _txtLibStatus.Text = "✓ Added " + added + " tracks to " + pl.Name;
        }

        private void PlayQueueIndex(int index, bool pcSwitchConfirmed = false)
        {
            if (_queue == null || _queue.Count == 0) return;
            if (index < 0) index = _queue.Count - 1;
            if (index >= _queue.Count) index = 0;
            _queueIndex = index;
            AudioTrack tr = _queue[_queueIndex];

            if (!_cfg.AudioPlayOnPc)
            {
                if (!pcSwitchConfirmed)
                {
                    bool isFa = (_cfg.Lang == "FA");
                    string msg = isFa
                        ? string.Format("حالت فعلی «پخش از گوشی» است. آیا می‌خواهید آهنگ «{0}» روی سیستم کش شود و به «پخش PC» منتقل شوید؟", tr.Title)
                        : string.Format("You are in Phone Live mode. Cache \"{0}\" on this PC and switch to PC Mode?", tr.Title);
                    if (!UiFactory.ShowConfirmDialog(this, _cfg, _t, isFa ? "تغییر به پخش روی سیستم" : "Switch to PC Playback", msg, isFa ? "بله، کش و پخش روی سیستم" : "Cache & Play on PC", isFa ? "نه، روی گوشی بمان" : "Stay on Phone"))
                    {
                        // User chose to stay in Phone Live mode — ensure audio stream stays active without switching to PC!
                        if (!_sc.IsRunning) StartPhoneAudioStream();
                        _adb.RunShellAsync(_target, "cmd media_session dispatch play 2>/dev/null || input keyevent 126");
                        return;
                    }
                }
                _isOnlineServiceTrack = false;
                _cfg.AudioPlayOnPc = true;
                ConfigStore.SaveAtomic(_cfgPath, _cfg);
                _btnEngine.Content = (_cfg.Lang == "FA") ? "💻 پخش PC" : "💻 PC Mode";
                _sc.Stop(true);
                RestorePhoneVolumeIfBoosted();
            }
            else
            {
                _isOnlineServiceTrack = false;
            }

            int reqId = Interlocked.Increment(ref _playRequestSeq);
            _cfg.RememberRecentTrack(tr.FullRemotePath);
            ConfigStore.SaveAtomic(_cfgPath, _cfg);
            RefreshHeartButton();
            if (_leftTab == "Folders" && _recentExpanded) RenderLeftList();
            _txtTrackTitle.Text = tr.Title;
            _txtTrackArtist.Text = tr.Artist;
            _txtFormatBadge.Text = tr.Format + " • CACHING...";

            ThreadPool.QueueUserWorkItem(delegate
            {
                string err;
                bool ok = _lib.EnsureTrackCached(_target, tr, null, out err, _cfg.AudioCacheMaxMB);
                if (reqId != _playRequestSeq || _isClosed) return;

                AudioTagMetadata tag = ok ? AudioTagReader.ReadFromFile(tr.LocalCachePath, tr.DurationMs) : new AudioTagMetadata();
                if (tag.CoverBytes == null || tag.CoverBytes.Length < 256)
                {
                    byte[] sideCov = _lib.LoadSidecarCoverBytes(_target, tr);
                    if (sideCov != null && sideCov.Length > 256)
                    {
                        tag.CoverBytes = sideCov;
                        tag.DominantAccentHex = AudioTagReader.ExtractDominantAccentHex(sideCov);
                    }
                }
                string rawLrc = _lib.LoadCombinedLyricsText(_target, tr, tag.EmbeddedLyrics);
                if (reqId != _playRequestSeq || _isClosed) return;
                List<LrcLine> parsedLrc = LrcParser.Parse(rawLrc);

                // START AUDIO PLAYBACK IMMEDIATELY — zero internet wait!
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (reqId != _playRequestSeq || _isClosed) return;
                    UpdateCacheBadge();
                    if (!ok) { _txtFormatBadge.Text = "CACHE ERR: " + err; return; }
                    if (!string.IsNullOrEmpty(tag.Title)) tr.Title = tag.Title;
                    if (!string.IsNullOrEmpty(tag.Artist)) tr.Artist = tag.Artist;

                    _txtTrackTitle.Text = tr.Title;
                    _txtTrackArtist.Text = tr.Artist;
                    string specStr = tag.BuildSpecsDisplay(tr.Format);
                    _txtFormatBadge.Text = specStr + (parsedLrc.Count > 0 ? " • LRC" : "");

                    if (tag.CoverBytes != null && tag.CoverBytes.Length > 256) { ApplyCoverBytes(tag.CoverBytes); GlobalChromaticSyncService.ApplyCoverBytes(tag.CoverBytes, tr.FullRemotePath, true); }
                    else SetFallbackCover();

                    if (_cfg.AudioDynamicCoverTheme && !string.IsNullOrEmpty(tag.DominantAccentHex))
                    {
                        ApplyAccentColor(tag.DominantAccentHex);
                    }

                    BuildLyricsUi(parsedLrc);

                    if (!string.Equals(_cfg.AudioPcPlayer, "BuiltIn", StringComparison.OrdinalIgnoreCase) && File.Exists(_cfg.AudioPcPlayer))
                    {
                        _player.Stop();
                        _isPlaying = false;
                        PlayerPickerService.LaunchExternalPcPlayer(_cfg.AudioPcPlayer, tr.LocalCachePath);
                        _txtFormatBadge.Text = specStr + " • " + Path.GetFileNameWithoutExtension(_cfg.AudioPcPlayer).ToUpperInvariant();
                        return;
                    }

                    try
                    {
                        _player.Stop();
                        _player.Close();
                        _player.IsMuted = false;
                        _player.Volume = _cfg.AudioVolume;
                        _pendingAutoPlay = true;
                        _player.Open(new Uri(tr.LocalCachePath, UriKind.Absolute));
                        _player.Play();
                        _isPlaying = true;
                        _btnPlayPause.Content = VectorIcons.Create("Pause", 20, _t.OnPrimary);
                    }
                    catch (Exception ex)
                    {
                        _pendingAutoPlay = false;
                        _txtFormatBadge.Text = "PLAY ERR: " + ex.Message;
                    }
                }));

                // Fetch missing cover/lyrics online asynchronously AFTER playback already started!
                bool needCovOnline = (tag.CoverBytes == null || tag.CoverBytes.Length < 256);
                bool needLrcOnline = (parsedLrc == null || parsedLrc.Count == 0);
                if (ok && (needCovOnline || needLrcOnline))
                {
                    string qTitle = !string.IsNullOrEmpty(tag.Title) ? tag.Title : tr.Title;
                    string qArtist = !string.IsNullOrEmpty(tag.Artist) ? tag.Artist : tr.Artist;
                    OnlineMediaResult online = OnlineMediaMetaService.FetchOnlineCoverAndLyrics(qTitle, qArtist, "", "", _lib.CacheDir, needCovOnline, needLrcOnline);
                    if (reqId != _playRequestSeq || _isClosed) return;
                    if (needLrcOnline && !string.IsNullOrWhiteSpace(online.LyricsRaw)) { LrcParser.SaveOfflineLyricsCache(UserDataPaths.GetDefaultLyricsCacheDir(), tr.Artist, tr.Title, online.LyricsRaw); }
                                List<LrcLine> onlineLrc = (needLrcOnline && !string.IsNullOrWhiteSpace(online.LyricsRaw)) ? LrcParser.Parse(online.LyricsRaw) : null;
                    bool gotCov = needCovOnline && online.CoverBytes != null && online.CoverBytes.Length > 256;
                    bool gotLrc = onlineLrc != null && onlineLrc.Count > 0;
                    if (gotCov || gotLrc)
                    {
                        Dispatcher.BeginInvoke(new Action(delegate
                        {
                            if (reqId != _playRequestSeq || _isClosed) return;
                            if (gotCov)
                            {
                                ApplyCoverBytes(online.CoverBytes);
                                if (_cfg.AudioDynamicCoverTheme && !string.IsNullOrEmpty(online.DominantAccentHex)) ApplyAccentColor(online.DominantAccentHex);
                            }
                            if (gotLrc)
                            {
                                BuildLyricsUi(onlineLrc);
                                if (!_txtFormatBadge.Text.Contains("LRC")) _txtFormatBadge.Text += " • LRC";
                            }
                        }));
                    }
                }
            });
        }

        private void ApplyCoverBytes(byte[] bytes)
        {
            try
            {
                using (MemoryStream ms = new MemoryStream(bytes))
                {
                    BitmapImage bi = new BitmapImage();
                    bi.BeginInit(); bi.CacheOption = BitmapCacheOption.OnLoad; bi.DecodePixelWidth = 480; bi.StreamSource = ms; bi.EndInit(); bi.Freeze();
                    _currentCoverSource = bi;
                    _coverArtBorder.Background = new ImageBrush { ImageSource = bi, Stretch = Stretch.UniformToFill, AlignmentX = AlignmentX.Center, AlignmentY = AlignmentY.Center };
                    _coverArtBorder.Opacity = 0.0;
                    _coverArtBorder.Visibility = Visibility.Visible;
                    _coverFallback.Visibility = Visibility.Collapsed;
                    _onlineVizHost.Visibility = Visibility.Collapsed;
                    _coverArtBorder.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(260)));
                }
            }
            catch { SetFallbackCover(); }
        }

        public static bool IsOnlineStreamingService(string serviceLabel)
        {
            if (string.IsNullOrWhiteSpace(serviceLabel)) return false;
            string s = serviceLabel.Trim().ToUpperInvariant();
            return s == "YOUTUBE" || s == "YT MUSIC" || s == "DEEZER" || s == "SPOTIFY" ||
                   s == "SOUNDCLOUD" || s == "TIDAL" || s == "APPLE MUSIC" || s == "WEB STREAM";
        }

        private void SetFallbackCover(bool useOnlineVisualizer = false)
        {
            _currentCoverSource = null;
            _coverArtBorder.Visibility = Visibility.Collapsed;
            if (useOnlineVisualizer)
            {
                _coverFallback.Visibility = Visibility.Collapsed;
                _onlineVizHost.Visibility = Visibility.Visible;
            }
            else
            {
                _onlineVizHost.Visibility = Visibility.Collapsed;
                _coverFallback.Visibility = Visibility.Visible;
            }
        }

        /// <summary>
        /// Full-UI Dynamic Cover Theme Sync: repaints EVERY container, pill, button, slider, glow, and re-renders Library & Lyrics!
        /// </summary>
        private void ApplyAccentColor(string hex)
        {
            if (string.IsNullOrWhiteSpace(hex)) return;
            if (string.Equals(_lastAppliedAccentHex, hex, StringComparison.OrdinalIgnoreCase)) return;
            _lastAppliedAccentHex = hex;
            _t = ThemeTokens.FromConfig(_cfg, hex);

            // Shell + all 3 columns + inner surfaces
            _shellRoot.Background = ThemeTokens.GradientOf(_t.WinBg, _t.WinBg2);
            _shellRoot.BorderBrush = ThemeTokens.GradientOf(_t.WinBorder, _t.WinBorder2);
            Brush sCont = ThemeTokens.BrushOf(_t.SurfaceCont);
            Brush sLow = ThemeTokens.BrushOf(_t.SurfaceLow);
            Brush sHigh = ThemeTokens.BrushOf(_t.SurfaceHigh);
            Brush bd2 = ThemeTokens.BrushOf(_t.WinBorder2);

            _col1Card.Background = sCont; _col1Card.BorderBrush = bd2;
            _col2Card.Background = sCont; _col2Card.BorderBrush = bd2;
            _col3Card.Background = sCont; _col3Card.BorderBrush = bd2;
            _viewSegBox.Background = sLow;
            _libTabBox.Background = sLow;
            _leftWrap.Background = sLow;
            _lyrBox.Background = sLow;
            _fmtPill.Background = sLow;

            // Top bar pills & brand
            _brandIconBox.Background = ThemeTokens.BrushOf(_t.PrimaryCont);
            _brandIconBox.Child = VectorIcons.Create("Audio", 15, _t.OnPrimaryCont);
            _btnViewPro.Background = ThemeTokens.BrushOf(_t.Primary);
            _btnViewPro.Foreground = ThemeTokens.BrushOf(_t.OnPrimary);
            _btnToggleLib.Background = ThemeTokens.BrushOf(_cfg.AudioLibOpen ? _t.PrimaryCont : _t.SurfaceHigh);
            _btnToggleLib.Foreground = ThemeTokens.BrushOf(_cfg.AudioLibOpen ? _t.OnPrimaryCont : _t.OnSurfaceVar);
            _btnToggleLyrics.Background = ThemeTokens.BrushOf(_cfg.AudioLyricsOpen ? _t.PrimaryCont : _t.SurfaceHigh);
            _btnToggleLyrics.Foreground = ThemeTokens.BrushOf(_cfg.AudioLyricsOpen ? _t.OnPrimaryCont : _t.OnSurfaceVar);
            _btnCoverSync.Background = ThemeTokens.BrushOf(_cfg.AudioDynamicCoverTheme ? _t.PrimaryCont : _t.SurfaceHigh);
            _btnCoverSync.Foreground = ThemeTokens.BrushOf(_cfg.AudioDynamicCoverTheme ? _t.OnPrimaryCont : _t.OnSurfaceVar);

            // Library controls & tabs
            _btnRootScope.Background = sHigh;
            _btnScan.Background = ThemeTokens.BrushOf(_t.Primary);
            _btnScan.Content = VectorIcons.Create("Refresh", 13, _t.OnPrimary);
            _btnClearCache.Background = sHigh;
            _txtSearch.Background = sLow;
            _txtSearch.BorderBrush = bd2;
            _txtSearch.CaretBrush = ThemeTokens.BrushOf(_t.Primary);
            RefreshLeftTabButtons();

            // Center Stage: Glow, Badge, Sleek SeekBar, Transport & Bottom Dock!
            _coverGlow.Background = ThemeTokens.BrushOf(_t.Primary);
            _coverFallback.Background = ThemeTokens.GradientOf(_t.PrimaryCont, _t.SurfaceHigh);
            _onlineVizHost.Background = ThemeTokens.GradientOf(_t.PrimaryCont, _t.SurfaceLow);
            for (int vi = 0; vi < _vizBars.Length; vi++) { if (_vizBars[vi] != null) _vizBars[vi].Background = ThemeTokens.BrushOf(_t.Primary); }
            _txtFormatBadge.Foreground = ThemeTokens.BrushOf(_t.Primary);
            _sldSeek.Style = UiFactory.BuildSlimSliderStyle(_t);
            _btnPrev.Background = sHigh;
            _btnNext.Background = sHigh;
            _btnPlayPause.Background = ThemeTokens.BrushOf(_t.Primary);
            _btnPlayPause.Content = VectorIcons.Create(_isPlaying ? "Pause" : "Play", 20, _t.OnPrimary);
            if (_shuffle) _btnShuffle.Background = ThemeTokens.BrushOf(_t.PrimaryCont);
            if (_repeatOne) _btnRepeat.Background = ThemeTokens.BrushOf(_t.PrimaryCont);
            _btnEngine.Background = ThemeTokens.BrushOf(_t.PrimaryCont);
            _btnEngine.Foreground = ThemeTokens.BrushOf(_t.OnPrimaryCont);
            _btnPlayerPick.Background = sHigh;
            _btnDac.Background = sHigh;

            // Lyrics header + global resources + re-render left list & active lyric row
            _txtLyricsHeader.Foreground = ThemeTokens.BrushOf(_t.Primary);
            UiFactory.ApplyGlobalThemeStyles(Application.Current, _t);
            RenderLeftList();
            if (_activeLyricIdx >= 0) HighlightLyricRow(_activeLyricIdx, true);
        }

        private void BuildLyricsUi(List<LrcLine> lines)
        {
            _lyrics = lines ?? new List<LrcLine>();
            _lyricRowBorders.Clear();
            _lyricsPanel.Children.Clear();
            _activeLyricIdx = -1;

            if (_lyrics.Count == 0)
            {
                _lyricsPanel.Children.Add(new TextBlock
                {
                    Text = (_cfg.Lang == "FA") ? "متن آهنگ (فایل .lrc یا تگ داخلی) برای این ترک پیدا نشد." : "No .lrc file or embedded lyrics tag found for this track.",
                    Foreground = ThemeTokens.BrushOf(_t.OnSurfaceVar),
                    FontSize = 10.6,
                    TextAlignment = TextAlignment.Center,
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(12, 60, 12, 12)
                });
                return;
            }

            bool isSynced = (_lyrics[0].TimeSec >= 0);
            for (int i = 0; i < _lyrics.Count; i++)
            {
                LrcLine ln = _lyrics[i];
                double jumpSec = ln.TimeSec;

                StackPanel sp = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
                sp.Children.Add(new TextBlock
                {
                    Text = ln.PrimaryText,
                    Foreground = ThemeTokens.BrushOf(isSynced ? _t.OnSurfaceVar : _t.OnSurface),
                    FontSize = isSynced ? 11.4 : 11.8,
                    FontWeight = FontWeights.Medium,
                    TextAlignment = TextAlignment.Center,
                    TextWrapping = TextWrapping.Wrap
                });
                if (!string.IsNullOrEmpty(ln.SecondaryText))
                {
                    sp.Children.Add(new TextBlock
                    {
                        Text = ln.SecondaryText,
                        Foreground = ThemeTokens.BrushOf(_t.OnSurfaceVar),
                        FontSize = 10.4,
                        Opacity = 0.84,
                        TextAlignment = TextAlignment.Center,
                        TextWrapping = TextWrapping.Wrap,
                        Margin = new Thickness(0, 2, 0, 0)
                    });
                }

                Border row = new Border
                {
                    CornerRadius = new CornerRadius(11),
                    Padding = new Thickness(10, 6, 10, 6),
                    Margin = new Thickness(2, 3, 2, 3),
                    Background = Brushes.Transparent,
                    Cursor = isSynced ? Cursors.Hand : Cursors.Arrow,
                    Child = sp
                };
                if (isSynced)
                {
                    row.MouseLeftButtonUp += delegate
                    {
                        if (_cfg.AudioPlayOnPc && _player.NaturalDuration.HasTimeSpan)
                        {
                            _player.Position = TimeSpan.FromSeconds(jumpSec);
                            _manualScrollPauseUntil = DateTime.MinValue;
                        }
                        else if (!_cfg.AudioPlayOnPc)
                        {
                            // Direct Live Phone Lyric-Tap Seek via SyncFrame Link Companion (NO PC-Cache prompt!)
                            SeekPhoneLiveToSeconds(jumpSec);
                            int hitIdx = LrcParser.FindActiveIndex(_lyrics, jumpSec);
                            if (hitIdx >= 0 && hitIdx != _activeLyricIdx)
                            {
                                HighlightLyricRow(_activeLyricIdx, false);
                                _activeLyricIdx = hitIdx;
                                HighlightLyricRow(_activeLyricIdx, true);
                            }
                        }
                    };
                }
                _lyricRowBorders.Add(row);
                _lyricsPanel.Children.Add(row);
            }
        }

        private void OnPlaybackTick(object sender, EventArgs e)
        {
            if (GlassWindowHelper.IsAnyWindowDragging) return;
            if (_isClosed) return;
            if (_volHud.Visibility == Visibility.Visible && DateTime.Now > _volHudHideAt)
            {
                _volHud.Visibility = Visibility.Collapsed;
                if (_coverWin != null) _coverWin.HideVolumeHud();
                if (_capsule != null) _capsule.HideVolumeHud();
            }

            // Animate simple sleek equalizer visualizer when online streaming service has no cover art
            if (_onlineVizHost.Visibility == Visibility.Visible)
            {
                _vizTick++;
                for (int vi = 0; vi < _vizBars.Length; vi++)
                {
                    if (_vizBars[vi] == null) continue;
                    double targetH = _isPlaying
                        ? (22.0 + 78.0 * Math.Abs(Math.Sin((_vizTick * 0.48) + (vi * 0.72))) * (0.62 + 0.38 * Math.Sin((_vizTick * 0.23) + (vi * 1.15))))
                        : (14.0 + (vi % 3) * 4.0);
                    _vizBars[vi].Height = Math.Max(12.0, Math.Min(114.0, targetH));
                }
            }

            _phonePollCounter++;
            if (!_cfg.AudioPlayOnPc)
            {
                if ((_phonePollCounter % 10) == 0) PollPhoneNowPlayingOnce();
                _streamWatchTick++;
                // Auto-Watchdog: if scrcpy Phone Audio Stream dropped over Wi-Fi, revive it (only when not sharing DeX bridge!)
                if (!_embeddedInDex && (_streamWatchTick % 30) == 0 && !_streamStarting && !_sc.IsRunning)
                {
                    StartPhoneAudioStream();
                }
            }

            double total = 0.0, pos = 0.0;
            if (_cfg.AudioPlayOnPc && _player.NaturalDuration.HasTimeSpan)
            {
                total = _player.NaturalDuration.TimeSpan.TotalSeconds;
                pos = _player.Position.TotalSeconds;
            }
            else if (!_cfg.AudioPlayOnPc && _phoneDurSec > 1.0)
            {
                if (_isPlaying) _phonePosSec = Math.Min(_phoneDurSec, _phonePosSec + 0.2);
                total = _phoneDurSec;
                pos = _phonePosSec;
            }

            if (total > 0.1)
            {
                if (!_isSeeking)
                {
                    _sldSeek.Maximum = total;
                    _sldSeek.Value = Math.Min(total, pos);
                }
                _txtCurTime.Text = FormatTime(pos);
                _txtTotTime.Text = FormatTime(total);

                int idx = LrcParser.FindActiveIndex(_lyrics, pos);
                if (idx != _activeLyricIdx)
                {
                    HighlightLyricRow(_activeLyricIdx, false);
                    _activeLyricIdx = idx;
                    HighlightLyricRow(_activeLyricIdx, true);

                    if (idx >= 0 && idx < _lyricRowBorders.Count && DateTime.Now > _manualScrollPauseUntil && IsVisible)
                    {
                        try
                        {
                            Point rel = _lyricRowBorders[idx].TransformToAncestor(_lyricsPanel).Transform(new Point(0, 0));
                            double targetOff = Math.Max(0, rel.Y - (_lyricsScroll.ViewportHeight / 2.0) + (_lyricRowBorders[idx].ActualHeight / 2.0));
                            _lyricsScroll.ScrollToVerticalOffset(targetOff);
                        }
                        catch { }
                    }
                }
            }

            string curLyrTop = (_activeLyricIdx >= 0 && _activeLyricIdx < _lyrics.Count) ? _lyrics[_activeLyricIdx].PrimaryText : "";
            string curLyrBot = (_activeLyricIdx >= 0 && _activeLyricIdx < _lyrics.Count) ? _lyrics[_activeLyricIdx].SecondaryText : "";
            double p01 = total > 0.1 ? (pos / total) : 0.0;
            bool isFav = IsCurrentTrackFavorited();
            if (_capsule != null && _capsule.IsVisible) _capsule.UpdateState(_txtTrackTitle.Text, _txtTrackArtist.Text, curLyrTop, curLyrBot, _isPlaying, isFav, p01, _currentCoverSource, _t);
            if (_coverWin != null && _coverWin.IsVisible) _coverWin.UpdateState(_txtTrackTitle.Text, _txtTrackArtist.Text, curLyrTop, curLyrBot, _isPlaying, isFav, p01, _currentCoverSource, _t);
        }

        private void HighlightLyricRow(int idx, bool active)
        {
            if (idx < 0 || idx >= _lyricRowBorders.Count) return;
            Border bd = _lyricRowBorders[idx];
            bd.Background = active ? ThemeTokens.BrushOf(_t.PrimaryCont) : Brushes.Transparent;
            StackPanel sp = bd.Child as StackPanel;
            if (sp != null)
            {
                if (sp.Children.Count > 0 && sp.Children[0] is TextBlock)
                {
                    TextBlock t0 = (TextBlock)sp.Children[0];
                    t0.Foreground = ThemeTokens.BrushOf(active ? _t.OnPrimaryCont : _t.OnSurfaceVar);
                    t0.FontSize = active ? 13.4 : 11.4;
                    t0.FontWeight = active ? FontWeights.Bold : FontWeights.Medium;
                }
                if (sp.Children.Count > 1 && sp.Children[1] is TextBlock)
                {
                    TextBlock t1 = (TextBlock)sp.Children[1];
                    t1.Foreground = ThemeTokens.BrushOf(active ? _t.Primary : _t.OnSurfaceVar);
                    t1.FontSize = active ? 11.6 : 10.4;
                    t1.Opacity = active ? 1.0 : 0.78;
                }
            }
        }

        private void AdjustVolume(int delta)
        {
            UnifiedVolumeService.StepVolume(
                delta > 0 ? 1 : -1,
                _cfg,
                _sc,
                CompanionBridgeService.Current,
                _qsSvc,
                _target,
                ref _phoneVolCur,
                Math.Max(1, _phoneVolMax),
                _player);
        }

        private IntPtr AudioMediaHotkeyHook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == SyncFrame.Core.Native.Win32Native.WM_HOTKEY && _cfg != null && _cfg.EnableMediaHotkeys)
            {
                int id = wParam.ToInt32();
                if (id == 9201) { TogglePlayPause(); handled = true; }
                else if (id == 9202) { PlayNext(); handled = true; }
                else if (id == 9203) { PlayPrev(); handled = true; }
            }
            return IntPtr.Zero;
        }

        private void TogglePlayPause()
        {
            if (!_cfg.AudioPlayOnPc)
            {
                // Ensure scrcpy Phone Audio Stream is alive (guarded against double launch!)
                if (!_streamStarting && !_sc.IsRunning) StartPhoneAudioStream();

                bool wantPlay = !_isPlaying;
                _isPlaying = wantPlay;
                _btnPlayPause.Content = VectorIcons.Create(_isPlaying ? "Pause" : "Play", 20, _t.OnPrimary);

                ThreadPool.QueueUserWorkItem(delegate
                {
                    if (wantPlay)
                    {
                        // Wake selected phone music app if no media session is active yet
                        if (string.IsNullOrEmpty(_lastPhoneTitle) && !string.IsNullOrEmpty(_cfg.AudioPhonePlayerPkg))
                        {
                            _adb.Shell(_target, "monkey -p " + _cfg.AudioPhonePlayerPkg + " -c android.intent.category.LAUNCHER 1 2>/dev/null", 1800);
                            Thread.Sleep(350);
                        }
                        CompanionBridgeService comp = CompanionBridgeService.Current;
                        bool sent = (comp != null && comp.IsConnected && comp.SendMediaControl("play"));
                        if (!sent || !comp.HasMediaSessionAccess)
                            _adb.Shell(_target, "cmd media_session dispatch play 2>/dev/null || input keyevent 126", 1800);
                    }
                    else
                    {
                        CompanionBridgeService comp = CompanionBridgeService.Current;
                        bool sent = (comp != null && comp.IsConnected && comp.SendMediaControl("pause"));
                        if (!sent || !comp.HasMediaSessionAccess)
                            _adb.Shell(_target, "cmd media_session dispatch pause 2>/dev/null || input keyevent 127", 1800);
                    }
                    Thread.Sleep(450);
                    PollPhoneNowPlayingOnce();
                });
                return;
            }
            if (_queueIndex < 0 && _queue.Count > 0) { PlayQueueIndex(0); return; }
            if (_isPlaying)
            {
                _player.Pause();
                _isPlaying = false;
                _btnPlayPause.Content = VectorIcons.Create("Play", 20, _t.OnPrimary);
            }
            else
            {
                _player.Play();
                _isPlaying = true;
                _btnPlayPause.Content = VectorIcons.Create("Pause", 20, _t.OnPrimary);
            }
        }

        private void PlayNext()
        {
            if (!_cfg.AudioPlayOnPc) { CompanionBridgeService c = CompanionBridgeService.Current; bool ok = (c != null && c.IsConnected && c.SendMediaControl("next")); if (!ok || !c.HasMediaSessionAccess) _adb.RunShellAsync(_target, "cmd media_session dispatch next 2>/dev/null || input keyevent 87"); return; }
            if (_queue.Count == 0) return;
            int next = _shuffle ? _rng.Next(0, _queue.Count) : (_queueIndex + 1);
            PlayQueueIndex(next);
        }

        private void PlayPrev()
        {
            if (!_cfg.AudioPlayOnPc) { CompanionBridgeService c = CompanionBridgeService.Current; bool ok = (c != null && c.IsConnected && c.SendMediaControl("prev")); if (!ok || !c.HasMediaSessionAccess) _adb.RunShellAsync(_target, "cmd media_session dispatch previous 2>/dev/null || input keyevent 88"); return; }
            if (_queue.Count == 0) return;
            PlayQueueIndex(_queueIndex - 1);
        }

        private void ToggleAudioEngine()
        {
            bool fa = (_cfg.Lang == "FA");
            _cfg.AudioPlayOnPc = !_cfg.AudioPlayOnPc;
            ConfigStore.SaveAtomic(_cfgPath, _cfg);
            if (_cfg.AudioPlayOnPc)
            {
                _sc.Stop(true);
                RestorePhoneVolumeIfBoosted();
                _isOnlineServiceTrack = false;
                _btnEngine.Content = fa ? "💻 پخش PC" : "💻 PC Mode";
            }
            else
            {
                try { _player.Stop(); _player.Close(); } catch { }
                _isPlaying = false;
                _lastPhoneTitle = "";
                _btnEngine.Content = fa ? "📱 پخش گوشی" : "📱 Phone Live";
                StartPhoneAudioStream();
                PollPhoneNowPlayingOnce();
            }
        }

        private void BoostPhoneVolumeForStream()
        {
            try
            {
                QuickControlState qs = _qsSvc.ReadState(_target);
                _phoneVolMax = Math.Max(1, qs.VolumeMax);
                _phoneVolCur = qs.VolumeCur;
                // When streaming exclusively to PC (speaker muted by scrcpy), boost phone media stream to 100% (0dB) so YouTube/Deezer/Spotify are LOUD & crystal-clear!
                if (_cfg.AudioRoute != "Both")
                {
                    if (_savedPhoneVol < 0) _savedPhoneVol = qs.VolumeCur;
                    if (qs.VolumeCur < _phoneVolMax)
                    {
                        _qsSvc.SetVolume(_target, _phoneVolMax);
                        _phoneVolCur = _phoneVolMax;
                    }
                }
            }
            catch { }
        }

        private void RestorePhoneVolumeIfBoosted()
        {
            if (_savedPhoneVol >= 0)
            {
                int restore = _savedPhoneVol;
                _savedPhoneVol = -1;
                try { _qsSvc.SetVolume(_target, restore); } catch { }
            }
        }

        private void OnCompanionPhoneVolumeChanged(int cur, int max)
        {
            if (_isClosed || _cfg.AudioPlayOnPc || max <= 0) return;
            UnifiedVolumeService.SyncFromPhoneHardwareVolume(cur, max, _cfg, _sc);
        }

        private void OnCompanionMediaState(CompanionMediaState ms)
        {
            if (_isClosed || ms == null || !ms.Active || string.IsNullOrWhiteSpace(ms.Title)) return;
            Dispatcher.BeginInvoke(new Action(delegate
            {
                if (_isClosed || (_cfg.AudioPlayOnPc && _isPlaying)) return;
                bool trackChanged = !string.Equals(NormalizeTrackTitleKey(_lastPhoneTitle), NormalizeTrackTitleKey(ms.Title), StringComparison.Ordinal);
                if (!_isSeeking) _phonePosSec = ms.PositionMs / 1000.0;
                if (ms.DurationMs > 1000) _phoneDurSec = ms.DurationMs / 1000.0;
                _isPlaying = ms.IsPlaying;
                _btnPlayPause.Content = VectorIcons.Create(_isPlaying ? "Pause" : "Play", 20, _t.OnPrimary);

                bool hasDirectArt = (ms.ArtBytes != null && ms.ArtBytes.Length > 128) && (ms.HasNewArt || trackChanged);
                if (hasDirectArt)
                {
                    ApplyCoverBytes(ms.ArtBytes);
                    GlobalChromaticSyncService.ApplyCoverBytes(ms.ArtBytes, (ms.PackageName ?? "") + "|" + (ms.Title ?? ""), ms.IsPlaying);
                }
                else
                {
                    GlobalChromaticSyncService.SetPlayingState(ms.IsPlaying);
                }

                if (trackChanged)
                {
                    _lastPhoneTitle = ms.Title;
                    _isOnlineServiceTrack = IsOnlineStreamingService(ms.PackageName);
                    _txtTrackTitle.Text = ms.Title;
                    _txtTrackArtist.Text = string.IsNullOrEmpty(ms.Artist) ? "Phone Live" : ms.Artist;
                    _txtFormatBadge.Text = "⚡ LINK • LIVE";
                    _activePhoneMatchedTrack = AudioLibraryService.MatchTrackByTitleArtist(_allTracks, ms.Title, ms.Artist);
                    RefreshHeartButton();
                    if (!hasDirectArt) SetFallbackCover(_isOnlineServiceTrack);
                    // 0ms Instant Offline Lyrics from SyncFrameData\lyrics_cache before any background ADB/HTTP fetch!
                    string cachedLrcRaw = LrcParser.LoadOfflineLyricsCache(UserDataPaths.GetDefaultLyricsCacheDir(), ms.Artist, ms.Title);
                    List<LrcLine> instantLrc = !string.IsNullOrWhiteSpace(cachedLrcRaw) ? LrcParser.Parse(cachedLrcRaw) : null;
                    BuildLyricsUi((instantLrc != null && instantLrc.Count > 0) ? instantLrc : null);

                    // Resolve synced Lyrics (and fallback Cover if Companion had no embedded art) ONCE per track change!
                    PhoneNowPlaying synth = new PhoneNowPlaying
                    {
                        Active = true,
                        IsPlaying = ms.IsPlaying,
                        Title = ms.Title,
                        Artist = ms.Artist ?? "",
                        PositionMs = ms.PositionMs,
                        DurationMs = ms.DurationMs,
                        ServiceLabel = ms.PackageName ?? ""
                    };
                    int metaReq = Interlocked.Increment(ref _phoneMetaSeq);
                    bool alreadyHadArt = hasDirectArt;
                    ThreadPool.QueueUserWorkItem(delegate
                    {
                        try
                        {
                            AudioLibraryService.StreamResolvedMedia resolved = _lib.ResolveStreamCoverAndLyrics(_target, synth, _allTracks);
                            if (metaReq != _phoneMetaSeq || _isClosed) return;
                            Dispatcher.BeginInvoke(new Action(delegate
                            {
                                if (metaReq != _phoneMetaSeq || _isClosed || (_cfg.AudioPlayOnPc && _isPlaying)) return;
                                if (resolved.MatchedTrack != null)
                                {
                                    _activePhoneMatchedTrack = resolved.MatchedTrack;
                                    _cfg.RememberRecentTrack(resolved.MatchedTrack.FullRemotePath);
                                    if (_phoneDurSec < 1.0 && resolved.MatchedTrack.DurationMs > 1000) _phoneDurSec = resolved.MatchedTrack.DurationMs / 1000.0;
                                    RefreshHeartButton();
                                }
                                bool hasLrc = (resolved.Lyrics != null && resolved.Lyrics.Count > 0);
                                _txtFormatBadge.Text = "⚡ LINK • " + (resolved.SpecsBadge ?? "LIVE") + (hasLrc ? " • LRC" : "");
                                if (!alreadyHadArt && resolved.CoverBytes != null && resolved.CoverBytes.Length > 256)
                                {
                                    ApplyCoverBytes(resolved.CoverBytes);
                                    GlobalChromaticSyncService.ApplyCoverBytes(resolved.CoverBytes, ms.Title, ms.IsPlaying);
                                }
                                if (_cfg.AudioDynamicCoverTheme && !string.IsNullOrEmpty(resolved.DominantAccentHex))
                                {
                                    ApplyAccentColor(resolved.DominantAccentHex);
                                    if (!alreadyHadArt && (resolved.CoverBytes == null || resolved.CoverBytes.Length <= 256))
                                        GlobalChromaticSyncService.ApplyAccentHex(resolved.DominantAccentHex, null, ms.Title, ms.IsPlaying);
                                }
                                if (hasLrc) BuildLyricsUi(resolved.Lyrics);
                            }));
                        }
                        catch { }
                    });
                }
            }));
        }

        private void StartPhoneAudioStream()
        {
            if (_isClosed || _streamStarting || _embeddedInDex) return;
            _streamStarting = true;
            ScrcpyLaunchPlan plan = _sc.BuildAudioStreamPlan(_target, _cfg, "Audio");
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    BoostPhoneVolumeForStream();
                    bool ok = _sc.Launch(plan, true);
                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        if (_isClosed || _cfg.AudioPlayOnPc) return;
                        if (!ok) _txtFormatBadge.Text = "⚠ STREAM ERR — CLICK DAC -> RESTART STREAM";
                    }));
                }
                finally { _streamStarting = false; }
            });
        }

        private void OpenPlayerPicker()
        {
            bool fa = (_cfg.Lang == "FA");
            List<AudioPlayerChoice> pcPlayers = PlayerPickerService.DetectPcPlayers();
            List<AudioPlayerChoice> phoneApps = _cachedPhoneApps ?? new List<AudioPlayerChoice>();
            if (!_phoneAppsLoaded)
            {
                ThreadPool.QueueUserWorkItem(delegate
                {
                    try { List<AudioPlayerChoice> a = PlayerPickerService.DetectPhoneMusicApps(_adb, _target); if (a != null) { _cachedPhoneApps = a; _phoneAppsLoaded = true; } } catch { }
                });
            }
            List<UiFactory.DropdownChoice> menu = new List<UiFactory.DropdownChoice>();

            for (int i = 0; i < pcPlayers.Count; i++)
            {
                AudioPlayerChoice p = pcPlayers[i];
                menu.Add(new UiFactory.DropdownChoice
                {
                    Value = "PC|" + p.PathOrPackage,
                    Label = "💻 " + p.Name,
                    Selected = _cfg.AudioPlayOnPc && string.Equals(_cfg.AudioPcPlayer, p.PathOrPackage, StringComparison.OrdinalIgnoreCase)
                });
            }
            menu.Add(new UiFactory.DropdownChoice { Value = "BROWSE_PC", Label = fa ? "📂 انتخاب فایل exe پلیر دیگر روی ویندوز..." : "📂 Browse Custom PC Player (.exe)..." });

            for (int i = 0; i < phoneApps.Count; i++)
            {
                AudioPlayerChoice a = phoneApps[i];
                menu.Add(new UiFactory.DropdownChoice
                {
                    Value = "PHONE|" + a.PathOrPackage,
                    Label = "📱 " + a.Name + (fa ? " (گوشی)" : " (Phone)"),
                    Selected = !_cfg.AudioPlayOnPc && string.Equals(_cfg.AudioPhonePlayerPkg, a.PathOrPackage, StringComparison.OrdinalIgnoreCase)
                });
            }

            UiFactory.ShowDropdownMenu(this, _btnPlayerPick, _cfg, menu, delegate(string val)
            {
                if (val == "BROWSE_PC")
                {
                    Microsoft.Win32.OpenFileDialog dlg = new Microsoft.Win32.OpenFileDialog { Filter = "Audio Player (*.exe)|*.exe", Title = "Select PC Audio Player" };
                    if (dlg.ShowDialog() == true && File.Exists(dlg.FileName))
                    {
                        _cfg.AudioPlayOnPc = true;
                        _cfg.AudioPcPlayer = dlg.FileName;
                        ConfigStore.SaveAtomic(_cfgPath, _cfg);
                        _txtLibStatus.Text = "✓ PC Player: " + Path.GetFileNameWithoutExtension(dlg.FileName);
                    }
                    return;
                }
                if (val.StartsWith("PC|"))
                {
                    _cfg.AudioPlayOnPc = true;
                    _cfg.AudioPcPlayer = val.Substring(3);
                    _sc.Stop(true);
                    _btnEngine.Content = fa ? "💻 پخش PC" : "💻 PC Mode";
                    ConfigStore.SaveAtomic(_cfgPath, _cfg);
                    _txtLibStatus.Text = "✓ Player: " + (_cfg.AudioPcPlayer == "BuiltIn" ? "SyncFrame Native" : Path.GetFileNameWithoutExtension(_cfg.AudioPcPlayer));
                }
                else if (val.StartsWith("PHONE|"))
                {
                    string pkg = val.Substring(6);
                    _cfg.AudioPhonePlayerPkg = pkg;
                    if (_cfg.AudioPlayOnPc) ToggleAudioEngine();
                    else ConfigStore.SaveAtomic(_cfgPath, _cfg);
                    _adb.RunShellAsync(_target, "monkey -p " + pkg + " -c android.intent.category.LAUNCHER 1 2>/dev/null");
                    _txtLibStatus.Text = "✓ Launched Phone App: " + pkg;
                }
            });
        }

        private void OpenDacPicker()
        {
            List<string> devs = WindowsAudioDeviceService.ListOutputDevices();
            List<UiFactory.DropdownChoice> choices = new List<UiFactory.DropdownChoice>();
            for (int i = 0; i < devs.Count; i++)
            {
                choices.Add(new UiFactory.DropdownChoice { Value = "DEV_" + i, Label = "🎧 " + devs[i], Selected = (i == 0) });
            }
            bool fa = (_cfg.Lang == "FA");
            choices.Add(new UiFactory.DropdownChoice { Value = "RESTART_STREAM", Label = fa ? "🔄 ریستارت فوری استریم صدای گوشی (رفع قطعی صدا)" : "🔄 Restart Phone Audio Stream (Fix Silent Stream)" });
            choices.Add(new UiFactory.DropdownChoice { Value = "DUP_TOGGLE", Label = (_cfg.AudioRoute == "Both" ? "✓ " : "") + (fa ? "🔊 پخش هم‌زمان روی سیستم و گوشی (--audio-dup)" : "🔊 Play on Both PC + Phone (--audio-dup)"), Selected = (_cfg.AudioRoute == "Both") });
            choices.Add(new UiFactory.DropdownChoice { Value = "OPEN_WIN", Label = fa ? "⚙ تنظیمات خروجی صدا / DAC ویندوز..." : "⚙ Open Windows Audio Output / DAC Settings..." });
            UiFactory.ShowDropdownMenu(this, _btnDac, _cfg, choices, delegate(string val)
            {
                if (val == "RESTART_STREAM")
                {
                    if (_cfg.AudioPlayOnPc) ToggleAudioEngine();
                    else StartPhoneAudioStream();
                    _txtLibStatus.Text = fa ? "🔄 استریم صوتی گوشی مجدداً متصل شد" : "🔄 Phone audio stream restarted";
                }
                else if (val == "DUP_TOGGLE")
                {
                    _cfg.AudioRoute = (_cfg.AudioRoute == "Both") ? "PC" : "Both";
                    ConfigStore.SaveAtomic(_cfgPath, _cfg);
                    if (!_cfg.AudioPlayOnPc) StartPhoneAudioStream();
                }
                else
                {
                    WindowsAudioDeviceService.OpenWindowsOutputPicker();
                }
            });
        }

        private void EnterCompactMode()
        {
            _switchingMiniMode = true;
            try
            {
                CloseMiniWindows();
                Hide();
                _capsule = new AudioCapsuleWindow(_cfg, _cfgPath, _t, PlayPrev, TogglePlayPause, PlayNext, ToggleCurrentTrackFavorite,
                    delegate { EnterCoverMode(); },
                    delegate { ReturnToPro(); },
                    AdjustVolume);
                _capsule.Closed += delegate
                {
                    if (!_isClosed && !_switchingMiniMode && !IsVisible) ReturnToPro();
                };
                _capsule.Show();
                _capsule.Activate();
            }
            finally { _switchingMiniMode = false; }
        }

        private void EnterCoverMode()
        {
            _switchingMiniMode = true;
            try
            {
                CloseMiniWindows();
                Hide();
                _coverWin = new AudioCoverWindow(_cfg, _cfgPath, _t, PlayPrev, TogglePlayPause, PlayNext, ToggleCurrentTrackFavorite,
                    delegate { EnterCompactMode(); },
                    delegate { ReturnToPro(); },
                    AdjustVolume);
                _coverWin.Closed += delegate
                {
                    if (!_isClosed && !_switchingMiniMode && !IsVisible) ReturnToPro();
                };
                _coverWin.Show();
                _coverWin.Activate();
            }
            finally { _switchingMiniMode = false; }
        }

        public void ReturnToPro()
        {
            if (_isClosed) return;
            _switchingMiniMode = true;
            try
            {
                CloseMiniWindows();
                Show();
                WindowState = WindowState.Normal;
                Activate();
            }
            finally { _switchingMiniMode = false; }
        }

        private void CloseMiniWindows()
        {
            if (_capsule != null) { AudioCapsuleWindow c = _capsule; _capsule = null; try { c.Close(); } catch { } }
            if (_coverWin != null) { AudioCoverWindow w = _coverWin; _coverWin = null; try { w.Close(); } catch { } }
        }

        private static string FormatTime(double sec)
        {
            if (sec < 0) sec = 0;
            TimeSpan ts = TimeSpan.FromSeconds(sec);
            return string.Format("{0:D2}:{1:D2}", (int)ts.TotalMinutes, ts.Seconds);
        }
    }
}
