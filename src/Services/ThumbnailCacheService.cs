using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using SyncFrame.Core.Models;

namespace SyncFrame.Services
{
    public class PhoneRecentPhotoItem
    {
        public string Path { get; set; }
        public string Name { get; set; }
        public long SizeBytes { get; set; }
        public byte[] ThumbBytes { get; set; }

        public PhoneRecentPhotoItem()
        {
            Path = "";
            Name = "";
        }
    }

    public static class ThumbnailCacheService
    {
        private static readonly object _lock = new object();
        private static readonly Dictionary<string, BitmapSource> _memCache = new Dictionary<string, BitmapSource>(StringComparer.OrdinalIgnoreCase);
        private static readonly LinkedList<string> _lruOrder = new LinkedList<string>();
        private static readonly HashSet<string> _inFlight = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private const int MaxMemEntries = 300;
        private static string _diskCacheDir = "";

        public static bool IsImageFileName(string nameOrPath)
        {
            if (string.IsNullOrWhiteSpace(nameOrPath)) return false;
            string ext = Path.GetExtension(nameOrPath).ToLowerInvariant();
            return ext == ".jpg" || ext == ".jpeg" || ext == ".png" || ext == ".webp" || ext == ".bmp" || ext == ".gif";
        }

        public static void ConfigureCacheDirectory(string appBaseDir)
        {
            try
            {
                string norm = string.IsNullOrWhiteSpace(appBaseDir) ? "." : appBaseDir.TrimEnd('\\', '/');
                string root = Path.GetDirectoryName(norm);
                if (string.IsNullOrWhiteSpace(root)) root = norm;
                string dataDir = UserDataPaths.ResolveDataDirectory(root, norm);
                string dir = SyncFrame.Core.Models.UserDataPaths.GetDefaultThumbsDir();
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                _diskCacheDir = dir;
            }
            catch { }
        }

        public static BitmapSource TryGetCached(string remotePath)
        {
            if (string.IsNullOrWhiteSpace(remotePath)) return null;
            lock (_lock)
            {
                BitmapSource bmp;
                if (_memCache.TryGetValue(remotePath, out bmp)) return bmp;
            }

            string diskFile = GetDiskPath(remotePath);
            if (!string.IsNullOrEmpty(diskFile) && File.Exists(diskFile))
            {
                try
                {
                    byte[] bytes = File.ReadAllBytes(diskFile);
                    BitmapSource bmp = DecodeFrozenThumb(bytes, 96);
                    if (bmp != null)
                    {
                        PutMemory(remotePath, bmp);
                        return bmp;
                    }
                }
                catch { }
            }
            return null;
        }

        public static BitmapSource StoreThumbnailBytes(string remotePath, byte[] imgBytes)
        {
            if (string.IsNullOrWhiteSpace(remotePath) || imgBytes == null || imgBytes.Length < 48) return null;
            BitmapSource bmp = DecodeFrozenThumb(imgBytes, 96);
            if (bmp == null) return null;

            PutMemory(remotePath, bmp);
            lock (_lock) { _inFlight.Remove(remotePath); }

            string diskFile = GetDiskPath(remotePath);
            if (!string.IsNullOrEmpty(diskFile))
            {
                try { File.WriteAllBytes(diskFile, imgBytes); } catch { }
            }
            return bmp;
        }

        public static bool MarkInFlightIfNeeded(string remotePath)
        {
            if (string.IsNullOrWhiteSpace(remotePath)) return false;
            lock (_lock)
            {
                if (_memCache.ContainsKey(remotePath) || _inFlight.Contains(remotePath)) return false;
                _inFlight.Add(remotePath);
                return true;
            }
        }

        public static void ClearInFlight()
        {
            lock (_lock) { _inFlight.Clear(); }
        }

        public static BitmapSource DecodeFrozenThumb(byte[] bytes, int decodeWidth = 96)
        {
            if (bytes == null || bytes.Length < 48) return null;
            try
            {
                using (MemoryStream ms = new MemoryStream(bytes))
                {
                    BitmapImage bi = new BitmapImage();
                    bi.BeginInit();
                    bi.CacheOption = BitmapCacheOption.OnLoad;
                    bi.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
                    if (decodeWidth > 0) bi.DecodePixelWidth = decodeWidth;
                    bi.StreamSource = ms;
                    bi.EndInit();

                    int w = bi.PixelWidth;
                    int h = bi.PixelHeight;
                    if (w <= 0 || h <= 0) return null;
                    FormatConvertedBitmap bgra = new FormatConvertedBitmap(bi, PixelFormats.Pbgra32, null, 0);
                    int stride = w * 4;
                    byte[] pix = new byte[stride * h];
                    bgra.CopyPixels(pix, stride, 0);
                    BitmapSource pure = BitmapSource.Create(w, h, 96, 96, PixelFormats.Pbgra32, null, pix, stride);
                    pure.Freeze();
                    return pure;
                }
            }
            catch
            {
                return null;
            }
        }

        private static void PutMemory(string key, BitmapSource bmp)
        {
            lock (_lock)
            {
                if (_memCache.ContainsKey(key))
                {
                    _memCache[key] = bmp;
                    return;
                }
                _memCache[key] = bmp;
                _lruOrder.AddLast(key);
                while (_lruOrder.Count > MaxMemEntries)
                {
                    string oldest = _lruOrder.First.Value;
                    _lruOrder.RemoveFirst();
                    _memCache.Remove(oldest);
                }
            }
        }

        private static string GetDiskPath(string remotePath)
        {
            if (string.IsNullOrEmpty(_diskCacheDir)) return "";
            try
            {
                using (SHA256 sha = SHA256.Create())
                {
                    byte[] h = sha.ComputeHash(Encoding.UTF8.GetBytes(remotePath.ToLowerInvariant()));
                    StringBuilder sb = new StringBuilder(32);
                    for (int i = 0; i < 16; i++) sb.Append(h[i].ToString("x2"));
                    return Path.Combine(_diskCacheDir, sb.ToString() + ".thumb");
                }
            }
            catch { return ""; }
        }
    }
}
