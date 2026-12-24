using System;
using System.IO;
using System.Text;
using SyncFrame.Core.Native;

namespace SyncFrame.Audio
{
    public static class AudioTagReader
    {
        public static AudioTagMetadata ReadFromFile(string localPath, long fallbackDurationMs = 0)
        {
            AudioTagMetadata meta = new AudioTagMetadata();
            if (string.IsNullOrEmpty(localPath) || !File.Exists(localPath)) return meta;
            try
            {
                long fileLen = new FileInfo(localPath).Length;
                using (FileStream fs = File.OpenRead(localPath))
                {
                    ParseStream(fs, fileLen, fallbackDurationMs, meta);
                }
            }
            catch { }
            return meta;
        }

        public static AudioTagMetadata ReadFromBytes(byte[] headerBytes, long totalFileBytes = 0, long fallbackDurationMs = 0)
        {
            AudioTagMetadata meta = new AudioTagMetadata();
            if (headerBytes == null || headerBytes.Length < 16) return meta;
            try
            {
                using (MemoryStream ms = new MemoryStream(headerBytes))
                {
                    ParseStream(ms, totalFileBytes > 0 ? totalFileBytes : headerBytes.Length, fallbackDurationMs, meta);
                }
            }
            catch { }
            return meta;
        }

        private static void ParseStream(Stream s, long totalFileBytes, long fallbackDurationMs, AudioTagMetadata meta)
        {
            byte[] magic = new byte[4];
            if (s.Read(magic, 0, 4) < 4) return;
            if (magic[0] == 'f' && magic[1] == 'L' && magic[2] == 'a' && magic[3] == 'C')
            {
                ReadFlacMetadata(s, totalFileBytes, meta);
            }
            else if (magic[0] == 'I' && magic[1] == 'D' && magic[2] == '3')
            {
                s.Seek(0, SeekOrigin.Begin);
                ReadId3v2Metadata(s, totalFileBytes, meta);
            }
            else
            {
                // Check MP4/M4A container (`ftyp` at offset 4) for embedded `covr` art & `©lyr` lyrics!
                byte[] probe8 = new byte[8];
                s.Seek(0, SeekOrigin.Begin);
                if (s.Read(probe8, 0, 8) == 8 && probe8[4] == 'f' && probe8[5] == 't' && probe8[6] == 'y' && probe8[7] == 'p')
                {
                    s.Seek(0, SeekOrigin.Begin);
                    ReadMp4Metadata(s, meta);
                }
                else
                {
                    s.Seek(0, SeekOrigin.Begin);
                    TryReadMp3FrameHeader(s, meta);
                }
            }

            if (meta.DurationSec <= 0.1 && fallbackDurationMs > 1000) meta.DurationSec = fallbackDurationMs / 1000.0;
            if (meta.BitrateKbps <= 0 && totalFileBytes > 4096 && meta.DurationSec > 1.0)
            {
                meta.BitrateKbps = (int)Math.Round((totalFileBytes * 8.0) / (meta.DurationSec * 1000.0));
            }
            if (meta.CoverBytes != null && meta.CoverBytes.Length > 256)
            {
                meta.DominantAccentHex = ExtractDominantAccentHex(meta.CoverBytes);
            }
        }

        private static void ReadFlacMetadata(Stream s, long totalFileBytes, AudioTagMetadata meta)
        {
            byte[] hdr = new byte[4];
            int guard = 0;
            while (guard++ < 40 && s.Read(hdr, 0, 4) == 4)
            {
                bool isLast = (hdr[0] & 0x80) != 0;
                int bType = hdr[0] & 0x7F;
                int bLen = (hdr[1] << 16) | (hdr[2] << 8) | hdr[3];
                if (bLen < 0 || bLen > 16 * 1024 * 1024) break;
                long nextPos = s.Position + bLen;
                if (nextPos > s.Length) break;

                if (bType == 0 && bLen >= 34) // STREAMINFO: exact sample rate, bit depth, total samples -> bitrate!
                {
                    byte[] d = ReadBytesExact(s, 34);
                    if (d != null && d.Length >= 18)
                    {
                        int sampleRate = (d[10] << 12) | (d[11] << 4) | ((d[12] >> 4) & 0x0F);
                        int bitDepth = (((d[12] & 0x01) << 4) | ((d[13] >> 4) & 0x0F)) + 1;
                        long totalSamples = ((long)(d[13] & 0x0F) << 32) | ((long)d[14] << 24) | ((long)d[15] << 16) | ((long)d[16] << 8) | d[17];
                        if (sampleRate >= 8000 && sampleRate <= 384000) meta.SampleRateHz = sampleRate;
                        if (bitDepth >= 8 && bitDepth <= 32) meta.BitDepth = bitDepth;
                        if (sampleRate > 0 && totalSamples > 0)
                        {
                            meta.DurationSec = (double)totalSamples / (double)sampleRate;
                            if (totalFileBytes > 4096 && meta.DurationSec > 1.0)
                            {
                                meta.BitrateKbps = (int)Math.Round((totalFileBytes * 8.0) / (meta.DurationSec * 1000.0));
                            }
                        }
                    }
                }
                else if (bType == 4 && bLen < 1024 * 1024) // VORBIS_COMMENT
                {
                    byte[] data = ReadBytesExact(s, bLen);
                    if (data != null && data.Length >= 8) ParseVorbisComments(data, meta);
                }
                else if (bType == 6 && meta.CoverBytes == null && bLen < 12 * 1024 * 1024) // PICTURE
                {
                    byte[] data = ReadBytesExact(s, bLen);
                    if (data != null && data.Length > 32) ParseFlacPicture(data, meta);
                }

                s.Seek(nextPos, SeekOrigin.Begin);
                if (isLast) break;
            }
        }

        private static void ParseVorbisComments(byte[] d, AudioTagMetadata meta)
        {
            int off = 0;
            if (off + 4 > d.Length) return;
            int vendLen = BitConverter.ToInt32(d, off); off += 4 + Math.Max(0, vendLen);
            if (off + 4 > d.Length) return;
            int count = BitConverter.ToInt32(d, off); off += 4;
            for (int i = 0; i < count && off + 4 <= d.Length; i++)
            {
                int clen = BitConverter.ToInt32(d, off); off += 4;
                if (clen <= 0 || off + clen > d.Length) break;
                string entry = Encoding.UTF8.GetString(d, off, clen);
                off += clen;
                int eq = entry.IndexOf('=');
                if (eq <= 0) continue;
                string k = entry.Substring(0, eq).Trim().ToUpperInvariant();
                string v = entry.Substring(eq + 1).Trim();
                if (k == "TITLE" && string.IsNullOrEmpty(meta.Title)) meta.Title = v;
                else if (k == "ARTIST" && string.IsNullOrEmpty(meta.Artist)) meta.Artist = v;
                else if (k == "ALBUM" && string.IsNullOrEmpty(meta.Album)) meta.Album = v;
                else if ((k == "LYRICS" || k == "SYNCEDLYRICS" || k == "UNSYNCEDLYRICS" || k == "LYRIC" || k == "TRANSLATION") && !string.IsNullOrWhiteSpace(v))
                {
                    AppendLyrics(meta, v);
                }
            }
        }

        private static int ReadBE32(byte[] d, int off)
        {
            return (d[off] << 24) | (d[off + 1] << 16) | (d[off + 2] << 8) | d[off + 3];
        }

        private static void ParseFlacPicture(byte[] d, AudioTagMetadata meta)
        {
            int off = 4; // skip picture type
            if (off + 4 > d.Length) return;
            int mimeLen = ReadBE32(d, off); off += 4 + Math.Max(0, mimeLen);
            if (off + 4 > d.Length) return;
            int descLen = ReadBE32(d, off); off += 4 + Math.Max(0, descLen);
            off += 16; // width, height, depth, indexed colors
            if (off + 4 > d.Length) return;
            int picLen = ReadBE32(d, off); off += 4;
            if (picLen > 256 && off + picLen <= d.Length)
            {
                meta.CoverBytes = new byte[picLen];
                Buffer.BlockCopy(d, off, meta.CoverBytes, 0, picLen);
            }
        }

        private static void ReadId3v2Metadata(Stream s, long totalFileBytes, AudioTagMetadata meta)
        {
            byte[] hdr = new byte[10];
            if (s.Read(hdr, 0, 10) < 10) return;
            int verMajor = hdr[3];
            int tagSize = ((hdr[6] & 0x7F) << 21) | ((hdr[7] & 0x7F) << 14) | ((hdr[8] & 0x7F) << 7) | (hdr[9] & 0x7F);
            long tagEnd = Math.Min(s.Length, 10L + tagSize);

            byte[] fHdr = new byte[10];
            int guard = 0;
            while (guard++ < 140 && s.Position + 10 <= tagEnd)
            {
                if (s.Read(fHdr, 0, 10) < 10) break;
                if (fHdr[0] == 0) break;
                string fid = Encoding.ASCII.GetString(fHdr, 0, 4);
                int fSize = (verMajor >= 4)
                    ? (((fHdr[4] & 0x7F) << 21) | ((fHdr[5] & 0x7F) << 14) | ((fHdr[6] & 0x7F) << 7) | (fHdr[7] & 0x7F))
                    : ReadBE32(fHdr, 4);
                if (fSize <= 0 || s.Position + fSize > tagEnd) break;
                long nextPos = s.Position + fSize;

                if ((fid == "TIT2" || fid == "TPE1" || fid == "TALB") && fSize < 65536)
                {
                    byte[] d = ReadBytesExact(s, fSize);
                    if (d != null && d.Length > 1)
                    {
                        string val = DecodeId3Text(d, 0);
                        if (fid == "TIT2" && string.IsNullOrEmpty(meta.Title)) meta.Title = val;
                        else if (fid == "TPE1" && string.IsNullOrEmpty(meta.Artist)) meta.Artist = val;
                        else if (fid == "TALB" && string.IsNullOrEmpty(meta.Album)) meta.Album = val;
                    }
                }
                else if (fid == "USLT" && fSize > 6 && fSize < 512 * 1024)
                {
                    byte[] d = ReadBytesExact(s, fSize);
                    if (d != null && d.Length > 5)
                    {
                        int enc = d[0];
                        int pos = 4; // encoding(1) + lang(3)
                        if (enc == 1 || enc == 2)
                        {
                            while (pos + 1 < d.Length && !(d[pos] == 0 && d[pos + 1] == 0)) pos += 2;
                            pos += 2;
                        }
                        else
                        {
                            while (pos < d.Length && d[pos] != 0) pos++;
                            pos++;
                        }
                        if (pos < d.Length)
                        {
                            string lyr = DecodeId3Payload(enc, d, pos, d.Length - pos);
                            if (!string.IsNullOrWhiteSpace(lyr)) AppendLyrics(meta, lyr);
                        }
                    }
                }
                else if (fid == "APIC" && meta.CoverBytes == null && fSize < 12 * 1024 * 1024)
                {
                    byte[] d = ReadBytesExact(s, fSize);
                    if (d != null && d.Length > 16)
                    {
                        int enc = d[0];
                        int pos = 1;
                        while (pos < d.Length && d[pos] != 0) pos++;
                        pos += 2; // null + picture type
                        if (enc == 1 || enc == 2)
                        {
                            while (pos + 1 < d.Length && !(d[pos] == 0 && d[pos + 1] == 0)) pos += 2;
                            pos += 2;
                        }
                        else
                        {
                            while (pos < d.Length && d[pos] != 0) pos++;
                            pos++;
                        }
                        if (pos < d.Length - 128)
                        {
                            int len = d.Length - pos;
                            meta.CoverBytes = new byte[len];
                            Buffer.BlockCopy(d, pos, meta.CoverBytes, 0, len);
                        }
                    }
                }
                s.Seek(nextPos, SeekOrigin.Begin);
            }

            if (tagEnd < s.Length)
            {
                s.Seek(tagEnd, SeekOrigin.Begin);
                TryReadMp3FrameHeader(s, meta);
            }
        }

        private static void AppendLyrics(AudioTagMetadata meta, string snippet)
        {
            if (meta == null || string.IsNullOrWhiteSpace(snippet)) return;
            string s = snippet.Trim();
            if (string.IsNullOrEmpty(meta.EmbeddedLyrics)) { meta.EmbeddedLyrics = s; return; }
            if (meta.EmbeddedLyrics.IndexOf(s, StringComparison.Ordinal) >= 0) return;
            meta.EmbeddedLyrics = meta.EmbeddedLyrics + "\n" + s;
        }

        private static void ReadMp4Metadata(Stream s, AudioTagMetadata meta)
        {
            try
            {
                int scanLen = (int)Math.Min(s.Length, 3 * 1024 * 1024);
                byte[] buf = new byte[scanLen];
                int n = s.Read(buf, 0, scanLen);
                if (n < 32) return;
                for (int i = 0; i < n - 24; i++)
                {
                    // `covr` atom -> nested `data` atom (16 bytes header after `covr` + 4-byte size)
                    if (meta.CoverBytes == null && buf[i] == 'c' && buf[i + 1] == 'o' && buf[i + 2] == 'v' && buf[i + 3] == 'r')
                    {
                        int dPos = i + 4;
                        if (dPos + 16 < n && buf[dPos + 4] == 'd' && buf[dPos + 5] == 'a' && buf[dPos + 6] == 't' && buf[dPos + 7] == 'a')
                        {
                            int dataLen = ReadBE32(buf, dPos);
                            int imgLen = dataLen - 16;
                            if (imgLen > 256 && dPos + 16 + imgLen <= n)
                            {
                                meta.CoverBytes = new byte[imgLen];
                                Buffer.BlockCopy(buf, dPos + 16, meta.CoverBytes, 0, imgLen);
                            }
                        }
                    }
                    // `©lyr` atom (0xA9 'l' 'y' 'r') -> nested `data` atom
                    else if (buf[i] == 0xA9 && buf[i + 1] == 'l' && buf[i + 2] == 'y' && buf[i + 3] == 'r')
                    {
                        int dPos = i + 4;
                        if (dPos + 16 < n && buf[dPos + 4] == 'd' && buf[dPos + 5] == 'a' && buf[dPos + 6] == 't' && buf[dPos + 7] == 'a')
                        {
                            int dataLen = ReadBE32(buf, dPos);
                            int txtLen = dataLen - 16;
                            if (txtLen > 4 && txtLen < 512 * 1024 && dPos + 16 + txtLen <= n)
                            {
                                string lyr = Encoding.UTF8.GetString(buf, dPos + 16, txtLen);
                                AppendLyrics(meta, lyr);
                            }
                        }
                    }
                }
            }
            catch { }
        }

        private static void TryReadMp3FrameHeader(Stream s, AudioTagMetadata meta)
        {
            byte[] buf = new byte[Math.Min(4096, (int)Math.Max(0, s.Length - s.Position))];
            if (buf.Length < 4) return;
            int n = s.Read(buf, 0, buf.Length);
            int[] brMpeg1L3 = new int[] { 0, 32, 40, 48, 56, 64, 80, 96, 112, 128, 160, 192, 224, 256, 320, 0 };
            int[] srMpeg1 = new int[] { 44100, 48000, 32000, 0 };
            for (int i = 0; i < n - 3; i++)
            {
                if (buf[i] == 0xFF && (buf[i + 1] & 0xE0) == 0xE0)
                {
                    int ver = (buf[i + 1] >> 3) & 0x03; // 3 = MPEG1
                    int layer = (buf[i + 1] >> 1) & 0x03; // 1 = Layer III
                    int brIdx = (buf[i + 2] >> 4) & 0x0F;
                    int srIdx = (buf[i + 2] >> 2) & 0x03;
                    if (ver == 3 && layer == 1 && brIdx > 0 && brIdx < 15 && srIdx < 3)
                    {
                        if (meta.BitrateKbps <= 0) meta.BitrateKbps = brMpeg1L3[brIdx];
                        if (meta.SampleRateHz <= 0) meta.SampleRateHz = srMpeg1[srIdx];
                        break;
                    }
                }
            }
        }

        private static string DecodeId3Text(byte[] d, int offset)
        {
            return DecodeId3Payload(d[offset], d, offset + 1, d.Length - offset - 1);
        }

        private static string DecodeId3Payload(int enc, byte[] d, int start, int count)
        {
            if (count <= 0 || start >= d.Length) return "";
            if (enc == 0) return Encoding.GetEncoding("ISO-8859-1").GetString(d, start, count).Trim('\0', ' ');
            if (enc == 1 && count >= 2)
            {
                bool bigEndian = (d[start] == 0xFE && d[start + 1] == 0xFF);
                Encoding u = bigEndian ? Encoding.BigEndianUnicode : Encoding.Unicode;
                int s0 = ((d[start] == 0xFF && d[start + 1] == 0xFE) || bigEndian) ? (start + 2) : start;
                return u.GetString(d, s0, Math.Max(0, start + count - s0)).Trim('\0', ' ');
            }
            if (enc == 2) return Encoding.BigEndianUnicode.GetString(d, start, count).Trim('\0', ' ');
            return Encoding.UTF8.GetString(d, start, count).Trim('\0', ' ');
        }

        private static byte[] ReadBytesExact(Stream s, int count)
        {
            byte[] buf = new byte[count];
            int off = 0;
            while (off < count)
            {
                int n = s.Read(buf, off, count - off);
                if (n <= 0) return null;
                off += n;
            }
            return buf;
        }

        /// <summary>
        /// Extracts a contrast-safe Primary + Secondary complementary chromatic palette from any album cover.
        /// Guarantees readable UI contrast via ColorMath.ClampForUiContrast and separates Secondary by >= 28° hue.
        /// </summary>
        public static bool ExtractPaletteFromBytes(byte[] imageBytes, out string primaryHex, out string secondaryHex)
        {
            primaryHex = null;
            secondaryHex = null;
            if (imageBytes == null || imageBytes.Length < 128) return false;
            try
            {
                using (MemoryStream ms = new MemoryStream(imageBytes))
                using (System.Drawing.Bitmap src = new System.Drawing.Bitmap(ms))
                using (System.Drawing.Bitmap small = new System.Drawing.Bitmap(src, 28, 28))
                {
                    double bestScore1 = -1.0;
                    double bestHue1 = -1.0;
                    string raw1 = null;

                    double bestScore2 = -1.0;
                    string raw2 = null;

                    // Pass 1: Strongest primary chromatic tone
                    for (int y = 0; y < small.Height; y++)
                    {
                        for (int x = 0; x < small.Width; x++)
                        {
                            System.Drawing.Color c = small.GetPixel(x, y);
                            string hx = string.Format("#{0:X2}{1:X2}{2:X2}", c.R, c.G, c.B);
                            double[] hsl = ColorMath.HexToHsl(hx);
                            double sat = hsl[1], lum = hsl[2];
                            if (lum < 0.14 || lum > 0.86 || sat < 0.22) continue;
                            double score = sat * (1.0 - Math.Abs(lum - 0.52));
                            if (score > bestScore1)
                            {
                                bestScore1 = score;
                                bestHue1 = hsl[0];
                                raw1 = hx;
                            }
                        }
                    }

                    if (string.IsNullOrEmpty(raw1)) return false;

                    // Pass 2: Distinct secondary tone (>= 28° hue distance from Primary)
                    for (int y = 0; y < small.Height; y++)
                    {
                        for (int x = 0; x < small.Width; x++)
                        {
                            System.Drawing.Color c = small.GetPixel(x, y);
                            string hx = string.Format("#{0:X2}{1:X2}{2:X2}", c.R, c.G, c.B);
                            double[] hsl = ColorMath.HexToHsl(hx);
                            double sat = hsl[1], lum = hsl[2];
                            if (lum < 0.14 || lum > 0.86 || sat < 0.24) continue;
                            double dh = Math.Abs(hsl[0] - bestHue1);
                            if (dh > 180.0) dh = 360.0 - dh;
                            if (dh < 28.0) continue;
                            double score = sat * (1.0 - Math.Abs(lum - 0.52)) * Math.Min(1.25, dh / 60.0);
                            if (score > bestScore2)
                            {
                                bestScore2 = score;
                                raw2 = hx;
                            }
                        }
                    }

                    primaryHex = ColorMath.ClampForUiContrast(raw1);
                    secondaryHex = !string.IsNullOrEmpty(raw2)
                        ? ColorMath.ClampForUiContrast(raw2)
                        : ColorMath.ComplementaryHex(primaryHex, 42.0);
                    return true;
                }
            }
            catch { return false; }
        }

        public static string ExtractDominantAccentHex(byte[] imageBytes)
        {
            if (imageBytes == null || imageBytes.Length < 128) return null;
            try
            {
                using (MemoryStream ms = new MemoryStream(imageBytes))
                using (System.Drawing.Bitmap src = new System.Drawing.Bitmap(ms))
                using (System.Drawing.Bitmap small = new System.Drawing.Bitmap(src, 24, 24))
                {
                    double bestScore = -1.0;
                    string bestHex = null;
                    for (int y = 0; y < small.Height; y++)
                    {
                        for (int x = 0; x < small.Width; x++)
                        {
                            System.Drawing.Color c = small.GetPixel(x, y);
                            string hx = string.Format("#{0:X2}{1:X2}{2:X2}", c.R, c.G, c.B);
                            double[] hsl = ColorMath.HexToHsl(hx);
                            double sat = hsl[1], lum = hsl[2];
                            if (lum < 0.16 || lum > 0.84 || sat < 0.25) continue;
                            double score = sat * (1.0 - Math.Abs(lum - 0.54));
                            if (score > bestScore)
                            {
                                bestScore = score;
                                bestHex = hx;
                            }
                        }
                    }
                    return bestHex;
                }
            }
            catch { return null; }
        }
    }
}
