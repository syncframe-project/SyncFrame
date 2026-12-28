using Avalonia;
using Avalonia.Headless;
using SyncFrame.Desktop;

[assembly: AvaloniaTestApplication(typeof(SyncFrame.Tests.TestAppBuilder))]

namespace SyncFrame.Tests;

public class TestAppBuilder
{
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions());
}
