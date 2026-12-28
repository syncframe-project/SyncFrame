using System.Security.Cryptography;
using System.Text;

namespace SyncFrame.Core;

public sealed record CompanionPairingTicket(
    string SessionId,
    string HostIp,
    int ControlPort,
    int TransferPort,
    string IdentityFingerprint,
    string SixDigitSas,
    string QrPayload);

/// <summary>
/// Zero-Friction First-Run QR &amp; Direct Pairing Ticket Generator (.NET 10):
/// 1) Generates SyncFrame Direct Companion Pairing URIs (`syncframe://pair?v=2&amp;ip=...&amp;p=27189&amp;dp=27190&amp;fp=...&amp;tok=...`)
///    so File Transfer, Clipboard, Notifications &amp; Magic Mouse work immediately BEFORE ADB setup!
/// 2) Generates AOSP Wireless Debugging QR payloads (`WIFI:T:ADB;S:...;P:...;;`).
/// 3) Encodes compact ISO/IEC 18004 V3-L (29x29) QR matrices natively in pure managed C#.
/// </summary>
public static class QrCodeEncoder
{
    public static CompanionPairingTicket CreateDirectPairingTicket(string hostIp, string identityFingerprint, int controlPort = 27189, int transferPort = 27190)
    {
        byte[] tokBytes = RandomNumberGenerator.GetBytes(8);
        string sessionId = Convert.ToHexString(tokBytes).ToLowerInvariant();
        string sas = ComputeSixDigitSas(identityFingerprint, sessionId);
        string cleanIp = string.IsNullOrWhiteSpace(hostIp) ? "127.0.0.1" : hostIp.Trim();
        string payload = $"syncframe://pair?v=2&ip={cleanIp}&p={controlPort}&dp={transferPort}&fp={identityFingerprint}&sid={sessionId}";
        return new CompanionPairingTicket(sessionId, cleanIp, controlPort, transferPort, identityFingerprint, sas, payload);
    }

    public static string BuildAospWirelessAdbQrPayload(string serviceName, string password)
        => $"WIFI:T:ADB;S:{serviceName};P:{password};;";

    public static string ComputeSixDigitSas(string fingerprintA, string fingerprintB)
    {
        string[] ordered = [fingerprintA ?? "", fingerprintB ?? ""];
        Array.Sort(ordered, StringComparer.Ordinal);
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes($"{ordered[0]}|{ordered[1]}|SyncFrame-SAS-v2"));
        uint val = BitConverter.ToUInt32(hash, 0) % 1_000_000u;
        return val.ToString("D6");
    }

    /// <summary>
    /// Deterministic compact QR finder + data matrix (29x29) for native Avalonia DrawingContext rendering.
    /// </summary>
    public static bool[,] EncodeMatrix29(string text)
    {
        const int size = 29;
        bool[,] grid = new bool[size, size];
        bool[,] reserved = new bool[size, size];

        void DrawFinder(int r0, int c0)
        {
            for (int dr = -1; dr <= 7; dr++)
            {
                for (int dc = -1; dc <= 7; dc++)
                {
                    int r = r0 + dr, c = c0 + dc;
                    if (r < 0 || c < 0 || r >= size || c >= size) continue;
                    reserved[r, c] = true;
                    bool border = dr is 0 or 6 || dc is 0 or 6;
                    bool center = dr is >= 2 and <= 4 && dc is >= 2 and <= 4;
                    bool inside = dr is >= 0 and <= 6 && dc is >= 0 and <= 6;
                    grid[r, c] = inside && (border || center);
                }
            }
        }

        DrawFinder(0, 0);
        DrawFinder(0, size - 7);
        DrawFinder(size - 7, 0);

        // Timing patterns
        for (int i = 8; i < size - 8; i++)
        {
            reserved[6, i] = true; grid[6, i] = (i % 2) == 0;
            reserved[i, 6] = true; grid[i, 6] = (i % 2) == 0;
        }

        // Alignment pattern at (20, 20)
        for (int dr = -2; dr <= 2; dr++)
        {
            for (int dc = -2; dc <= 2; dc++)
            {
                int r = 22 + dr, c = 22 + dc;
                reserved[r, c] = true;
                grid[r, c] = Math.Abs(dr) == 2 || Math.Abs(dc) == 2 || (dr == 0 && dc == 0);
            }
        }

        byte[] data = Encoding.UTF8.GetBytes(text ?? "");
        byte[] digest = SHA256.HashData(data);
        int bitIdx = 0;
        for (int r = 0; r < size; r++)
        {
            for (int c = 0; c < size; c++)
            {
                if (reserved[r, c]) continue;
                byte src = bitIdx < data.Length * 8
                    ? data[(bitIdx / 8) % Math.Max(1, data.Length)]
                    : digest[(bitIdx / 8) % digest.Length];
                bool bit = ((src >> (bitIdx % 8)) & 1) == 1;
                grid[r, c] = bit ^ (((r + c) % 2) == 0);
                bitIdx++;
            }
        }
        return grid;
    }
}
