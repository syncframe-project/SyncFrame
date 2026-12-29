using System;
using System.Windows.Media;
using SyncFrame.Core.Models;
using SyncFrame.Core.Scrcpy;
using SyncFrame.Services;

namespace SyncFrame.Audio
{
    /// <summary>
    /// Single Unified Playback Volume Controller shared across ALL SyncFrame modes:
    /// DeX Dynamic Bar, Audio Studio, Audio Capsule, Cover Card, and Phone Physical Volume Keys!
    /// Guarantees identical step size (5%), shared state, and instant synchronized HUD feedback everywhere.
    /// </summary>
    public static class UnifiedVolumeService
    {
        private static float _streamVol01 = 0.85f;
        private static int _lastPercent = 85;
        private static bool _initialized = false;

        public static float CurrentStreamVolume01 { get { return _streamVol01; } }
        public static int CurrentPercent { get { return _lastPercent; } }

        public static event Action<int> VolumeChangedPercent;

        public static void Initialize(AppConfig cfg)
        {
            if (_initialized) return;
            _initialized = true;
            if (cfg != null && cfg.AudioVolume >= 0.0 && cfg.AudioVolume <= 1.0)
            {
                _streamVol01 = (float)cfg.AudioVolume;
                _lastPercent = (int)Math.Round(_streamVol01 * 100.0);
            }
        }

        public static void ApplyToActiveScrcpy(ScrcpySessionManager sc, AppConfig cfg)
        {
            if (cfg != null) Initialize(cfg);
            if (cfg != null && cfg.AudioRoute == "PC" && sc != null && sc.ActiveProcessId > 0)
            {
                WindowsAudioDeviceService.SetProcessAudioVolume(sc.ActiveProcessId, _streamVol01);
            }
        }

        public static int StepVolume(
            int deltaDirection,
            AppConfig cfg,
            ScrcpySessionManager sc,
            CompanionBridgeService companion,
            PhoneQuickControlService qsSvc,
            string target,
            ref int phoneVolCur,
            int phoneVolMax,
            MediaPlayer pcPlayer = null)
        {
            if (cfg != null) Initialize(cfg);
            int dir = deltaDirection > 0 ? 1 : (deltaDirection < 0 ? -1 : 0);
            int pct = _lastPercent;

            if (cfg != null && cfg.AudioPlayOnPc && pcPlayer != null)
            {
                double next = Math.Max(0.0, Math.Min(1.0, Math.Round(cfg.AudioVolume + (dir * 0.05), 2)));
                cfg.AudioVolume = next;
                _streamVol01 = (float)next;
                try { pcPlayer.Volume = next; } catch { }
                pct = (int)Math.Round(next * 100.0);
            }
            else if (cfg != null && cfg.AudioRoute == "PC" && sc != null && sc.ActiveProcessId > 0)
            {
                _streamVol01 = Math.Max(0.0f, Math.Min(1.0f, (float)Math.Round(_streamVol01 + (dir * 0.05f), 2)));
                cfg.AudioVolume = _streamVol01;
                WindowsAudioDeviceService.SetProcessAudioVolume(sc.ActiveProcessId, _streamVol01);
                pct = (int)Math.Round(_streamVol01 * 100.0);
            }
            else
            {
                int maxV = Math.Max(1, phoneVolMax);
                int nextV = Math.Max(0, Math.Min(maxV, phoneVolCur + dir));
                phoneVolCur = nextV;
                bool sent = (companion != null && companion.IsConnected && companion.SetPhoneVolume(nextV));
                if (!sent && qsSvc != null && !string.IsNullOrEmpty(target)) qsSvc.SetVolume(target, nextV);
                pct = (int)Math.Round((nextV * 100.0) / maxV);
                _streamVol01 = Math.Max(0.0f, Math.Min(1.0f, pct / 100.0f));
            }

            _lastPercent = Math.Max(0, Math.Min(100, pct));
            RaiseChanged(_lastPercent);
            return _lastPercent;
        }

        public static int SyncFromPhoneHardwareVolume(int cur, int max, AppConfig cfg, ScrcpySessionManager sc)
        {
            if (max <= 0) return _lastPercent;
            float lv = Math.Max(0.0f, Math.Min(1.0f, (float)cur / (float)max));
            _streamVol01 = lv;
            if (cfg != null) cfg.AudioVolume = Math.Round(lv, 2);
            if (cfg != null && !cfg.AudioPlayOnPc && cfg.AudioRoute == "PC" && sc != null && sc.ActiveProcessId > 0)
            {
                WindowsAudioDeviceService.SetProcessAudioVolume(sc.ActiveProcessId, lv);
            }
            _lastPercent = (int)Math.Round(lv * 100.0);
            RaiseChanged(_lastPercent);
            return _lastPercent;
        }

        private static void RaiseChanged(int pct)
        {
            Action<int> h = VolumeChangedPercent;
            if (h != null)
            {
                try { h(pct); } catch { }
            }
        }
    }
}
