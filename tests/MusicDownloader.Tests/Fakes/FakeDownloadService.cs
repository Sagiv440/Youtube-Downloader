using MusicDownloader.Models;
using MusicDownloader.Services;

namespace MusicDownloader.Tests.Fakes;

/// <summary>
/// Stand-in for <see cref="DownloadService"/> that never touches the network or shells out to ffmpeg.
/// Each simulated download blocks on a per-video-URL gate until the test explicitly completes it (or the
/// caller cancels), which lets tests deterministically observe in-flight/concurrent state before letting
/// downloads finish.
/// </summary>
internal sealed class FakeDownloadService : IDownloadService
{
    private readonly object _lock = new();
    private readonly Dictionary<string, TaskCompletionSource> _startedSignals = new();
    private readonly Dictionary<string, TaskCompletionSource> _completionGates = new();

    public int ActiveCount { get; private set; }
    public int MaxObservedConcurrency { get; private set; }
    public List<(string VideoUrl, AudioMetadata Metadata, AudioFormat Format, int BitrateKbps, string OutputDirectory)> CompletedCalls { get; } = new();
    public List<(string VideoUrl, VideoResolution Resolution, string OutputDirectory)> CompletedVideoCalls { get; } = new();
    public HashSet<string> UrlsThatShouldFail { get; } = new();

    /// <summary>Resolves once <see cref="DownloadAsAudioAsync"/> or <see cref="DownloadAsVideoAsync"/> has been entered for the given video URL.</summary>
    public Task WaitUntilStartedAsync(string videoUrl) => GetSignal(_startedSignals, videoUrl).Task;

    /// <summary>Lets a previously-started simulated download for the given video URL finish successfully.</summary>
    public void Complete(string videoUrl) => GetSignal(_completionGates, videoUrl).TrySetResult();

    public async Task DownloadAsAudioAsync(
        string videoUrl,
        string outputDirectory,
        string fileNameWithoutExtension,
        AudioMetadata metadata,
        AudioFormat format = AudioFormat.Mp3,
        int bitrateKbps = 192,
        TimeSpan? duration = null,
        IProgress<double>? progress = null,
        CancellationToken ct = default)
    {
        await RunAsync(videoUrl, ct);
        lock (_lock)
            CompletedCalls.Add((videoUrl, metadata, format, bitrateKbps, outputDirectory));
    }

    public async Task DownloadAsVideoAsync(
        string videoUrl,
        string outputDirectory,
        string fileNameWithoutExtension,
        VideoResolution resolution = VideoResolution.Best,
        TimeSpan? duration = null,
        IProgress<double>? progress = null,
        CancellationToken ct = default)
    {
        await RunAsync(videoUrl, ct);
        lock (_lock)
            CompletedVideoCalls.Add((videoUrl, resolution, outputDirectory));
    }

    private async Task RunAsync(string videoUrl, CancellationToken ct)
    {
        GetSignal(_startedSignals, videoUrl).TrySetResult();

        lock (_lock)
        {
            ActiveCount++;
            MaxObservedConcurrency = Math.Max(MaxObservedConcurrency, ActiveCount);
        }

        try
        {
            if (UrlsThatShouldFail.Contains(videoUrl))
                throw new InvalidOperationException("simulated failure");

            var gate = GetSignal(_completionGates, videoUrl);
            using var registration = ct.Register(() => gate.TrySetCanceled(ct));
            await gate.Task;
        }
        finally
        {
            lock (_lock)
                ActiveCount--;
        }
    }

    private TaskCompletionSource GetSignal(Dictionary<string, TaskCompletionSource> signals, string videoUrl)
    {
        lock (_lock)
        {
            if (!signals.TryGetValue(videoUrl, out var tcs))
            {
                tcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                signals[videoUrl] = tcs;
            }
            return tcs;
        }
    }
}
