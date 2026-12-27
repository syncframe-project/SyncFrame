using System.Text.Json;

namespace SyncFrame.Core;

public sealed record SuperHubItem(string Id, string Kind, string Title, string Payload, string Source, DateTime AddedUtc);

public sealed class SuperHubStore
{
    private readonly Lock _lock = new();
    private readonly List<SuperHubItem> _items = [];
    public event Action? Changed;

    public int Count { get { lock (_lock) return _items.Count; } }

    public IReadOnlyList<SuperHubItem> GetAll() { lock (_lock) return [.. _items]; }

    public SuperHubItem Add(string kind, string title, string payload, string source = "PC")
    {
        var item = new SuperHubItem(Guid.NewGuid().ToString("N")[..8], kind, title, payload, source, DateTime.UtcNow);
        lock (_lock)
        {
            _items.RemoveAll(x => string.Equals(x.Payload, payload, StringComparison.OrdinalIgnoreCase));
            _items.Insert(0, item);
            while (_items.Count > 24) _items.RemoveAt(_items.Count - 1);
        }
        Changed?.Invoke();
        return item;
    }

    public bool Remove(string id)
    {
        bool ok;
        lock (_lock) ok = _items.RemoveAll(x => x.Id == id) > 0;
        if (ok) Changed?.Invoke();
        return ok;
    }

    public void Clear()
    {
        lock (_lock) _items.Clear();
        Changed?.Invoke();
    }
}

public sealed record WidgetPluginLink(string Label, string Url);
public sealed record WidgetPluginManifest(string Id, string Title, string Description, string AccentHex, IReadOnlyList<WidgetPluginLink> Links);

public static class WidgetPluginLoader
{
    public static bool IsSafeWebUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url)) return false;
        return Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri) &&
               (uri.Scheme.Equals("https", StringComparison.OrdinalIgnoreCase) ||
                uri.Scheme.Equals("http", StringComparison.OrdinalIgnoreCase));
    }

    public static WidgetPluginManifest? TryParseJson(string json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            string id = root.TryGetProperty("id", out var idEl) ? (idEl.GetString() ?? "") : "";
            string title = root.TryGetProperty("title", out var tEl) ? (tEl.GetString() ?? "") : "";
            if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(title)) return null;
            string desc = root.TryGetProperty("description", out var dEl) ? (dEl.GetString() ?? "") : "";
            string accent = root.TryGetProperty("accent", out var aEl) ? (aEl.GetString() ?? "#38BDF8") : "#38BDF8";

            var links = new List<WidgetPluginLink>();
            if (root.TryGetProperty("links", out var arr) && arr.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in arr.EnumerateArray())
                {
                    string lbl = item.TryGetProperty("label", out var lEl) ? (lEl.GetString() ?? "") : "";
                    string url = item.TryGetProperty("url", out var uEl) ? (uEl.GetString() ?? "") : "";
                    if (!string.IsNullOrWhiteSpace(lbl) && IsSafeWebUrl(url))
                        links.Add(new WidgetPluginLink(lbl, url));
                }
            }
            return new WidgetPluginManifest(id, title, desc, accent, links);
        }
        catch { return null; }
    }
}
