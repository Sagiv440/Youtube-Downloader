using MusicDownloader.Models;

namespace MusicDownloader.Services;

/// <summary>
/// Abstraction over <see cref="DownloadService"/> so <see cref="ViewModels.MainViewModel"/> can be unit tested
/// with a fake instead of hitting the network and shelling out to ffmpeg.
/// </summary>
public interface IDownloadService
{
    Task DownloadAsAudioAsync(
        string videoUrl,
        string outputDirectory,
        string fileNameWithoutExtension,
        AudioMetadata metadata,
        AudioFormat format = AudioFormat.Mp3,
        int bitrateKbps = 192,
        TimeSpan? duration = null,
        IProgress<double>? progress = null,
        CancellationToken ct = default);

    Task DownloadAsVideoAsync(
        string videoUrl,
        string outputDirectory,
        string fileNameWithoutExtension,
        VideoResolution resolution = VideoResolution.Best,
        TimeSpan? duration = null,
        IProgress<double>? progress = null,
        CancellationToken ct = default);
}
