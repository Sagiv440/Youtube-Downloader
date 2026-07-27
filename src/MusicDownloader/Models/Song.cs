namespace MusicDownloader.Models;

public sealed record Song(
    string Id,
    string Url,
    string Title,
    string Artist,
    TimeSpan? Duration,
    string? ThumbnailUrl);
