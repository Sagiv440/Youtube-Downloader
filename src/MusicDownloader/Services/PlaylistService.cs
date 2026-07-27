using MusicDownloader.Models;
using YoutubeExplode;
using YoutubeExplode.Common;
using YoutubeExplode.Playlists;
using YoutubeExplode.Videos;

namespace MusicDownloader.Services;

public sealed class PlaylistService : IPlaylistService
{
    private readonly YoutubeClient _youtube = new();

    public bool IsPlaylistUrl(string url) => PlaylistId.TryParse(url) is not null;

    public bool IsVideoUrl(string url) => VideoId.TryParse(url) is not null;

    public async IAsyncEnumerable<Song> GetSongsAsync(
        string playlistUrl,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct = default)
    {
        await foreach (var video in _youtube.Playlists.GetVideosAsync(playlistUrl, ct))
        {
            yield return new Song(
                video.Id.Value,
                video.Url,
                video.Title,
                video.Author.ChannelTitle,
                video.Duration,
                GetBestThumbnailUrl(video.Thumbnails));
        }
    }

    public async Task<Song> GetSingleVideoAsync(string videoUrl, CancellationToken ct = default)
    {
        var video = await _youtube.Videos.GetAsync(videoUrl, ct);

        return new Song(
            video.Id.Value,
            video.Url,
            video.Title,
            video.Author.ChannelTitle,
            video.Duration,
            GetBestThumbnailUrl(video.Thumbnails));
    }

    public async Task<DateTimeOffset?> GetUploadDateAsync(string videoUrl, CancellationToken ct = default)
    {
        var video = await _youtube.Videos.GetAsync(videoUrl, ct);
        return video.UploadDate;
    }

    public async Task<string> GetPlaylistTitleAsync(string playlistUrl, CancellationToken ct = default)
    {
        var playlist = await _youtube.Playlists.GetAsync(playlistUrl, ct);
        return playlist.Title;
    }

    private static string? GetBestThumbnailUrl(IReadOnlyList<Thumbnail> thumbnails) =>
        thumbnails.OrderByDescending(t => t.Resolution.Area).FirstOrDefault()?.Url;
}
