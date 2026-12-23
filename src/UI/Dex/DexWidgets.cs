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
        public Action<string> ShowToast;
    }

    public class DexWidgetCatalogItem
    {
        public string Id { get; set; }
        public string TitleEn { get; set; }
        public string TitleFa { get; set; }
        public string ShapeTag { get; set; } // "Circle" | "Pill" | "Square" | "Wide" | "Tall"
        public string IconKey { get; set; }
    }

    /// <summary>
    /// Modular Lumina Frame Widget Engine (14 diverse widgets in Circle, Pill, Square, Wide & Tall geometries).
    /// All live widgets are fed by a single shared snapshot from DexWorkspaceWindow — zero extra timers or battery drain!
    /// </summary>
    public class DexWidgetHost
    {
        private readonly AppConfig _cfg;
        private readonly ThemeTokens _t;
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
        private Button _musWidePlay;

        private Border _musSqCov;
        private TextBlock _musSqTitle;
        private Button _musSqPlay;

        private ImageSource _lastCoverRef;

        public static readonly DexWidgetCatalogItem[] Catalog = new DexWidgetCatalogItem[]
        {
            new DexWidgetCatalogItem { Id = "SearchGoogle",     TitleEn = "Google Search Bar",      TitleFa = "نوار جستجوی گوگل",           ShapeTag = "Pill",   IconKey = "Scan" },
            new DexWidgetCatalogItem { Id = "SearchAI",         TitleEn = "Ask AI Capsule",         TitleFa = "کپسول هوش مصنوعی",           ShapeTag = "Pill",   IconKey = "Wizard" },
            new DexWidgetCatalogItem { Id = "AnalogClock",      TitleEn = "Analog Clock",           TitleFa = "ساعت آنالوگ گرد",            ShapeTag = "Circle", IconKey = "Clock" },
            new DexWidgetCatalogItem { Id = "BatteryRing",      TitleEn = "Battery & Temp Ring",    TitleFa = "حلقه باتری و دما",           ShapeTag = "Square", IconKey = "Battery" },
            new DexWidgetCatalogItem { Id = "DigitalStatus",    TitleEn = "Digital Clock & Device", TitleFa = "ساعت دیجیتال و گوشی",         ShapeTag = "Wide",   IconKey = "Clock" },
            new DexWidgetCatalogItem { Id = "Calendar",         TitleEn = "Monthly Calendar",       TitleFa = "تقویم ماهانه (شمسی/میلادی)", ShapeTag = "Tall",   IconKey = "Calendar" },
            new DexWidgetCatalogItem { Id = "QuickToggles",     TitleEn = "Phone Quick Controls",   TitleFa = "کنترل سریع گوشی روی صفحه",   ShapeTag = "Wide",   IconKey = "Sliders" },
            new DexWidgetCatalogItem { Id = "DeviceStorage",    TitleEn = "Phone Storage & Link",   TitleFa = "حافظه گوشی و اتصال",         ShapeTag = "Wide",   IconKey = "Storage" },
            new DexWidgetCatalogItem { Id = "QuickNotes",       TitleEn = "Sticky Notes",           TitleFa = "یادداشت سریع دسکتاپ",        ShapeTag = "Square", IconKey = "Notes" },
            new DexWidgetCatalogItem { Id = "TodoList",         TitleEn = "To-Do Checklist",        TitleFa = "فهرست کارها (چک‌لیست)",      ShapeTag = "Tall",   IconKey = "Check" },
            new DexWidgetCatalogItem { Id = "ClipboardHistory", TitleEn = "Clipboard History",      TitleFa = "تاریخچه کلیپ‌بورد دوطرفه",   ShapeTag = "Wide",   IconKey = "Clipboard" },
            new DexWidgetCatalogItem { Id = "MusicCard",        TitleEn = "Wide Music & Lyrics",    TitleFa = "کارت عریض موزیک و لایریکس",  ShapeTag = "Wide",   IconKey = "Audio" },
            new DexWidgetCatalogItem { Id = "MusicSquare",      TitleEn = "Cover Art Music Tile",   TitleFa = "کارت مربعی کاور موزیک",      ShapeTag = "Square", IconKey = "Audio" },
            new DexWidgetCatalogItem { Id = "PhotoFrame",       TitleEn = "Photo Frame",            TitleFa = "قاب عکس دلخواه",             ShapeTag = "Square", IconKey = "Photo" }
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
            _musWideCov = null; _musWideTitle = null; _musWideArtist = null; _musWideLyr = null; _musWidePlay = null;
            _musSqCov = null; _musSqTitle = null; _musSqPlay = null;
            _lastCoverRef = null;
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
                default:                 return null;
            }
        }

        // ---------------------------------------------------------------------
        // LIVE SNAPSHOT PUSHERS (ZERO EXTRA TIMERS!)
        // ---------------------------------------------------------------------
        public void UpdateClocks()
        {
            DateTime now = DateTime.Now;
            if (_digTime != null) _digTime.Text = now.ToString("HH:mm");
            if (_digDate != null) _digDate.Text = FormatLocalizedDate(now, _cfg.Lang == "FA");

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

        public void UpdateMedia(PhoneNowPlaying media, ImageSource cover, string lyricLine)
        {
            bool playing = (media != null && media.Active && media.IsPlaying);
            string title = (media != null && !string.IsNullOrWhiteSpace(media.Title)) ? media.Title : (_cfg.Lang == "FA" ? "پخش موزیک گوشی" : "Phone Music");
            string artist = (media != null && !string.IsNullOrWhiteSpace(media.Artist)) ? media.Artist : "";

            if (_musWideTitle != null) _musWideTitle.Text = title;
            if (_musWideArtist != null) _musWideArtist.Text = artist;
            if (_musWideLyr != null) _musWideLyr.Text = string.IsNullOrEmpty(lyricLine) ? "" : ("♪ " + lyricLine);
            if (_musWidePlay != null) _musWidePlay.Content = VectorIcons.Create(playing ? "Pause" : "Play", 12, _t.OnPrimary);

            if (_musSqTitle != null) _musSqTitle.Text = title;
            if (_musSqPlay != null) _musSqPlay.Content = VectorIcons.Create(playing ? "Pause" : "Play", 14, _t.OnPrimary);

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
            return new Border
            {
                CornerRadius = new CornerRadius(outerRadius),
                Padding = pad,
                Background = ThemeTokens.BrushOf(_t.SurfaceElevated ?? "#940D1426"),
                BorderBrush = ThemeTokens.BrushOf(_t.LuminaRim ?? "#52FFFFFF"),
                BorderThickness = new Thickness(1.0),
                Cursor = Cursors.SizeAll,
                Effect = new DropShadowEffect { Color = Colors.Black, BlurRadius = 22, ShadowDepth = 4, Opacity = 0.40 },
                Child = child
            };
        }

        private FrameworkElement BuildGoogleSearchWidget(bool fa)
        {
            Grid g = new Grid { Width = 368, Height = 40 };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(34) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(32) });

            TextBlock gLogo = new TextBlock { Text = "G", Foreground = ThemeTokens.BrushOf("#FF60A5FA"), FontSize = 17, FontWeight = FontWeights.ExtraBold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(gLogo, 0); g.Children.Add(gLogo);

            string ph = fa ? "جستجو در گوگل..." : "Search Google...";
            TextBox tb = CreatePlaceholderBox(ph);
            tb.KeyDown += delegate(object s, KeyEventArgs e) { if (e.Key == Key.Enter) LaunchSearchUrl("https://www.google.com/search?q=", tb, ph); };
            Grid.SetColumn(tb, 1); g.Children.Add(tb);

            Button bGo = UiFactory.CreateIconButton("Scan", 12, "#FFE2E8F0", "Transparent", 26, fa ? "جستجو" : "Search");
            bGo.Click += delegate { LaunchSearchUrl("https://www.google.com/search?q=", tb, ph); };
            Grid.SetColumn(bGo, 2); g.Children.Add(bGo);

            return WrapLuminaWidget(g, 20.0, new Thickness(4, 0, 4, 0));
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

            return new Border
            {
                Width = sz, Height = sz, CornerRadius = new CornerRadius(sz / 2.0),
                Background = ThemeTokens.GradientOf("#E20B1120", "#D616213A"),
                BorderBrush = ThemeTokens.BrushOf(_t.LuminaRim ?? "#55FFFFFF"), BorderThickness = new Thickness(1.2),
                Cursor = Cursors.SizeAll,
                Effect = new DropShadowEffect { Color = Colors.Black, BlurRadius = 24, ShadowDepth = 5, Opacity = 0.44 },
                Child = face
            };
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
            StackPanel sp = new StackPanel { Width = 242 };
            DateTime now = DateTime.Now;
            string monthTitle;
            int daysInMonth, todayDay, firstCol;

            if (fa)
            {
                PersianCalendar pc = new PersianCalendar();
                int y = pc.GetYear(now);
                int m = pc.GetMonth(now);
                todayDay = pc.GetDayOfMonth(now);
                daysInMonth = pc.GetDaysInMonth(y, m);
                string[] faMonths = new string[] { "", "فروردین", "اردیبهشت", "خرداد", "تیر", "مرداد", "شهریور", "مهر", "آبان", "آذر", "دی", "بهمن", "اسفند" };
                monthTitle = faMonths[m] + " " + y;
                DateTime firstDt = pc.ToDateTime(y, m, 1, 0, 0, 0, 0);
                // Saturday=0 .. Friday=6
                firstCol = ((int)firstDt.DayOfWeek + 1) % 7;
            }
            else
            {
                todayDay = now.Day;
                daysInMonth = DateTime.DaysInMonth(now.Year, now.Month);
                monthTitle = now.ToString("MMMM yyyy", CultureInfo.InvariantCulture);
                firstCol = (int)new DateTime(now.Year, now.Month, 1).DayOfWeek;
            }

            DockPanel hdr = new DockPanel { Margin = new Thickness(2, 0, 2, 7) };
            hdr.Children.Add(new TextBlock { Text = "📅  " + monthTitle, Foreground = Brushes.White, FontSize = 11.4, FontWeight = FontWeights.Bold });
            sp.Children.Add(hdr);

            Grid calGrid = new Grid();
            for (int c = 0; c < 7; c++) calGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            for (int r = 0; r < 7; r++) calGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(24) });

            string[] dNames = fa ? new string[] { "ش", "ی", "د", "س", "چ", "پ", "ج" } : new string[] { "Su", "Mo", "Tu", "We", "Th", "Fr", "Sa" };
            for (int c = 0; c < 7; c++)
            {
                TextBlock dh = new TextBlock { Text = dNames[c], Foreground = ThemeTokens.BrushOf(_t.Primary), FontSize = 9.0, FontWeight = FontWeights.Bold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                Grid.SetRow(dh, 0); Grid.SetColumn(dh, c); calGrid.Children.Add(dh);
            }

            for (int d = 1; d <= daysInMonth; d++)
            {
                int slot = firstCol + (d - 1);
                int r = 1 + (slot / 7);
                int c = slot % 7;
                if (r >= 7) break;
                bool isToday = (d == todayDay);
                Border cell = new Border
                {
                    Width = 22, Height = 22, CornerRadius = new CornerRadius(11),
                    Background = isToday ? ThemeTokens.BrushOf(_t.Primary) : Brushes.Transparent,
                    HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                    Child = new TextBlock
                    {
                        Text = d.ToString(),
                        Foreground = ThemeTokens.BrushOf(isToday ? _t.OnPrimary : "#E6F1F5F9"),
                        FontSize = 9.4,
                        FontWeight = isToday ? FontWeights.Bold : FontWeights.Normal,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center
                    }
                };
                Grid.SetRow(cell, r); Grid.SetColumn(cell, c); calGrid.Children.Add(cell);
            }
            sp.Children.Add(calGrid);
            return WrapLuminaWidget(sp, 22.0, new Thickness(12, 11, 12, 10));
        }

        private FrameworkElement BuildQuickTogglesWidget(bool fa)
        {
            StackPanel sp = new StackPanel { Width = 286 };
            sp.Children.Add(new TextBlock { Text = fa ? "⚡ کنترل سریع گوشی" : "⚡ Phone Quick Controls", Foreground = ThemeTokens.BrushOf(_t.Primary), FontSize = 10.2, FontWeight = FontWeights.Bold, Margin = new Thickness(2, 0, 0, 7) });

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
            sp.Children.Add(new TextBlock { Text = fa ? "📝 یادداشت سریع" : "📝 Sticky Notes", Foreground = ThemeTokens.BrushOf(_t.Primary), FontSize = 10.8, FontWeight = FontWeights.Bold, Margin = new Thickness(2, 0, 0, 6) });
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
            sp.Children.Add(new TextBlock { Text = fa ? "✅ فهرست کارها" : "✅ To-Do Checklist", Foreground = ThemeTokens.BrushOf(_t.Primary), FontSize = 10.8, FontWeight = FontWeights.Bold, Margin = new Thickness(2, 0, 0, 6) });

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
            sp.Children.Add(new TextBlock { Text = fa ? "📋 تاریخچه کلیپ‌بورد دوطرفه (کلیک = کپی)" : "📋 Clipboard History (Click to Re-Copy)", Foreground = ThemeTokens.BrushOf(_t.Primary), FontSize = 10.2, FontWeight = FontWeights.Bold, Margin = new Thickness(2, 0, 0, 5) });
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
            _musWideLyr = new TextBlock { Text = "", Foreground = ThemeTokens.BrushOf(_t.Primary), FontSize = 9.4, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 2, 0, 4) };

            StackPanel ctrl = new StackPanel { Orientation = Orientation.Horizontal };
            Button bP = UiFactory.CreateIconButton("Prev", 11, "#FFFFFFFF", "#30FFFFFF", 25);
            bP.Click += delegate { if (_cb.MediaPrev != null) _cb.MediaPrev(); };
            _musWidePlay = UiFactory.CreateIconButton("Play", 12, _t.OnPrimary, _t.Primary, 27);
            _musWidePlay.Margin = new Thickness(5, 0, 5, 0);
            _musWidePlay.Click += delegate { if (_cb.MediaPlayPause != null) _cb.MediaPlayPause(); };
            Button bN = UiFactory.CreateIconButton("Next", 11, "#FFFFFFFF", "#30FFFFFF", 25);
            bN.Click += delegate { if (_cb.MediaNext != null) _cb.MediaNext(); };
            ctrl.Children.Add(bP); ctrl.Children.Add(_musWidePlay); ctrl.Children.Add(bN);

            info.Children.Add(_musWideTitle); info.Children.Add(_musWideArtist); info.Children.Add(_musWideLyr); info.Children.Add(ctrl);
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
                Effect = new DropShadowEffect { Color = Colors.Black, BlurRadius = 22, ShadowDepth = 4, Opacity = 0.42 },
                Child = g
            };
        }

        private FrameworkElement BuildPhotoFrameWidget(bool fa)
        {
            Grid g = new Grid { Width = 186, Height = 186 };
            Border photoBox = new Border
            {
                CornerRadius = new CornerRadius(ThemeTokens.ConcentricRadius(22.0, 6.0)),
                Background = ThemeTokens.GradientOf(_t.SurfaceHigh, "#FF0B1120"),
                Child = new StackPanel
                {
                    VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center,
                    Children =
                    {
                        VectorIcons.Create("Photo", 36, _t.Primary),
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
        // LUMINA WIDGET GALLERY (2-COLUMN INTERACTIVE PICKER WITH SHAPE BADGES!)
        // ---------------------------------------------------------------------
        public UIElement BuildWidgetGalleryContent()
        {
            bool fa = (_cfg.Lang == "FA");
            StackPanel root = new StackPanel { Width = 548 };
            root.Children.Add(new TextBlock
            {
                Text = fa ? "🧩 گالری ویجت‌های Lumina Frame (۱۴ ویجت متنوع و قابل جابه‌جایی)" : "🧩 Lumina Frame Widget Gallery (14 Draggable Widgets)",
                Foreground = Brushes.White,
                FontSize = 13.6,
                FontWeight = FontWeights.Bold,
                Margin = new Thickness(2, 0, 2, 4)
            });
            root.Children.Add(new TextBlock
            {
                Text = fa ? "هر ویجت را فعال کن و با کشیدن روی دسکتاپ در جای دلخواه قرار بده." : "Toggle any widget on and drag it freely anywhere on your DeX workspace.",
                Foreground = ThemeTokens.BrushOf(_t.OnSurfaceVar),
                FontSize = 9.8,
                Margin = new Thickness(2, 0, 2, 10)
            });

            WrapPanel grid = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center };
            for (int i = 0; i < Catalog.Length; i++)
            {
                DexWidgetCatalogItem item = Catalog[i];
                DexWidgetConfig wc = _cfg.GetWidgetConfig(item.Id);
                bool active = (wc != null && wc.Visible);

                Grid cardGrid = new Grid();
                cardGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(36) });
                cardGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                cardGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                Border ico = new Border
                {
                    Width = 30, Height = 30, CornerRadius = new CornerRadius(10),
                    Background = ThemeTokens.BrushOf(active ? _t.Primary : _t.SurfaceHigh),
                    Child = VectorIcons.Create(item.IconKey, 15, active ? _t.OnPrimary : _t.OnSurface)
                };
                Grid.SetColumn(ico, 0); cardGrid.Children.Add(ico);

                StackPanel txt = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(5, 0, 4, 0) };
                txt.Children.Add(new TextBlock { Text = fa ? item.TitleFa : item.TitleEn, Foreground = Brushes.White, FontSize = 10.2, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
                txt.Children.Add(new TextBlock { Text = item.ShapeTag, Foreground = ThemeTokens.BrushOf(_t.Primary), FontSize = 8.4, Opacity = 0.85 });
                Grid.SetColumn(txt, 1); cardGrid.Children.Add(txt);

                TextBlock stateBadge = new TextBlock
                {
                    Text = active ? "✓" : "+",
                    Foreground = ThemeTokens.BrushOf(active ? _t.OnPrimary : _t.OnSurfaceVar),
                    FontSize = 11.5, FontWeight = FontWeights.Bold,
                    HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
                };
                Border pill = new Border
                {
                    Width = 24, Height = 24, CornerRadius = new CornerRadius(12),
                    Background = ThemeTokens.BrushOf(active ? _t.OkGreen : "#28FFFFFF"),
                    Child = stateBadge
                };
                Grid.SetColumn(pill, 2); cardGrid.Children.Add(pill);

                Border card = new Border
                {
                    Width = 258,
                    Margin = new Thickness(4),
                    Padding = new Thickness(9, 8, 9, 8),
                    CornerRadius = new CornerRadius(14),
                    Background = ThemeTokens.BrushOf(active ? "#422563EB" : _t.SurfaceCont),
                    BorderBrush = ThemeTokens.BrushOf(active ? _t.Primary : "#30FFFFFF"),
                    BorderThickness = new Thickness(1),
                    Cursor = Cursors.Hand,
                    Child = cardGrid
                };
                LuminaMotion.AttachInteractiveSpring(card, 1.025, 0.97);
                card.MouseLeftButtonUp += delegate
                {
                    if (wc == null) return;
                    wc.Visible = !wc.Visible;
                    bool on = wc.Visible;
                    ico.Background = ThemeTokens.BrushOf(on ? _t.Primary : _t.SurfaceHigh);
                    ico.Child = VectorIcons.Create(item.IconKey, 15, on ? _t.OnPrimary : _t.OnSurface);
                    pill.Background = ThemeTokens.BrushOf(on ? _t.OkGreen : "#28FFFFFF");
                    stateBadge.Text = on ? "✓" : "+";
                    stateBadge.Foreground = ThemeTokens.BrushOf(on ? _t.OnPrimary : _t.OnSurfaceVar);
                    card.Background = ThemeTokens.BrushOf(on ? "#422563EB" : _t.SurfaceCont);
                    card.BorderBrush = ThemeTokens.BrushOf(on ? _t.Primary : "#30FFFFFF");
                    if (_cb.SaveConfig != null) _cb.SaveConfig();
                    if (_cb.RebuildDesktop != null) _cb.RebuildDesktop();
                };
                grid.Children.Add(card);
            }

            LuminaMotion.AnimateStaggeredChildren(grid, 14, 14);
            root.Children.Add(new ScrollViewer { MaxHeight = 410, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = grid });
            return root;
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
