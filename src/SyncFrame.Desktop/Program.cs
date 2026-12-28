using Avalonia;
using SyncFrame.Core;

namespace SyncFrame.Desktop;

public sealed class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            if (e.ExceptionObject is Exception ex) AppLogger.Exception("Unhandled", ex);
        };
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            AppLogger.Exception("UnobservedTask", e.Exception);
            e.SetObserved();
        };

        if (args is { Length: >= 5 } && string.Equals(args[0], "--apply-update", StringComparison.OrdinalIgnoreCase))
        {
            int.TryParse(args[1], out int oldPid);
            return SafeUpdateVerifier.ExecuteManagedSelfApply(oldPid, args[2], args[3], args[4]);
        }

        AppLogger.Info("Startup", "SyncFrame v0.5.1 (.NET 10 LTS + Avalonia 12.2) starting");
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        return 0;
    }

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .LogToTrace();
}
