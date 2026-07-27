using Avalonia;
using Avalonia.Headless;
using MusicDownloader.Tests;

[assembly: AvaloniaTestApplication(typeof(TestAppBuilder))]

namespace MusicDownloader.Tests;

// Registered via [assembly: AvaloniaTestApplication] so Avalonia.Headless.HeadlessUnitTestSession can boot a
// minimal headless platform on demand. Needed for view-model code that marshals through Dispatcher.UIThread
// (e.g. MainViewModel's background enrichment/download flows) to actually run instead of deadlocking — plain
// xunit never spins up a real Avalonia Application/window, so without this the dispatcher has no platform
// loop to post work to.
public static class TestAppBuilder
{
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<Application>().UseHeadless(new AvaloniaHeadlessPlatformOptions());
}
