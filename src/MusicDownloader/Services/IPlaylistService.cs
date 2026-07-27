using MusicDownloader.Models;

namespace MusicDownloader.Services;

/// <summary>
/// Abstraction over <see cref="PlaylistService"/> so <see cref="ViewModels.MainViewModel"/> can be unit tested
/// with a fake instead of hitting the network.
/// </summary>
public interface IPlaylistService
{
    bool IsPlaylistUrl(string url);

    bool IsVideoUrl(string url);

    IAsyncEnumerable<Song> GetSongsAsync(string playlistUrl, CancellationToken ct = default);

    Task<Song> GetSingleVideoAsync(string videoUrl, CancellationToken ct = default);

    Task<DateTimeOffset?> GetUploadDateAsync(string videoUrl, CancellationToken ct = default);

    Task<string> GetPlaylistTitleAsync(string playlistUrl, CancellationToken ct = default);
}
