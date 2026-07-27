using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using MusicDownloader.Models;

namespace MusicDownloader.ViewModels;

public partial class SongViewModel : ViewModelBase
{
    public SongViewModel(Song song)
    {
        Id = song.Id;
        Url = song.Url;
        Title = song.Title;
        Artist = song.Artist;
        ThumbnailUrl = song.ThumbnailUrl;
        Duration = song.Duration;
    }

    public string Id { get; }
    public string Url { get; }
    public string Title { get; }
    public string Artist { get; }
    public string? ThumbnailUrl { get; }

    [ObservableProperty]
    public partial TimeSpan? Duration { get; set; }

    [ObservableProperty]
    public partial DateTimeOffset? PublishDate { get; set; }

    [ObservableProperty]
    public partial Bitmap? Thumbnail { get; set; }

    // Raw bytes behind Thumbnail, reused as mp3 cover art so we don't re-fetch the image on download.
    public byte[]? ThumbnailBytes { get; set; }

    // Album tag for this song, resolved from whichever playlist load added it (null for single videos).
    public string? Album { get; set; }

    // Set while a download for this song is in flight; used by the Cancel button.
    public CancellationTokenSource? DownloadCts { get; set; }

    [ObservableProperty]
    public partial DownloadStatus Status { get; set; } = DownloadStatus.Pending;

    [ObservableProperty]
    public partial double Progress { get; set; }

    [ObservableProperty]
    public partial string? ErrorMessage { get; set; }

    public string LengthDisplay => Duration is { } d
        ? d.ToString(d.Hours > 0 ? @"h\:mm\:ss" : @"m\:ss")
        : "—";

    public string PublishDateDisplay => PublishDate is { } d
        ? d.ToString("yyyy-MM-dd")
        : "—";

    public string StatusDisplay => Status switch
    {
        DownloadStatus.Pending => "",
        DownloadStatus.Downloading => $"Downloading… {Progress:P0}",
        DownloadStatus.Converting => "Converting…",
        DownloadStatus.Completed => "Done",
        DownloadStatus.Failed => $"Failed: {ErrorMessage}",
        DownloadStatus.Cancelled => "Cancelled",
        _ => "",
    };

    public bool CanDownload => Status is DownloadStatus.Pending or DownloadStatus.Failed or DownloadStatus.Cancelled;

    public bool IsActive => Status is DownloadStatus.Downloading or DownloadStatus.Converting;

    partial void OnDurationChanged(TimeSpan? value) => OnPropertyChanged(nameof(LengthDisplay));

    partial void OnPublishDateChanged(DateTimeOffset? value) => OnPropertyChanged(nameof(PublishDateDisplay));

    partial void OnStatusChanged(DownloadStatus value)
    {
        OnPropertyChanged(nameof(StatusDisplay));
        OnPropertyChanged(nameof(CanDownload));
        OnPropertyChanged(nameof(IsActive));
    }

    partial void OnProgressChanged(double value) => OnPropertyChanged(nameof(StatusDisplay));

    partial void OnErrorMessageChanged(string? value) => OnPropertyChanged(nameof(StatusDisplay));
}
