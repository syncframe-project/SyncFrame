using System;
using System.Collections.Generic;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using SyncFrame.Audio;
using SyncFrame.Core.Models;
using SyncFrame.Core.Native;

namespace SyncFrame.UI.Theme
{
    public class ChromaticPaletteEventArgs
    {
        public string PrimaryHex { get; set; }
        public string SecondaryHex { get; set; }
        public bool IsMusicActive { get; set; }
        public bool IsPlaying { get; set; }
        public string TrackKey { get; set; }
    }

    /// <summary>
    /// Global Music-to-UI Chromatic Sync Hub for SyncFrame (Stage 2).
    /// Extracts contrast-clamped Primary + Secondary colors from live album art (Companion, Audio Studio, or DeX),
    /// debounces rapid track skips, broadcasts across ALL active SyncFrame windows/modes, and dynamically
    /// tints registered Lumina Glass shells without memory leaks (WeakReference tracking).
    /// </summary>
    public static class GlobalChromaticSyncService
    {
        private sealed class LiveShellRef
        {
            public WeakReference Shell;
            public WeakReference Rim;
            public double Radius;
        }

        private sealed class LiveAccentEl
        {
            public WeakReference Target;
            public string Role; // "PrimaryBg" | "PrimaryContBg" | "AccentText"
        }

        private static readonly object _lock = new object();
        private static readonly List<LiveShellRef> _liveShells = new List<LiveShellRef>();
        private static readonly List<LiveAccentEl> _liveAccents = new List<LiveAccentEl>();
        private static readonly Dictionary<string, string[]> _trackPaletteCache = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);

        private static AppConfig _cfg;
        private static Dispatcher _uiDispatcher;
        private static int _debounceSeq = 0;

        public static string CurrentPrimaryHex { get; private set; }
        public static string CurrentSecondaryHex { get; private set; }
        public static bool IsMusicPaletteActive { get; private set; }
        public static bool IsMusicPlaying { get; private set; }
        public static string ActiveTrackKey { get; private set; }

        public static event Action<ChromaticPaletteEventArgs> PaletteChanged;

        static GlobalChromaticSyncService()
        {
            CurrentPrimaryHex = "#FF38BDF8";
            CurrentSecondaryHex = "#FF8B5CF6";
            IsMusicPaletteActive = false;
            IsMusicPlaying = false;
            ActiveTrackKey = "";
        }

        public static void Configure(AppConfig cfg, Dispatcher uiDispatcher)
        {
            _cfg = cfg;
            _uiDispatcher = uiDispatcher;
            if (!IsMusicPaletteActive && cfg != null && !string.IsNullOrEmpty(cfg.SeedHex))
            {
                CurrentPrimaryHex = ColorMath.ClampForUiContrast(cfg.SeedHex);
                CurrentSecondaryHex = ColorMath.ComplementaryHex(CurrentPrimaryHex, 42.0);
            }
        }

        /// <summary>
        /// Returns the live music accent when GlobalMusicColorSync is enabled and a cover palette is active,
        /// otherwise falls back cleanly to the user's configured SeedHex.
        /// </summary>
        public static string EffectiveSeedHex(AppConfig cfg)
        {
            AppConfig c = cfg ?? _cfg;
            if (c != null && c.GlobalMusicColorSync && IsMusicPaletteActive && !string.IsNullOrEmpty(CurrentPrimaryHex))
            {
                return CurrentPrimaryHex;
            }
            return (c != null && !string.IsNullOrEmpty(c.SeedHex)) ? c.SeedHex : "#6750A4";
        }

        public static string EffectiveSecondaryHex(AppConfig cfg)
        {
            AppConfig c = cfg ?? _cfg;
            if (c != null && c.GlobalMusicColorSync && IsMusicPaletteActive && !string.IsNullOrEmpty(CurrentSecondaryHex))
            {
                return CurrentSecondaryHex;
            }
            return ColorMath.ComplementaryHex(EffectiveSeedHex(c), 42.0);
        }

        public static void RegisterAccentElement(FrameworkElement el, string role)
        {
            if (el == null || string.IsNullOrEmpty(role)) return;
            lock (_lock)
            {
                if (_liveAccents.Count > 240)
                {
                    for (int i = _liveAccents.Count - 1; i >= 0; i--)
                    {
                        if (_liveAccents[i].Target == null || !_liveAccents[i].Target.IsAlive) _liveAccents.RemoveAt(i);
                    }
                }
                _liveAccents.Add(new LiveAccentEl { Target = new WeakReference(el), Role = role });
            }
        }

        public static void RegisterLiveShell(Border shell, Border rimSheen, double radius)
        {
            if (shell == null) return;
            lock (_lock)
            {
                PruneDeadShellsLocked();
                _liveShells.Add(new LiveShellRef
                {
                    Shell = new WeakReference(shell),
                    Rim = (rimSheen != null) ? new WeakReference(rimSheen) : null,
                    Radius = radius
                });
            }
        }

        private static void PruneDeadShellsLocked()
        {
            for (int i = _liveShells.Count - 1; i >= 0; i--)
            {
                if (_liveShells[i].Shell == null || !_liveShells[i].Shell.IsAlive)
                {
                    _liveShells.RemoveAt(i);
                }
            }
        }

        public static void ApplyCoverBytes(byte[] coverBytes, string trackKey, bool isPlaying)
        {
            if (coverBytes == null || coverBytes.Length < 128) return;
            string key = string.IsNullOrWhiteSpace(trackKey) ? ("bytes_" + coverBytes.Length) : trackKey.Trim();

            string[] cached = null;
            lock (_lock)
            {
                _trackPaletteCache.TryGetValue(key, out cached);
            }
            if (cached != null && cached.Length == 2)
            {
                PublishPaletteImmediate(cached[0], cached[1], key, true, isPlaying);
                return;
            }

            byte[] copy = new byte[coverBytes.Length];
            Buffer.BlockCopy(coverBytes, 0, copy, 0, coverBytes.Length);
            ThreadPool.QueueUserWorkItem(delegate
            {
                string pHex, sHex;
                if (AudioTagReader.ExtractPaletteFromBytes(copy, out pHex, out sHex))
                {
                    lock (_lock)
                    {
                        if (_trackPaletteCache.Count > 64) _trackPaletteCache.Clear();
                        _trackPaletteCache[key] = new string[] { pHex, sHex };
                    }
                    PublishPaletteDebounced(pHex, sHex, key, true, isPlaying);
                }
            });
        }

        public static void ApplyAccentHex(string primaryHex, string secondaryHex, string trackKey, bool isPlaying)
        {
            if (string.IsNullOrWhiteSpace(primaryHex)) return;
            string p = ColorMath.ClampForUiContrast(primaryHex);
            string s = string.IsNullOrWhiteSpace(secondaryHex) ? ColorMath.ComplementaryHex(p, 42.0) : ColorMath.ClampForUiContrast(secondaryHex);
            PublishPaletteDebounced(p, s, trackKey ?? "", true, isPlaying);
        }

        public static void SetPlayingState(bool isPlaying)
        {
            if (IsMusicPlaying == isPlaying) return;
            IsMusicPlaying = isPlaying;
            RaisePaletteChangedOnUi();
        }

        public static void ResetToThemeSeed(AppConfig cfg)
        {
            AppConfig c = cfg ?? _cfg;
            string seed = (c != null && !string.IsNullOrEmpty(c.SeedHex)) ? c.SeedHex : "#6750A4";
            CurrentPrimaryHex = ColorMath.ClampForUiContrast(seed);
            CurrentSecondaryHex = ColorMath.ComplementaryHex(CurrentPrimaryHex, 42.0);
            IsMusicPaletteActive = false;
            IsMusicPlaying = false;
            ActiveTrackKey = "";
            RaisePaletteChangedOnUi();
        }

        private static void PublishPaletteImmediate(string primaryHex, string secondaryHex, string trackKey, bool active, bool isPlaying)
        {
            Interlocked.Increment(ref _debounceSeq);
            CurrentPrimaryHex = primaryHex;
            CurrentSecondaryHex = secondaryHex;
            IsMusicPaletteActive = active;
            IsMusicPlaying = isPlaying;
            ActiveTrackKey = trackKey ?? "";
            RaisePaletteChangedOnUi();
        }

        private static void PublishPaletteDebounced(string primaryHex, string secondaryHex, string trackKey, bool active, bool isPlaying)
        {
            int seq = Interlocked.Increment(ref _debounceSeq);
            ThreadPool.QueueUserWorkItem(delegate
            {
                Thread.Sleep(25);
                if (seq != _debounceSeq) return;
                CurrentPrimaryHex = primaryHex;
                CurrentSecondaryHex = secondaryHex;
                IsMusicPaletteActive = active;
                IsMusicPlaying = isPlaying;
                ActiveTrackKey = trackKey ?? "";
                RaisePaletteChangedOnUi();
            });
        }

        private static void RaisePaletteChangedOnUi()
        {
            Action fire = delegate
            {
                bool enabled = (_cfg == null || _cfg.GlobalMusicColorSync);
                string effP = enabled && IsMusicPaletteActive ? CurrentPrimaryHex : EffectiveSeedHex(_cfg);
                string effS = enabled && IsMusicPaletteActive ? CurrentSecondaryHex : EffectiveSecondaryHex(_cfg);

                if (enabled)
                {
                    RefreshRegisteredLiveShells(effP, effS);
                }

                ChromaticPaletteEventArgs args = new ChromaticPaletteEventArgs
                {
                    PrimaryHex = effP,
                    SecondaryHex = effS,
                    IsMusicActive = enabled && IsMusicPaletteActive,
                    IsPlaying = IsMusicPlaying,
                    TrackKey = ActiveTrackKey
                };

                Action<ChromaticPaletteEventArgs> h = PaletteChanged;
                if (h != null)
                {
                    try { h(args); } catch { }
                }
            };

            if (_uiDispatcher != null && !_uiDispatcher.HasShutdownStarted)
            {
                try { _uiDispatcher.BeginInvoke(fire); } catch { }
            }
            else
            {
                try { fire(); } catch { }
            }
        }

        private static void RefreshRegisteredLiveShells(string primaryHex, string secondaryHex)
        {
            try
            {
                if (_cfg != null && Application.Current != null)
                {
                    ThemeTokens liveT = ThemeTokens.FromConfig(_cfg, primaryHex);
                    UiFactory.ApplyGlobalThemeStyles(Application.Current, liveT);
                }

                byte pr, pg, pb, sr, sg, sb;
                ColorMath.ParseRgb(primaryHex, out pr, out pg, out pb);
                ColorMath.ParseRgb(secondaryHex, out sr, out sg, out sb);

                LinearGradientBrush liveBorder = new LinearGradientBrush(
                    Color.FromArgb(0x88, pr, pg, pb),
                    Color.FromArgb(0x46, sr, sg, sb),
                    new Point(0, 0), new Point(1, 1));
                liveBorder.Freeze();

                LinearGradientBrush liveRim = new LinearGradientBrush { StartPoint = new Point(0.0, 0.0), EndPoint = new Point(1.0, 1.0) };
                liveRim.GradientStops.Add(new GradientStop(Color.FromArgb(0x28, pr, pg, pb), 0.0));
                liveRim.GradientStops.Add(new GradientStop(Color.FromArgb(0x14, sr, sg, sb), 0.5));
                liveRim.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, sr, sg, sb), 1.0));
                liveRim.Freeze();

                List<LiveShellRef> snap;
                lock (_lock)
                {
                    PruneDeadShellsLocked();
                    snap = new List<LiveShellRef>(_liveShells);
                }
                ThemeTokens shellT = ThemeTokens.FromConfig(_cfg, primaryHex);
                Brush liveShellBg = shellT.IsGlass
                    ? (Brush)ThemeTokens.GradientOf(shellT.GlassWindowBg ?? shellT.GlassCapsuleBg, shellT.GlassWindowBg2 ?? shellT.GlassSheetBg)
                    : (Brush)ThemeTokens.BrushOf(shellT.WinBg);
                for (int i = 0; i < snap.Count; i++)
                {
                    Border sh = snap[i].Shell.Target as Border;
                    if (sh != null && sh.IsLoaded)
                    {
                        sh.BorderBrush = liveBorder;
                        sh.Background = liveShellBg;
                    }
                    Border rm = (snap[i].Rim != null) ? (snap[i].Rim.Target as Border) : null;
                    if (rm != null && rm.IsLoaded)
                    {
                        rm.Background = liveRim;
                    }
                }

                // Live-recolor ALL registered primary/container/accent controls across EVERY open SyncFrame window!
                ThemeTokens effTokens = ThemeTokens.FromConfig(_cfg, primaryHex);
                Brush priBg = ThemeTokens.BrushOf(effTokens.Primary);
                Brush onPriFg = ThemeTokens.BrushOf(effTokens.OnPrimary);
                Brush priContBg = ThemeTokens.BrushOf(effTokens.PrimaryCont);
                Brush onPriContFg = ThemeTokens.BrushOf(effTokens.OnPrimaryCont);

                List<LiveAccentEl> accSnap;
                lock (_lock)
                {
                    for (int i = _liveAccents.Count - 1; i >= 0; i--)
                    {
                        if (_liveAccents[i].Target == null || !_liveAccents[i].Target.IsAlive) _liveAccents.RemoveAt(i);
                    }
                    accSnap = new List<LiveAccentEl>(_liveAccents);
                }

                for (int i = 0; i < accSnap.Count; i++)
                {
                    FrameworkElement fe = accSnap[i].Target.Target as FrameworkElement;
                    if (fe == null || !fe.IsLoaded) continue;
                    string role = accSnap[i].Role;
                    if (role == "PrimaryBg")
                    {
                        Control ctrl = fe as Control;
                        if (ctrl != null) { ctrl.Background = priBg; ctrl.Foreground = onPriFg; }
                        else { Border bd = fe as Border; if (bd != null) bd.Background = priBg; }
                    }
                    else if (role == "PrimaryContBg")
                    {
                        Control ctrl = fe as Control;
                        if (ctrl != null) { ctrl.Background = priContBg; ctrl.Foreground = onPriContFg; }
                        else { Border bd = fe as Border; if (bd != null) bd.Background = priContBg; }
                    }
                    else if (role == "AccentText")
                    {
                        TextBlock tb = fe as TextBlock;
                        if (tb != null) tb.Foreground = priBg;
                    }
                }
            }
            catch { }
        }
    }
}
