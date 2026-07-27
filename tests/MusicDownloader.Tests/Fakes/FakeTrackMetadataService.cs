using MusicDownloader.Models;
using MusicDownloader.Services;

namespace MusicDownloader.Tests.Fakes;

/// <summary>
/// In-memory stand-in for <see cref="TrackMetadataService"/>. Defaults to "no match" for every
/// lookup (the common case — most videos won't have a TheAudioDB entry), matching real-world
/// behavior so tests that don't care about this lookup aren't affected by it.
/// </summary>
internal sealed class FakeTrackMetadataService : ITrackMetadataService
{
    private readonly Dictionary<(string Artist, string Title), TrackMetadataResult> _results = new();

    public void AddMatch(string artist, string title, TrackMetadataResult result) =>
        _results[(artist, title)] = result;

    public Task<TrackMetadataResult?> LookupAsync(string artist, string title, CancellationToken ct = default) =>
        Task.FromResult(_results.GetValueOrDefault((artist, title)));
}
