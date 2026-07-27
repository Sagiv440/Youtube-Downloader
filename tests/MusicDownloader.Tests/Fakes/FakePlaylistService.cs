using System.Runtime.CompilerServices;
using MusicDownloader.Models;
using MusicDownloader.Services;

namespace MusicDownloader.Tests.Fakes;

/// <summary>
/// In-memory stand-in for <see cref="PlaylistService"/> so MainViewModel's orchestration logic (append,
/// dedup, per-load album assignment) can be exercised without hitting YouTube.
/// </summary>
internal sealed class FakePlaylistService : IPlaylistService
{
    private readonly Dictionary<string, List<Song>> _playlists = new();
    private readonly Dictionary<string, string> _playlistTitles = new();
    private readonly Dictionary<string, Song> _videos = new();

    public HashSet<string> PlaylistUrls { get; } = new();
    public HashSet<string> VideoUrls { get; } = new();

    public void AddPlaylist(string url, string title, params Song[] songs)
    {
        PlaylistUrls.Add(url);
        _playlistTitles[url] = title;
        _playlists[url] = songs.ToList();
    }

    public void AddVideo(string url, Song song)
    {
        VideoUrls.Add(url);
        _videos[url] = song;
    }

    public bool IsPlaylistUrl(string url) => PlaylistUrls.Contains(url);

    public bool IsVideoUrl(string url) => VideoUrls.Contains(url);

    public async IAsyncEnumerable<Song> GetSongsAsync(
        string playlistUrl,
        [EnumeratorCancellation] CancellationToken ct = default)
    {
        foreach (var song in _playlists[playlistUrl])
        {
            ct.ThrowIfCancellationRequested();
            yield return song;
            await Task.Yield();
        }
    }

    public Task<Song> GetSingleVideoAsync(string videoUrl, CancellationToken ct = default) =>
        Task.FromResult(_videos[videoUrl]);

    public Task<DateTimeOffset?> GetUploadDateAsync(string videoUrl, CancellationToken ct = default) =>
        Task.FromResult<DateTimeOffset?>(null);

    public Task<string> GetPlaylistTitleAsync(string playlistUrl, CancellationToken ct = default) =>
        Task.FromResult(_playlistTitles[playlistUrl]);
}
