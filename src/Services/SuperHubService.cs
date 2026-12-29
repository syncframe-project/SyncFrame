using System;
using System.Collections.Generic;
using System.IO;

namespace SyncFrame.Services
{
    public class SuperHubItem
    {
        public string Id { get; set; }
        public string Kind { get; set; }    // "Text" | "Link" | "File"
        public string Title { get; set; }
        public string Content { get; set; } // Text, URL, or Local File Path
        public string Source { get; set; }  // "PC" | "Phone"
        public DateTime AddedUtc { get; set; }

        public SuperHubItem()
        {
            Id = Guid.NewGuid().ToString("N").Substring(0, 8);
            Kind = "Text";
            Title = "";
            Content = "";
            Source = "PC";
            AddedUtc = DateTime.UtcNow;
        }
    }

    public static class SuperHubService
    {
        private static readonly object _lock = new object();
        private static readonly List<SuperHubItem> _items = new List<SuperHubItem>();
        public const int MaxItems = 16;

        public static event Action ItemsChanged;

        public static List<SuperHubItem> GetSnapshot()
        {
            lock (_lock) { return new List<SuperHubItem>(_items); }
        }

        public static int Count
        {
            get { lock (_lock) { return _items.Count; } }
        }

        public static SuperHubItem AddTextOrLink(string text, string source = "PC")
        {
            if (string.IsNullOrWhiteSpace(text)) return null;
            string trimmed = text.Trim();
            bool isUrl = trimmed.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                         trimmed.StartsWith("https://", StringComparison.OrdinalIgnoreCase);
            string title = trimmed.Length > 48 ? (trimmed.Substring(0, 48) + "...") : trimmed;
            SuperHubItem item = new SuperHubItem
            {
                Kind = isUrl ? "Link" : "Text",
                Title = title,
                Content = trimmed,
                Source = string.IsNullOrEmpty(source) ? "PC" : source
            };
            InsertUnique(item);
            return item;
        }

        public static SuperHubItem AddFile(string filePath, string source = "PC")
        {
            if (string.IsNullOrWhiteSpace(filePath)) return null;
            string name = Path.GetFileName(filePath);
            SuperHubItem item = new SuperHubItem
            {
                Kind = "File",
                Title = string.IsNullOrEmpty(name) ? filePath : name,
                Content = filePath,
                Source = string.IsNullOrEmpty(source) ? "PC" : source
            };
            InsertUnique(item);
            return item;
        }

        private static void InsertUnique(SuperHubItem item)
        {
            lock (_lock)
            {
                _items.RemoveAll(delegate(SuperHubItem x)
                {
                    return string.Equals(x.Kind, item.Kind, StringComparison.OrdinalIgnoreCase) &&
                           string.Equals(x.Content, item.Content, StringComparison.Ordinal);
                });
                _items.Insert(0, item);
                while (_items.Count > MaxItems) _items.RemoveAt(_items.Count - 1);
            }
            RaiseChanged();
        }

        public static bool RemoveById(string id)
        {
            if (string.IsNullOrWhiteSpace(id)) return false;
            bool removed;
            lock (_lock)
            {
                removed = _items.RemoveAll(delegate(SuperHubItem x) { return string.Equals(x.Id, id, StringComparison.OrdinalIgnoreCase); }) > 0;
            }
            if (removed) RaiseChanged();
            return removed;
        }

        public static void ClearAll()
        {
            lock (_lock) { _items.Clear(); }
            RaiseChanged();
        }

        private static void RaiseChanged()
        {
            Action h = ItemsChanged;
            if (h != null) { try { h(); } catch { } }
        }
    }
}
