using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using SyncFrame.Audio;
using SyncFrame.Core.Models;
using SyncFrame.Core.Native;
using SyncFrame.Services;
using SyncFrame.UI.Theme;
using WinShapes = System.Windows.Shapes;

namespace SyncFrame.UI.Dex
{
    public class DexWidgetCallbacks
    {
        public Action SaveConfig;
        public Action RebuildDesktop;
        public Action ToggleScreenOff;
        public Action ToggleWifi;
        public Action ToggleBluetooth;
        public Action ToggleDnd;
        public Action<int> StepVolume;
        public Action MediaPrev;
        public Action MediaPlayPause;
        public Action MediaNext;
        public Action<string> LaunchSystem;
        public Action<string> ShowToast;
    }

    public class DexWidgetCatalogItem
    {
        public string Id { get; set; }
        public string TitleEn { get; set; }
        public string TitleFa { get; set; }
        public string ShapeTag { get; set; } // "Circle" | "Pill" | "Square" | "Wide" | "Tall"
        public string Category { get; set; } // "Time" | "Productivity" | "Media" | "System"
        public string IconKey { get; set; }
    }

    /// <summary>
    /// Modular Lumina Frame Widget Engine (14 diverse widgets in Circle, Pill, Square, Wide & Tall geometries).
    /// All live widgets are fed by a single shared snapshot from DexWorkspaceWindow — zero extra timers or battery drain!
    /// </summary>
    public class DexWidgetHost
    {
        private readonly AppConfig _cfg;
        private ThemeTokens _t;
        private readonly DeviceCapabilities _dev;
        private readonly DexWidgetCallbacks _cb;

        // Live visual handles (cleared on Rebuild)
        private WinShapes.Line _handHour;
        private WinShapes.Line _handMin;
        private WinShapes.Line _handSec;

        private TextBlock _digTime;
        private TextBlock _digDate;
        private TextBlock _digBat;

        private WinShapes.Path _batArc;
        private TextBlock _batPct;
        private TextBlock _batTemp;
        private TextBlock _batSrc;

        private Button _qtScreenBtn;
        private Button _qtWifiBtn;
        private Button _qtBtBtn;
        private Button _qtDndBtn;

        private Border _storFill;
        private Grid _storBarHost;
        private TextBlock _storInfo;

        private StackPanel _clipList;
        private StackPanel _todoListPanel;

        private Border _musWideCov;
        private TextBlock _musWideTitle;
        private TextBlock _musWideArtist;
        private TextBlock _musWideLyr;
        private TextBlock _musWideLyrBot;
        private Button _musWidePlay;

        private Border _musSqCov;
        private TextBlock _musSqTitle;
        private Button _musSqPlay;

        private ImageSource _lastCoverRef;
        private bool? _lastMediaPlaying;
        private string _lastMediaTitle = "";
        private string _lastMediaArtist = "";
        private string _lastLyricTop = "";
        private string _lastLyricBot = "";
        private string _lastDigMin = "";
        private sealed class LiveAccentIconSlot
        {
            public Border Host;
            public string IconKey;
            public double Size;
            public bool UseOnPrimary;
        }

        private readonly List<Border> _liveWidgetBorders = new List<Border>();
        private readonly List<Border> _liveWidgetTintLayers = new List<Border>();
        private readonly List<Border> _liveWidgetBlurLayers = new List<Border>();
        private readonly List<TextBlock> _liveAccentHeaders = new List<TextBlock>();
        private readonly List<Button> _liveAccentPrimaryBtns = new List<Button>();
        private readonly List<LiveAccentIconSlot> _liveAccentIcons = new List<LiveAccentIconSlot>();
        private readonly List<Border> _liveAccentBars = new List<Border>();

        private TextBlock _widTimerTxt;
        private Button _widTimerStartBtn;
        private int _widTimerRemainSec = 25 * 60;
        private bool _widTimerRunning = false;
        private DateTime _widTimerLastTick = DateTime.UtcNow;

        private TextBlock _wcCityName;
        private TextBlock _wcCityTime;
        private TextBlock _wcLocalTime;
        private int _wcCityIdx = 0;

        private TextBlock _pcRamTxt;
        private Border _pcRamFill;
        private Grid _pcRamHost;
        private TextBlock _pcUptimeTxt;

        private int _quoteIdx = 0;
        private List<WidgetPluginDefinition> _loadedPlugins = new List<WidgetPluginDefinition>();
        public List<WidgetPluginDefinition> LoadedPlugins { get { return _loadedPlugins; } }
        private int _smartStackPage = 0;
        private TextBlock _ssTitle;
        private TextBlock _ssBig;
        private TextBlock _ssSub;
        private readonly Border[] _ssDots = new Border[4];
        private string _ssLastBatStr = "--%";
        private string _ssLastBatSub = "Battery";
        private Border _calTodayCell;
        private TextBlock _calTodayTxt;
        private QuickControlState _lastQsSnap;
        private bool _lastScreenOffSnap;
        private string _activePrimaryHex = "#FF38BDF8";
        private string _activeSecondaryHex = "#FF8B5CF6";

        public static readonly DexWidgetCatalogItem[] Catalog = new DexWidgetCatalogItem[]
        {
            new DexWidgetCatalogItem { Id = "AnalogClock",      TitleEn = "Analog Clock",           TitleFa = "ساعت آنالوگ گرد",            ShapeTag = "Circle", Category = "Time",         IconKey = "Clock" },
            new DexWidgetCatalogItem { Id = "DigitalStatus",    TitleEn = "Digital Clock & Device", TitleFa = "ساعت دیجیتال و گوشی",         ShapeTag = "Wide",   Category = "Time",         IconKey = "Clock" },
            new DexWidgetCatalogItem { Id = "WorldClock",       TitleEn = "World Clock",            TitleFa = "ساعت جهانی دوگانه",           ShapeTag = "Wide",   Category = "Time",         IconKey = "Clock" },
            new DexWidgetCatalogItem { Id = "Calendar",         TitleEn = "Monthly Calendar",       TitleFa = "تقویم ماهانه (شمسی/میلادی)", ShapeTag = "Tall",   Category = "Time",         IconKey = "Calendar" },
            new DexWidgetCatalogItem { Id = "SearchGoogle",     TitleEn = "Lumina Omni-Search",     TitleFa = "نوار جستجوی یکپارچه",        ShapeTag = "Pill",   Category = "Productivity", IconKey = "Scan" },
            new DexWidgetCatalogItem { Id = "SearchAI",         TitleEn = "Ask AI Capsule",         TitleFa = "کپسول هوش مصنوعی",           ShapeTag = "Pill",   Category = "Productivity", IconKey = "Wizard" },
            new DexWidgetCatalogItem { Id = "FocusTimer",       TitleEn = "Focus Pomodoro Timer",   TitleFa = "تایمر تمرکز پومودورو",       ShapeTag = "Wide",   Category = "Productivity", IconKey = "Clock" },
            new DexWidgetCatalogItem { Id = "QuickNotes",       TitleEn = "Sticky Notes",           TitleFa = "یادداشت سریع دسکتاپ",        ShapeTag = "Square", Category = "Productivity", IconKey = "Notes" },
            new DexWidgetCatalogItem { Id = "TodoList",         TitleEn = "To-Do Checklist",        TitleFa = "فهرست کارها (چک‌لیست)",      ShapeTag = "Tall",   Category = "Productivity", IconKey = "Check" },
            new DexWidgetCatalogItem { Id = "QuickCalc",        TitleEn = "Quick Calculator",       TitleFa = "ماشین‌حساب سریع",            ShapeTag = "Square", Category = "Productivity", IconKey = "Grid" },
            new DexWidgetCatalogItem { Id = "DailyQuote",       TitleEn = "Daily Focus Quote",      TitleFa = "جمله الهام‌بخش روز",         ShapeTag = "Wide",   Category = "Productivity", IconKey = "Sparkles" },
            new DexWidgetCatalogItem { Id = "MusicCard",        TitleEn = "Wide Music & Lyrics",    TitleFa = "کارت عریض موزیک و لایریکس",  ShapeTag = "Wide",   Category = "Media",        IconKey = "Audio" },
            new DexWidgetCatalogItem { Id = "MusicSquare",      TitleEn = "Cover Art Music Tile",   TitleFa = "کارت مربعی کاور موزیک",      ShapeTag = "Square", Category = "Media",        IconKey = "Audio" },
            new DexWidgetCatalogItem { Id = "PhotoFrame",       TitleEn = "Photo Frame",            TitleFa = "قاب عکس دلخواه",             ShapeTag = "Square", Category = "Media",        IconKey = "Photo" },
            new DexWidgetCatalogItem { Id = "BatteryRing",      TitleEn = "Battery & Temp Ring",    TitleFa = "حلقه باتری و دما",           ShapeTag = "Square", Category = "System",       IconKey = "Battery" },
            new DexWidgetCatalogItem { Id = "QuickToggles",     TitleEn = "Phone Quick Controls",   TitleFa = "کنترل سریع گوشی",            ShapeTag = "Wide",   Category = "System",       IconKey = "Sliders" },
            new DexWidgetCatalogItem { Id = "DeviceStorage",    TitleEn = "Phone Storage & Link",   TitleFa = "حافظه گوشی و اتصال",         ShapeTag = "Wide",   Category = "System",       IconKey = "Storage" },
            new DexWidgetCatalogItem { Id = "ClipboardHistory", TitleEn = "Clipboard History",      TitleFa = "تاریخچه کلیپ‌بورد دوطرفه",   ShapeTag = "Wide",   Category = "System",       IconKey = "Clipboard" },
            new DexWidgetCatalogItem { Id = "PcMonitor",        TitleEn = "PC Live Pulse (RAM)",    TitleFa = "وضعیت زنده سیستم و رم",      ShapeTag = "Wide",   Category = "System",       IconKey = "Desktop" },
            new DexWidgetCatalogItem { Id = "QuickLauncher",    TitleEn = "Speed Dock (4-Action)",  TitleFa = "داک سریع ۴ کلیدی",           ShapeTag = "Wide",   Category = "System",       IconKey = "Layers" },
            new DexWidgetCatalogItem { Id = "SmartStack",       TitleEn = "Smart Widget Stack",     TitleFa = "پشته هوشمند ویجت‌ها (اسکرول)", ShapeTag = "Wide",   Category = "Productivity", IconKey = "Layers" }
        };

        public DexWidgetHost(AppConfig cfg, ThemeTokens tokens, DeviceCapabilities dev, DexWidgetCallbacks callbacks)
        {
            _cfg = cfg;
            _t = tokens;
            _dev = dev;
            _cb = callbacks ?? new DexWidgetCallbacks();
        }

        public void ResetRefs()
        {
            _handHour = null; _handMin = null; _handSec = null;
            _digTime = null; _digDate = null; _digBat = null;
            _batArc = null; _batPct = null; _batTemp = null; _batSrc = null;
            _qtScreenBtn = null; _qtWifiBtn = null; _qtBtBtn = null; _qtDndBtn = null;
            _storFill = null; _storBarHost = null; _storInfo = null;
            _clipList = null; _todoListPanel = null;
            _musWideCov = null; _musWideTitle = null; _musWideArtist = null; _musWideLyr = null; _musWideLyrBot = null; _musWidePlay = null;
            _musSqCov = null; _musSqTitle = null; _musSqPlay = null;
            _lastCoverRef = null;
            _lastMediaPlaying = null;
            _lastMediaTitle = ""; _lastMediaArtist = ""; _lastLyricTop = ""; _lastLyricBot = ""; _lastDigMin = "";
            _liveWidgetBorders.Clear();
            _liveWidgetTintLayers.Clear();
            _liveWidgetBlurLayers.Clear();
            _liveAccentHeaders.Clear();
            _liveAccentPrimaryBtns.Clear();
            _liveAccentIcons.Clear();
            _liveAccentBars.Clear();
            _widTimerTxt = null; _widTimerStartBtn = null;
            _wcCityName = null; _wcCityTime = null; _wcLocalTime = null;
            _pcRamTxt = null; _pcRamFill = null; _pcRamHost = null; _pcUptimeTxt = null;
            _ssTitle = null; _ssBig = null; _ssSub = null; for (int i = 0; i < _ssDots.Length; i++) _ssDots[i] = null;
            _calTodayCell = null;
            _calTodayTxt = null;
        }

        public void ApplyChromaticAccent(string primaryHex, string secondaryHex, ThemeTokens updatedTokens = null)
        {
            if (string.IsNullOrWhiteSpace(primaryHex)) return;
            if (updatedTokens != null) _t = updatedTokens;
            else _t = ThemeTokens.FromConfig(_cfg, primaryHex);
            _activePrimaryHex = primaryHex;
            _activeSecondaryHex = string.IsNullOrWhiteSpace(secondaryHex) ? ColorMath.ComplementaryHex(primaryHex, 42.0) : secondaryHex;
            try
            {
                byte pr, pg, pb, sr, sg, sb;
                ColorMath.ParseRgb(_activePrimaryHex, out pr, out pg, out pb);
                ColorMath.ParseRgb(_activeSecondaryHex, out sr, out sg, out sb);
                LinearGradientBrush rim = new LinearGradientBrush(
                    Color.FromArgb(0x88, pr, pg, pb),
                    Color.FromArgb(0x40, sr, sg, sb),
                    new Point(0, 0), new Point(1, 1));
                rim.Freeze();
                SolidColorBrush priBrush = ThemeTokens.BrushOf(_t.Primary);

                Brush effRim = (_t != null && !_t.IsGlass) ? (Brush)ThemeTokens.BrushOf(_t.WinBorder) : (Brush)rim;
                Brush effBg = ThemeTokens.BrushOf((_t == null || _t.IsGlass) ? _t.GlassWidgetBg : _t.SurfaceElevated);
                for (int i = 0; i < _liveWidgetBorders.Count; i++)
                {
                    if (_liveWidgetBorders[i] != null) _liveWidgetBorders[i].BorderBrush = effRim;
                    if (i < _liveWidgetTintLayers.Count && _liveWidgetTintLayers[i] != null) _liveWidgetTintLayers[i].Background = effBg;
                }
                SolidColorBrush onPriBrush = ThemeTokens.BrushOf(_t.OnPrimary);
                for (int i = 0; i < _liveAccentHeaders.Count; i++)
                {
                    if (_liveAccentHeaders[i] != null) _liveAccentHeaders[i].Foreground = priBrush;
                }
                for (int i = 0; i < _liveAccentPrimaryBtns.Count; i++)
                {
                    Button pbBtn = _liveAccentPrimaryBtns[i];
                    if (pbBtn != null)
                    {
                        pbBtn.Background = priBrush;
                        pbBtn.Foreground = onPriBrush;
                        string tagIco = pbBtn.Tag as string;
                        if (!string.IsNullOrEmpty(tagIco))
                        {
                            pbBtn.Content = VectorIcons.Create(tagIco, 12, _t.OnPrimary);
                        }
                    }
                }
                for (int i = 0; i < _liveAccentIcons.Count; i++)
                {
                    LiveAccentIconSlot slot = _liveAccentIcons[i];
                    if (slot != null && slot.Host != null)
                    {
                        slot.Host.Child = VectorIcons.Create(slot.IconKey, slot.Size, slot.UseOnPrimary ? _t.OnPrimary : _t.Primary);
                    }
                }
                for (int i = 0; i < _liveAccentBars.Count; i++)
                {
                    if (_liveAccentBars[i] != null) _liveAccentBars[i].Background = priBrush;
                }
                if (_calTodayCell != null) _calTodayCell.Background = priBrush;
                if (_calTodayTxt != null) _calTodayTxt.Foreground = onPriBrush;
                if (_handSec != null) _handSec.Stroke = priBrush;
                if (_batSrc != null) _batSrc.Foreground = priBrush;
                if (_storFill != null) _storFill.Background = priBrush;
                if (_musWideLyr != null) _musWideLyr.Foreground = priBrush;
                if (_musWidePlay != null) { _musWidePlay.Background = priBrush; _musWidePlay.Foreground = onPriBrush; }
                if (_musSqPlay != null) { _musSqPlay.Background = priBrush; _musSqPlay.Foreground = onPriBrush; }
                if (_lastQsSnap != null)
                {
                    StyleTogglePill(_qtScreenBtn, _lastScreenOffSnap, "ScreenOff", "ScreenOn");
                    StyleTogglePill(_qtWifiBtn, _lastQsSnap.WifiOn, null, null);
                    StyleTogglePill(_qtBtBtn, _lastQsSnap.BluetoothOn, null, null);
                    StyleTogglePill(_qtDndBtn, _lastQsSnap.DndOn, null, null);
                }
            }
            catch { }
        }

        public FrameworkElement BuildWidget(DexWidgetConfig wc)
        {
            if (wc == null) return null;
            bool fa = (_cfg.Lang == "FA");
            switch (wc.Id)
            {
                case "SearchGoogle":     return BuildGoogleSearchWidget(fa);
                case "SearchAI":         return BuildAiSearchWidget(fa);
                case "AnalogClock":      return BuildAnalogClockWidget();
                case "BatteryRing":      return BuildBatteryRingWidget(fa);
                case "DigitalStatus":    return BuildDigitalStatusWidget(fa);
                case "Calendar":         return BuildCalendarWidget(fa);
                case "QuickToggles":     return BuildQuickTogglesWidget(fa);
                case "DeviceStorage":    return BuildDeviceStorageWidget(fa);
                case "QuickNotes":       return BuildQuickNotesWidget(fa);
                case "TodoList":         return BuildTodoListWidget(fa);
                case "ClipboardHistory": return BuildClipboardHistoryWidget(fa);
                case "MusicCard":        return BuildMusicWideWidget(fa);
                case "MusicSquare":      return BuildMusicSquareWidget(fa);
                case "PhotoFrame":       return BuildPhotoFrameWidget(fa);
                case "FocusTimer":       return BuildFocusTimerWidget(fa);
                case "WorldClock":       return BuildWorldClockWidget(fa);
                case "PcMonitor":        return BuildPcMonitorWidget(fa);
                case "QuickCalc":        return BuildQuickCalcWidget(fa);
                case "QuickLauncher":    return BuildQuickLauncherWidget(fa);
                case "DailyQuote":       return BuildDailyQuoteWidget(fa);
                case "SmartStack":       return BuildSmartStackWidget(fa);
                default:
                    if (!string.IsNullOrEmpty(wc.Id) && wc.Id.StartsWith("plugin_", StringComparison.OrdinalIgnoreCase))
                    {
                        for (int i = 0; i < _loadedPlugins.Count; i++)
                        {
                            if (string.Equals(_loadedPlugins[i].Id, wc.Id, StringComparison.OrdinalIgnoreCase))
                                return BuildPluginWidget(_loadedPlugins[i], fa);
                        }
                    }
                    return null;
            }
        }

        // ---------------------------------------------------------------------
        // LIVE SNAPSHOT PUSHERS (ZERO EXTRA TIMERS!)
        // ---------------------------------------------------------------------
        public void UpdateClocks()
        {
            DateTime now = DateTime.Now;
            string minStr = now.ToString("HH:mm");
            if (!string.Equals(_lastDigMin, minStr, StringComparison.Ordinal))
            {
                _lastDigMin = minStr;
                if (_digTime != null) _digTime.Text = minStr;
                if (_digDate != null) _digDate.Text = FormatLocalizedDate(now, string.Equals(_cfg.DexCalendarMode, "Persian", StringComparison.OrdinalIgnoreCase));
            }
            TickExtraWidgets(now);
            RefreshSmartStackView();

            if (_handHour != null && _handMin != null && _handSec != null)
            {
                const double cx = 86.0;
                const double cy = 86.0;
                double secAng = (now.Second * 6.0 - 90.0) * Math.PI / 180.0;
                double minAng = ((now.Minute + now.Second / 60.0) * 6.0 - 90.0) * Math.PI / 180.0;
                double hrAng = (((now.Hour % 12) + now.Minute / 60.0) * 30.0 - 90.0) * Math.PI / 180.0;
                _handSec.X2 = cx + Math.Cos(secAng) * 64.0;
                _handSec.Y2 = cy + Math.Sin(secAng) * 64.0;
                _handMin.X2 = cx + Math.Cos(minAng) * 56.0;
                _handMin.Y2 = cy + Math.Sin(minAng) * 56.0;
                _handHour.X2 = cx + Math.Cos(hrAng) * 39.0;
                _handHour.Y2 = cy + Math.Sin(hrAng) * 39.0;
            }
        }

        public void UpdateDeviceSnapshot(BatteryThermalSnapshot bat, QuickControlState qs, bool screenOff, double usedGb, double totalGb)
        {
            if (bat != null)
            {
                _ssLastBatStr = bat.BatteryLevel + "%";
                _ssLastBatSub = string.Format("{0:0.0}°C  •  {1}", bat.TemperatureC, string.IsNullOrEmpty(bat.ChargeSource) ? "Battery" : bat.ChargeSource);
                if (_smartStackPage == 1) RefreshSmartStackView();
                if (_digBat != null) _digBat.Text = string.Format("{0}  •  {1}", bat.ShortChipText, bat.ChargeSource);
                if (_batPct != null) _batPct.Text = bat.BatteryLevel + "%";
                if (_batTemp != null) _batTemp.Text = bat.TemperatureC > 5.0 ? string.Format("{0:0.#}°C", bat.TemperatureC) : "--°C";
                if (_batSrc != null) _batSrc.Text = string.IsNullOrEmpty(bat.ChargeSource) ? "Battery" : bat.ChargeSource;
                if (_batArc != null)
                {
                    _batArc.Data = BuildProgressArcGeometry(46.0, 46.0, 38.0, Math.Max(0.02, Math.Min(0.999, bat.BatteryLevel / 100.0)));
                    _batArc.Stroke = ThemeTokens.BrushOf(bat.ShouldThrottle ? _t.OnErrCont : (bat.BatteryLevel <= 20 ? _t.WarnAmber : _t.OkGreen));
                }
            }

            if (qs != null)
            {
                _lastQsSnap = qs;
                _lastScreenOffSnap = screenOff;
                StyleTogglePill(_qtScreenBtn, screenOff, "ScreenOff", "ScreenOn");
                StyleTogglePill(_qtWifiBtn, qs.WifiOn, null, null);
                StyleTogglePill(_qtBtBtn, qs.BluetoothOn, null, null);
                StyleTogglePill(_qtDndBtn, qs.DndOn, null, null);
            }

            if (_storInfo != null && _storFill != null && totalGb > 0.1)
            {
                double frac = Math.Max(0.02, Math.Min(1.0, usedGb / totalGb));
                double freeGb = Math.Max(0.0, totalGb - usedGb);
                _storInfo.Text = string.Format("{0:0.0} GB / {1:0.0} GB  ({2:0.0} GB free)", usedGb, totalGb, freeGb);
                double maxW = (_storBarHost != null && _storBarHost.ActualWidth > 20) ? _storBarHost.ActualWidth : 244.0;
                _storFill.Width = maxW * frac;
                _storFill.Background = ThemeTokens.BrushOf(frac > 0.88 ? _t.WarnAmber : _t.Primary);
            }
        }

        private void StyleTogglePill(Button btn, bool active, string iconActive, string iconIdle)
        {
            if (btn == null) return;
            btn.Background = ThemeTokens.BrushOf(active ? _t.Primary : "#30FFFFFF");
            btn.Foreground = ThemeTokens.BrushOf(active ? _t.OnPrimary : "#FFF1F5F9");
            if (!string.IsNullOrEmpty(iconActive) && !string.IsNullOrEmpty(iconIdle))
            {
                btn.Content = VectorIcons.Create(active ? iconActive : iconIdle, 14, active ? _t.OnPrimary : "#FFF1F5F9");
            }
        }

        public void UpdateMedia(PhoneNowPlaying media, ImageSource cover, string lyricLine, string lyricBottom = "")
        {
            bool playing = (media != null && media.Active && media.IsPlaying);
            string title = (media != null && !string.IsNullOrWhiteSpace(media.Title)) ? media.Title : (_cfg.Lang == "FA" ? "پخش موزیک گوشی" : "Phone Music");
            string artist = (media != null && !string.IsNullOrWhiteSpace(media.Artist)) ? media.Artist : "";

            if (!string.Equals(_lastMediaTitle, title, StringComparison.Ordinal))
            {
                _lastMediaTitle = title;
                if (_musWideTitle != null) _musWideTitle.Text = title;
                if (_musSqTitle != null) _musSqTitle.Text = title;
            }
            if (!string.Equals(_lastMediaArtist, artist, StringComparison.Ordinal))
            {
                _lastMediaArtist = artist;
                if (_musWideArtist != null) _musWideArtist.Text = artist;
            }
            string lTop = lyricLine ?? "";
            if (!string.Equals(_lastLyricTop, lTop, StringComparison.Ordinal))
            {
                _lastLyricTop = lTop;
                if (_musWideLyr != null)
                {
                    _musWideLyr.Text = string.IsNullOrEmpty(lTop) ? "" : ("♪ " + lTop);
                    _musWideLyr.Visibility = string.IsNullOrEmpty(lTop) ? Visibility.Collapsed : Visibility.Visible;
                }
            }
            string lBot = lyricBottom ?? "";
            if (!string.Equals(_lastLyricBot, lBot, StringComparison.Ordinal))
            {
                _lastLyricBot = lBot;
                if (_musWideLyrBot != null)
                {
                    _musWideLyrBot.Text = lBot;
                    _musWideLyrBot.Visibility = string.IsNullOrEmpty(lBot) ? Visibility.Collapsed : Visibility.Visible;
                }
            }
            if (!_lastMediaPlaying.HasValue || _lastMediaPlaying.Value != playing)
            {
                _lastMediaPlaying = playing;
                if (_musWidePlay != null) _musWidePlay.Content = VectorIcons.Create(playing ? "Pause" : "Play", 12, _t.OnPrimary);
                if (_musSqPlay != null) _musSqPlay.Content = VectorIcons.Create(playing ? "Pause" : "Play", 14, _t.OnPrimary);
            }

            if (cover != null && cover != _lastCoverRef)
            {
                _lastCoverRef = cover;
                ImageBrush ib = new ImageBrush { ImageSource = cover, Stretch = Stretch.UniformToFill, AlignmentX = AlignmentX.Center, AlignmentY = AlignmentY.Center };
                if (_musWideCov != null) { _musWideCov.Child = null; _musWideCov.Background = ib; }
                if (_musSqCov != null) { _musSqCov.Child = null; _musSqCov.Background = ib; }
            }
        }

        public void RefreshClipboardWidget()
        {
            if (_clipList == null) return;
            _clipList.Children.Clear();
            bool fa = (_cfg.Lang == "FA");
            List<string> hist = GlobalClipboardSyncManager.GetRecentHistory();
            if (hist.Count == 0)
            {
                _clipList.Children.Add(new TextBlock
                {
                    Text = fa ? "هر متنی روی گوشی یا PC کپی کنی اینجا می‌آید." : "Copied text from Phone or PC appears here.",
                    Foreground = ThemeTokens.BrushOf("#99CBD5E1"),
                    FontSize = 9.4,
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(2, 6, 2, 4)
                });
                return;
            }
            for (int i = 0; i < hist.Count && i < 4; i++)
            {
                string clipVal = hist[i];
                string singleLine = clipVal.Replace('\r', ' ').Replace('\n', ' ');
                Button b = UiFactory.CreatePillButton("📋  " + singleLine, "#24FFFFFF", "#FFF1F5F9", 26, 9, 9.4);
                b.HorizontalContentAlignment = HorizontalAlignment.Left;
                b.Padding = new Thickness(8, 0, 8, 0);
                b.Margin = new Thickness(0, 2, 0, 2);
                b.Click += delegate
                {
                    try { Clipboard.SetText(clipVal); } catch { }
                    if (GlobalClipboardSyncManager.Current != null) GlobalClipboardSyncManager.Current.PushTextToPhone(clipVal);
                    if (_cb.ShowToast != null) _cb.ShowToast(fa ? "✓ کپی و همگام‌سازی شد" : "✓ Copied & Synced");
                };
                _clipList.Children.Add(b);
            }
        }

        // ---------------------------------------------------------------------
        // WIDGET BUILDERS (CONCENTRIC LUMINA GEOMETRY)
        // ---------------------------------------------------------------------
        private Border WrapLuminaWidget(UIElement child, double outerRadius, Thickness pad)
        {
            bool isGlass = (_t == null || _t.IsGlass);
            double rad = isGlass ? outerRadius : Math.Min(28.0, outerRadius + 4.0);
            CornerRadius cr = new CornerRadius(rad);

            // Layer 0: Exact coordinate-aligned blurred wallpaper crop behind THIS widget (zero miniature repetition!)
            Border blurLayer = new Border
            {
                CornerRadius = cr,
                IsHitTestVisible = false,
                Visibility = Visibility.Collapsed
            };
            // Layer 1: Smoked frosted glass tint controlled by Frosty Glass Opacity slider
            Border tintLayer = new Border
            {
                CornerRadius = cr,
                Background = ThemeTokens.BrushOf(isGlass ? _t.GlassWidgetBg : _t.SurfaceElevated),
                IsHitTestVisible = false
            };
            // Layer 2: Crisp widget content
            Border contentPad = new Border { Padding = pad, Child = child };

            Grid layers = new Grid();
            layers.Children.Add(blurLayer);
            layers.Children.Add(tintLayer);
            layers.Children.Add(contentPad);

            Border bd = new Border
            {
                CornerRadius = cr,
                Background = Brushes.Transparent,
                BorderBrush = ThemeTokens.BrushOf(isGlass ? (_t.LuminaRim ?? "#4CFFFFFF") : _t.WinBorder),
                BorderThickness = new Thickness(isGlass ? 1.0 : 1.45),
                Cursor = Cursors.SizeAll,
                Effect = new DropShadowEffect { Color = Colors.Black, BlurRadius = isGlass ? 18 : 22, ShadowDepth = isGlass ? 4 : 5, Opacity = isGlass ? 0.40 : 0.52, RenderingBias = RenderingBias.Performance },
                Child = layers
            };
            LuminaMotion.EnableGpuCache(bd);
            _liveWidgetBorders.Add(bd);
            _liveWidgetTintLayers.Add(tintLayer);
            _liveWidgetBlurLayers.Add(blurLayer);
            return bd;
        }

        public void UpdateAllWidgetBlurBackdrops(BitmapSource blurredWallpaper, FrameworkElement rootRef, bool enableBlur)
        {
            bool active = enableBlur && blurredWallpaper != null && rootRef != null && (_t == null || _t.IsGlass);
            double rootW = (rootRef != null) ? rootRef.ActualWidth : 0.0;
            double rootH = (rootRef != null) ? rootRef.ActualHeight : 0.0;

            for (int i = 0; i < _liveWidgetBorders.Count && i < _liveWidgetBlurLayers.Count; i++)
            {
                UpdateBlurLayerForIndex(i, blurredWallpaper, rootRef, rootW, rootH, active);
            }
        }

        public void UpdateSingleWidgetBlurBackdrop(FrameworkElement widgetEl, BitmapSource blurredWallpaper, FrameworkElement rootRef, bool enableBlur)
        {
            if (widgetEl == null) return;
            int idx = _liveWidgetBorders.IndexOf(widgetEl as Border);
            if (idx < 0 || idx >= _liveWidgetBlurLayers.Count) return;
            bool active = enableBlur && blurredWallpaper != null && rootRef != null && (_t == null || _t.IsGlass);
            double rootW = (rootRef != null) ? rootRef.ActualWidth : 0.0;
            double rootH = (rootRef != null) ? rootRef.ActualHeight : 0.0;
            UpdateBlurLayerForIndex(idx, blurredWallpaper, rootRef, rootW, rootH, active);
        }

        private void UpdateBlurLayerForIndex(int idx, BitmapSource blurredWallpaper, FrameworkElement rootRef, double rootW, double rootH, bool active)
        {
            Border wb = _liveWidgetBorders[idx];
            Border bl = _liveWidgetBlurLayers[idx];
            if (wb == null || bl == null) return;
            if (!active || rootW < 100.0 || rootH < 100.0 || wb.ActualWidth < 8.0 || wb.ActualHeight < 8.0 || !wb.IsLoaded)
            {
                bl.Visibility = Visibility.Collapsed;
                return;
            }
            try
            {
                Point pt = wb.TranslatePoint(new Point(0, 0), rootRef);
                double vx = Math.Max(0.0, Math.Min(0.99, pt.X / rootW));
                double vy = Math.Max(0.0, Math.Min(0.99, pt.Y / rootH));
                double vw = Math.Max(0.005, Math.Min(1.0 - vx, wb.ActualWidth / rootW));
                double vh = Math.Max(0.005, Math.Min(1.0 - vy, wb.ActualHeight / rootH));

                ImageBrush ib = bl.Background as ImageBrush;
                if (ib == null || !ReferenceEquals(ib.ImageSource, blurredWallpaper))
                {
                    ib = new ImageBrush
                    {
                        ImageSource = blurredWallpaper,
                        ViewboxUnits = BrushMappingMode.RelativeToBoundingBox,
                        Stretch = Stretch.Fill
                    };
                    bl.Background = ib;
                }
                ib.Viewbox = new Rect(vx, vy, vw, vh);
                bl.Visibility = Visibility.Visible;
            }
            catch { bl.Visibility = Visibility.Collapsed; }
        }

        public void ApplySkinTokens(ThemeTokens tokens)
        {
            if (tokens == null) return;
            _t = tokens;
            bool isGlass = _t.IsGlass;
            Brush bg = ThemeTokens.BrushOf(isGlass ? _t.GlassWidgetBg : _t.SurfaceElevated);
            Brush bdBrush = ThemeTokens.BrushOf(isGlass ? (_t.LuminaRim ?? "#4CFFFFFF") : _t.WinBorder);
            Thickness th = new Thickness(isGlass ? 1.0 : 1.45);
            for (int i = 0; i < _liveWidgetBorders.Count; i++)
            {
                if (_liveWidgetBorders[i] != null)
                {
                    _liveWidgetBorders[i].BorderBrush = bdBrush;
                    _liveWidgetBorders[i].BorderThickness = th;
                }
                if (i < _liveWidgetTintLayers.Count && _liveWidgetTintLayers[i] != null)
                {
                    _liveWidgetTintLayers[i].Background = bg;
                }
                if (!isGlass && i < _liveWidgetBlurLayers.Count && _liveWidgetBlurLayers[i] != null)
                {
                    _liveWidgetBlurLayers[i].Visibility = Visibility.Collapsed;
                }
            }
        }

        private FrameworkElement BuildGoogleSearchWidget(bool fa)
        {
            // Unified Lumina Omni-Search Pill (Top-Center Hero!): 1-click toggle between Google & AI (Gemini / Perplexity / ChatGPT)!
            Grid g = new Grid { Width = 448, Height = 44 };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(36) });

            string activeEngine = "Google"; // "Google" | "Gemini" | "Perplexity" | "ChatGPT"
            Button engPill = UiFactory.CreatePillButton("G  Google", "#30FFFFFF", "#FFFFFFFF", 28, 14, 9.2);
            engPill.Padding = new Thickness(10, 0, 10, 0);
            engPill.Margin = new Thickness(4, 0, 8, 0);
            engPill.ToolTip = fa ? "کلیک برای تغییر موتور جستجو (Google / Gemini / Perplexity / ChatGPT)" : "Click to switch search engine (Google / Gemini / Perplexity / ChatGPT)";

            string ph = fa ? "جستجو در گوگل یا پرسش از هوش مصنوعی..." : "Search Google or ask AI...";
            TextBox tb = CreatePlaceholderBox(ph);

            Action runOmni = delegate
            {
                string q = (tb.Text ?? "").Trim();
                if (string.IsNullOrEmpty(q) || q == ph) return;
                string url;
                if (activeEngine == "Gemini") url = "https://gemini.google.com/app?q=" + Uri.EscapeDataString(q);
                else if (activeEngine == "Perplexity") url = "https://www.perplexity.ai/search?q=" + Uri.EscapeDataString(q);
                else if (activeEngine == "ChatGPT") url = "https://chatgpt.com/?q=" + Uri.EscapeDataString(q);
                else url = "https://www.google.com/search?q=" + Uri.EscapeDataString(q);
                try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch { }
                tb.Text = ph; tb.Foreground = ThemeTokens.BrushOf("#B0E2E8F0");
            };

            engPill.Click += delegate
            {
                if (activeEngine == "Google") { activeEngine = "Gemini"; engPill.Content = "✦ Gemini"; engPill.Background = ThemeTokens.BrushOf("#446750A4"); }
                else if (activeEngine == "Gemini") { activeEngine = "Perplexity"; engPill.Content = "✦ Perplexity"; engPill.Background = ThemeTokens.BrushOf("#440EA5E9"); }
                else if (activeEngine == "Perplexity") { activeEngine = "ChatGPT"; engPill.Content = "✦ ChatGPT"; engPill.Background = ThemeTokens.BrushOf("#4410B981"); }
                else { activeEngine = "Google"; engPill.Content = "G  Google"; engPill.Background = ThemeTokens.BrushOf("#30FFFFFF"); }
            };

            tb.KeyDown += delegate(object s, KeyEventArgs e) { if (e.Key == Key.Enter) runOmni(); };
            Grid.SetColumn(engPill, 0); g.Children.Add(engPill);
            Grid.SetColumn(tb, 1); g.Children.Add(tb);

            Button bGo = UiFactory.CreateIconButton("Scan", 13, "#FFE2E8F0", "#22FFFFFF", 28, fa ? "جستجو" : "Search");
            bGo.Click += delegate { runOmni(); };
            Grid.SetColumn(bGo, 2); g.Children.Add(bGo);

            return WrapLuminaWidget(g, 22.0, new Thickness(4, 0, 5, 0));
        }

        private FrameworkElement BuildAiSearchWidget(bool fa)
        {
            Grid g = new Grid { Width = 368, Height = 40 };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(32) });

            Button engBtn = UiFactory.CreatePillButton("✦ " + _cfg.DexAiEngine, "#38FFFFFF", "#FFFFFFFF", 26, 13, 9.0);
            engBtn.Padding = new Thickness(9, 0, 9, 0);
            engBtn.Margin = new Thickness(3, 0, 6, 0);
            engBtn.ToolTip = fa ? "تغییر موتور هوش مصنوعی (Gemini / Perplexity / ChatGPT)" : "Switch AI Engine";
            engBtn.Click += delegate
            {
                if (_cfg.DexAiEngine == "Gemini") _cfg.DexAiEngine = "Perplexity";
                else if (_cfg.DexAiEngine == "Perplexity") _cfg.DexAiEngine = "ChatGPT";
                else _cfg.DexAiEngine = "Gemini";
                engBtn.Content = "✦ " + _cfg.DexAiEngine;
                if (_cb.SaveConfig != null) _cb.SaveConfig();
            };
            Grid.SetColumn(engBtn, 0); g.Children.Add(engBtn);

            string ph = fa ? "از هوش مصنوعی بپرس..." : "Ask AI anything...";
            TextBox tb = CreatePlaceholderBox(ph);
            tb.KeyDown += delegate(object s, KeyEventArgs e) { if (e.Key == Key.Enter) LaunchAiUrl(tb, ph); };
            Grid.SetColumn(tb, 1); g.Children.Add(tb);

            Button bGo = UiFactory.CreateIconButton("Wizard", 12, "#FF38BDF8", "Transparent", 26, fa ? "پرسش" : "Ask");
            bGo.Click += delegate { LaunchAiUrl(tb, ph); };
            Grid.SetColumn(bGo, 2); g.Children.Add(bGo);

            return WrapLuminaWidget(g, 20.0, new Thickness(4, 0, 4, 0));
        }

        private FrameworkElement BuildAnalogClockWidget()
        {
            const double sz = 172.0;
            const double cx = sz / 2.0;
            const double cy = sz / 2.0;
            Canvas face = new Canvas { Width = sz, Height = sz };
            for (int i = 0; i < 12; i++)
            {
                double ang = (i * 30.0 - 90.0) * Math.PI / 180.0;
                bool major = (i % 3 == 0);
                double rOut = 74.0;
                double rIn = major ? 62.0 : 68.0;
                face.Children.Add(new WinShapes.Line
                {
                    X1 = cx + Math.Cos(ang) * rIn, Y1 = cy + Math.Sin(ang) * rIn,
                    X2 = cx + Math.Cos(ang) * rOut, Y2 = cy + Math.Sin(ang) * rOut,
                    Stroke = ThemeTokens.BrushOf(major ? "#EEFFFFFF" : "#60CBD5E1"),
                    StrokeThickness = major ? 2.2 : 1.1,
                    StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round
                });
            }
            _handHour = new WinShapes.Line { X1 = cx, Y1 = cy, X2 = cx, Y2 = cy - 39, Stroke = Brushes.White, StrokeThickness = 3.5, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round };
            _handMin = new WinShapes.Line { X1 = cx, Y1 = cy, X2 = cx, Y2 = cy - 56, Stroke = ThemeTokens.BrushOf("#FFE2E8F0"), StrokeThickness = 2.3, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round };
            _handSec = new WinShapes.Line { X1 = cx, Y1 = cy, X2 = cx, Y2 = cy - 64, Stroke = ThemeTokens.BrushOf(_t.Primary), StrokeThickness = 1.4, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round };
            face.Children.Add(_handHour); face.Children.Add(_handMin); face.Children.Add(_handSec);

            WinShapes.Ellipse pivot = new WinShapes.Ellipse { Width = 8.5, Height = 8.5, Fill = ThemeTokens.BrushOf(_t.Primary), Stroke = Brushes.White, StrokeThickness = 1.3 };
            Canvas.SetLeft(pivot, cx - 4.25); Canvas.SetTop(pivot, cy - 4.25);
            face.Children.Add(pivot);

            Border clkBd = new Border
            {
                Width = sz, Height = sz, CornerRadius = new CornerRadius(sz / 2.0),
                Background = ThemeTokens.BrushOf(_t.IsGlass ? _t.GlassWidgetBg : _t.SurfaceElevated),
                BorderBrush = ThemeTokens.BrushOf(_t.IsGlass ? (_t.LuminaRim ?? "#55FFFFFF") : _t.WinBorder),
                BorderThickness = new Thickness(_t.IsGlass ? 1.15 : 1.6),
                Cursor = Cursors.SizeAll,
                Effect = new DropShadowEffect { Color = Colors.Black, BlurRadius = 18, ShadowDepth = 4, Opacity = 0.44, RenderingBias = RenderingBias.Performance },
                Child = face
            };
            LuminaMotion.EnableGpuCache(clkBd);
            _liveWidgetBorders.Add(clkBd);
            return clkBd;
        }

        private FrameworkElement BuildBatteryRingWidget(bool fa)
        {
            StackPanel sp = new StackPanel { Width = 148, HorizontalAlignment = HorizontalAlignment.Center };
            Grid ringHost = new Grid { Width = 92, Height = 92, HorizontalAlignment = HorizontalAlignment.Center };
            ringHost.Children.Add(new WinShapes.Ellipse { Width = 84, Height = 84, Stroke = ThemeTokens.BrushOf("#28FFFFFF"), StrokeThickness = 7 });
            _batArc = new WinShapes.Path
            {
                Stroke = ThemeTokens.BrushOf(_t.OkGreen),
                StrokeThickness = 7,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                Data = BuildProgressArcGeometry(46.0, 46.0, 38.0, 0.72)
            };
            ringHost.Children.Add(_batArc);

            StackPanel mid = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            _batPct = new TextBlock { Text = "--%", Foreground = Brushes.White, FontSize = 18.5, FontWeight = FontWeights.Bold, HorizontalAlignment = HorizontalAlignment.Center };
            _batTemp = new TextBlock { Text = "--°C", Foreground = ThemeTokens.BrushOf("#B8CBD5E1"), FontSize = 9.4, HorizontalAlignment = HorizontalAlignment.Center };
            mid.Children.Add(_batPct); mid.Children.Add(_batTemp);
            ringHost.Children.Add(mid);
            sp.Children.Add(ringHost);

            _batSrc = new TextBlock { Text = fa ? "سلامت باتری گوشی" : "Phone Battery", Foreground = ThemeTokens.BrushOf(_t.Primary), FontSize = 9.8, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 5, 0, 0) };
            sp.Children.Add(_batSrc);
            return WrapLuminaWidget(sp, 22.0, new Thickness(12, 12, 12, 11));
        }

        private FrameworkElement BuildDigitalStatusWidget(bool fa)
        {
            StackPanel sp = new StackPanel { Width = 232 };
            _digTime = new TextBlock { Text = DateTime.Now.ToString("HH:mm"), Foreground = Brushes.White, FontSize = 34, FontWeight = FontWeights.Bold };
            _digDate = new TextBlock { Text = FormatLocalizedDate(DateTime.Now, fa), Foreground = ThemeTokens.BrushOf("#CCF1F5F9"), FontSize = 11.0, Margin = new Thickness(0, -2, 0, 8) };
            string model = (_dev != null && !string.IsNullOrEmpty(_dev.Model)) ? _dev.Model : "Android Phone";
            sp.Children.Add(_digTime);
            sp.Children.Add(_digDate);
            sp.Children.Add(new TextBlock { Text = "📱 " + model, Foreground = ThemeTokens.BrushOf(_t.Primary), FontSize = 10.6, FontWeight = FontWeights.SemiBold });
            _digBat = new TextBlock { Text = "🔋 --%  •  --°C", Foreground = ThemeTokens.BrushOf(_t.OkGreen), FontSize = 10.0, Margin = new Thickness(0, 3, 0, 0) };
            sp.Children.Add(_digBat);
            return WrapLuminaWidget(sp, 22.0, new Thickness(16, 12, 16, 12));
        }

        private FrameworkElement BuildCalendarWidget(bool fa)
        {
            bool persianMode = string.Equals(_cfg.DexCalendarMode, "Persian", StringComparison.OrdinalIgnoreCase);
            int y, m;
            DexCalendarHelper.GetCurrentYearMonth(DateTime.Now, persianMode, out y, out m);
            DexCalendarMonthData md = DexCalendarHelper.BuildMonth(y, m, persianMode, fa);

            StackPanel sp = new StackPanel { Width = 248, FlowDirection = persianMode ? FlowDirection.RightToLeft : FlowDirection.LeftToRight };
            DockPanel hdr = new DockPanel { Margin = new Thickness(2, 0, 2, 7) };
            TextBlock calBadge = new TextBlock
            {
                Text = persianMode ? (fa ? "شمسی" : "Jalali") : (fa ? "میلادی" : "Gregorian"),
                Foreground = ThemeTokens.BrushOf(_t.Primary),
                FontSize = 8.4, FontWeight = FontWeights.Bold,
                VerticalAlignment = VerticalAlignment.Center
            };
            _liveAccentHeaders.Add(calBadge);
            DockPanel.SetDock(calBadge, Dock.Right);
            hdr.Children.Add(calBadge);
            hdr.Children.Add(new TextBlock { Text = md.MonthTitle, Foreground = Brushes.White, FontSize = 11.4, FontWeight = FontWeights.Bold });
            sp.Children.Add(hdr);

            Grid calGrid = new Grid();
            for (int c = 0; c < 7; c++) calGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            for (int r = 0; r < 7; r++) calGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(24) });

            for (int c = 0; c < 7; c++)
            {
                bool isWkndCol = (c == 6);
                TextBlock dh = new TextBlock
                {
                    Text = md.WeekdayHeaders[c],
                    Foreground = ThemeTokens.BrushOf(isWkndCol ? "#FFFB7185" : _t.Primary),
                    FontSize = 8.8, FontWeight = FontWeights.Bold,
                    HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
                };
                if (!isWkndCol) _liveAccentHeaders.Add(dh);
                Grid.SetRow(dh, 0); Grid.SetColumn(dh, c); calGrid.Children.Add(dh);
            }

            for (int i = 0; i < md.Days.Count; i++)
            {
                DexCalendarDayCell dc = md.Days[i];
                int r = 1 + dc.Row;
                if (r >= 7) break;
                TextBlock dtTxt = new TextBlock
                {
                    Text = dc.DayNumber.ToString(),
                    Foreground = ThemeTokens.BrushOf(dc.IsToday ? _t.OnPrimary : (dc.IsHoliday ? "#FFFDA4AF" : "#E6F1F5F9")),
                    FontSize = 9.3,
                    FontWeight = (dc.IsToday || dc.IsHoliday) ? FontWeights.Bold : FontWeights.Normal,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                };
                Border cell = new Border
                {
                    Width = 23, Height = 23, CornerRadius = new CornerRadius(11.5),
                    Background = dc.IsToday ? ThemeTokens.BrushOf(_t.Primary) : (dc.IsHoliday ? ThemeTokens.BrushOf("#24FB7185") : Brushes.Transparent),
                    HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                    ToolTip = !string.IsNullOrEmpty(dc.HolidayName) ? dc.HolidayName : null,
                    Child = dtTxt
                };
                if (dc.IsToday) { _calTodayCell = cell; _calTodayTxt = dtTxt; }
                Grid.SetRow(cell, r); Grid.SetColumn(cell, dc.Col); calGrid.Children.Add(cell);
            }
            sp.Children.Add(calGrid);
            return WrapLuminaWidget(sp, 22.0, new Thickness(12, 11, 12, 10));
        }

        private FrameworkElement BuildQuickTogglesWidget(bool fa)
        {
            StackPanel sp = new StackPanel { Width = 286 };
            TextBlock qtHdr = new TextBlock { Text = fa ? "کنترل سریع گوشی" : "Phone Quick Controls", Foreground = ThemeTokens.BrushOf(_t.Primary), FontSize = 10.2, FontWeight = FontWeights.Bold, Margin = new Thickness(2, 0, 0, 7) };
            _liveAccentHeaders.Add(qtHdr);
            sp.Children.Add(qtHdr);

            StackPanel row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
            _qtScreenBtn = UiFactory.CreateIconButton("ScreenOff", 14, "#FFF1F5F9", "#30FFFFFF", 36, fa ? "خاموش / روشن کردن صفحه گوشی" : "Phone Screen Off / On");
            _qtScreenBtn.Margin = new Thickness(0, 0, 6, 0);
            _qtScreenBtn.Click += delegate { if (_cb.ToggleScreenOff != null) _cb.ToggleScreenOff(); };

            _qtWifiBtn = UiFactory.CreatePillButton("Wi-Fi", "#30FFFFFF", "#FFF1F5F9", 36, 12, 9.4);
            _qtWifiBtn.Padding = new Thickness(10, 0, 10, 0); _qtWifiBtn.Margin = new Thickness(0, 0, 6, 0);
            _qtWifiBtn.Click += delegate { if (_cb.ToggleWifi != null) _cb.ToggleWifi(); };

            _qtBtBtn = UiFactory.CreatePillButton("BT", "#30FFFFFF", "#FFF1F5F9", 36, 12, 9.4);
            _qtBtBtn.Padding = new Thickness(10, 0, 10, 0); _qtBtBtn.Margin = new Thickness(0, 0, 6, 0);
            _qtBtBtn.Click += delegate { if (_cb.ToggleBluetooth != null) _cb.ToggleBluetooth(); };

            _qtDndBtn = UiFactory.CreatePillButton("DND", "#30FFFFFF", "#FFF1F5F9", 36, 12, 9.4);
            _qtDndBtn.Padding = new Thickness(9, 0, 9, 0); _qtDndBtn.Margin = new Thickness(0, 0, 6, 0);
            _qtDndBtn.Click += delegate { if (_cb.ToggleDnd != null) _cb.ToggleDnd(); };

            Button bVm = UiFactory.CreatePillButton("−", "#28FFFFFF", "#FFF1F5F9", 36, 12, 13.0);
            bVm.Width = 30; bVm.Padding = new Thickness(0); bVm.Margin = new Thickness(0, 0, 4, 0);
            bVm.ToolTip = fa ? "کاهش صدا" : "Volume Down";
            bVm.Click += delegate { if (_cb.StepVolume != null) _cb.StepVolume(-1); };

            Button bVp = UiFactory.CreatePillButton("+", "#28FFFFFF", "#FFF1F5F9", 36, 12, 13.0);
            bVp.Width = 30; bVp.Padding = new Thickness(0);
            bVp.ToolTip = fa ? "افزایش صدا" : "Volume Up";
            bVp.Click += delegate { if (_cb.StepVolume != null) _cb.StepVolume(1); };

            row.Children.Add(_qtScreenBtn); row.Children.Add(_qtWifiBtn); row.Children.Add(_qtBtBtn);
            row.Children.Add(_qtDndBtn); row.Children.Add(bVm); row.Children.Add(bVp);
            sp.Children.Add(row);

            return WrapLuminaWidget(sp, 22.0, new Thickness(12, 10, 12, 11));
        }

        private FrameworkElement BuildDeviceStorageWidget(bool fa)
        {
            StackPanel sp = new StackPanel { Width = 256 };
            string model = (_dev != null && !string.IsNullOrEmpty(_dev.Model)) ? _dev.Model : "Android";
            sp.Children.Add(new TextBlock { Text = "💾  " + (fa ? "حافظه " : "Storage • ") + model, Foreground = Brushes.White, FontSize = 10.6, FontWeight = FontWeights.Bold });
            _storInfo = new TextBlock { Text = fa ? "در حال خواندن فضا..." : "Reading storage...", Foreground = ThemeTokens.BrushOf("#B8CBD5E1"), FontSize = 9.2, Margin = new Thickness(0, 3, 0, 7) };
            sp.Children.Add(_storInfo);

            _storBarHost = new Grid { Height = 8, Background = ThemeTokens.BrushOf("#28FFFFFF") };
            _storFill = new Border { Height = 8, Width = 80, HorizontalAlignment = HorizontalAlignment.Left, CornerRadius = new CornerRadius(4), Background = ThemeTokens.BrushOf(_t.Primary) };
            _storBarHost.Children.Add(_storFill);
            Border barClip = new Border { CornerRadius = new CornerRadius(4), ClipToBounds = true, Child = _storBarHost };
            sp.Children.Add(barClip);

            sp.Children.Add(new TextBlock { Text = "● Direct ADB TCP  •  Zero-APK", Foreground = ThemeTokens.BrushOf(_t.OkGreen), FontSize = 8.6, Margin = new Thickness(0, 6, 0, 0) });
            return WrapLuminaWidget(sp, 20.0, new Thickness(14, 11, 14, 11));
        }

        private FrameworkElement BuildQuickNotesWidget(bool fa)
        {
            StackPanel sp = new StackPanel { Width = 246 };
            TextBlock nHdr = new TextBlock { Text = fa ? "یادداشت سریع" : "Sticky Notes", Foreground = ThemeTokens.BrushOf(_t.Primary), FontSize = 10.8, FontWeight = FontWeights.Bold, Margin = new Thickness(2, 0, 0, 6) };
            _liveAccentHeaders.Add(nHdr);
            sp.Children.Add(nHdr);
            TextBox nb = new TextBox
            {
                Text = _cfg.DexNoteText ?? "",
                Height = 132,
                AcceptsReturn = true,
                TextWrapping = TextWrapping.Wrap,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                Background = ThemeTokens.BrushOf("#2C000000"),
                Foreground = Brushes.White,
                CaretBrush = Brushes.White,
                BorderBrush = ThemeTokens.BrushOf("#30FFFFFF"),
                BorderThickness = new Thickness(0.8),
                Padding = new Thickness(8, 6, 8, 6),
                FontSize = 10.8
            };
            nb.LostFocus += delegate { _cfg.DexNoteText = nb.Text ?? ""; if (_cb.SaveConfig != null) _cb.SaveConfig(); };
            sp.Children.Add(nb);
            return WrapLuminaWidget(sp, 22.0, new Thickness(12, 10, 12, 12));
        }

        private FrameworkElement BuildTodoListWidget(bool fa)
        {
            StackPanel sp = new StackPanel { Width = 250 };
            TextBlock tdHdr = new TextBlock { Text = fa ? "فهرست کارها" : "To-Do Checklist", Foreground = ThemeTokens.BrushOf(_t.Primary), FontSize = 10.8, FontWeight = FontWeights.Bold, Margin = new Thickness(2, 0, 0, 6) };
            _liveAccentHeaders.Add(tdHdr);
            sp.Children.Add(tdHdr);

            Grid addRow = new Grid { Margin = new Thickness(0, 0, 0, 6) };
            addRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            addRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(4) });
            addRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            string ph = fa ? "کار جدید..." : "New task...";
            TextBox tb = CreatePlaceholderBox(ph);
            Border tbBox = new Border { Background = ThemeTokens.BrushOf("#2A000000"), CornerRadius = new CornerRadius(9), Padding = new Thickness(8, 3, 8, 3), Height = 28, Child = tb };
            Grid.SetColumn(tbBox, 0); addRow.Children.Add(tbBox);

            Action addTask = delegate
            {
                string val = (tb.Text ?? "").Trim();
                if (string.IsNullOrEmpty(val) || val == ph) return;
                if (_cfg.DexTodoItems == null) _cfg.DexTodoItems = new List<DexTodoItem>();
                _cfg.DexTodoItems.Insert(0, new DexTodoItem { Text = val, Done = false });
                if (_cfg.DexTodoItems.Count > 12) _cfg.DexTodoItems.RemoveAt(_cfg.DexTodoItems.Count - 1);
                tb.Text = ph; tb.Foreground = ThemeTokens.BrushOf("#B0E2E8F0");
                if (_cb.SaveConfig != null) _cb.SaveConfig();
                RenderTodoItems(fa);
            };
            tb.KeyDown += delegate(object s, KeyEventArgs e) { if (e.Key == Key.Enter) addTask(); };
            Button bAdd = UiFactory.CreateIconButton("Plus", 12, _t.OnPrimary, _t.Primary, 28);
            bAdd.Tag = "Plus";
            _liveAccentPrimaryBtns.Add(bAdd);
            bAdd.Click += delegate { addTask(); };
            Grid.SetColumn(bAdd, 2); addRow.Children.Add(bAdd);
            sp.Children.Add(addRow);

            _todoListPanel = new StackPanel();
            sp.Children.Add(new ScrollViewer { MaxHeight = 148, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = _todoListPanel });
            RenderTodoItems(fa);
            return WrapLuminaWidget(sp, 22.0, new Thickness(12, 10, 12, 11));
        }

        private void RenderTodoItems(bool fa)
        {
            if (_todoListPanel == null) return;
            _todoListPanel.Children.Clear();
            if (_cfg.DexTodoItems == null || _cfg.DexTodoItems.Count == 0)
            {
                _todoListPanel.Children.Add(new TextBlock { Text = fa ? "کاری ثبت نشده است." : "No tasks yet.", Foreground = ThemeTokens.BrushOf("#90CBD5E1"), FontSize = 9.4, Margin = new Thickness(4) });
                return;
            }
            for (int i = 0; i < _cfg.DexTodoItems.Count; i++)
            {
                DexTodoItem item = _cfg.DexTodoItems[i];
                Grid row = new Grid { Margin = new Thickness(0, 2, 0, 2) };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                CheckBox chk = new CheckBox
                {
                    IsChecked = item.Done,
                    Content = new TextBlock
                    {
                        Text = item.Text,
                        Foreground = ThemeTokens.BrushOf(item.Done ? "#8894A3B8" : "#FFF1F5F9"),
                        TextDecorations = item.Done ? TextDecorations.Strikethrough : null,
                        FontSize = 10.2,
                        TextTrimming = TextTrimming.CharacterEllipsis
                    },
                    VerticalAlignment = VerticalAlignment.Center
                };
                chk.Click += delegate
                {
                    item.Done = (chk.IsChecked == true);
                    if (_cb.SaveConfig != null) _cb.SaveConfig();
                    RenderTodoItems(fa);
                };
                Grid.SetColumn(chk, 0); row.Children.Add(chk);

                Button bDel = UiFactory.CreateIconButton("Close", 9, "#FF94A3B8", "Transparent", 20);
                bDel.Click += delegate
                {
                    _cfg.DexTodoItems.Remove(item);
                    if (_cb.SaveConfig != null) _cb.SaveConfig();
                    RenderTodoItems(fa);
                };
                Grid.SetColumn(bDel, 1); row.Children.Add(bDel);
                _todoListPanel.Children.Add(row);
            }
        }

        private FrameworkElement BuildClipboardHistoryWidget(bool fa)
        {
            StackPanel sp = new StackPanel { Width = 286 };
            TextBlock clHdr = new TextBlock { Text = fa ? "تاریخچه کلیپ‌بورد دوطرفه (کلیک = کپی)" : "Clipboard History (Click to Re-Copy)", Foreground = ThemeTokens.BrushOf(_t.Primary), FontSize = 10.2, FontWeight = FontWeights.Bold, Margin = new Thickness(2, 0, 0, 5) };
            _liveAccentHeaders.Add(clHdr);
            sp.Children.Add(clHdr);
            _clipList = new StackPanel();
            sp.Children.Add(_clipList);
            RefreshClipboardWidget();
            return WrapLuminaWidget(sp, 22.0, new Thickness(12, 10, 12, 10));
        }

        private FrameworkElement BuildMusicWideWidget(bool fa)
        {
            Grid g = new Grid { Width = 312 };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(68) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            _musWideCov = new Border
            {
                Width = 60, Height = 60,
                CornerRadius = new CornerRadius(ThemeTokens.ConcentricRadius(22.0, 10.0)),
                Background = ThemeTokens.BrushOf(_t.PrimaryCont),
                Child = VectorIcons.Create("Audio", 24, _t.OnPrimaryCont)
            };
            Grid.SetColumn(_musWideCov, 0); g.Children.Add(_musWideCov);

            StackPanel info = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0) };
            _musWideTitle = new TextBlock { Text = fa ? "پخش موزیک گوشی" : "Phone Music", Foreground = Brushes.White, FontSize = 11.8, FontWeight = FontWeights.Bold, TextTrimming = TextTrimming.CharacterEllipsis };
            _musWideArtist = new TextBlock { Text = "", Foreground = ThemeTokens.BrushOf("#B8CBD5E1"), FontSize = 9.4, TextTrimming = TextTrimming.CharacterEllipsis };
            _musWideLyr = new TextBlock { Text = "", Foreground = ThemeTokens.BrushOf(_t.Primary), FontSize = 9.5, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 2, 0, 0), Visibility = Visibility.Collapsed };
            _musWideLyrBot = new TextBlock { Text = "", Foreground = ThemeTokens.BrushOf("#D4E2E8F0"), FontSize = 8.6, Opacity = 0.88, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 1, 0, 4), Visibility = Visibility.Collapsed };

            StackPanel ctrl = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 3, 0, 0) };
            Button bP = UiFactory.CreateIconButton("Prev", 11, "#FFFFFFFF", "#30FFFFFF", 25);
            bP.Click += delegate { if (_cb.MediaPrev != null) _cb.MediaPrev(); };
            _musWidePlay = UiFactory.CreateIconButton("Play", 12, _t.OnPrimary, _t.Primary, 27);
            _musWidePlay.Margin = new Thickness(5, 0, 5, 0);
            _musWidePlay.Click += delegate { if (_cb.MediaPlayPause != null) _cb.MediaPlayPause(); };
            Button bN = UiFactory.CreateIconButton("Next", 11, "#FFFFFFFF", "#30FFFFFF", 25);
            bN.Click += delegate { if (_cb.MediaNext != null) _cb.MediaNext(); };
            ctrl.Children.Add(bP); ctrl.Children.Add(_musWidePlay); ctrl.Children.Add(bN);

            info.Children.Add(_musWideTitle); info.Children.Add(_musWideArtist); info.Children.Add(_musWideLyr); info.Children.Add(_musWideLyrBot); info.Children.Add(ctrl);
            Grid.SetColumn(info, 1); g.Children.Add(info);
            return WrapLuminaWidget(g, 22.0, new Thickness(10, 10, 12, 10));
        }

        private FrameworkElement BuildMusicSquareWidget(bool fa)
        {
            Grid g = new Grid { Width = 176, Height = 176 };
            _musSqCov = new Border
            {
                CornerRadius = new CornerRadius(22.0),
                Background = ThemeTokens.GradientOf(_t.PrimaryCont, "#FF0F172A"),
                Child = VectorIcons.Create("Audio", 46, _t.OnPrimaryCont)
            };
            g.Children.Add(_musSqCov);

            LinearGradientBrush scrim = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
            scrim.GradientStops.Add(new GradientStop(Color.FromArgb(0, 6, 10, 20), 0.0));
            scrim.GradientStops.Add(new GradientStop(Color.FromArgb(220, 6, 10, 20), 1.0));
            scrim.Freeze();
            g.Children.Add(new Border { CornerRadius = new CornerRadius(0, 0, 22, 22), Height = 96, VerticalAlignment = VerticalAlignment.Bottom, Background = scrim, IsHitTestVisible = false });

            StackPanel bot = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(10, 0, 10, 10) };
            _musSqTitle = new TextBlock { Text = fa ? "موزیک" : "Music", Foreground = Brushes.White, FontSize = 11.2, FontWeight = FontWeights.Bold, TextAlignment = TextAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 0, 0, 6) };
            StackPanel ctrls = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
            Button bP = UiFactory.CreateIconButton("Prev", 11, "#FFFFFFFF", "#660B1020", 26);
            bP.Click += delegate { if (_cb.MediaPrev != null) _cb.MediaPrev(); };
            _musSqPlay = UiFactory.CreateIconButton("Play", 14, _t.OnPrimary, _t.Primary, 32);
            _musSqPlay.Margin = new Thickness(7, 0, 7, 0);
            _musSqPlay.Click += delegate { if (_cb.MediaPlayPause != null) _cb.MediaPlayPause(); };
            Button bN = UiFactory.CreateIconButton("Next", 11, "#FFFFFFFF", "#660B1020", 26);
            bN.Click += delegate { if (_cb.MediaNext != null) _cb.MediaNext(); };
            ctrls.Children.Add(bP); ctrls.Children.Add(_musSqPlay); ctrls.Children.Add(bN);
            bot.Children.Add(_musSqTitle); bot.Children.Add(ctrls);
            g.Children.Add(bot);

            return new Border
            {
                Width = 176, Height = 176, CornerRadius = new CornerRadius(22.0),
                BorderBrush = ThemeTokens.BrushOf(_t.LuminaRim ?? "#55FFFFFF"), BorderThickness = new Thickness(1.1),
                Cursor = Cursors.SizeAll,
                Effect = new DropShadowEffect { Color = Colors.Black, BlurRadius = 22, ShadowDepth = 4, Opacity = 0.42, RenderingBias = RenderingBias.Performance },
                Child = g
            };
        }

        private FrameworkElement BuildPhotoFrameWidget(bool fa)
        {
            Grid g = new Grid { Width = 186, Height = 186 };
            Border phIconHost = new Border { HorizontalAlignment = HorizontalAlignment.Center, Child = VectorIcons.Create("Photo", 36, _t.Primary) };
            _liveAccentIcons.Add(new LiveAccentIconSlot { Host = phIconHost, IconKey = "Photo", Size = 36, UseOnPrimary = false });
            Border photoBox = new Border
            {
                CornerRadius = new CornerRadius(ThemeTokens.ConcentricRadius(22.0, 6.0)),
                Background = ThemeTokens.GradientOf(_t.SurfaceHigh, _t.SurfaceLow),
                Child = new StackPanel
                {
                    VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center,
                    Children =
                    {
                        phIconHost,
                        new TextBlock { Text = fa ? "کلیک برای انتخاب عکس" : "Click to choose photo", Foreground = ThemeTokens.BrushOf("#CCB8C7E0"), FontSize = 9.4, Margin = new Thickness(0, 6, 0, 0) }
                    }
                }
            };

            if (!string.IsNullOrEmpty(_cfg.DexPhotoFramePath) && File.Exists(_cfg.DexPhotoFramePath))
            {
                try
                {
                    BitmapImage bi = new BitmapImage();
                    bi.BeginInit(); bi.CacheOption = BitmapCacheOption.OnLoad; bi.DecodePixelWidth = 360;
                    bi.UriSource = new Uri(_cfg.DexPhotoFramePath, UriKind.Absolute); bi.EndInit(); bi.Freeze();
                    photoBox.Child = null;
                    photoBox.Background = new ImageBrush { ImageSource = bi, Stretch = Stretch.UniformToFill, AlignmentX = AlignmentX.Center, AlignmentY = AlignmentY.Center };
                }
                catch { }
            }

            Button bPick = UiFactory.CreateIconButton("Photo", 11, "#FFFFFFFF", "#AA0A0E1A", 26, fa ? "تغییر عکس قاب" : "Change Frame Photo");
            bPick.HorizontalAlignment = HorizontalAlignment.Right;
            bPick.VerticalAlignment = VerticalAlignment.Top;
            bPick.Margin = new Thickness(0, 8, 8, 0);
            bPick.Click += delegate
            {
                OpenFileDialog ofd = new OpenFileDialog();
                ofd.Filter = "Images (*.jpg;*.jpeg;*.png;*.bmp)|*.jpg;*.jpeg;*.png;*.bmp|All Files (*.*)|*.*";
                if (ofd.ShowDialog() == true && File.Exists(ofd.FileName))
                {
                    _cfg.DexPhotoFramePath = ofd.FileName;
                    if (_cb.SaveConfig != null) _cb.SaveConfig();
                    if (_cb.RebuildDesktop != null) _cb.RebuildDesktop();
                }
            };

            g.Children.Add(photoBox);
            g.Children.Add(bPick);
            return WrapLuminaWidget(g, 22.0, new Thickness(6));
        }

        // ---------------------------------------------------------------------
        // 6 NEW LUMINA WIDGETS (15..20 -> TOTAL 20 BUILT-IN WIDGETS!)
        // ---------------------------------------------------------------------
        private static readonly string[,] WorldCities = new string[,]
        {
            { "London",   "لندن",     "0" },
            { "Berlin",   "برلین",    "1" },
            { "Tehran",   "تهران",    "3.5" },
            { "Dubai",    "دبی",      "4" },
            { "Tokyo",    "توکیو",    "9" },
            { "New York", "نیویورک",  "-5" }
        };

        private static readonly string[,] DailyQuotes = new string[,]
        {
            { "Focus on one meaningful task at a time.", "روی یک کار ارزشمند در هر لحظه تمرکز کن." },
            { "Small consistent steps outperform sudden bursts.", "قدم‌های کوچک و پیوسته از جهش‌های کوتاه قدرتمندترند." },
            { "Simplicity is the highest form of sophistication.", "سادگی، بالاترین شکل ظرافت و هوشمندی است." },
            { "Protect your attention — it builds your future.", "از تمرکزت محافظت کن؛ آینده‌ات را همان می‌سازد." },
            { "Finish what you start before chasing the next idea.", "کاری را که شروع کردی تمام کن، سپس سراغ ایده بعدی برو." },
            { "Clarity beats speed every single day.", "شفافیت مسیر همیشه از سرعت بی‌هدف بهتر است." }
        };

        private void TickExtraWidgets(DateTime now)
        {
            if (_widTimerRunning)
            {
                DateTime nowU = DateTime.UtcNow;
                int dt = (int)(nowU - _widTimerLastTick).TotalSeconds;
                if (dt >= 1)
                {
                    _widTimerLastTick = nowU;
                    _widTimerRemainSec = Math.Max(0, _widTimerRemainSec - dt);
                    if (_widTimerTxt != null) _widTimerTxt.Text = string.Format("{0:00}:{1:00}", _widTimerRemainSec / 60, _widTimerRemainSec % 60);
                    if (_widTimerRemainSec <= 0)
                    {
                        _widTimerRunning = false;
                        if (_widTimerStartBtn != null) _widTimerStartBtn.Content = (_cfg.Lang == "FA") ? "شروع" : "Start";
                        if (_cb.ShowToast != null) _cb.ShowToast((_cfg.Lang == "FA") ? "تایمر تمرکز تمام شد!" : "Focus Pomodoro Finished!");
                    }
                }
            }
            if (_wcCityTime != null)
            {
                double offH;
                double.TryParse(WorldCities[_wcCityIdx, 2], NumberStyles.Float, CultureInfo.InvariantCulture, out offH);
                DateTime utc = DateTime.UtcNow.AddHours(offH);
                _wcCityTime.Text = utc.ToString("HH:mm");
                if (_wcLocalTime != null) _wcLocalTime.Text = now.ToString("HH:mm");
            }
            if (_pcRamTxt != null)
            {
                int load; double usedGb, totalGb;
                if (Win32Native.GetSystemMemoryStats(out load, out usedGb, out totalGb))
                {
                    _pcRamTxt.Text = string.Format(CultureInfo.InvariantCulture, "RAM {0}%  •  {1:0.0} / {2:0.0} GB", load, usedGb, totalGb);
                    if (_pcRamFill != null)
                    {
                        double maxW = (_pcRamHost != null && _pcRamHost.ActualWidth > 20) ? _pcRamHost.ActualWidth : 228.0;
                        _pcRamFill.Width = maxW * Math.Max(0.04, Math.Min(1.0, load / 100.0));
                    }
                }
                if (_pcUptimeTxt != null)
                {
                    TimeSpan up = TimeSpan.FromMilliseconds(Environment.TickCount & Int32.MaxValue);
                    _pcUptimeTxt.Text = string.Format("PC Uptime: {0}h {1:00}m", (int)up.TotalHours, up.Minutes);
                }
            }
        }

        private FrameworkElement BuildFocusTimerWidget(bool fa)
        {
            StackPanel sp = new StackPanel { Width = 248 };
            DockPanel hdr = new DockPanel { Margin = new Thickness(0, 0, 0, 5) };
            TextBlock title = new TextBlock { Text = fa ? "تایمر تمرکز پومودورو" : "Focus Pomodoro", Foreground = ThemeTokens.BrushOf(_t.Primary), FontSize = 10.2, FontWeight = FontWeights.Bold };
            _liveAccentHeaders.Add(title);
            hdr.Children.Add(title);
            sp.Children.Add(hdr);

            Grid mid = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            mid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            mid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _widTimerTxt = new TextBlock { Text = string.Format("{0:00}:{1:00}", _widTimerRemainSec / 60, _widTimerRemainSec % 60), Foreground = Brushes.White, FontSize = 24.0, FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(_widTimerTxt, 0); mid.Children.Add(_widTimerTxt);

            StackPanel btns = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _widTimerStartBtn = UiFactory.CreatePillButton(_widTimerRunning ? (fa ? "مکث" : "Pause") : (fa ? "شروع" : "Start"), _t.Primary, _t.OnPrimary, 28, 10, 9.2);
            _widTimerStartBtn.Padding = new Thickness(11, 0, 11, 0); _widTimerStartBtn.Margin = new Thickness(0, 0, 5, 0);
            _liveAccentPrimaryBtns.Add(_widTimerStartBtn);
            _widTimerStartBtn.Click += delegate
            {
                _widTimerRunning = !_widTimerRunning;
                _widTimerLastTick = DateTime.UtcNow;
                _widTimerStartBtn.Content = _widTimerRunning ? (fa ? "مکث" : "Pause") : (fa ? "شروع" : "Start");
            };
            Button bRes = UiFactory.CreateIconButton("Refresh", 11, "#FFF1F5F9", "#26FFFFFF", 28, fa ? "ریست" : "Reset");
            bRes.Click += delegate
            {
                _widTimerRunning = false; _widTimerRemainSec = 25 * 60;
                _widTimerTxt.Text = "25:00";
                _widTimerStartBtn.Content = fa ? "شروع" : "Start";
            };
            btns.Children.Add(_widTimerStartBtn); btns.Children.Add(bRes);
            Grid.SetColumn(btns, 1); mid.Children.Add(btns);
            sp.Children.Add(mid);

            Grid pre = new Grid();
            int[] mins = new int[] { 5, 15, 25, 45 };
            for (int c = 0; c < 4; c++) { pre.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }); if (c < 3) pre.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(5) }); }
            for (int i = 0; i < 4; i++)
            {
                int m = mins[i];
                Button bp = UiFactory.CreatePillButton(m + "m", "#22FFFFFF", "#FFE2E8F0", 23, 8, 8.6);
                bp.Click += delegate
                {
                    _widTimerRemainSec = m * 60; _widTimerRunning = true; _widTimerLastTick = DateTime.UtcNow;
                    _widTimerTxt.Text = string.Format("{0:00}:00", m);
                    _widTimerStartBtn.Content = fa ? "مکث" : "Pause";
                };
                Grid.SetColumn(bp, i * 2); pre.Children.Add(bp);
            }
            sp.Children.Add(pre);
            return WrapLuminaWidget(sp, 22.0, new Thickness(13, 10, 13, 11));
        }

        private FrameworkElement BuildWorldClockWidget(bool fa)
        {
            StackPanel sp = new StackPanel { Width = 248 };
            DockPanel hdr = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
            Button bCycle = UiFactory.CreatePillButton(fa ? "تغییر شهر ↻" : "Next City ↻", "#22FFFFFF", "#FFE2E8F0", 21, 8, 8.0);
            bCycle.Padding = new Thickness(7, 0, 7, 0);
            DockPanel.SetDock(bCycle, Dock.Right);
            hdr.Children.Add(bCycle);
            TextBlock hTxt = new TextBlock { Text = fa ? "ساعت جهانی" : "World Clock", Foreground = ThemeTokens.BrushOf(_t.Primary), FontSize = 10.2, FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center };
            _liveAccentHeaders.Add(hTxt);
            hdr.Children.Add(hTxt);
            sp.Children.Add(hdr);

            Grid cols = new Grid();
            cols.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            cols.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
            cols.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            StackPanel c1 = new StackPanel();
            c1.Children.Add(new TextBlock { Text = fa ? "محلی" : "Local", Foreground = ThemeTokens.BrushOf("#B8CBD5E1"), FontSize = 8.6 });
            _wcLocalTime = new TextBlock { Text = DateTime.Now.ToString("HH:mm"), Foreground = Brushes.White, FontSize = 20.0, FontWeight = FontWeights.Bold };
            c1.Children.Add(_wcLocalTime);

            StackPanel c2 = new StackPanel();
            _wcCityName = new TextBlock { Text = fa ? WorldCities[_wcCityIdx, 1] : WorldCities[_wcCityIdx, 0], Foreground = ThemeTokens.BrushOf(_t.Primary), FontSize = 8.6, FontWeight = FontWeights.SemiBold };
            _liveAccentHeaders.Add(_wcCityName);
            _wcCityTime = new TextBlock { Text = "--:--", Foreground = Brushes.White, FontSize = 20.0, FontWeight = FontWeights.Bold };
            c2.Children.Add(_wcCityName); c2.Children.Add(_wcCityTime);

            bCycle.Click += delegate
            {
                _wcCityIdx = (_wcCityIdx + 1) % WorldCities.GetLength(0);
                _wcCityName.Text = fa ? WorldCities[_wcCityIdx, 1] : WorldCities[_wcCityIdx, 0];
                TickExtraWidgets(DateTime.Now);
            };

            Grid.SetColumn(c1, 0); Grid.SetColumn(c2, 2);
            cols.Children.Add(c1); cols.Children.Add(c2);
            sp.Children.Add(cols);
            TickExtraWidgets(DateTime.Now);
            return WrapLuminaWidget(sp, 22.0, new Thickness(13, 10, 13, 11));
        }

        private FrameworkElement BuildPcMonitorWidget(bool fa)
        {
            StackPanel sp = new StackPanel { Width = 256 };
            TextBlock hdr = new TextBlock { Text = fa ? "وضعیت زنده کامپیوتر" : "PC Live Pulse", Foreground = ThemeTokens.BrushOf(_t.Primary), FontSize = 10.4, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 3) };
            _liveAccentHeaders.Add(hdr);
            sp.Children.Add(hdr);

            _pcRamTxt = new TextBlock { Text = "RAM --%", Foreground = Brushes.White, FontSize = 9.4, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 6) };
            sp.Children.Add(_pcRamTxt);

            _pcRamHost = new Grid { Height = 8, Background = ThemeTokens.BrushOf("#28FFFFFF") };
            _pcRamFill = new Border { Height = 8, Width = 96, HorizontalAlignment = HorizontalAlignment.Left, CornerRadius = new CornerRadius(4), Background = ThemeTokens.BrushOf(_t.Primary) };
            _liveAccentBars.Add(_pcRamFill);
            _pcRamHost.Children.Add(_pcRamFill);
            sp.Children.Add(new Border { CornerRadius = new CornerRadius(4), ClipToBounds = true, Child = _pcRamHost });

            _pcUptimeTxt = new TextBlock { Text = "PC Uptime: --", Foreground = ThemeTokens.BrushOf(_t.OkGreen), FontSize = 8.4, Margin = new Thickness(0, 6, 0, 0) };
            sp.Children.Add(_pcUptimeTxt);
            TickExtraWidgets(DateTime.Now);
            return WrapLuminaWidget(sp, 20.0, new Thickness(14, 11, 14, 11));
        }

        private FrameworkElement BuildQuickCalcWidget(bool fa)
        {
            StackPanel sp = new StackPanel { Width = 198 };
            TextBlock hdr = new TextBlock { Text = fa ? "ماشین‌حساب سریع" : "Quick Calculator", Foreground = ThemeTokens.BrushOf(_t.Primary), FontSize = 9.8, FontWeight = FontWeights.Bold, Margin = new Thickness(2, 0, 0, 5) };
            _liveAccentHeaders.Add(hdr);
            sp.Children.Add(hdr);

            TextBlock disp = new TextBlock { Text = "0", Foreground = Brushes.White, FontSize = 18.0, FontWeight = FontWeights.Bold, TextAlignment = TextAlignment.Right, TextTrimming = TextTrimming.CharacterEllipsis };
            sp.Children.Add(new Border { Background = ThemeTokens.BrushOf("#30000000"), CornerRadius = new CornerRadius(10), Padding = new Thickness(9, 6, 9, 6), Margin = new Thickness(0, 0, 0, 6), Child = disp });

            double acc = 0; string pendingOp = ""; bool resetNext = false;
            Grid g = new Grid();
            for (int c = 0; c < 4; c++) { g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }); if (c < 3) g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(4) }); }
            for (int r = 0; r < 4; r++) { g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(30) }); if (r < 3) g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(4) }); }

            string[,] keys = new string[,]
            {
                { "7", "8", "9", "÷" },
                { "4", "5", "6", "×" },
                { "1", "2", "3", "−" },
                { "C", "0", "=", "+" }
            };
            for (int r = 0; r < 4; r++)
            {
                for (int c = 0; c < 4; c++)
                {
                    string k = keys[r, c];
                    bool isEq = (k == "=");
                    bool isOp = (k == "÷" || k == "×" || k == "−" || k == "+" || k == "C");
                    Button kb = UiFactory.CreatePillButton(k, isEq ? _t.Primary : (isOp ? "#34FFFFFF" : "#1EFFFFFF"), isEq ? _t.OnPrimary : "#FFFFFFFF", 28, 9, 10.6);
                    kb.Padding = new Thickness(0);
                    if (isEq) _liveAccentPrimaryBtns.Add(kb);
                    kb.Click += delegate
                    {
                        if (k == "C") { acc = 0; pendingOp = ""; resetNext = false; disp.Text = "0"; return; }
                        if (k == "÷" || k == "×" || k == "−" || k == "+")
                        {
                            double.TryParse(disp.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out acc);
                            pendingOp = k; resetNext = true; return;
                        }
                        if (k == "=")
                        {
                            double cur;
                            if (double.TryParse(disp.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out cur))
                            {
                                double res = cur;
                                if (pendingOp == "+") res = acc + cur;
                                else if (pendingOp == "−") res = acc - cur;
                                else if (pendingOp == "×") res = acc * cur;
                                else if (pendingOp == "÷") res = (Math.Abs(cur) > 1e-9) ? (acc / cur) : 0;
                                disp.Text = Math.Round(res, 6).ToString(CultureInfo.InvariantCulture);
                                pendingOp = ""; resetNext = true;
                            }
                            return;
                        }
                        if (resetNext || disp.Text == "0") { disp.Text = k; resetNext = false; }
                        else if (disp.Text.Length < 12) { disp.Text += k; }
                    };
                    Grid.SetRow(kb, r * 2); Grid.SetColumn(kb, c * 2);
                    g.Children.Add(kb);
                }
            }
            sp.Children.Add(g);
            return WrapLuminaWidget(sp, 22.0, new Thickness(11, 10, 11, 11));
        }

        private FrameworkElement BuildQuickLauncherWidget(bool fa)
        {
            StackPanel sp = new StackPanel { Width = 286 };
            TextBlock hdr = new TextBlock { Text = fa ? "داک دسترسی سریع" : "Speed Dock", Foreground = ThemeTokens.BrushOf(_t.Primary), FontSize = 10.0, FontWeight = FontWeights.Bold, Margin = new Thickness(2, 0, 0, 7) };
            _liveAccentHeaders.Add(hdr);
            sp.Children.Add(hdr);

            Grid g = new Grid();
            for (int c = 0; c < 4; c++) { g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }); if (c < 3) g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) }); }

            string[,] items = new string[,]
            {
                { "SYNCFRAME:Mirror", "Mirror", fa ? "میرور" : "Mirror" },
                { "SYNCFRAME:Audio",  "Audio",  fa ? "موزیک" : "Audio" },
                { "SYNCFRAME:Files",  "Folder", fa ? "فایل" : "Files" },
                { "SYNCFRAME:Webcam", "Camera", fa ? "وبکم" : "Camera" }
            };
            for (int i = 0; i < 4; i++)
            {
                string key = items[i, 0];
                string ico = items[i, 1];
                string lbl = items[i, 2];
                StackPanel col = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
                Border ih = new Border { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 3), Child = VectorIcons.Create(ico, 15, _t.Primary) };
                _liveAccentIcons.Add(new LiveAccentIconSlot { Host = ih, IconKey = ico, Size = 15, UseOnPrimary = false });
                col.Children.Add(ih);
                col.Children.Add(new TextBlock { Text = lbl, Foreground = Brushes.White, FontSize = 8.4, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center });
                Button b = UiFactory.CreatePillButton("", "#22FFFFFF", "#FFFFFFFF", 48, 13, 8.4);
                b.Content = col; b.Padding = new Thickness(2);
                b.Click += delegate { if (_cb.LaunchSystem != null) _cb.LaunchSystem(key); };
                Grid.SetColumn(b, i * 2); g.Children.Add(b);
            }
            sp.Children.Add(g);
            return WrapLuminaWidget(sp, 22.0, new Thickness(12, 10, 12, 11));
        }

        private void RefreshSmartStackView()
        {
            if (_ssTitle == null || _ssBig == null || _ssSub == null) return;
            bool fa = (_cfg.Lang == "FA");
            DateTime now = DateTime.Now;
            if (_smartStackPage == 0)
            {
                _ssTitle.Text = fa ? "پشته هوشمند • ساعت و تاریخ" : "Smart Stack • Clock";
                _ssBig.Text = now.ToString("HH:mm");
                _ssSub.Text = FormatLocalizedDate(now, string.Equals(_cfg.DexCalendarMode, "Persian", StringComparison.OrdinalIgnoreCase));
            }
            else if (_smartStackPage == 1)
            {
                _ssTitle.Text = fa ? "پشته هوشمند • باتری گوشی" : "Smart Stack • Battery";
                _ssBig.Text = _ssLastBatStr;
                _ssSub.Text = _ssLastBatSub;
            }
            else if (_smartStackPage == 2)
            {
                int load; double usedGb, totalGb;
                _ssTitle.Text = fa ? "پشته هوشمند • رم کامپیوتر" : "Smart Stack • PC Pulse";
                if (Win32Native.GetSystemMemoryStats(out load, out usedGb, out totalGb))
                {
                    _ssBig.Text = load + "% RAM";
                    _ssSub.Text = string.Format(CultureInfo.InvariantCulture, "{0:0.0} / {1:0.0} GB Used", usedGb, totalGb);
                }
                else { _ssBig.Text = "PC Ready"; _ssSub.Text = "SyncFrame v0.3.0"; }
            }
            else
            {
                _ssTitle.Text = fa ? "پشته هوشمند • تمرکز روز" : "Smart Stack • Focus";
                _ssBig.Text = fa ? "تمرکز روی یک هدف" : "Stay Focused";
                _ssSub.Text = DailyQuotes[_quoteIdx, fa ? 1 : 0];
            }
            for (int i = 0; i < 4; i++)
            {
                if (_ssDots[i] == null) continue;
                bool active = (i == _smartStackPage);
                _ssDots[i].Width = active ? 16 : 6;
                _ssDots[i].Background = ThemeTokens.BrushOf(active ? _t.Primary : "#40FFFFFF");
            }
        }

        private FrameworkElement BuildSmartStackWidget(bool fa)
        {
            StackPanel sp = new StackPanel { Width = 264 };
            DockPanel hdr = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
            Button bFlip = UiFactory.CreatePillButton(fa ? "بعدی ⇅" : "Flip ⇅", "#24FFFFFF", "#FFE2E8F0", 21, 8, 8.0);
            bFlip.Padding = new Thickness(7, 0, 7, 0);
            DockPanel.SetDock(bFlip, Dock.Right);
            hdr.Children.Add(bFlip);

            _ssTitle = new TextBlock { Text = fa ? "پشته هوشمند" : "Smart Stack", Foreground = ThemeTokens.BrushOf(_t.Primary), FontSize = 9.8, FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center };
            _liveAccentHeaders.Add(_ssTitle);
            hdr.Children.Add(_ssTitle);
            sp.Children.Add(hdr);

            _ssBig = new TextBlock { Text = DateTime.Now.ToString("HH:mm"), Foreground = Brushes.White, FontSize = 22.0, FontWeight = FontWeights.Bold, TextTrimming = TextTrimming.CharacterEllipsis };
            _ssSub = new TextBlock { Text = fa ? "اسکرول موس برای ورق زدن" : "Scroll wheel to flip stack", Foreground = ThemeTokens.BrushOf("#CCD2DCEB"), FontSize = 9.2, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 2, 0, 8) };
            sp.Children.Add(_ssBig);
            sp.Children.Add(_ssSub);

            StackPanel dots = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
            for (int i = 0; i < 4; i++)
            {
                int page = i;
                Border dot = new Border
                {
                    Width = (i == _smartStackPage) ? 16 : 6,
                    Height = 6,
                    CornerRadius = new CornerRadius(3),
                    Margin = new Thickness(3, 0, 3, 0),
                    Cursor = Cursors.Hand,
                    Background = ThemeTokens.BrushOf((i == _smartStackPage) ? _t.Primary : "#40FFFFFF")
                };
                dot.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
                {
                    e.Handled = true;
                    _smartStackPage = page;
                    RefreshSmartStackView();
                };
                _ssDots[i] = dot;
                dots.Children.Add(dot);
            }
            sp.Children.Add(dots);

            bFlip.Click += delegate
            {
                _smartStackPage = (_smartStackPage + 1) % 4;
                RefreshSmartStackView();
            };

            Border wrap = WrapLuminaWidget(sp, 22.0, new Thickness(14, 10, 14, 10));
            wrap.ToolTip = fa ? "با اسکرول موس بین ۴ کارت هوشمند ورق بزن" : "Scroll mouse wheel to flip between 4 stacked live cards";
            wrap.MouseWheel += delegate(object s, MouseWheelEventArgs e)
            {
                e.Handled = true;
                _smartStackPage = (_smartStackPage + (e.Delta > 0 ? 3 : 1)) % 4;
                RefreshSmartStackView();
            };
            RefreshSmartStackView();
            return wrap;
        }

        public void ReloadPlugins(string appBaseDir)
        {
            _loadedPlugins = WidgetPluginService.LoadAllPlugins(appBaseDir);
            if (_cfg != null && _cfg.DexWidgets != null)
            {
                for (int i = 0; i < _loadedPlugins.Count; i++)
                {
                    WidgetPluginDefinition p = _loadedPlugins[i];
                    if (_cfg.GetWidgetConfig(p.Id) == null)
                    {
                        _cfg.DexWidgets.Add(new DexWidgetConfig { Id = p.Id, Visible = false, X = 234 + (i * 18), Y = 120 + (i * 18) });
                    }
                }
            }
        }

        private FrameworkElement BuildPluginWidget(WidgetPluginDefinition def, bool fa)
        {
            StackPanel sp = new StackPanel { Width = Math.Max(180.0, Math.Min(340.0, def.Width)) };
            StackPanel hdrRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 0, 5) };
            Border icoHost = new Border { Margin = new Thickness(0, 0, 6, 0), Child = VectorIcons.Create(string.IsNullOrEmpty(def.Icon) ? "Sparkles" : def.Icon, 12.5, _t.Primary) };
            _liveAccentIcons.Add(new LiveAccentIconSlot { Host = icoHost, IconKey = string.IsNullOrEmpty(def.Icon) ? "Sparkles" : def.Icon, Size = 12.5, UseOnPrimary = false });
            hdrRow.Children.Add(icoHost);
            TextBlock hTxt = new TextBlock { Text = def.Title, Foreground = ThemeTokens.BrushOf(_t.Primary), FontSize = 10.4, FontWeight = FontWeights.Bold, TextTrimming = TextTrimming.CharacterEllipsis };
            _liveAccentHeaders.Add(hTxt);
            hdrRow.Children.Add(hTxt);
            sp.Children.Add(hdrRow);

            if (!string.IsNullOrEmpty(def.Subtitle))
            {
                sp.Children.Add(new TextBlock { Text = def.Subtitle, Foreground = ThemeTokens.BrushOf("#B8CBD5E1"), FontSize = 8.4, Margin = new Thickness(0, 0, 0, 6), TextTrimming = TextTrimming.CharacterEllipsis });
            }

            if (def.Items != null)
            {
                for (int i = 0; i < def.Items.Count; i++)
                {
                    WidgetPluginLinkItem it = def.Items[i];
                    Button b = UiFactory.CreatePillButton(it.Label + (string.IsNullOrEmpty(it.Url) ? "" : " ↗"), "#22FFFFFF", "#FFF8FAFF", 26, 9, 9.2);
                    b.HorizontalContentAlignment = HorizontalAlignment.Left;
                    b.Padding = new Thickness(9, 0, 9, 0);
                    b.Margin = new Thickness(0, 0, 0, 4);
                    string targetUrl = it.Url;
                    b.Click += delegate
                    {
                        if (WidgetPluginService.IsSafeExternalUrl(targetUrl))
                        {
                            try { Process.Start(new ProcessStartInfo(targetUrl) { UseShellExecute = true }); } catch { }
                        }
                    };
                    sp.Children.Add(b);
                }
            }
            return WrapLuminaWidget(sp, 22.0, new Thickness(13, 10, 13, 9));
        }

        private FrameworkElement BuildDailyQuoteWidget(bool fa)
        {
            StackPanel sp = new StackPanel { Width = 286, FlowDirection = fa ? FlowDirection.RightToLeft : FlowDirection.LeftToRight };
            DockPanel hdr = new DockPanel { Margin = new Thickness(0, 0, 0, 5) };
            Button bNext = UiFactory.CreateIconButton("Refresh", 10, "#FFF1F5F9", "#24FFFFFF", 22, fa ? "جمله بعدی" : "Next Quote");
            DockPanel.SetDock(bNext, Dock.Right);
            hdr.Children.Add(bNext);
            TextBlock hTxt = new TextBlock { Text = fa ? "الهام روزانه" : "Daily Focus", Foreground = ThemeTokens.BrushOf(_t.Primary), FontSize = 10.0, FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center };
            _liveAccentHeaders.Add(hTxt);
            hdr.Children.Add(hTxt);
            sp.Children.Add(hdr);

            TextBlock qTxt = new TextBlock
            {
                Text = "“" + DailyQuotes[_quoteIdx, fa ? 1 : 0] + "”",
                Foreground = Brushes.White,
                FontSize = 10.8, FontWeight = FontWeights.Medium,
                TextWrapping = TextWrapping.Wrap,
                LineHeight = 17
            };
            bNext.Click += delegate
            {
                _quoteIdx = (_quoteIdx + 1) % DailyQuotes.GetLength(0);
                qTxt.Text = "“" + DailyQuotes[_quoteIdx, fa ? 1 : 0] + "”";
            };
            sp.Children.Add(qTxt);
            return WrapLuminaWidget(sp, 22.0, new Thickness(14, 10, 14, 12));
        }

        // ---------------------------------------------------------------------
        // REORGANIZED LUMINA WIDGET GALLERY (CATEGORY PILLS + SPACIOUS 2-COL PREVIEWS FOR ALL 20 WIDGETS!)
        // ---------------------------------------------------------------------
        private string _activeGalleryCategory = "All";

        public UIElement BuildWidgetGalleryContent(string filterQuery = "", string categoryOverride = null)
        {
            bool fa = (_cfg.Lang == "FA");
            bool isGlass = (_t == null || _t.IsGlass);
            if (!string.IsNullOrEmpty(categoryOverride)) _activeGalleryCategory = categoryOverride;
            string q = (filterQuery ?? "").Trim().ToLowerInvariant();

            StackPanel root = new StackPanel { Width = 544 };

            string[,] cats = new string[,]
            {
                { "All",          fa ? "همه (۲۱)" : "All (21)" },
                { "Time",         fa ? "ساعت و تقویم" : "Time & Cal" },
                { "Productivity", fa ? "بهره‌وری" : "Productivity" },
                { "Media",        fa ? "مدیا و عکس" : "Media" },
                { "System",       fa ? "سیستم و کنترل" : "System" }
            };
            Grid catRow = new Grid { Margin = new Thickness(0, 0, 0, 9), FlowDirection = FlowDirection.LeftToRight };
            for (int c = 0; c < 5; c++)
            {
                catRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                if (c < 4) catRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(5) });
            }

            Border gridHost = new Border();
            Button[] catBtns = new Button[5];

            Action<bool> renderCards = delegate(bool anim)
            {
                WrapPanel grid = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center };
                int matchCount = 0;
                for (int i = 0; i < Catalog.Length; i++)
                {
                    DexWidgetCatalogItem item = Catalog[i];
                    if (q.Length == 0 && _activeGalleryCategory != "All" && !string.Equals(item.Category, _activeGalleryCategory, StringComparison.OrdinalIgnoreCase))
                        continue;
                    if (q.Length > 0 &&
                        item.TitleEn.ToLowerInvariant().IndexOf(q) < 0 &&
                        item.TitleFa.ToLowerInvariant().IndexOf(q) < 0 &&
                        item.ShapeTag.ToLowerInvariant().IndexOf(q) < 0 &&
                        item.Category.ToLowerInvariant().IndexOf(q) < 0 &&
                        item.Id.ToLowerInvariant().IndexOf(q) < 0)
                        continue;

                    matchCount++;
                    DexWidgetConfig wc = _cfg.GetWidgetConfig(item.Id);
                    bool active = (wc != null && wc.Visible);

                    StackPanel cardSp = new StackPanel();
                    Border previewStage = new Border
                    {
                        Height = 76,
                        CornerRadius = new CornerRadius(isGlass ? 12 : 16),
                        Background = ThemeTokens.GradientOf(_t.SurfaceLow, _t.SurfaceCont),
                        BorderBrush = ThemeTokens.BrushOf("#22FFFFFF"),
                        BorderThickness = new Thickness(0.8),
                        Margin = new Thickness(0, 0, 0, 7),
                        ClipToBounds = true,
                        Child = BuildMiniWidgetPreview(item.Id)
                    };
                    cardSp.Children.Add(previewStage);

                    DockPanel foot = new DockPanel();
                    TextBlock stateBadge = new TextBlock
                    {
                        Text = active ? "✓" : "+",
                        Foreground = ThemeTokens.BrushOf(active ? _t.OnPrimary : _t.OnSurfaceVar),
                        FontSize = 11.0, FontWeight = FontWeights.Bold,
                        HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
                    };
                    Border pill = new Border
                    {
                        Width = 23, Height = 23, CornerRadius = new CornerRadius(11.5),
                        Background = ThemeTokens.BrushOf(active ? _t.OkGreen : "#28FFFFFF"),
                        Child = stateBadge
                    };
                    DockPanel.SetDock(pill, Dock.Right);
                    foot.Children.Add(pill);

                    StackPanel lbls = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(2, 0, 6, 0) };
                    lbls.Children.Add(new TextBlock { Text = fa ? item.TitleFa : item.TitleEn, Foreground = Brushes.White, FontSize = 10.2, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
                    lbls.Children.Add(new TextBlock { Text = item.ShapeTag + "  •  " + item.Category, Foreground = ThemeTokens.BrushOf(_t.Primary), FontSize = 8.0, Opacity = 0.86 });
                    foot.Children.Add(lbls);
                    cardSp.Children.Add(foot);

                    Border card = new Border
                    {
                        Width = 252,
                        Margin = new Thickness(5),
                        Padding = new Thickness(9, 9, 9, 8),
                        CornerRadius = new CornerRadius(isGlass ? 16 : 20),
                        Background = ThemeTokens.BrushOf(active ? ColorMath.SetAlpha(_t.Primary, "28") : _t.SurfaceCont),
                        BorderBrush = ThemeTokens.BrushOf(active ? _t.Primary : "#2CFFFFFF"),
                        BorderThickness = new Thickness(active ? 1.25 : 0.9),
                        Cursor = Cursors.Hand,
                        Child = cardSp
                    };
                    LuminaMotion.AttachInteractiveSpring(card, 1.022, 0.97);
                    card.MouseLeftButtonUp += delegate
                    {
                        if (wc == null) return;
                        wc.Visible = !wc.Visible;
                        bool on = wc.Visible;
                        pill.Background = ThemeTokens.BrushOf(on ? _t.OkGreen : "#28FFFFFF");
                        stateBadge.Text = on ? "✓" : "+";
                        stateBadge.Foreground = ThemeTokens.BrushOf(on ? _t.OnPrimary : _t.OnSurfaceVar);
                        card.Background = ThemeTokens.BrushOf(on ? ColorMath.SetAlpha(_t.Primary, "28") : _t.SurfaceCont);
                        card.BorderBrush = ThemeTokens.BrushOf(on ? _t.Primary : "#2CFFFFFF");
                        card.BorderThickness = new Thickness(on ? 1.25 : 0.9);
                        if (_cb.SaveConfig != null) _cb.SaveConfig();
                        if (_cb.RebuildDesktop != null) _cb.RebuildDesktop();
                    };
                    grid.Children.Add(card);
                }

                if (matchCount == 0)
                {
                    gridHost.Child = new TextBlock
                    {
                        Text = fa ? "ویجتی با این نام پیدا نشد." : "No Lumina widgets match this filter.",
                        Foreground = ThemeTokens.BrushOf(_t.OnSurfaceVar),
                        FontSize = 9.6, HorizontalAlignment = HorizontalAlignment.Center,
                        Margin = new Thickness(8, 22, 8, 22)
                    };
                }
                else
                {
                    if (anim) LuminaMotion.AnimateStaggeredChildren(grid, 10, 12);
                    gridHost.Child = new ScrollViewer { MaxHeight = 342, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = grid };
                }
            };

            for (int c = 0; c < 5; c++)
            {
                string cKey = cats[c, 0];
                bool sel = string.Equals(_activeGalleryCategory, cKey, StringComparison.OrdinalIgnoreCase);
                Button cb = UiFactory.CreatePillButton(cats[c, 1], sel ? _t.Primary : (isGlass ? "#1EFFFFFF" : _t.SurfaceHigh), sel ? _t.OnPrimary : _t.OnSurfaceVar, 27, isGlass ? 10 : 14, 8.8);
                cb.Padding = new Thickness(4, 0, 4, 0);
                catBtns[c] = cb;
                cb.Click += delegate
                {
                    _activeGalleryCategory = cKey;
                    for (int k = 0; k < 5; k++)
                    {
                        bool on = string.Equals(cats[k, 0], cKey, StringComparison.OrdinalIgnoreCase);
                        catBtns[k].Background = ThemeTokens.BrushOf(on ? _t.Primary : (isGlass ? "#1EFFFFFF" : _t.SurfaceHigh));
                        catBtns[k].Foreground = ThemeTokens.BrushOf(on ? _t.OnPrimary : _t.OnSurfaceVar);
                    }
                    renderCards(true);
                };
                Grid.SetColumn(cb, c * 2);
                catRow.Children.Add(cb);
            }

            root.Children.Add(catRow);
            root.Children.Add(gridHost);
            renderCards(q.Length == 0);
            return root;
        }

        private UIElement BuildMiniWidgetPreview(string id)
        {
            if (id == "SearchGoogle")
            {
                StackPanel r = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                r.Children.Add(new TextBlock { Text = "G", Foreground = ThemeTokens.BrushOf("#FF60A5FA"), FontWeight = FontWeights.ExtraBold, FontSize = 12, Margin = new Thickness(9, 0, 7, 0) });
                r.Children.Add(new TextBlock { Text = "Search Google or AI...", Foreground = ThemeTokens.BrushOf("#B0CBD5E1"), FontSize = 9.0, VerticalAlignment = VerticalAlignment.Center });
                return new Border { Width = 186, Height = 28, CornerRadius = new CornerRadius(14), Background = ThemeTokens.BrushOf("#50142038"), BorderBrush = ThemeTokens.BrushOf("#44FFFFFF"), BorderThickness = new Thickness(0.8), Child = r };
            }
            if (id == "SearchAI")
            {
                StackPanel r = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                r.Children.Add(new Border { CornerRadius = new CornerRadius(8), Background = ThemeTokens.BrushOf(_t.PrimaryCont), Padding = new Thickness(6, 2, 6, 2), Margin = new Thickness(5, 0, 6, 0), Child = new TextBlock { Text = "✦ AI", Foreground = ThemeTokens.BrushOf(_t.OnPrimaryCont), FontSize = 8.2, FontWeight = FontWeights.Bold } });
                r.Children.Add(new TextBlock { Text = "Ask anything...", Foreground = ThemeTokens.BrushOf("#B0CBD5E1"), FontSize = 8.8, VerticalAlignment = VerticalAlignment.Center });
                return new Border { Width = 186, Height = 28, CornerRadius = new CornerRadius(14), Background = ThemeTokens.BrushOf("#50142038"), BorderBrush = ThemeTokens.BrushOf("#44FFFFFF"), BorderThickness = new Thickness(0.8), Child = r };
            }
            if (id == "AnalogClock")
            {
                Canvas c = new Canvas { Width = 54, Height = 54 };
                c.Children.Add(new WinShapes.Ellipse { Width = 54, Height = 54, Fill = ThemeTokens.BrushOf("#CC0C1426"), Stroke = ThemeTokens.BrushOf("#66FFFFFF"), StrokeThickness = 1.2 });
                c.Children.Add(new WinShapes.Line { X1 = 27, Y1 = 27, X2 = 27, Y2 = 13, Stroke = Brushes.White, StrokeThickness = 2.0, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round });
                c.Children.Add(new WinShapes.Line { X1 = 27, Y1 = 27, X2 = 39, Y2 = 22, Stroke = ThemeTokens.BrushOf(_t.Primary), StrokeThickness = 1.5, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round });
                return c;
            }
            if (id == "BatteryRing")
            {
                Grid g = new Grid { Width = 54, Height = 54 };
                g.Children.Add(new WinShapes.Ellipse { Width = 50, Height = 50, Stroke = ThemeTokens.BrushOf("#28FFFFFF"), StrokeThickness = 5.0 });
                g.Children.Add(new WinShapes.Path { Stroke = ThemeTokens.BrushOf(_t.OkGreen), StrokeThickness = 5.0, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, Data = BuildProgressArcGeometry(27, 27, 22.0, 0.82) });
                g.Children.Add(new TextBlock { Text = "82%", Foreground = Brushes.White, FontSize = 10.2, FontWeight = FontWeights.Bold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center });
                return g;
            }
            if (id == "DigitalStatus")
            {
                StackPanel sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
                sp.Children.Add(new TextBlock { Text = DateTime.Now.ToString("HH:mm"), Foreground = Brushes.White, FontSize = 19, FontWeight = FontWeights.Bold, HorizontalAlignment = HorizontalAlignment.Center });
                sp.Children.Add(new TextBlock { Text = "88% • 31°C • Connected", Foreground = ThemeTokens.BrushOf(_t.OkGreen), FontSize = 8.4, HorizontalAlignment = HorizontalAlignment.Center });
                return sp;
            }
            if (id == "WorldClock")
            {
                StackPanel r = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                StackPanel a = new StackPanel { Margin = new Thickness(0, 0, 18, 0) };
                a.Children.Add(new TextBlock { Text = "Local", Foreground = ThemeTokens.BrushOf("#B0CBD5E1"), FontSize = 8.0 });
                a.Children.Add(new TextBlock { Text = DateTime.Now.ToString("HH:mm"), Foreground = Brushes.White, FontSize = 15, FontWeight = FontWeights.Bold });
                StackPanel b = new StackPanel();
                b.Children.Add(new TextBlock { Text = "London", Foreground = ThemeTokens.BrushOf(_t.Primary), FontSize = 8.0, FontWeight = FontWeights.Bold });
                b.Children.Add(new TextBlock { Text = DateTime.UtcNow.ToString("HH:mm"), Foreground = Brushes.White, FontSize = 15, FontWeight = FontWeights.Bold });
                r.Children.Add(a); r.Children.Add(b);
                return r;
            }
            if (id == "FocusTimer")
            {
                StackPanel r = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                r.Children.Add(new TextBlock { Text = "25:00", Foreground = Brushes.White, FontSize = 18, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center });
                r.Children.Add(new Border { CornerRadius = new CornerRadius(9), Background = ThemeTokens.BrushOf(_t.Primary), Padding = new Thickness(10, 4, 10, 4), VerticalAlignment = VerticalAlignment.Center, Child = new TextBlock { Text = "Start", Foreground = ThemeTokens.BrushOf(_t.OnPrimary), FontSize = 8.6, FontWeight = FontWeights.Bold } });
                return r;
            }
            if (id == "PcMonitor")
            {
                StackPanel sp = new StackPanel { Width = 172, VerticalAlignment = VerticalAlignment.Center };
                sp.Children.Add(new TextBlock { Text = "PC RAM 48% • 15.4 / 32 GB", Foreground = Brushes.White, FontSize = 8.6, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 6) });
                Grid bar = new Grid { Height = 7, Background = ThemeTokens.BrushOf("#2AFFFFFF") };
                bar.Children.Add(new Border { Width = 84, Height = 7, CornerRadius = new CornerRadius(3.5), HorizontalAlignment = HorizontalAlignment.Left, Background = ThemeTokens.BrushOf(_t.Primary) });
                sp.Children.Add(new Border { CornerRadius = new CornerRadius(3.5), ClipToBounds = true, Child = bar });
                return sp;
            }
            if (id == "QuickCalc")
            {
                StackPanel sp = new StackPanel { Width = 112, VerticalAlignment = VerticalAlignment.Center };
                sp.Children.Add(new Border { CornerRadius = new CornerRadius(5), Background = ThemeTokens.BrushOf("#40000000"), Padding = new Thickness(6, 2, 6, 2), Margin = new Thickness(0, 0, 0, 4), Child = new TextBlock { Text = "1,248", Foreground = Brushes.White, FontSize = 9.4, FontWeight = FontWeights.Bold, TextAlignment = TextAlignment.Right } });
                StackPanel row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
                string[] ks = new string[] { "7", "8", "9", "=" };
                for (int k = 0; k < 4; k++)
                    row.Children.Add(new Border { Width = 22, Height = 18, CornerRadius = new CornerRadius(5), Background = ThemeTokens.BrushOf(k == 3 ? _t.Primary : "#28FFFFFF"), Margin = new Thickness(2, 0, 2, 0), Child = new TextBlock { Text = ks[k], Foreground = ThemeTokens.BrushOf(k == 3 ? _t.OnPrimary : "#FFFFFFFF"), FontSize = 8.4, FontWeight = FontWeights.Bold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } });
                sp.Children.Add(row);
                return sp;
            }
            if (id == "QuickLauncher")
            {
                StackPanel r = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                string[] ics = new string[] { "Mirror", "Audio", "Folder", "Camera" };
                for (int k = 0; k < 4; k++)
                    r.Children.Add(new Border { Width = 34, Height = 34, CornerRadius = new CornerRadius(10), Background = ThemeTokens.BrushOf("#24FFFFFF"), Margin = new Thickness(4, 0, 4, 0), Child = VectorIcons.Create(ics[k], 15, _t.Primary) });
                return r;
            }
            if (id == "SmartStack")
            {
                StackPanel sp = new StackPanel { Width = 186, VerticalAlignment = VerticalAlignment.Center };
                sp.Children.Add(new TextBlock { Text = "Smart Stack  •  1 / 4", Foreground = ThemeTokens.BrushOf(_t.Primary), FontSize = 8.2, FontWeight = FontWeights.Bold });
                sp.Children.Add(new TextBlock { Text = DateTime.Now.ToString("HH:mm") + "  •  88%  •  RAM", Foreground = Brushes.White, FontSize = 10.6, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 3, 0, 5) });
                StackPanel dots = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
                for (int k = 0; k < 4; k++) dots.Children.Add(new Border { Width = k == 0 ? 14 : 5, Height = 5, CornerRadius = new CornerRadius(2.5), Margin = new Thickness(2, 0, 2, 0), Background = ThemeTokens.BrushOf(k == 0 ? _t.Primary : "#44FFFFFF") });
                sp.Children.Add(dots);
                return sp;
            }
            if (id == "DailyQuote")
            {
                StackPanel sp = new StackPanel { Width = 196, VerticalAlignment = VerticalAlignment.Center };
                sp.Children.Add(new TextBlock { Text = "Daily Focus", Foreground = ThemeTokens.BrushOf(_t.Primary), FontSize = 8.4, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 3) });
                sp.Children.Add(new TextBlock { Text = "“Simplicity is the highest form of sophistication.”", Foreground = Brushes.White, FontSize = 8.6, TextWrapping = TextWrapping.Wrap });
                return sp;
            }
            if (id == "Calendar")
            {
                StackPanel sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
                sp.Children.Add(new TextBlock { Text = DateTime.Now.ToString("MMMM yyyy"), Foreground = ThemeTokens.BrushOf(_t.Primary), FontSize = 9.0, FontWeight = FontWeights.Bold, HorizontalAlignment = HorizontalAlignment.Center });
                sp.Children.Add(new TextBlock { Text = "1   2   3   4   5   6   7\n8   9  10  11  12  13  14", Foreground = ThemeTokens.BrushOf("#CCD2DCEB"), FontSize = 8.0, TextAlignment = TextAlignment.Center, Margin = new Thickness(0, 3, 0, 0) });
                return sp;
            }
            if (id == "QuickToggles")
            {
                StackPanel r = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                string[] pills = new string[] { "Screen", "Wi-Fi", "BT", "DND" };
                for (int k = 0; k < pills.Length; k++)
                    r.Children.Add(new Border { CornerRadius = new CornerRadius(8), Background = ThemeTokens.BrushOf(k < 2 ? _t.Primary : "#28FFFFFF"), Padding = new Thickness(7, 4, 7, 4), Margin = new Thickness(2.5, 0, 2.5, 0), Child = new TextBlock { Text = pills[k], Foreground = ThemeTokens.BrushOf(k < 2 ? _t.OnPrimary : "#FFFFFFFF"), FontSize = 8.0, FontWeight = FontWeights.Bold } });
                return r;
            }
            if (id == "DeviceStorage")
            {
                StackPanel sp = new StackPanel { Width = 172, VerticalAlignment = VerticalAlignment.Center };
                sp.Children.Add(new TextBlock { Text = "Storage  142 / 256 GB", Foreground = Brushes.White, FontSize = 8.8, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 6) });
                Grid bar = new Grid { Height = 7, Background = ThemeTokens.BrushOf("#2AFFFFFF") };
                bar.Children.Add(new Border { Width = 98, Height = 7, CornerRadius = new CornerRadius(3.5), HorizontalAlignment = HorizontalAlignment.Left, Background = ThemeTokens.BrushOf(_t.Primary) });
                sp.Children.Add(new Border { CornerRadius = new CornerRadius(3.5), ClipToBounds = true, Child = bar });
                return sp;
            }
            if (id == "QuickNotes")
            {
                StackPanel sp = new StackPanel { Width = 166, VerticalAlignment = VerticalAlignment.Center };
                sp.Children.Add(new TextBlock { Text = "Sticky Notes", Foreground = ThemeTokens.BrushOf(_t.Primary), FontSize = 9.0, FontWeight = FontWeights.Bold });
                sp.Children.Add(new Border { Height = 3.5, Width = 136, HorizontalAlignment = HorizontalAlignment.Left, Background = ThemeTokens.BrushOf("#55FFFFFF"), CornerRadius = new CornerRadius(2), Margin = new Thickness(0, 6, 0, 4) });
                sp.Children.Add(new Border { Height = 3.5, Width = 96, HorizontalAlignment = HorizontalAlignment.Left, Background = ThemeTokens.BrushOf("#38FFFFFF"), CornerRadius = new CornerRadius(2) });
                return sp;
            }
            if (id == "TodoList")
            {
                StackPanel sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(18, 0, 0, 0) };
                sp.Children.Add(new TextBlock { Text = "✓ SyncFrame DeX Ready", Foreground = ThemeTokens.BrushOf(_t.OkGreen), FontSize = 8.8, FontWeight = FontWeights.SemiBold });
                sp.Children.Add(new TextBlock { Text = "○ Check Messages", Foreground = Brushes.White, FontSize = 8.8, Margin = new Thickness(0, 3, 0, 0) });
                return sp;
            }
            if (id == "ClipboardHistory")
            {
                StackPanel sp = new StackPanel { Width = 176, VerticalAlignment = VerticalAlignment.Center };
                sp.Children.Add(new Border { CornerRadius = new CornerRadius(6), Background = ThemeTokens.BrushOf("#28FFFFFF"), Padding = new Thickness(7, 3, 7, 3), Margin = new Thickness(0, 0, 0, 4), Child = new TextBlock { Text = "Synced PC Clip #1", Foreground = Brushes.White, FontSize = 8.2 } });
                sp.Children.Add(new Border { CornerRadius = new CornerRadius(6), Background = ThemeTokens.BrushOf("#1CFFFFFF"), Padding = new Thickness(7, 3, 7, 3), Child = new TextBlock { Text = "Phone Clip #2", Foreground = ThemeTokens.BrushOf("#B8CBD5E1"), FontSize = 8.2 } });
                return sp;
            }
            if (id == "MusicCard")
            {
                StackPanel r = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
                r.Children.Add(new Border { Width = 40, Height = 40, CornerRadius = new CornerRadius(10), Background = ThemeTokens.GradientOf(_t.Primary, "#FF7C3AED"), Margin = new Thickness(0, 0, 10, 0), Child = VectorIcons.Create("Audio", 17, "#FFFFFFFF") });
                StackPanel t = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                t.Children.Add(new TextBlock { Text = "Now Playing", Foreground = Brushes.White, FontSize = 9.4, FontWeight = FontWeights.Bold });
                t.Children.Add(new TextBlock { Text = "⏮   ▶   ⏭", Foreground = ThemeTokens.BrushOf(_t.Primary), FontSize = 10.0, Margin = new Thickness(0, 2, 0, 0) });
                r.Children.Add(t);
                return r;
            }
            if (id == "MusicSquare")
            {
                Border sq = new Border { Width = 56, Height = 56, CornerRadius = new CornerRadius(14), Background = ThemeTokens.GradientOf(_t.PrimaryCont, "#FF0F172A"), BorderBrush = ThemeTokens.BrushOf(_t.Primary), BorderThickness = new Thickness(1) };
                StackPanel sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
                sp.Children.Add(VectorIcons.Create("Audio", 18, "#FFFFFFFF"));
                sp.Children.Add(new TextBlock { Text = "▶", Foreground = ThemeTokens.BrushOf(_t.Primary), FontSize = 10.0, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 2, 0, 0) });
                sq.Child = sp;
                return sq;
            }
            return new Border { Width = 60, Height = 52, CornerRadius = new CornerRadius(12), Background = ThemeTokens.GradientOf(_t.PrimaryCont, "#FF0F172A"), BorderBrush = ThemeTokens.BrushOf(_t.Primary), BorderThickness = new Thickness(1), Child = VectorIcons.Create("Photo", 22, _t.Primary) };
        }

        // ---------------------------------------------------------------------
        // HELPERS
        // ---------------------------------------------------------------------
        private static TextBox CreatePlaceholderBox(string placeholder)
        {
            TextBox tb = new TextBox
            {
                Text = placeholder,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Foreground = ThemeTokens.BrushOf("#B0E2E8F0"),
                CaretBrush = Brushes.White,
                FontSize = 11.4,
                VerticalContentAlignment = VerticalAlignment.Center
            };
            tb.GotFocus += delegate { if (tb.Text == placeholder) { tb.Text = ""; tb.Foreground = Brushes.White; } };
            tb.LostFocus += delegate { if (string.IsNullOrWhiteSpace(tb.Text)) { tb.Text = placeholder; tb.Foreground = ThemeTokens.BrushOf("#B0E2E8F0"); } };
            return tb;
        }

        private static void LaunchSearchUrl(string prefix, TextBox tb, string ph)
        {
            string q = (tb != null ? tb.Text : "").Trim();
            if (string.IsNullOrEmpty(q) || q == ph) return;
            try { Process.Start(new ProcessStartInfo(prefix + Uri.EscapeDataString(q)) { UseShellExecute = true }); } catch { }
            tb.Text = ph; tb.Foreground = ThemeTokens.BrushOf("#B0E2E8F0");
        }

        private void LaunchAiUrl(TextBox tb, string ph)
        {
            string q = (tb != null ? tb.Text : "").Trim();
            if (string.IsNullOrEmpty(q) || q == ph) return;
            string url = (_cfg.DexAiEngine == "Perplexity")
                ? ("https://www.perplexity.ai/search?q=" + Uri.EscapeDataString(q))
                : ((_cfg.DexAiEngine == "ChatGPT") ? ("https://chatgpt.com/?q=" + Uri.EscapeDataString(q)) : ("https://gemini.google.com/app?q=" + Uri.EscapeDataString(q)));
            try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch { }
            tb.Text = ph; tb.Foreground = ThemeTokens.BrushOf("#B0E2E8F0");
        }

        public static string FormatLocalizedDate(DateTime dt, bool persian)
        {
            if (persian)
            {
                try
                {
                    PersianCalendar pc = new PersianCalendar();
                    string[] faMonths = new string[] { "", "فروردین", "اردیبهشت", "خرداد", "تیر", "مرداد", "شهریور", "مهر", "آبان", "آذر", "دی", "بهمن", "اسفند" };
                    return string.Format("{0} {1} {2}", pc.GetDayOfMonth(dt), faMonths[pc.GetMonth(dt)], pc.GetYear(dt));
                }
                catch { }
            }
            return dt.ToString("dddd, MMM dd", CultureInfo.InvariantCulture);
        }

        public static Geometry BuildProgressArcGeometry(double cx, double cy, double r, double fraction01)
        {
            double f = Math.Max(0.01, Math.Min(0.999, fraction01));
            double startRad = -Math.PI / 2.0;
            double endRad = startRad + (f * 2.0 * Math.PI);
            Point p0 = new Point(cx + r * Math.Cos(startRad), cy + r * Math.Sin(startRad));
            Point p1 = new Point(cx + r * Math.Cos(endRad), cy + r * Math.Sin(endRad));
            bool largeArc = f > 0.5;
            PathFigure fig = new PathFigure { StartPoint = p0, IsClosed = false };
            fig.Segments.Add(new ArcSegment(p1, new Size(r, r), 0, largeArc, SweepDirection.Clockwise, true));
            PathGeometry geo = new PathGeometry();
            geo.Figures.Add(fig);
            geo.Freeze();
            return geo;
        }
    }
}
