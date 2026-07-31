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
    // NOTE: this must double-await, exactly like the documented Dispatcher.UIThread.InvokeAsync quirk in
    // MainViewModel.AddFromExternalUrlAsync. HeadlessUnitTestSession.Dispatch has no Dispatch(Func<Task>,
    // CancellationToken) overload; with `action` statically typed as Func<Task>, overload resolution can
    // only bind to Dispatch<TResult>(Func<TResult>, CancellationToken) with TResult inferred as Task,
    // returning Task<Task> (implicitly widened to plain Task by this method's return type if returned
    // directly). That outer task completes as soon as the dispatched async lambda returns *its own* Task
    // -- i.e. at its first real await -- without ever awaiting the inner Task that actually carries out the
    // test body and its assertions. A single `return Dispatch(...)` therefore lets a test's Task complete
    // (and xUnit report Passed) before the test body has finished running, silently swallowing any
    // exception/assertion failure that happens afterward as an unobserved task exception. Verified this
    // the hard way: a bare `throw` placed after any await in a test body was not reported as a failure
    // until this method was changed to await both layers.
    public static async Task RunAsync(Func<Task> action)
    {
        var innerTask = await HeadlessUnitTestSession
            .GetOrStartForAssembly(typeof(AvaloniaTestHelper).Assembly)
            .Dispatch(action, default);
        await innerTask;
    }
}
