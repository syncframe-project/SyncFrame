using System;
using System.Collections.Generic;
using System.IO;
using System.Web.Script.Serialization;
using SyncFrame.Core.Models;

namespace SyncFrame.Services
{
    public class WidgetPluginLinkItem
    {
        public string Label { get; set; }
        public string Url { get; set; }

        public WidgetPluginLinkItem()
        {
            Label = "";
            Url = "";
        }
    }

    public class WidgetPluginDefinition
    {
        public string Id { get; set; }
        public string Title { get; set; }
        public string Subtitle { get; set; }
        public string Icon { get; set; }
        public double Width { get; set; }
        public string SourcePath { get; set; }
        public List<WidgetPluginLinkItem> Items { get; set; }

        public WidgetPluginDefinition()
        {
            Id = "";
            Title = "Custom Widget";
            Subtitle = "JSON Plugin";
            Icon = "Sparkles";
            Width = 256.0;
            SourcePath = "";
            Items = new List<WidgetPluginLinkItem>();
        }
    }

    /// <summary>
    /// Phase 4 Extensible Community Widget Plugin Loader:
    /// Safely loads declarative JSON widget plugins from both user data (`%LocalAppData%\SyncFrame\plugins\widgets`)
    /// and bundled `app\plugins\widgets`, enforcing strict http/https URL sanitization (zero arbitrary code execution).
    /// </summary>
    public static class WidgetPluginService
    {
        public static string GetUserPluginsDirectory(string appBaseDir)
        {
            string normBase = string.IsNullOrWhiteSpace(appBaseDir) ? "." : appBaseDir.TrimEnd('\\', '/');
            string installRoot = Path.GetDirectoryName(normBase);
            if (string.IsNullOrWhiteSpace(installRoot)) installRoot = normBase;
            string dataDir = UserDataPaths.ResolveDataDirectory(installRoot, normBase);
            string dir = Path.Combine(Path.Combine(dataDir, "plugins"), "widgets");
            try { if (!Directory.Exists(dir)) Directory.CreateDirectory(dir); } catch { }
            return dir;
        }

        public static bool IsSafeExternalUrl(string url)
        {
            if (string.IsNullOrWhiteSpace(url)) return false;
            string u = url.Trim();
            return u.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ||
                   u.StartsWith("http://", StringComparison.OrdinalIgnoreCase);
        }

        public static WidgetPluginDefinition ParsePluginJson(string json, string sourcePath = "")
        {
            if (string.IsNullOrWhiteSpace(json)) return null;
            try
            {
                JavaScriptSerializer ser = new JavaScriptSerializer();
                Dictionary<string, object> obj = ser.DeserializeObject(json) as Dictionary<string, object>;
                if (obj == null) return null;

                string id = obj.ContainsKey("id") ? (Convert.ToString(obj["id"]) ?? "").Trim() : "";
                string title = obj.ContainsKey("title") ? (Convert.ToString(obj["title"]) ?? "").Trim() : "";
                if (string.IsNullOrEmpty(id) || string.IsNullOrEmpty(title)) return null;

                string sub = obj.ContainsKey("subtitle") ? (Convert.ToString(obj["subtitle"]) ?? "").Trim() : "Plugin Widget";
                string icon = obj.ContainsKey("icon") ? (Convert.ToString(obj["icon"]) ?? "Sparkles").Trim() : "Sparkles";
                double width = 256.0;
                if (obj.ContainsKey("width"))
                {
                    try { width = Math.Max(180.0, Math.Min(360.0, Convert.ToDouble(obj["width"]))); } catch { }
                }

                WidgetPluginDefinition def = new WidgetPluginDefinition
                {
                    Id = id,
                    Title = title,
                    Subtitle = sub,
                    Icon = string.IsNullOrEmpty(icon) ? "Sparkles" : icon,
                    Width = width,
                    SourcePath = sourcePath ?? ""
                };

                object[] arr = obj.ContainsKey("items") ? (obj["items"] as object[]) : null;
                if (arr != null)
                {
                    for (int i = 0; i < arr.Length && def.Items.Count < 6; i++)
                    {
                        Dictionary<string, object> it = arr[i] as Dictionary<string, object>;
                        if (it == null) continue;
                        string lbl = it.ContainsKey("label") ? (Convert.ToString(it["label"]) ?? "").Trim() : "";
                        string url = it.ContainsKey("url") ? (Convert.ToString(it["url"]) ?? "").Trim() : "";
                        if (!string.IsNullOrEmpty(lbl) && (string.IsNullOrEmpty(url) || IsSafeExternalUrl(url)))
                        {
                            def.Items.Add(new WidgetPluginLinkItem { Label = lbl, Url = url });
                        }
                    }
                }
                return def;
            }
            catch
            {
                return null;
            }
        }

        public static List<WidgetPluginDefinition> LoadAllPlugins(string appBaseDir)
        {
            List<WidgetPluginDefinition> list = new List<WidgetPluginDefinition>();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            List<string> dirs = new List<string>();
            dirs.Add(GetUserPluginsDirectory(appBaseDir));
            if (!string.IsNullOrWhiteSpace(appBaseDir))
            {
                string bundled = Path.Combine(Path.Combine(appBaseDir, "plugins"), "widgets");
                if (Directory.Exists(bundled)) dirs.Add(bundled);
            }

            for (int d = 0; d < dirs.Count; d++)
            {
                if (!Directory.Exists(dirs[d])) continue;
                try
                {
                    string[] files = Directory.GetFiles(dirs[d], "*.json");
                    for (int i = 0; i < files.Length && list.Count < 16; i++)
                    {
                        try
                        {
                            string raw = File.ReadAllText(files[i]);
                            WidgetPluginDefinition def = ParsePluginJson(raw, files[i]);
                            if (def != null && seen.Add(def.Id))
                            {
                                list.Add(def);
                            }
                        }
                        catch { }
                    }
                }
                catch { }
            }
            return list;
        }
    }
}
