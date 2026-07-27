using Avalonia.Headless;

namespace MusicDownloader.Tests;

/// <summary>
/// A handful of MainViewModel code paths (thumbnail/upload-date enrichment, download progress) marshal
/// through <c>Dispatcher.UIThread</c>. Outside of a real running Avalonia application there is no loop
/// pumping that dispatcher, so awaiting such code directly from a plain xunit test would deadlock. Routing
/// the test body through the headless unit test session gives it a pumped dispatcher to run against.
/// </summary>
internal static class AvaloniaTestHelper
{
    public static Task RunAsync(Func<Task> action) =>
        HeadlessUnitTestSession.GetOrStartForAssembly(typeof(AvaloniaTestHelper).Assembly).Dispatch(action, default);
}
