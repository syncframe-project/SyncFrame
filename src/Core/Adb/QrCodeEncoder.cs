using System;
using System.Security.Cryptography;
using System.Text;
using SyncFrame.Core.Models;

namespace SyncFrame.Core.Adb
{
    /// <summary>
    /// Pure C# ISO/IEC 18004 QR Code Encoder (Byte Mode, ECC-L single-block Versions 1..5, up to 106 UTF-8 bytes).
    /// Zero external dependencies; generates Android Wireless Debugging compatible QR codes.
    /// </summary>
    public static class QrCodeEncoder
    {
        private static readonly int[] GfExp = new int[512];
        private static readonly int[] GfLog = new int[256];

        // Version 1..5 ECC-L specs: { dataCodewords, eccCodewords, alignmentCenter (0 if none) }
        private static readonly int[,] VersionTable = new int[,]
        {
            {  19,  7,  0 }, // V1 (21x21) max 17 bytes
            {  34, 10, 18 }, // V2 (25x25) max 32 bytes
            {  55, 15, 22 }, // V3 (29x29) max 53 bytes
            {  80, 20, 26 }, // V4 (33x33) max 78 bytes
            { 108, 26, 30 }  // V5 (37x37) max 106 bytes
        };

        static QrCodeEncoder()
        {
            int x = 1;
            for (int i = 0; i < 255; i++)
            {
                GfExp[i] = x;
                GfLog[x] = i;
                x <<= 1;
                if ((x & 0x100) != 0) x ^= 0x11D;
            }
            for (int i = 255; i < 512; i++) GfExp[i] = GfExp[i - 255];
        }

        private static int GfMul(int a, int b)
        {
            if (a == 0 || b == 0) return 0;
            return GfExp[GfLog[a] + GfLog[b]];
        }

        public static byte[] ComputeReedSolomon(byte[] data, int eccCount)
        {
            int[] gen = new int[] { 1 };
            for (int i = 0; i < eccCount; i++)
            {
                int[] next = new int[gen.Length + 1];
                for (int j = 0; j < gen.Length; j++)
                {
                    next[j] ^= gen[j];
                    next[j + 1] ^= GfMul(gen[j], GfExp[i]);
                }
                gen = next;
            }

            int[] buf = new int[data.Length + eccCount];
            for (int i = 0; i < data.Length; i++) buf[i] = data[i];
            for (int i = 0; i < data.Length; i++)
            {
                int coef = buf[i];
                if (coef != 0)
                {
                    for (int j = 1; j < gen.Length; j++) buf[i + j] ^= GfMul(gen[j], coef);
                }
            }
            byte[] ecc = new byte[eccCount];
            for (int i = 0; i < eccCount; i++) ecc[i] = (byte)buf[data.Length + i];
            return ecc;
        }

        public static int ComputeFormatBitsEccL(int mask)
        {
            int d = (1 << 3) | (mask & 7); // ECC-L = 01
            int r = d << 10;
            for (int i = 4; i >= 0; i--)
            {
                if ((r & (1 << (i + 10))) != 0) r ^= (0x537 << i);
            }
            return ((d << 10) | r) ^ 0x5412;
        }

        public static QrPairingInfo GenerateAdbPairingPayload()
        {
            const string lower = "abcdefghijklmnopqrstuvwxyz0123456789";
            const string alnum = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789";
            string svc = "SyncFrame-" + RandomChars(lower, 8);
            string pwd = RandomChars(alnum, 12);
            return new QrPairingInfo
            {
                ServiceName = svc,
                Password = pwd,
                Payload = "WIFI:T:ADB;S:" + svc + ";P:" + pwd + ";;"
            };
        }

        private static string RandomChars(string alphabet, int len)
        {
            byte[] b = new byte[len];
            using (RNGCryptoServiceProvider rng = new RNGCryptoServiceProvider()) rng.GetBytes(b);
            char[] c = new char[len];
            for (int i = 0; i < len; i++) c[i] = alphabet[b[i] % alphabet.Length];
            return new string(c);
        }

        public static bool[,] Encode(string text)
        {
            byte[] payload = Encoding.UTF8.GetBytes(text ?? "");
            int verIdx = -1;
            for (int v = 0; v < 5; v++)
            {
                if (payload.Length <= VersionTable[v, 0] - 2) { verIdx = v; break; }
            }
            if (verIdx < 0) throw new ArgumentException("QR payload exceeds Version 5-L capacity (106 bytes).");

            int version = verIdx + 1;
            int size = 17 + (version * 4);
            int dataCw = VersionTable[verIdx, 0];
            int eccCw = VersionTable[verIdx, 1];
            int alignPos = VersionTable[verIdx, 2];

            // Build bit buffer: Mode=0100 (4 bits) + Length (8 bits) + payload + terminator + padding
            int totalBits = dataCw * 8;
            byte[] data = new byte[dataCw];
            int bitPos = 0;
            Action<int, int> pushBits = delegate(int val, int count)
            {
                for (int i = count - 1; i >= 0; i--)
                {
                    if (((val >> i) & 1) != 0) data[bitPos >> 3] |= (byte)(1 << (7 - (bitPos & 7)));
                    bitPos++;
                }
            };

            pushBits(4, 4); // Byte mode
            pushBits(payload.Length, 8);
            for (int i = 0; i < payload.Length; i++) pushBits(payload[i], 8);
            int term = Math.Min(4, totalBits - bitPos);
            pushBits(0, term);
            while ((bitPos & 7) != 0) pushBits(0, 1);

            int padIdx = 0;
            while (bitPos < totalBits)
            {
                pushBits((padIdx & 1) == 0 ? 0xEC : 0x11, 8);
                padIdx++;
            }

            byte[] ecc = ComputeReedSolomon(data, eccCw);
            byte[] allCw = new byte[data.Length + ecc.Length];
            Buffer.BlockCopy(data, 0, allCw, 0, data.Length);
            Buffer.BlockCopy(ecc, 0, allCw, data.Length, ecc.Length);

            // Build base matrix + function-module mask
            bool[,] baseMod = new bool[size, size];
            bool[,] isFunc = new bool[size, size];
            PlaceFinder(baseMod, isFunc, 0, 0, size);
            PlaceFinder(baseMod, isFunc, size - 7, 0, size);
            PlaceFinder(baseMod, isFunc, 0, size - 7, size);

            if (alignPos > 0) PlaceAlignment(baseMod, isFunc, alignPos, alignPos);

            for (int i = 8; i < size - 8; i++)
            {
                bool dark = (i % 2) == 0;
                baseMod[6, i] = dark; isFunc[6, i] = true;
                baseMod[i, 6] = dark; isFunc[i, 6] = true;
            }
            // Dark module + reserve format areas
            baseMod[4 * version + 9, 8] = true; isFunc[4 * version + 9, 8] = true;
            ReserveFormatAreas(isFunc, size);

            // Place data + ECC bits in standard upward/downward 2-column zigzag
            int bitCursor = 0;
            int totalCodeBits = allCw.Length * 8;
            bool upward = true;
            for (int col = size - 1; col > 0; col -= 2)
            {
                if (col == 6) col--;
                for (int step = 0; step < size; step++)
                {
                    int row = upward ? (size - 1 - step) : step;
                    for (int dx = 0; dx < 2; dx++)
                    {
                        int c = col - dx;
                        if (isFunc[row, c]) continue;
                        bool bit = false;
                        if (bitCursor < totalCodeBits)
                        {
                            bit = ((allCw[bitCursor >> 3] >> (7 - (bitCursor & 7))) & 1) != 0;
                            bitCursor++;
                        }
                        baseMod[row, c] = bit;
                    }
                }
                upward = !upward;
            }

            // Evaluate masks 0..7 and pick lowest penalty
            bool[,] best = null;
            int bestPenalty = int.MaxValue;
            for (int mask = 0; mask < 8; mask++)
            {
                bool[,] cand = new bool[size, size];
                for (int r = 0; r < size; r++)
                {
                    for (int c = 0; c < size; c++)
                    {
                        bool m = !isFunc[r, c] && MaskCondition(mask, r, c);
                        cand[r, c] = baseMod[r, c] ^ m;
                    }
                }
                WriteFormatBits(cand, size, ComputeFormatBitsEccL(mask));
                int pen = EvaluatePenalty(cand, size);
                if (pen < bestPenalty)
                {
                    bestPenalty = pen;
                    best = cand;
                }
            }
            return best;
        }

        private static void PlaceFinder(bool[,] mat, bool[,] fn, int row, int col, int size)
        {
            for (int dr = -1; dr <= 7; dr++)
            {
                for (int dc = -1; dc <= 7; dc++)
                {
                    int r = row + dr, c = col + dc;
                    if (r < 0 || r >= size || c < 0 || c >= size) continue;
                    bool dark = dr >= 0 && dr <= 6 && dc >= 0 && dc <= 6 &&
                                (dr == 0 || dr == 6 || dc == 0 || dc == 6 || (dr >= 2 && dr <= 4 && dc >= 2 && dc <= 4));
                    mat[r, c] = dark;
                    fn[r, c] = true;
                }
            }
        }

        private static void PlaceAlignment(bool[,] mat, bool[,] fn, int cr, int cc)
        {
            for (int dr = -2; dr <= 2; dr++)
            {
                for (int dc = -2; dc <= 2; dc++)
                {
                    int d = Math.Max(Math.Abs(dr), Math.Abs(dc));
                    mat[cr + dr, cc + dc] = (d != 1);
                    fn[cr + dr, cc + dc] = true;
                }
            }
        }

        private static void ReserveFormatAreas(bool[,] fn, int size)
        {
            for (int i = 0; i <= 8; i++)
            {
                fn[8, i] = true;
                fn[i, 8] = true;
            }
            for (int i = 0; i < 8; i++)
            {
                fn[8, size - 1 - i] = true;
                fn[size - 1 - i, 8] = true;
            }
        }

        private static void WriteFormatBits(bool[,] mat, int size, int fmt)
        {
            int[] r1 = new int[] { 8, 8, 8, 8, 8, 8, 8, 8, 7, 5, 4, 3, 2, 1, 0 };
            int[] c1 = new int[] { 0, 1, 2, 3, 4, 5, 7, 8, 8, 8, 8, 8, 8, 8, 8 };
            for (int i = 0; i < 15; i++)
            {
                bool bit = ((fmt >> (14 - i)) & 1) != 0;
                mat[r1[i], c1[i]] = bit;
                if (i < 7) mat[size - 1 - i, 8] = bit;
                else mat[8, size - 15 + i] = bit;
            }
        }

        private static bool MaskCondition(int mask, int r, int c)
        {
            switch (mask)
            {
                case 0: return ((r + c) % 2) == 0;
                case 1: return (r % 2) == 0;
                case 2: return (c % 3) == 0;
                case 3: return ((r + c) % 3) == 0;
                case 4: return (((r / 2) + (c / 3)) % 2) == 0;
                case 5: return (((r * c) % 2) + ((r * c) % 3)) == 0;
                case 6: return ((((r * c) % 2) + ((r * c) % 3)) % 2) == 0;
                default: return ((((r + c) % 2) + ((r * c) % 3)) % 2) == 0;
            }
        }

        private static int EvaluatePenalty(bool[,] mat, int size)
        {
            int penalty = 0;
            for (int r = 0; r < size; r++)
            {
                int run = 1;
                for (int c = 1; c < size; c++)
                {
                    if (mat[r, c] == mat[r, c - 1]) { run++; if (run == 5) penalty += 3; else if (run > 5) penalty++; }
                    else run = 1;
                }
            }
            for (int c = 0; c < size; c++)
            {
                int run = 1;
                for (int r = 1; r < size; r++)
                {
                    if (mat[r, c] == mat[r - 1, c]) { run++; if (run == 5) penalty += 3; else if (run > 5) penalty++; }
                    else run = 1;
                }
            }
            for (int r = 0; r < size - 1; r++)
            {
                for (int c = 0; c < size - 1; c++)
                {
                    bool v = mat[r, c];
                    if (v == mat[r, c + 1] && v == mat[r + 1, c] && v == mat[r + 1, c + 1]) penalty += 3;
                }
            }
            return penalty;
        }
    }
}
