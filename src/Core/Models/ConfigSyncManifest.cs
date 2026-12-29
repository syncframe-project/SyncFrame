using System;
using System.Collections.Generic;
using System.Globalization;

namespace SyncFrame.Core.Models
{
    public static class ConfigSyncManifest
    {
        public static readonly string[] SharedKeys = new string[]
        {
            "DexAppDpi",
            "AudioRoute",
            "CallAnswerMode",
            "KeyboardMode",
            "ScreenOff",
            "UseH265",
            "DeskVdDesktopMode",
            "MagicInputInDex",
            "MagicSensitivity",
            "MagicVolumeSlides",
            "EncryptionMode",
            "SensitiveClipboardFilter",
            "DexGlassOpacity",
            "DexGlassBlurRadius",
            "GlassBackdropStyle",
            "ThemeSkin",
            "DexWallpaper"
        };

        public static void MarkKeyUpdated(AppConfig cfg, string key, long utcMs = 0)
        {
            if (cfg == null || string.IsNullOrWhiteSpace(key)) return;
            if (cfg.ConfigKeyTimestamps == null)
                cfg.ConfigKeyTimestamps = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
            long ts = utcMs > 0 ? utcMs : CurrentUtcMillis();
            cfg.ConfigKeyTimestamps[key] = ts;
        }

        public static void MarkAllSharedKeysUpdated(AppConfig cfg, long utcMs = 0)
        {
            if (cfg == null) return;
            long ts = utcMs > 0 ? utcMs : CurrentUtcMillis();
            for (int i = 0; i < SharedKeys.Length; i++) MarkKeyUpdated(cfg, SharedKeys[i], ts);
        }

        public static long CurrentUtcMillis()
        {
            return (long)(DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalMilliseconds;
        }

        public static Dictionary<string, object> BuildSyncPayload(AppConfig cfg)
        {
            Dictionary<string, object> entries = new Dictionary<string, object>();
            if (cfg == null) return entries;
            if (cfg.ConfigKeyTimestamps == null)
                cfg.ConfigKeyTimestamps = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < SharedKeys.Length; i++)
            {
                string k = SharedKeys[i];
                long ts;
                if (!cfg.ConfigKeyTimestamps.TryGetValue(k, out ts)) ts = 0L;
                Dictionary<string, object> item = new Dictionary<string, object>();
                item["v"] = ReadKeyValue(cfg, k);
                item["ts"] = ts;
                entries[k] = item;
            }
            return entries;
        }

        public static int MergeIncoming(AppConfig cfg, Dictionary<string, object> incomingEntries, bool immediatePatch = false)
        {
            if (cfg == null || incomingEntries == null || incomingEntries.Count == 0) return 0;
            if (cfg.ConfigKeyTimestamps == null)
                cfg.ConfigKeyTimestamps = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);

            int applied = 0;
            foreach (KeyValuePair<string, object> kv in incomingEntries)
            {
                Dictionary<string, object> rec = kv.Value as Dictionary<string, object>;
                if (rec == null || !rec.ContainsKey("v")) continue;
                long remoteTs = 0L;
                if (rec.ContainsKey("ts"))
                {
                    try { remoteTs = Convert.ToInt64(rec["ts"]); } catch { remoteTs = 0L; }
                }
                long localTs;
                if (!cfg.ConfigKeyTimestamps.TryGetValue(kv.Key, out localTs)) localTs = 0L;

                if (immediatePatch || remoteTs > localTs)
                {
                    if (ApplyKeyValue(cfg, kv.Key, rec["v"]))
                    {
                        cfg.ConfigKeyTimestamps[kv.Key] = immediatePatch ? Math.Max(CurrentUtcMillis(), remoteTs) : remoteTs;
                        applied++;
                    }
                }
            }
            if (applied > 0) cfg.Normalize();
            return applied;
        }

        public static object ReadKeyValue(AppConfig cfg, string key)
        {
            if (cfg == null || string.IsNullOrEmpty(key)) return "";
            switch (key)
            {
                case "DexAppDpi": return cfg.DexAppDpi;
                case "AudioRoute": return cfg.AudioRoute ?? "PC";
                case "CallAnswerMode": return cfg.CallAnswerMode ?? "Phone";
                case "KeyboardMode": return cfg.KeyboardMode ?? "UHID";
                case "ScreenOff": return cfg.ScreenOff;
                case "UseH265": return cfg.UseH265;
                case "DeskVdDesktopMode": return cfg.DeskVdDesktopMode;
                case "MagicInputInDex": return cfg.MagicInputInDex;
                case "MagicSensitivity": return cfg.MagicSensitivity;
                case "MagicVolumeSlides": return cfg.MagicVolumeSlides;
                case "EncryptionMode": return cfg.EncryptionMode ?? "Standard";
                case "SensitiveClipboardFilter": return cfg.SensitiveClipboardFilter;
                case "DexGlassOpacity": return cfg.DexGlassOpacity;
                case "DexGlassBlurRadius": return cfg.DexGlassBlurRadius;
                case "GlassBackdropStyle": return cfg.GlassBackdropStyle ?? "Acrylic";
                case "ThemeSkin": return cfg.Theme ?? "Glass";
                case "DexWallpaper": return cfg.DexWallpaper ?? "DEFAULT";
                default: return "";
            }
        }

        public static bool ApplyKeyValue(AppConfig cfg, string key, object val)
        {
            if (cfg == null || string.IsNullOrEmpty(key) || val == null) return false;
            try
            {
                switch (key)
                {
                    case "DexAppDpi":
                        int dpi = Convert.ToInt32(val);
                        if (dpi >= 100 && dpi <= 280) { cfg.DexAppDpi = dpi; return true; }
                        return false;
                    case "AudioRoute":
                        string ar = Convert.ToString(val) ?? "PC";
                        if (ar == "PC" || ar == "Phone" || ar == "Both") { cfg.AudioRoute = ar; return true; }
                        return false;
                    case "CallAnswerMode":
                        string cm = Convert.ToString(val) ?? "Phone";
                        cfg.CallAnswerMode = string.Equals(cm, "PC", StringComparison.OrdinalIgnoreCase) ? "PC" : "Phone";
                        return true;
                    case "KeyboardMode":
                        string km = Convert.ToString(val) ?? "UHID";
                        cfg.KeyboardMode = string.Equals(km, "SDK", StringComparison.OrdinalIgnoreCase) ? "SDK" : "UHID";
                        return true;
                    case "ScreenOff":
                        cfg.ScreenOff = Convert.ToBoolean(val); return true;
                    case "UseH265":
                        cfg.UseH265 = Convert.ToBoolean(val); return true;
                    case "DeskVdDesktopMode":
                        cfg.DeskVdDesktopMode = Convert.ToBoolean(val); return true;
                    case "MagicInputInDex":
                        cfg.MagicInputInDex = Convert.ToBoolean(val); return true;
                    case "MagicSensitivity":
                        double sens = Convert.ToDouble(val, CultureInfo.InvariantCulture);
                        cfg.MagicSensitivity = Math.Max(0.4, Math.Min(2.5, Math.Round(sens, 1)));
                        return true;
                    case "MagicVolumeSlides":
                        cfg.MagicVolumeSlides = Convert.ToBoolean(val); return true;
                    case "EncryptionMode":
                        string em = Convert.ToString(val) ?? "Standard";
                        cfg.EncryptionMode = string.Equals(em, "StrictVault", StringComparison.OrdinalIgnoreCase) ? "StrictVault" : "Standard";
                        return true;
                    case "SensitiveClipboardFilter":
                        cfg.SensitiveClipboardFilter = Convert.ToBoolean(val); return true;
                    case "DexGlassOpacity":
                        double op = Convert.ToDouble(val, CultureInfo.InvariantCulture);
                        cfg.DexGlassOpacity = Math.Max(0.15, Math.Min(1.0, Math.Round(op, 2)));
                        return true;
                    case "DexGlassBlurRadius":
                        int br = Convert.ToInt32(val);
                        cfg.DexGlassBlurRadius = Math.Max(0, Math.Min(36, br));
                        return true;
                    case "GlassBackdropStyle":
                        string gs = Convert.ToString(val) ?? "Acrylic";
                        if (gs == "Acrylic" || gs == "Blur" || gs == "Crystal" || gs == "Mica") { cfg.GlassBackdropStyle = gs; return true; }
                        return false;
                    case "ThemeSkin":
                        string ts = Convert.ToString(val) ?? "Glass";
                        cfg.Theme = string.Equals(ts, "Material", StringComparison.OrdinalIgnoreCase) ? "Material" : "Glass";
                        return true;
                    case "DexWallpaper":
                        string wp = Convert.ToString(val) ?? "DEFAULT";
                        if (!string.IsNullOrWhiteSpace(wp)) cfg.DexWallpaper = wp;
                        return true;
                    default:
                        return false;
                }
            }
            catch
            {
                return false;
            }
        }
    }
}
