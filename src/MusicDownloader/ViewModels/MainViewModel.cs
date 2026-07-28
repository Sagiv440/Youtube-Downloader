using System.Collections.ObjectModel;
using System.IO;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MusicDownloader.Models;
using MusicDownloader.Services;

namespace MusicDownloader.ViewModels;

public partial class MainViewModel : ViewModelBase
{
    // Bounds how many downloads run at once (per-song buttons and Download All all funnel through this),
    // so a big playlist plus a few manual clicks can't hammer YouTube with unbounded concurrent requests.
    private const int MaxConcurrentDownloads = 2;

    private readonly IPlaylistService _playlistService;
    private readonly IDownloadService _downloadService;
    private readonly ITrackMetadataService _trackMetadataService;
    private readonly HttpClient _httpClient = new();
    private readonly SemaphoreSlim _downloadSemaphore = new(MaxConcurrentDownloads);

    private CancellationTokenSource? _loadCts;

    [ObservableProperty]
    public partial string PlaylistUrl { get; set; } = "";

    [ObservableProperty]
    public partial bool IsLoading { get; set; }

    [ObservableProperty]
    public partial string StatusMessage { get; set; } =
        "Paste a YouTube Music playlist or video URL and click Load.";

    // Drives the dropdown next to the Load button: which mode newly-loaded songs start in. Each
    // song keeps its own DownloadMode afterward (see SongViewModel), so changing this doesn't
    // retroactively affect songs already in the list.
    [ObservableProperty]
    public partial DownloadMode SelectedDownloadMode { get; set; } = DownloadMode.Audio;

    public static IReadOnlyList<DownloadMode> DownloadModeOptions { get; } = Enum.GetValues<DownloadMode>();

    public ObservableCollection<SongViewModel> Songs { get; } = new();

    public static string OutputDirectory { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.MyMusic, Environment.SpecialFolderOption.Create),
        "Youtube Music");

    public bool HasSongs => Songs.Count > 0;

    public MainViewModel() : this(new PlaylistService(), new DownloadService(), new TrackMetadataService())
    {
    }

    // Exposed so tests can substitute fakes for PlaylistService/DownloadService/TrackMetadataService
    // instead of hitting the network and shelling out to ffmpeg.
    public MainViewModel(
        IPlaylistService playlistService,
        IDownloadService downloadService,
        ITrackMetadataService trackMetadataService)
    {
        _playlistService = playlistService;
        _downloadService = downloadService;
        _trackMetadataService = trackMetadataService;

        Songs.CollectionChanged += (_, _) =>
        {
            NotifySongCommandsCanExecuteChanged();
            OnPropertyChanged(nameof(HasSongs));
        };
    }

    partial void OnIsLoadingChanged(bool value) => LoadPlaylistCommand.NotifyCanExecuteChanged();

    private bool CanLoadPlaylist() => !IsLoading && !string.IsNullOrWhiteSpace(PlaylistUrl);

    partial void OnPlaylistUrlChanged(string value) => LoadPlaylistCommand.NotifyCanExecuteChanged();

    [RelayCommand(CanExecute = nameof(CanLoadPlaylist))]
    private async Task LoadPlaylistAsync()
    {
        _loadCts?.Cancel();
        var cts = _loadCts = new CancellationTokenSource();
        var ct = cts.Token;

        var url = PlaylistUrl;
        IsLoading = true;

        try
        {
            if (_playlistService.IsPlaylistUrl(url))
                await LoadFromPlaylistAsync(url, ct);
            else if (_playlistService.IsVideoUrl(url))
                await LoadSingleVideoAsync(url, ct);
            else
                StatusMessage = "That doesn't look like a valid YouTube playlist or video URL.";
        }
        catch (OperationCanceledException)
        {
            // A newer load superseded this one; nothing to report.
        }
        catch (Exception ex)
        {
            StatusMessage = $"Failed to load: {ex.Message}";
        }
        finally
        {
            IsLoading = false;
        }
    }

    private async Task LoadFromPlaylistAsync(string url, CancellationToken ct)
    {
        StatusMessage = "Loading playlist…";

        var albumTask = FetchPlaylistAlbumAsync(url, ct);
        var newSongs = new List<SongViewModel>();
        var enrichTasks = new List<Task>();

        await foreach (var song in _playlistService.GetSongsAsync(url, ct))
        {
            if (Songs.Any(s => s.Id == song.Id))
                continue;

            var vm = new SongViewModel(song) { DownloadMode = SelectedDownloadMode };
            Songs.Add(vm);
            newSongs.Add(vm);
            StatusMessage = $"Loaded {newSongs.Count} song(s)…";
            enrichTasks.Add(EnrichSongAsync(vm, ct));
        }

        var album = await albumTask;
        foreach (var vm in newSongs)
            vm.Album = album;

        await Task.WhenAll(enrichTasks);

        if (!ct.IsCancellationRequested)
        {
            StatusMessage = newSongs.Count == 0
                ? "No new songs found in that playlist."
                : $"Added {newSongs.Count} song(s).";
        }
    }

    private async Task LoadSingleVideoAsync(string url, CancellationToken ct)
    {
        StatusMessage = "Loading video…";

        var song = await _playlistService.GetSingleVideoAsync(url, ct);

        if (Songs.Any(s => s.Id == song.Id))
        {
            StatusMessage = "That video is already in the list.";
            return;
        }

        var vm = new SongViewModel(song) { DownloadMode = SelectedDownloadMode };
        Songs.Add(vm);
        await EnrichSongAsync(vm, ct);

        if (!ct.IsCancellationRequested)
            StatusMessage = $"Added \"{song.Title}\".";
    }

    // Entry point for the companion browser extension (see Services/LocalApiServer): adds a single
    // video without disturbing whatever the user currently has typed in the URL box.
    public async Task AddFromExternalUrlAsync(string url)
    {
        var task = await Dispatcher.UIThread.InvokeAsync<Task>(() => AddFromExternalUrlCoreAsync(url));
        await task;
    }

    private async Task AddFromExternalUrlCoreAsync(string url)
    {
        try
        {
            if (_playlistService.IsVideoUrl(url))
                await LoadSingleVideoAsync(url, CancellationToken.None);
            else if (_playlistService.IsPlaylistUrl(url))
                await LoadFromPlaylistAsync(url, CancellationToken.None);
            else
                StatusMessage = "Browser extension sent an invalid YouTube URL.";
        }
        catch (Exception ex)
        {
            StatusMessage = $"Failed to add from browser: {ex.Message}";
        }
    }

    private async Task<string?> FetchPlaylistAlbumAsync(string url, CancellationToken ct)
    {
        try
        {
            return await _playlistService.GetPlaylistTitleAsync(url, ct);
        }
        catch
        {
            // Best-effort: some playlists (e.g. auto-generated radio mixes) have no fetchable title.
            return null;
        }
    }

    private async Task EnrichSongAsync(SongViewModel vm, CancellationToken ct)
    {
        var thumbnailTask = LoadThumbnailAsync(vm, ct);
        var uploadDateTask = LoadUploadDateAsync(vm, ct);
        await Task.WhenAll(thumbnailTask, uploadDateTask);
    }

    private async Task LoadThumbnailAsync(SongViewModel vm, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(vm.ThumbnailUrl))
            return;

        try
        {
            var bytes = await _httpClient.GetByteArrayAsync(vm.ThumbnailUrl, ct);
            using var stream = new MemoryStream(bytes);
            var bitmap = new Bitmap(stream);
            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                vm.Thumbnail = bitmap;
                vm.ThumbnailBytes = bytes;
            });
        }
        catch
        {
            // Best-effort: a missing thumbnail shouldn't block the rest of the list.
        }
    }

    private async Task LoadUploadDateAsync(SongViewModel vm, CancellationToken ct)
    {
        try
        {
            var uploadDate = await _playlistService.GetUploadDateAsync(vm.Url, ct);
            await Dispatcher.UIThread.InvokeAsync(() => vm.PublishDate = uploadDate);
        }
        catch
        {
            // Best-effort: leave publish date blank on failure.
        }
    }

    private bool CanDownloadAll() => Songs.Any(s => s.CanDownload);

    [RelayCommand(CanExecute = nameof(CanDownloadAll))]
    private Task DownloadAllAsync()
    {
        var eligible = Songs.Where(s => s.CanDownload).ToList();
        return Task.WhenAll(eligible.Select(DownloadOneAsync));
    }

    [RelayCommand(CanExecute = nameof(CanDownloadSong))]
    private Task DownloadSongAsync(SongViewModel song) => DownloadOneAsync(song);

    private bool CanDownloadSong(SongViewModel? song) => song?.CanDownload == true;

    [RelayCommand(CanExecute = nameof(CanCancelDownload))]
    private void CancelDownload(SongViewModel? song) => song?.DownloadCts?.Cancel();

    private bool CanCancelDownload(SongViewModel? song) => song?.IsActive == true;

    [RelayCommand(CanExecute = nameof(CanRemoveSong))]
    private void RemoveSong(SongViewModel? song)
    {
        if (song is null)
            return;

        song.DownloadCts?.Cancel();
        Songs.Remove(song);
    }

    private bool CanRemoveSong(SongViewModel? song) => song?.IsActive != true;

    // Real metadata from TheAudioDB takes precedence over our YouTube-derived guesses (playlist
    // name as Album, video-frame thumbnail as art) when a confident match is found — falling
    // straight back to those guesses otherwise, same as every other best-effort lookup here.
    private async Task<Mp3Metadata> BuildMetadataAsync(SongViewModel song, CancellationToken ct)
    {
        var album = song.Album;
        string? genre = null;
        var coverArt = song.ThumbnailBytes;

        try
        {
            var lookup = await _trackMetadataService.LookupAsync(song.Artist, song.Title, ct);
            if (lookup is not null)
            {
                // TheAudioDB sometimes returns "" rather than omitting the field entirely (e.g.
                // singles with no album) — treat that the same as "no value" so we don't clobber a
                // perfectly good YouTube-derived fallback with an empty tag.
                if (!string.IsNullOrWhiteSpace(lookup.Album))
                    album = lookup.Album;
                genre = lookup.Genre;
                if (lookup.CoverArt is { Length: > 0 })
                    coverArt = lookup.CoverArt;
            }
        }
        catch
        {
            // Best-effort: TheAudioDB being unreachable/rate-limited shouldn't block the download.
        }

        return new Mp3Metadata(song.Title, song.Artist, album, genre, coverArt);
    }

    private async Task DownloadOneAsync(SongViewModel song)
    {
        var cts = new CancellationTokenSource();
        song.DownloadCts = cts;
        song.Status = DownloadStatus.Downloading;
        song.Progress = 0;
        song.ErrorMessage = null;
        NotifySongCommandsCanExecuteChanged();

        try
        {
            await _downloadSemaphore.WaitAsync(cts.Token);
            try
            {
                Directory.CreateDirectory(OutputDirectory);

                var fileName = SongFileNaming.BuildBaseFileName(song.Title, song.Artist);
                var progress = new Progress<double>(p =>
                    Dispatcher.UIThread.Post(() =>
                    {
                        song.Status = p >= 1 ? DownloadStatus.Converting : DownloadStatus.Downloading;
                        song.Progress = p;
                    }));

                if (song.DownloadMode == DownloadMode.Video)
                {
                    await _downloadService.DownloadAsVideoAsync(
                        song.Url, OutputDirectory, fileName, song.Duration, progress, cts.Token);
                }
                else
                {
                    var metadata = await BuildMetadataAsync(song, cts.Token);
                    await _downloadService.DownloadAsMp3Async(
                        song.Url, OutputDirectory, fileName, metadata, song.Duration, progress, cts.Token);
                }

                song.Status = DownloadStatus.Completed;
            }
            finally
            {
                _downloadSemaphore.Release();
            }
        }
        catch (OperationCanceledException)
        {
            song.Status = DownloadStatus.Cancelled;
        }
        catch (Exception ex)
        {
            song.Status = DownloadStatus.Failed;
            song.ErrorMessage = ex.Message;
        }
        finally
        {
            song.DownloadCts = null;
            cts.Dispose();
            NotifySongCommandsCanExecuteChanged();
        }
    }

    private void NotifySongCommandsCanExecuteChanged()
    {
        DownloadAllCommand.NotifyCanExecuteChanged();
        DownloadSongCommand.NotifyCanExecuteChanged();
        CancelDownloadCommand.NotifyCanExecuteChanged();
        RemoveSongCommand.NotifyCanExecuteChanged();
    }
}
