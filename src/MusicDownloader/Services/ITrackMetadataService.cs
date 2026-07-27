using MusicDownloader.Models;

namespace MusicDownloader.Services;

public interface ITrackMetadataService
{
    Task<TrackMetadataResult?> LookupAsync(string artist, string title, CancellationToken ct = default);
}
