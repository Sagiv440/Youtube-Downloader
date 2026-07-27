using MusicDownloader.Models;

namespace MusicDownloader.Services;

/// <summary>
/// Abstraction over <see cref="DownloadService"/> so <see cref="ViewModels.MainViewModel"/> can be unit tested
/// with a fake instead of hitting the network and shelling out to ffmpeg.
/// </summary>
public interface IDownloadService
{
    Task DownloadAsMp3Async(
        string videoUrl,
        string outputDirectory,
        string fileNameWithoutExtension,
        Mp3Metadata metadata,
        IProgress<double>? progress = null,
        CancellationToken ct = default);
}
