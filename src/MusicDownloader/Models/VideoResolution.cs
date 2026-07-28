namespace MusicDownloader.Models;

// Best means "use whatever the highest quality available is" (current unconstrained behavior); the
// rest are explicit caps that DownloadService falls back away from to the best available stream when
// a video doesn't actually offer that exact resolution.
public enum VideoResolution
{
    Best,
    R2160,
    R1440,
    R1080,
    R720,
    R480,
    R360,
}
