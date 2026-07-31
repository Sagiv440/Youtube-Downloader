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

    // Raw bytes behind Thumbnail, reused as audio cover art so we don't re-fetch the image on download.
    public byte[]? ThumbnailBytes { get; set; }

    // Album tag for this song, resolved from whichever playlist load added it (null for single videos).
    public string? Album { get; set; }

    // Whether this song downloads as audio (mp3/wav) or video (mp4); seeded from the Load-button dropdown
    // at load time (see MainViewModel), but changeable per-row afterward via the row's own dropdown.
    [ObservableProperty]
    public partial DownloadMode DownloadMode { get; set; } = DownloadMode.Audio;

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

    // DownloadService reports conversion progress (once ffmpeg's own encoded-time output is parseable
    // against a known song duration) as 1 + fraction, i.e. values beyond the 0-1 download range — so
    // the Converting state isn't always frozen at a flat "Converting…" indistinguishable from a hang.
    // When duration is unknown Progress just stays pinned at 1 and this falls back to the flat text.
    public string StatusDisplay => Status switch
    {
        DownloadStatus.Pending => "",
        DownloadStatus.Downloading => $"Downloading… {Progress:P0}",
        DownloadStatus.Converting => Progress > 1 ? $"Converting… {ConvertProgress:P0}" : "Converting…",
        DownloadStatus.Completed => "Done",
        DownloadStatus.Failed => $"Failed: {ErrorMessage}",
        DownloadStatus.Cancelled => "Cancelled",
        _ => "",
    };

    // What the progress bar should show: the raw 0-1 download fraction while downloading, or the 0-1
    // conversion fraction (Progress minus the 1.0 baseline) once converting — see StatusDisplay above.
    public double BarValue => Status == DownloadStatus.Converting ? ConvertProgress : Math.Clamp(Progress, 0, 1);

    private double ConvertProgress => Math.Clamp(Progress - 1, 0, 1);

    public bool CanDownload => Status is DownloadStatus.Pending or DownloadStatus.Failed or DownloadStatus.Cancelled;

    public bool IsActive => Status is DownloadStatus.Downloading or DownloadStatus.Converting;

    partial void OnDurationChanged(TimeSpan? value) => OnPropertyChanged(nameof(LengthDisplay));

    partial void OnPublishDateChanged(DateTimeOffset? value) => OnPropertyChanged(nameof(PublishDateDisplay));

    partial void OnStatusChanged(DownloadStatus value)
    {
        OnPropertyChanged(nameof(StatusDisplay));
        OnPropertyChanged(nameof(CanDownload));
        OnPropertyChanged(nameof(IsActive));
        OnPropertyChanged(nameof(BarValue));
    }

    partial void OnProgressChanged(double value)
    {
        OnPropertyChanged(nameof(StatusDisplay));
        OnPropertyChanged(nameof(BarValue));
    }

    partial void OnErrorMessageChanged(string? value) => OnPropertyChanged(nameof(StatusDisplay));
}
