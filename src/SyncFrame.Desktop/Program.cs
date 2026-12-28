using Avalonia;
using SyncFrame.Core;

namespace SyncFrame.Desktop;

public sealed class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        // AV-Safe Managed Self-Apply Mode (launched strictly from %LocalAppData%\SyncFrame\updates\, NEVER %TEMP%!)
        if (args is { Length: >= 5 } && string.Equals(args[0], "--apply-update", StringComparison.OrdinalIgnoreCase))
        {
            int.TryParse(args[1], out int oldPid);
            return SafeUpdateVerifier.ExecuteManagedSelfApply(oldPid, args[2], args[3], args[4]);
        }

        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        return 0;
    }

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .LogToTrace();
}
