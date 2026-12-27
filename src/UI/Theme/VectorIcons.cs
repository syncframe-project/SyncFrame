using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using System.Windows.Shapes;

namespace SyncFrame.UI.Theme
{
    public static class VectorIcons
    {
        public static bool CurrentIsMaterial { get; set; }

        private static readonly Dictionary<string, string> Paths = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "SyncFrame", "M2,6.5 A1.5,1.5 0 0 1 3.5,5 H8 M20.5,5 A1.5,1.5 0 0 1 22,6.5 V17.5 A1.5,1.5 0 0 1 20.5,19 H16 M8,19 H3.5 A1.5,1.5 0 0 1 2,17.5 V6.5 M9.5,2.5 H14.5 A1.5,1.5 0 0 1 16,4 V20 A1.5,1.5 0 0 1 14.5,21.5 H9.5 A1.5,1.5 0 0 1 8,20 V4 A1.5,1.5 0 0 1 9.5,2.5 Z M4.5,12 Q7,9 9.5,12 T14.5,12 T19.5,12" },
            { "Mirror",    "M7,2 H17 A2,2 0 0 1 19,4 V20 A2,2 0 0 1 17,22 H7 A2,2 0 0 1 5,20 V4 A2,2 0 0 1 7,2 Z M10.5,18.5 H13.5" },
            { "Camera",    "M3,8 A2,2 0 0 1 5,6 H7.5 L9,4 H15 L16.5,6 H19 A2,2 0 0 1 21,8 V18 A2,2 0 0 1 19,20 H5 A2,2 0 0 1 3,18 Z M12,16 A3.5,3.5 0 1 0 12,9 A3.5,3.5 0 1 0 12,16" },
            { "Desktop",   "M2,4 A2,2 0 0 1 4,2 H20 A2,2 0 0 1 22,4 V15 A2,2 0 0 1 20,17 H4 A2,2 0 0 1 2,15 Z M8,21 H16 M12,17 V21" },
            { "Audio",     "M3,14 V12 A9,9 0 0 1 21,12 V14 M3,14 H6 A2,2 0 0 1 8,16 V19 A2,2 0 0 1 6,21 H5 A2,2 0 0 1 3,19 Z M21,14 H18 A2,2 0 0 0 16,16 V19 A2,2 0 0 0 18,21 H19 A2,2 0 0 0 21,19 Z" },
            { "Sync",      "M17,2 L21,6 L17,10 M3,11 V9 A4,4 0 0 1 7,5 H21 M7,22 L3,18 L7,14 M21,13 V15 A4,4 0 0 1 17,19 H3" },
            { "Apps",      "M4,4 H10 V10 H4 Z M14,4 H20 V10 H14 Z M4,14 H10 V20 H4 Z M14,14 H20 V20 H14 Z" },
            { "Handoff",   "M4,7 H16 M12,3 L16,7 L12,11 M20,17 H8 M12,13 L8,17 L12,21" },
            { "Folder",    "M3,6 A2,2 0 0 1 5,4 H9.5 L11.5,6.5 H19 A2,2 0 0 1 21,8.5 V18 A2,2 0 0 1 19,20 H5 A2,2 0 0 1 3,18 Z" },
            { "Upload",    "M12,16 V4 M7,9 L12,4 L17,9 M4,20 H20" },
            { "Share",     "M18,5 A3,3 0 1 0 18,11 A3,3 0 1 0 18,5 M6,12 A3,3 0 1 0 6,18 A3,3 0 1 0 6,12 M18,19 A3,3 0 1 0 18,25 A3,3 0 1 0 18,19 M8.6,13.5 L15.4,9.5 M8.6,16.5 L15.4,20.5" },
            { "Download",  "M12,3 V15 M7,10 L12,15 L17,10 M4,20 H20" },
            { "Clipboard", "M9,3 H15 V6 H9 Z M6,5 H5 A2,2 0 0 0 3,7 V20 A2,2 0 0 0 5,22 H19 A2,2 0 0 0 21,20 V7 A2,2 0 0 0 19,5 H18" },
            { "Trash",     "M3,6 H21 M8,6 V4 H16 V6 M6,6 L7,20 H17 L18,6" },
            { "Plus",      "M12,5 V19 M5,12 H19" },
            { "Settings",  "M4,21 V14 M4,10 V3 M12,21 V12 M12,8 V3 M20,21 V16 M20,12 V3 M2,14 H6 M10,8 H14 M18,16 H22" },
            { "Wizard",    "M12,3 L14,9 L20,11 L14,13 L12,19 L10,13 L4,11 L10,9 Z M19,3 V7 M17,5 H21" },
            { "Debug",     "M8,2 L10,5 M16,2 L14,5 M6,10 H18 V15 A6,6 0 0 1 6,15 Z M2,13 H6 M18,13 H22 M3,8 L6,10 M21,8 L18,10 M3,18 L6.5,16.5 M21,18 L17.5,16.5" },
            { "Scan",      "M11,19 A8,8 0 1 0 11,3 A8,8 0 1 0 11,19 Z M21,21 L16.65,16.65" },
            { "Close",     "M6,6 L18,18 M18,6 L6,18" },
            { "Pin",       "M12,17 V22 M5,17 H19 V15 L17,13 V7 L18.5,5.5 V4 H5.5 V5.5 L7,7 V13 L5,15 Z" },
            { "Bell",      "M18,8 A6,6 0 0 0 6,8 C6,15 3,17 3,17 H21 C21,17 18,15 18,8 M13.73,21 A2,2 0 0 1 10.27,21" },
            { "Shot",      "M4,8 V6 A2,2 0 0 1 6,4 H8 M16,4 H18 A2,2 0 0 1 20,6 V8 M20,16 V18 A2,2 0 0 1 18,20 H16 M8,20 H6 A2,2 0 0 1 4,18 V16 M9,12 A3,3 0 1 0 15,12 A3,3 0 1 0 9,12" },
            { "Record",    "M12,12 m-8,0 a8,8 0 1,0 16,0 a8,8 0 1,0 -16,0 M12,12 m-3.5,0 a3.5,3.5 0 1,0 7,0 a3.5,3.5 0 1,0 -7,0" },
            { "Expand",    "M15,3 H21 V9 M9,21 H3 V15 M21,3 L14,10 M3,21 L10,14" },
            { "Refresh",   "M21,12 A9,9 0 1 1 18.36,5.64 M21,3 V8 H16" },
            { "Back",      "M19,12 H5 M11,18 L5,12 L11,6" },
            { "Home",      "M3,10.5 L12,3 L21,10.5 V20 A1,1 0 0 1 20,21 H14 V14 H10 V21 H4 A1,1 0 0 1 3,20 Z" },
            { "Recents",   "M4,6 H15 V17 H4 Z M9,3 H20 V14" },
            { "ScreenOff", "M21,12.79 A9,9 0 1 1 11.21,3 A7,7 0 0 0 21,12.79 Z" },
            { "ScreenOn",  "M12,7 A5,5 0 1 0 12,17 A5,5 0 1 0 12,7 Z M12,1 V3 M12,21 V23 M4.22,4.22 L5.64,5.64 M18.36,18.36 L19.78,19.78 M1,12 H3 M21,12 H23 M4.22,19.78 L5.64,18.36 M18.36,5.64 L19.78,4.22" },
            { "Rotate",    "M21,2 V8 H15 M3,12 A9,9 0 0 1 18.36,5.64 L21,8 M3,22 V16 H9 M21,12 A9,9 0 0 1 5.64,18.36 L3,16" },
            { "Magnet",    "M6,4 V13 A6,6 0 0 0 18,13 V4 H14 V13 A2,2 0 0 1 10,13 V4 Z M6,8 H10 M14,8 H18" },
            { "Sliders",   "M4,6 H20 M4,12 H20 M4,18 H20 M9,4 V8 M15,10 V14 M11,16 V20" },
            { "External",  "M14,3 H21 V10 M10,14 L21,3 M19,14 V19 A2,2 0 0 1 17,21 H5 A2,2 0 0 1 3,19 V7 A2,2 0 0 1 5,5 H10" },
            { "Globe",     "M12,2 A10,10 0 1 0 12,22 A10,10 0 1 0 12,2 M2,12 H22 M12,2 A15,15 0 0 1 16,12 A15,15 0 0 1 12,22 A15,15 0 0 1 8,12 A15,15 0 0 1 12,2" },
            { "Temp",      "M14,14.76 V5 A2,2 0 0 0 10,5 V14.76 A4,4 0 1 0 14,14.76 Z" },
            { "Power",     "M12,2 V11 M6.34,6.34 A8,8 0 1 0 17.66,6.34" },
            { "Play",      "M6,4 L20,12 L6,20 Z" },
            { "Pause",     "M6,4 H10 V20 H6 Z M14,4 H18 V20 H14 Z" },
            { "Prev",      "M19,5 L9,12 L19,19 Z M5,5 V19" },
            { "Next",      "M5,5 L15,12 L5,19 Z M19,5 V19" },
            { "Shuffle",   "M16,3 H21 V8 M4,20 L21,3 M21,16 V21 H16 M15,15 L21,21 M4,4 L9,9" },
            { "Repeat",    "M17,1 L21,5 L17,9 M3,11 V9 A4,4 0 0 1 7,5 H21 M7,23 L3,19 L7,15 M21,13 V15 A4,4 0 0 1 17,19 H3" },
            { "Heart",     "M20.84,4.61 A5.5,5.5 0 0 0 12,6.09 A5.5,5.5 0 0 0 3.16,4.61 A5.5,5.5 0 0 0 3.16,12.39 L12,21.23 L20.84,12.39 A5.5,5.5 0 0 0 20.84,4.61 Z" },
            { "Minimize",  "M5,18 H19" },
            { "Phone",     "M22,16.92 V19.92 A2,2 0 0 1 19.82,21.92 A19.79,19.79 0 0 1 11.19,18.85 A19.5,19.5 0 0 1 5.19,12.85 A19.79,19.79 0 0 1 2.12,4.18 A2,2 0 0 1 4.11,2 H7.11 A2,2 0 0 1 9.11,3.72 C9.24,4.68 9.48,5.62 9.81,6.53 A2,2 0 0 1 9.36,8.64 L8.09,9.91 A16,16 0 0 0 14.09,15.91 L15.36,14.64 A2,2 0 0 1 17.47,14.19 C18.38,14.52 19.32,14.76 20.28,14.89 A2,2 0 0 1 22,16.92 Z" },
            { "Contacts",  "M20,21 V19 A4,4 0 0 0 16,15 H8 A4,4 0 0 0 4,19 V21 M12,11 A4,4 0 1 0 12,3 A4,4 0 1 0 12,11 Z" },
            { "Sms",       "M21,15 A2,2 0 0 1 19,17 H7 L3,21 V5 A2,2 0 0 1 5,3 H19 A2,2 0 0 1 21,5 Z M8,9 H16 M8,13 H13" },
            { "Wallpaper", "M3,5 A2,2 0 0 1 5,3 H19 A2,2 0 0 1 21,5 V19 A2,2 0 0 1 19,21 H5 A2,2 0 0 1 3,19 Z M8.5,10 A1.5,1.5 0 1 0 8.5,7 A1.5,1.5 0 1 0 8.5,10 M21,16 L16,11 L5,21" },
            { "Widgets",   "M3,3 H11 V11 H3 Z M14,3 H21 V8 H14 Z M14,11 H21 V21 H14 Z M3,14 H11 V21 H3 Z" },
            { "Grid",      "M3,3 H8 V8 H3 Z M10,3 H15 V8 H10 Z M17,3 H22 V8 H17 Z M3,10 H8 V15 H3 Z M10,10 H15 V15 H10 Z M17,10 H22 V15 H17 Z M3,17 H8 V22 H3 Z M10,17 H15 V22 H10 Z M17,17 H22 V22 H17 Z" },
            { "Notes",     "M5,3 H19 A2,2 0 0 1 21,5 V15 L15,21 H5 A2,2 0 0 1 3,19 V5 A2,2 0 0 1 5,3 Z M15,21 V15 H21 M7,8 H17 M7,12 H13" },
            { "Clock",     "M12,2 A10,10 0 1 0 12,22 A10,10 0 1 0 12,2 M12,6 V12 L16,14" },
            { "Menu",      "M3,6 H21 M3,12 H21 M3,18 H21" },
            { "Calendar",  "M4,6 A2,2 0 0 1 6,4 H18 A2,2 0 0 1 20,6 V19 A2,2 0 0 1 18,21 H6 A2,2 0 0 1 4,19 Z M8,2 V6 M16,2 V6 M4,10 H20" },
            { "Check",     "M5,12 L10,17 L19,7" },
            { "Battery",   "M3,8 A2,2 0 0 1 5,6 H17 A2,2 0 0 1 19,8 V16 A2,2 0 0 1 17,18 H5 A2,2 0 0 1 3,16 Z M21,10 V14 M7,10 H13 V14 H7 Z" },
            { "Storage",   "M4,6 A2,2 0 0 1 6,4 H18 A2,2 0 0 1 20,6 V18 A2,2 0 0 1 18,20 H6 A2,2 0 0 1 4,18 Z M4,13 H20 M8,16.5 H8.1 M11.5,16.5 H11.6" },
            { "Photo",     "M4,5 A2,2 0 0 1 6,3 H18 A2,2 0 0 1 20,5 V19 A2,2 0 0 1 18,21 H6 A2,2 0 0 1 4,19 Z M9,9 A1.5,1.5 0 1 0 9,6 A1.5,1.5 0 1 0 9,9 M20,15 L15,10 L6,19" },
            { "Wifi",      "M2,8.82 C7.5,3.72 16.5,3.72 22,8.82 M5.5,12.5 C9.1,9.1 14.9,9.1 18.5,12.5 M9,16.1 C10.7,14.5 13.3,14.5 15,16.1 M12,19.5 A0.6,0.6 0 1 0 12,19.49" },
            { "Bluetooth", "M7,7 L17,17 L12,22 V2 L17,7 L7,17" },
            { "Dnd",       "M12,2 A10,10 0 1 0 12,22 A10,10 0 1 0 12,2 M8,12 H16" },
            { "Volume",    "M11,5 L6,9 H2 V15 H6 L11,19 Z M15.5,8.5 A5,5 0 0 1 15.5,15.5 M18.5,5.5 A9,9 0 0 1 18.5,18.5" },
            { "Sparkles",  "M12,3 L13.8,8.2 L19,10 L13.8,11.8 L12,17 L10.2,11.8 L5,10 L10.2,8.2 Z M18.5,16 L19.2,18 L21.2,18.7 L19.2,19.4 L18.5,21.4 L17.8,19.4 L15.8,18.7 L17.8,18 Z" },
            { "Palette",   "M12,2 A10,10 0 1 0 12,22 C13.7,22 14.5,20.8 14.5,19.7 C14.5,19.1 14.2,18.6 13.9,18.2 C13.6,17.8 13.4,17.4 13.4,16.9 C13.4,15.8 14.3,15 15.4,15 H17.5 C20,15 22,13 22,10.5 C22,5.8 17.5,2 12,2 Z M7.5,11.5 A1,1 0 1 0 7.5,9.5 A1,1 0 1 0 7.5,11.5 M10.5,7.5 A1,1 0 1 0 10.5,5.5 A1,1 0 1 0 10.5,7.5 M15,7.5 A1,1 0 1 0 15,5.5 A1,1 0 1 0 15,7.5 M17.5,11.5 A1,1 0 1 0 17.5,9.5 A1,1 0 1 0 17.5,11.5" },
            { "Link",      "M10,13 A5,5 0 0 0 17.5,13.5 L20,11 A5,5 0 0 0 13,4 L11.5,5.5 M14,11 A5,5 0 0 0 6.5,10.5 L4,13 A5,5 0 0 0 11,20 L12.5,18.5" },
            { "ArrowUp",   "M12,19 V5 M6,11 L12,5 L18,11" },
            { "ArrowDown", "M12,5 V19 M6,13 L12,19 L18,13" },
            { "Eye",       "M2,12 C4.5,7 8,5 12,5 C16,5 19.5,7 22,12 C19.5,17 16,19 12,19 C8,19 4.5,17 2,12 Z M12,15 A3,3 0 1 0 12,9 A3,3 0 1 0 12,15" },
            { "Layers",    "M12,3 L2,8 L12,13 L22,8 Z M2,13 L12,18 L22,13 M2,17.5 L12,22 L22,17.5" },
            { "Star",      "M12,2.5 L14.9,8.4 L21.4,9.3 L16.7,13.9 L17.8,20.4 L12,17.3 L6.2,20.4 L7.3,13.9 L2.6,9.3 L9.1,8.4 Z" },
            { "Github",    "M9,19 C4.5,20.4 4.5,16.5 3,16 M15,21 V17.5 C15,16.5 14.9,15.8 14.3,15.2 C17.4,14.8 20.5,13.7 20.5,8.5 C20.5,7.1 20,5.9 19.1,5 C19.4,4.2 19.5,2.9 18.9,1.7 C18.9,1.7 17.8,1.4 15.2,3.1 C13.2,2.6 10.8,2.6 8.8,3.1 C6.2,1.4 5.1,1.7 5.1,1.7 C4.5,2.9 4.6,4.2 4.9,5 C4,5.9 3.5,7.1 3.5,8.5 C3.5,13.7 6.6,14.8 9.7,15.2 C9.1,15.8 9,16.6 9,17.5 V21" },
            { "Lyrics",    "M4,6 H16 M4,11 H20 M4,16 H13 M17,14 V20 M17,14 L21,13 V18.5" }
        };

        private static readonly ConcurrentDictionary<string, Geometry> _geoCache = new ConcurrentDictionary<string, Geometry>(StringComparer.OrdinalIgnoreCase);

        private static Geometry GetCachedGeometry(string key, string data)
        {
            Geometry g;
            if (_geoCache.TryGetValue(key, out g)) return g;
            g = Geometry.Parse(data);
            if (g != null && g.CanFreeze) g.Freeze();
            _geoCache[key] = g;
            return g;
        }

        public static Path Create(string name, double size, string strokeHex, double thickness = -1)
        {
            string key = string.IsNullOrEmpty(name) ? "SyncFrame" : name;
            string data;
            if (!Paths.TryGetValue(key, out data)) { key = "SyncFrame"; data = Paths["SyncFrame"]; }
            bool isMat = CurrentIsMaterial;
            double effThick = thickness > 0 ? thickness : (isMat ? 2.2 : 1.55);

            Path p = new Path();
            p.Data = GetCachedGeometry(key, data);
            p.Width = size;
            p.Height = size;
            p.Stretch = Stretch.Uniform;
            p.Stroke = ThemeTokens.BrushOf(strokeHex);
            p.StrokeThickness = effThick;
            p.StrokeStartLineCap = PenLineCap.Round;
            p.StrokeEndLineCap = PenLineCap.Round;
            p.StrokeLineJoin = PenLineJoin.Round;
            // Material 3 Expressive uses soft tonal filled icons; Frosty Glass stays pure crystalline hairline!
            if (isMat)
            {
                p.Fill = ThemeTokens.BrushOf(SyncFrame.Core.Native.ColorMath.SetAlpha(strokeHex, "28"));
            }
            p.IsHitTestVisible = false;
            return p;
        }
    }
}
