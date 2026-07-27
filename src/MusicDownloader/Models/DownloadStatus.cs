namespace MusicDownloader.Models;

public enum DownloadStatus
{
    Pending,
    Downloading,
    Converting,
    Completed,
    Failed,
    Cancelled,
}
