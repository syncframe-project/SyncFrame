using System.Buffers.Binary;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace SyncFrame.Core;

public sealed record AudioTrackMetadata(
    string Path,
    string Title,
    string Artist,
    string Album,
    string FolderName,
    int SampleRateHz,
    int BitsPerSample,
    int BitrateKbps,
    string FormatLabel,
    string EmbeddedLyrics,
    byte[]? CoverBytes);

/// <summary>
/// Pure .NET 10 Binary Lossless Audio Tag Reader (FLAC STREAMINFO / Vorbis Comments / Picture + MP3 ID3v2)
/// + Phone MediaStore Library Indexer &amp; Online Artwork/Lyrics Resolver (Deezer / iTunes / LRCLIB).
/// </summary>
public static class AudioTagReader
{
    public static AudioTrackMetadata ReadFlacMetadata(string filePath)
    {
        string fallbackTitle = Path.GetFileNameWithoutExtension(filePath);
        string folder = Path.GetFileName(Path.GetDirectoryName(filePath) ?? "") ?? "Music";
        int sr = 0, bps = 0, kbps = 0;
        string title = fallbackTitle, artist = "", album = "";
        var lyricsList = new List<string>();
        byte[]? cover = null;

        try
        {
            using var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read);
            byte[] magic = new byte[4];
            if (fs.Read(magic, 0, 4) != 4 || Encoding.ASCII.GetString(magic) != "fLaC")
                return new AudioTrackMetadata(filePath, title, artist, album, folder, 0, 0, 0, Path.GetExtension(filePath).TrimStart('.').ToUpperInvariant(), "", null);

            bool lastBlock = false;
            byte[] hdr = new byte[4];
            while (!lastBlock && fs.Read(hdr, 0, 4) == 4)
            {
                lastBlock = (hdr[0] & 0x80) != 0;
                int blockType = hdr[0] & 0x7F;
                int blockLen = (hdr[1] << 16) | (hdr[2] << 8) | hdr[3];
                if (blockLen <= 0 || blockLen > 16 * 1024 * 1024) break;

                if (blockType == 0 && blockLen >= 34) // STREAMINFO
                {
                    byte[] si = new byte[blockLen];
                    if (fs.Read(si, 0, blockLen) != blockLen) break;
                    sr = (si[10] << 12) | (si[11] << 4) | ((si[12] & 0xF0) >> 4);
                    bps = (((si[12] & 0x01) << 4) | ((si[13] & 0xF0) >> 4)) + 1;
                    long totalSamples = ((long)(si[13] & 0x0F) << 32) | ((long)si[14] << 24) | ((long)si[15] << 16) | ((long)si[16] << 8) | si[17];
                    if (sr > 0 && totalSamples > 0)
                    {
                        double durSec = totalSamples / (double)sr;
                        if (durSec > 0.5) kbps = (int)Math.Round((fs.Length * 8.0) / (durSec * 1000.0));
                    }
                }
                else if (blockType == 4 && blockLen <= 2 * 1024 * 1024) // VORBIS_COMMENT
                {
                    byte[] vc = new byte[blockLen];
                    if (fs.Read(vc, 0, blockLen) != blockLen) break;
                    int pos = 0;
                    if (pos + 4 <= vc.Length)
                    {
                        int vLen = BinaryPrimitives.ReadInt32LittleEndian(vc.AsSpan(pos, 4));
                        pos += 4 + Math.Max(0, vLen);
                    }
                    if (pos + 4 <= vc.Length)
                    {
                        int count = BinaryPrimitives.ReadInt32LittleEndian(vc.AsSpan(pos, 4));
                        pos += 4;
                        for (int i = 0; i < count && pos + 4 <= vc.Length; i++)
                        {
                            int len = BinaryPrimitives.ReadInt32LittleEndian(vc.AsSpan(pos, 4));
                            pos += 4;
                            if (len <= 0 || pos + len > vc.Length) break;
                            string kv = Encoding.UTF8.GetString(vc, pos, len);
                            pos += len;
                            int eq = kv.IndexOf('=');
                            if (eq <= 0) continue;
                            string k = kv[..eq].ToUpperInvariant();
                            string v = kv[(eq + 1)..].Trim();
                            if (k == "TITLE" && !string.IsNullOrEmpty(v)) title = v;
                            else if (k == "ARTIST" && !string.IsNullOrEmpty(v)) artist = v;
                            else if (k == "ALBUM" && !string.IsNullOrEmpty(v)) album = v;
                            else if (k is "LYRICS" or "UNSYNCEDLYRICS" or "SYLT") lyricsList.Add(v);
                        }
                    }
                }
                else if (blockType == 6 && cover is null && blockLen <= 8 * 1024 * 1024) // PICTURE
                {
                    byte[] pic = new byte[blockLen];
                    if (fs.Read(pic, 0, blockLen) != blockLen) break;
                    int pos = 4; // skip picture type
                    if (pos + 4 <= pic.Length) { int mLen = BinaryPrimitives.ReadInt32BigEndian(pic.AsSpan(pos, 4)); pos += 4 + Math.Max(0, mLen); }
                    if (pos + 4 <= pic.Length) { int dLen = BinaryPrimitives.ReadInt32BigEndian(pic.AsSpan(pos, 4)); pos += 4 + Math.Max(0, dLen); }
                    pos += 16; // width, height, depth, colors
                    if (pos + 4 <= pic.Length)
                    {
                        int imgLen = BinaryPrimitives.ReadInt32BigEndian(pic.AsSpan(pos, 4));
                        pos += 4;
                        if (imgLen > 32 && pos + imgLen <= pic.Length) cover = pic[pos..(pos + imgLen)];
                    }
                }
                else
                {
                    fs.Seek(blockLen, SeekOrigin.Current);
                }
            }
        }
        catch { }

        string fmt = sr >= 48000 || bps >= 24 ? $"FLAC {sr / 1000.0:F1}kHz/{bps}-bit" : "FLAC LOSSLESS";
        return new AudioTrackMetadata(filePath, title, artist, album, folder, sr, bps, kbps, fmt, string.Join("\n", lyricsList), cover);
    }
}

public sealed class OnlineMediaMetaService
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(5) };
    private DateTime _circuitOpenUntilUtc = DateTime.MinValue;

    public static string CleanTrackTitle(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "";
        string s = Regex.Replace(raw, @"\s*[\(\[]\s*(?:official\s+(?:music\s+)?video|lyric\s+video|audio|hd|4k|hq|remastered)[^\)\]]*[\)\]]", "", RegexOptions.IgnoreCase);
        return s.Trim();
    }

    public static string? ParseDeezerCoverXl(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.TryGetProperty("data", out var arr) && arr.ValueKind == JsonValueKind.Array && arr.GetArrayLength() > 0)
            {
                var first = arr[0];
                if (first.TryGetProperty("album", out var alb) && alb.TryGetProperty("cover_xl", out var cx))
                    return cx.GetString();
            }
        }
        catch { }
        return null;
    }

    public static string? ParseLrcLibSyncedLyrics(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind == JsonValueKind.Array && doc.RootElement.GetArrayLength() > 0)
            {
                foreach (var item in doc.RootElement.EnumerateArray())
                {
                    if (item.TryGetProperty("syncedLyrics", out var sl) && sl.ValueKind == JsonValueKind.String)
                    {
                        string? s = sl.GetString();
                        if (!string.IsNullOrWhiteSpace(s)) return s;
                    }
                }
            }
        }
        catch { }
        return null;
    }

    public async Task<string?> FetchSyncedLyricsOnlineAsync(string artist, string title, CancellationToken ct = default)
    {
        if (DateTime.UtcNow < _circuitOpenUntilUtc) return null;
        try
        {
            string q = Uri.EscapeDataString($"{artist} {CleanTrackTitle(title)}".Trim());
            string json = await Http.GetStringAsync($"https://lrclib.net/api/search?q={q}", ct);
            return ParseLrcLibSyncedLyrics(json);
        }
        catch
        {
            _circuitOpenUntilUtc = DateTime.UtcNow.AddSeconds(30);
            return null;
        }
    }
}
