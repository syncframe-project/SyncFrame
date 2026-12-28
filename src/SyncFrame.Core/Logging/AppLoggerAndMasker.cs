using System.Text;
using System.Text.RegularExpressions;

namespace SyncFrame.Core;

public static partial class PrivacyMasker
{
    [GeneratedRegex(@"\b(?:\d{1,3}\.){3}\d{1,3}(?::\d{1,5})?\b")]
    private static partial Regex RxIpv4();

    [GeneratedRegex(@"\b(?:[0-9A-Fa-f]{2}[:-]){5}[0-9A-Fa-f]{2}\b")]
    private static partial Regex RxMac();

    [GeneratedRegex(@"(?i)(C:\\Users\\)([^\\/\r\n]+)")]
    private static partial Regex RxWinUser();

    [GeneratedRegex(@"(?i)(peer=)([0-9A-Fa-f:]{12,})([0-9A-Fa-f]{2}:[0-9A-Fa-f]{2})")]
    private static partial Regex RxPeerFp();

    public static string Mask(string? raw)
    {
        if (string.IsNullOrEmpty(raw)) return "";
        string s = RxIpv4().Replace(raw, "[MASKED_IP]");
        s = RxMac().Replace(s, "[MASKED_MAC]");
        s = RxWinUser().Replace(s, "$1[USER]");
        s = RxPeerFp().Replace(s, "$1xx:xx:xx:xx:$3");
        return s;
    }
}

public static class AppLogger
{
    private static readonly Lock Sync = new();
    private static readonly Queue<string> Ring = new(240);
    private const int MaxEntries = 220;

    public static void Info(string category, string message) => Append("INFO", category, message);
    public static void Warn(string category, string message) => Append("WARN", category, message);
    public static void Error(string category, string message) => Append("ERROR", category, message);

    public static void Exception(string category, Exception ex)
        => Append("ERROR", category, $"{ex.GetType().Name}: {ex.Message}");

    private static void Append(string level, string category, string message)
    {
        string line = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] [{level}] [{category}] {PrivacyMasker.Mask(message)}";
        lock (Sync)
        {
            Ring.Enqueue(line);
            while (Ring.Count > MaxEntries) Ring.Dequeue();
        }
        try
        {
            string logDir = Path.Combine(SafeUpdateVerifier.ResolveSafeUpdatesDirectory(), "..", "logs");
            Directory.CreateDirectory(logDir);
            string logPath = Path.Combine(logDir, "syncframe.log");
            File.AppendAllText(logPath, line + Environment.NewLine, Encoding.UTF8);
        }
        catch { }
    }

    public static IReadOnlyList<string> GetRecentLines(int maxCount = 80)
    {
        lock (Sync)
        {
            return Ring.TakeLast(Math.Clamp(maxCount, 10, MaxEntries)).ToList();
        }
    }

    public static string BuildSafeDiagnosticMarkdown(
        string appVersion,
        string skin,
        bool pureBlack,
        string activeProfile,
        bool hasBinaries,
        int detectedDevices,
        string sasCode,
        string userDescription = "")
    {
        var sb = new StringBuilder();
        sb.AppendLine($"## SyncFrame Diagnostic Report ({appVersion} — .NET 10 LTS + Avalonia 12.2)");
        sb.AppendLine($"- **Reported At:** {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
        sb.AppendLine($"- **OS:** {Environment.OSVersion} | **.NET:** {Environment.Version}");
        sb.AppendLine($"- **UI Skin:** {skin} (LocalPureBlack={pureBlack}) | **Profile:** {activeProfile}");
        sb.AppendLine($"- **Binaries (`app/bin`):** {hasBinaries} | **ADB Devices:** {detectedDevices} | **SAS:** {sasCode}");
        sb.AppendLine();
        sb.AppendLine("### What Happened");
        sb.AppendLine(string.IsNullOrWhiteSpace(userDescription) ? "(Describe the issue here)" : PrivacyMasker.Mask(userDescription.Trim()));
        sb.AppendLine();
        sb.AppendLine("<details><summary>Safe Masked Trace Log</summary>");
        sb.AppendLine();
        sb.AppendLine("```text");
        foreach (string ln in GetRecentLines(60)) sb.AppendLine(ln);
        sb.AppendLine("```");
        sb.AppendLine("</details>");
        return sb.ToString();
    }
}
