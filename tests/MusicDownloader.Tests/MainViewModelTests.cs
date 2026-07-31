using MusicDownloader.Models;
using MusicDownloader.Tests.Fakes;
using MusicDownloader.ViewModels;

namespace MusicDownloader.Tests;

public class MainViewModelTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

    private static Song MakeSong(string id, string title = "Title", string artist = "Artist") =>
        new(id, $"https://youtube.com/watch?v={id}", title, artist, TimeSpan.FromMinutes(3), null);

    [Fact]
    public Task LoadPlaylist_AppendsToExistingSongs_InsteadOfReplacing() => AvaloniaTestHelper.RunAsync(async () =>
    {
        var playlists = new FakePlaylistService();
        playlists.AddPlaylist("urlA", "Album A", MakeSong("song1"), MakeSong("song2"));
        playlists.AddPlaylist("urlB", "Album B", MakeSong("song3"));

        var vm = new MainViewModel(playlists, new FakeDownloadService(), new FakeTrackMetadataService());

        vm.PlaylistUrl = "urlA";
        await vm.LoadPlaylistCommand.ExecuteAsync(null).WaitAsync(Timeout);
        Assert.Equal(2, vm.Songs.Count);

        vm.PlaylistUrl = "urlB";
        await vm.LoadPlaylistCommand.ExecuteAsync(null).WaitAsync(Timeout);

        // Both loads' songs are present -- the second load appended rather than replacing the first.
        Assert.Equal(3, vm.Songs.Count);
        Assert.Equal(["song1", "song2", "song3"], vm.Songs.Select(s => s.Id));
    });

    [Fact]
    public Task LoadPlaylist_DedupesById_AgainstTheWholeExistingList() => AvaloniaTestHelper.RunAsync(async () =>
    {
        var playlists = new FakePlaylistService();
        playlists.AddPlaylist("urlA", "Album A", MakeSong("song1"), MakeSong("song2"));
        // song2 reappears in a second, otherwise-different playlist (e.g. re-loading an overlapping playlist).
        playlists.AddPlaylist("urlB", "Album B", MakeSong("song2"), MakeSong("song3"));

        var vm = new MainViewModel(playlists, new FakeDownloadService(), new FakeTrackMetadataService());

        vm.PlaylistUrl = "urlA";
        await vm.LoadPlaylistCommand.ExecuteAsync(null).WaitAsync(Timeout);

        vm.PlaylistUrl = "urlB";
        await vm.LoadPlaylistCommand.ExecuteAsync(null).WaitAsync(Timeout);

        Assert.Equal(["song1", "song2", "song3"], vm.Songs.Select(s => s.Id));
    });

    [Fact]
    public Task LoadPlaylist_AssignsAlbumPerLoad_NotSharedAcrossLoads() => AvaloniaTestHelper.RunAsync(async () =>
    {
        // Regression test: previously the album was tracked in a single field shared across loads, so
        // loading playlist B while playlist A's songs were still around would mistag A's songs with B's
        // album. Album is now stored per-song, assigned only to the batch that introduced it.
        var playlists = new FakePlaylistService();
        playlists.AddPlaylist("urlA", "Album A", MakeSong("song1"));
        playlists.AddPlaylist("urlB", "Album B", MakeSong("song2"));

        var vm = new MainViewModel(playlists, new FakeDownloadService(), new FakeTrackMetadataService());

        vm.PlaylistUrl = "urlA";
        await vm.LoadPlaylistCommand.ExecuteAsync(null).WaitAsync(Timeout);

        vm.PlaylistUrl = "urlB";
        await vm.LoadPlaylistCommand.ExecuteAsync(null).WaitAsync(Timeout);

        var song1 = vm.Songs.Single(s => s.Id == "song1");
        var song2 = vm.Songs.Single(s => s.Id == "song2");
        Assert.Equal("Album A", song1.Album);
        Assert.Equal("Album B", song2.Album);
    });

    [Fact]
    public Task LoadSingleVideo_SkipsAdd_WhenAlreadyInList() => AvaloniaTestHelper.RunAsync(async () =>
    {
        var playlists = new FakePlaylistService();
        playlists.AddPlaylist("urlA", "Album A", MakeSong("song1"));
        playlists.AddVideo("videoUrl", MakeSong("song1"));

        var vm = new MainViewModel(playlists, new FakeDownloadService(), new FakeTrackMetadataService());

        vm.PlaylistUrl = "urlA";
        await vm.LoadPlaylistCommand.ExecuteAsync(null).WaitAsync(Timeout);

        vm.PlaylistUrl = "videoUrl";
        await vm.LoadPlaylistCommand.ExecuteAsync(null).WaitAsync(Timeout);

        Assert.Single(vm.Songs);
        Assert.Equal("That video is already in the list.", vm.StatusMessage);
    });

    [Fact]
    public Task DownloadAll_OnlyStartsEligibleSongs_AndIsSafeToInvokeRepeatedly() =>
        AvaloniaTestHelper.RunAsync(async () =>
        {
            var playlists = new FakePlaylistService();
            playlists.AddPlaylist("urlA", "Album A", MakeSong("song1"), MakeSong("song2"), MakeSong("song3"));
            var downloads = new FakeDownloadService();

            var vm = new MainViewModel(playlists, downloads, new FakeTrackMetadataService());
            vm.PlaylistUrl = "urlA";
            await vm.LoadPlaylistCommand.ExecuteAsync(null).WaitAsync(Timeout);

            // song3 is already completed (e.g. from a previous run) and must not be re-downloaded.
            vm.Songs.Single(s => s.Id == "song3").Status = DownloadStatus.Completed;

            var firstRun = vm.DownloadAllCommand.ExecuteAsync(null);
            await Task.WhenAll(
                downloads.WaitUntilStartedAsync("https://youtube.com/watch?v=song1"),
                downloads.WaitUntilStartedAsync("https://youtube.com/watch?v=song2")).WaitAsync(Timeout);

            Assert.Equal(2, downloads.ActiveCount);

            // Clicking "Download All" again while song1/song2 are still downloading must not start them twice.
            var secondRun = vm.DownloadAllCommand.ExecuteAsync(null);

            downloads.Complete("https://youtube.com/watch?v=song1");
            downloads.Complete("https://youtube.com/watch?v=song2");
            await Task.WhenAll(firstRun, secondRun).WaitAsync(Timeout);

            Assert.Equal(2, downloads.CompletedCalls.Count);
            Assert.Equal(DownloadStatus.Completed, vm.Songs.Single(s => s.Id == "song1").Status);
            Assert.Equal(DownloadStatus.Completed, vm.Songs.Single(s => s.Id == "song2").Status);
            Assert.Equal(DownloadStatus.Completed, vm.Songs.Single(s => s.Id == "song3").Status);
        });

    [Fact]
    public Task DownloadAll_LimitsConcurrencyToTwo() => AvaloniaTestHelper.RunAsync(async () =>
    {
        Console.WriteLine("T0 start " + Environment.CurrentManagedThreadId);
        var playlists = new FakePlaylistService();
        playlists.AddPlaylist(
            "urlA", "Album A", MakeSong("song1"), MakeSong("song2"), MakeSong("song3"));
        var downloads = new FakeDownloadService();

        var vm = new MainViewModel(playlists, downloads, new FakeTrackMetadataService());
        vm.PlaylistUrl = "urlA";
        Console.WriteLine("T1 before load " + Environment.CurrentManagedThreadId);
        await vm.LoadPlaylistCommand.ExecuteAsync(null).WaitAsync(Timeout);
        Console.WriteLine("T2 after load " + Environment.CurrentManagedThreadId);

        var run = vm.DownloadAllCommand.ExecuteAsync(null);
        Console.WriteLine("T3 after ExecuteAsync call " + Environment.CurrentManagedThreadId);

        await Task.WhenAll(
            downloads.WaitUntilStartedAsync("https://youtube.com/watch?v=song1"),
            downloads.WaitUntilStartedAsync("https://youtube.com/watch?v=song2")).WaitAsync(Timeout);
        Console.WriteLine("T4 after first two started " + Environment.CurrentManagedThreadId);

        // Give a well-behaved implementation a moment to (incorrectly) start the third download, if it were
        // going to; the semaphore should be holding it back.
        var thirdStarted = downloads.WaitUntilStartedAsync("https://youtube.com/watch?v=song3");
        var wonRace = await Task.WhenAny(thirdStarted, Task.Delay(TimeSpan.FromMilliseconds(200)));
        Console.WriteLine("T5 after race " + Environment.CurrentManagedThreadId);
        Assert.NotSame(thirdStarted, wonRace);
        Assert.Equal(2, downloads.ActiveCount);
        Console.WriteLine("T6 asserted active count " + Environment.CurrentManagedThreadId);

        downloads.Complete("https://youtube.com/watch?v=song1");
        Console.WriteLine("T7 completed song1, awaiting third " + Environment.CurrentManagedThreadId);
        await thirdStarted.WaitAsync(Timeout);
        Console.WriteLine("T8 third started " + Environment.CurrentManagedThreadId);

        downloads.Complete("https://youtube.com/watch?v=song2");
        downloads.Complete("https://youtube.com/watch?v=song3");
        Console.WriteLine("T9 completed 2 and 3, awaiting run " + Environment.CurrentManagedThreadId);
        await run.WaitAsync(Timeout);
        Console.WriteLine("T10 run finished " + Environment.CurrentManagedThreadId);

        Assert.Equal(2, downloads.MaxObservedConcurrency);
        Assert.All(vm.Songs, s => Assert.Equal(DownloadStatus.Completed, s.Status));
        Console.WriteLine("T11 done");
    });

    [Fact]
    public Task CancelDownload_StopsInFlightDownload_AndMarksItCancelled() => AvaloniaTestHelper.RunAsync(async () =>
    {
        var playlists = new FakePlaylistService();
        playlists.AddPlaylist("urlA", "Album A", MakeSong("song1"));
        var downloads = new FakeDownloadService();

        var vm = new MainViewModel(playlists, downloads, new FakeTrackMetadataService());
        vm.PlaylistUrl = "urlA";
        await vm.LoadPlaylistCommand.ExecuteAsync(null).WaitAsync(Timeout);
        var song = vm.Songs.Single();

        var run = vm.DownloadSongCommand.ExecuteAsync(song);
        await downloads.WaitUntilStartedAsync(song.Url).WaitAsync(Timeout);

        Assert.True(vm.CancelDownloadCommand.CanExecute(song));
        vm.CancelDownloadCommand.Execute(song);

        await run.WaitAsync(Timeout);

        Assert.Equal(DownloadStatus.Cancelled, song.Status);
        Assert.Null(song.DownloadCts);
        Assert.True(vm.DownloadSongCommand.CanExecute(song));
    });

    [Fact]
    public Task RemoveSong_RemovesFromCollection_AndCancelsAnyActiveDownload() =>
        AvaloniaTestHelper.RunAsync(async () =>
        {
            var playlists = new FakePlaylistService();
            playlists.AddPlaylist("urlA", "Album A", MakeSong("song1"));
            var downloads = new FakeDownloadService();

            var vm = new MainViewModel(playlists, downloads, new FakeTrackMetadataService());
            vm.PlaylistUrl = "urlA";
            await vm.LoadPlaylistCommand.ExecuteAsync(null).WaitAsync(Timeout);
            var song = vm.Songs.Single();

            var run = vm.DownloadSongCommand.ExecuteAsync(song);
            await downloads.WaitUntilStartedAsync(song.Url).WaitAsync(Timeout);

            vm.RemoveSongCommand.Execute(song);
            Assert.Empty(vm.Songs);

            await run.WaitAsync(Timeout);
            Assert.Equal(DownloadStatus.Cancelled, song.Status);
        });

    [Fact]
    public Task DownloadSong_OnFailure_SetsFailedStatusAndBecomesRetryable() => AvaloniaTestHelper.RunAsync(async () =>
    {
        var playlists = new FakePlaylistService();
        playlists.AddPlaylist("urlA", "Album A", MakeSong("song1"));
        var downloads = new FakeDownloadService();
        downloads.UrlsThatShouldFail.Add("https://youtube.com/watch?v=song1");

        var vm = new MainViewModel(playlists, downloads, new FakeTrackMetadataService());
        vm.PlaylistUrl = "urlA";
        await vm.LoadPlaylistCommand.ExecuteAsync(null).WaitAsync(Timeout);
        var song = vm.Songs.Single();

        await vm.DownloadSongCommand.ExecuteAsync(song).WaitAsync(Timeout);

        // All of these are applied together in one dispatched block in DownloadOneAsync (Status,
        // ErrorMessage, DownloadCts, and the command-can-execute notification) -- assert the whole
        // set together, the same way the Completed/Cancelled paths are covered elsewhere, so a
        // regression that lands one piece without the others (e.g. Status flips to Failed but
        // DownloadCts is stale, or the Cancel button stays enabled) would be caught here too.
        Assert.Equal(DownloadStatus.Failed, song.Status);
        Assert.Equal("simulated failure", song.ErrorMessage);
        Assert.Null(song.DownloadCts);
        Assert.True(song.CanDownload);
        Assert.True(vm.DownloadSongCommand.CanExecute(song));
        Assert.False(vm.CancelDownloadCommand.CanExecute(song));
        Assert.True(vm.RemoveSongCommand.CanExecute(song));
    });

    [Fact]
    public Task Download_UsesMetadataLookupMatch_ToOverrideAlbumAndCoverArtAndSetGenre() =>
        AvaloniaTestHelper.RunAsync(async () =>
        {
            var playlists = new FakePlaylistService();
            playlists.AddPlaylist("urlA", "Album A", MakeSong("song1", title: "Song Title", artist: "Some Artist"));
            var downloads = new FakeDownloadService();
            var trackMetadata = new FakeTrackMetadataService();
            var coverArt = new byte[] { 1, 2, 3 };
            trackMetadata.AddMatch(
                "Some Artist", "Song Title", new TrackMetadataResult("Real Album", "Pop", coverArt));

            var vm = new MainViewModel(playlists, downloads, trackMetadata);
            vm.PlaylistUrl = "urlA";
            await vm.LoadPlaylistCommand.ExecuteAsync(null).WaitAsync(Timeout);
            var song = vm.Songs.Single();

            var run = vm.DownloadSongCommand.ExecuteAsync(song);
            await downloads.WaitUntilStartedAsync(song.Url).WaitAsync(Timeout);
            downloads.Complete(song.Url);
            await run.WaitAsync(Timeout);

            var metadata = downloads.CompletedCalls.Single().Metadata;
            Assert.Equal("Real Album", metadata.Album);
            Assert.Equal("Pop", metadata.Genre);
            Assert.Equal(coverArt, metadata.CoverArt);
        });

    [Fact]
    public Task Download_FallsBackToYouTubeDerivedMetadata_WhenLookupHasNoMatch() =>
        AvaloniaTestHelper.RunAsync(async () =>
        {
            var playlists = new FakePlaylistService();
            playlists.AddPlaylist("urlA", "Album A", MakeSong("song1", title: "Song Title", artist: "Some Artist"));
            var downloads = new FakeDownloadService();
            // Unconfigured fake -- no match added, matching the common case of a video with no
            // TheAudioDB entry at all.
            var trackMetadata = new FakeTrackMetadataService();

            var vm = new MainViewModel(playlists, downloads, trackMetadata);
            vm.PlaylistUrl = "urlA";
            await vm.LoadPlaylistCommand.ExecuteAsync(null).WaitAsync(Timeout);
            var song = vm.Songs.Single();

            var run = vm.DownloadSongCommand.ExecuteAsync(song);
            await downloads.WaitUntilStartedAsync(song.Url).WaitAsync(Timeout);
            downloads.Complete(song.Url);
            await run.WaitAsync(Timeout);

            var metadata = downloads.CompletedCalls.Single().Metadata;
            Assert.Equal("Album A", metadata.Album);
            Assert.Null(metadata.CoverArt);
            Assert.Null(metadata.Genre);
        });

    [Fact]
    public Task Download_DoesNotClobberFallbackAlbumWithBlankStringFromMatch() =>
        AvaloniaTestHelper.RunAsync(async () =>
        {
            // Regression guard for the audit's empty-string-vs-null fix: TheAudioDB can return ""
            // (not null) for a track with no known album, and that must not overwrite a perfectly
            // good YouTube-derived Album fallback with a blank tag.
            var playlists = new FakePlaylistService();
            playlists.AddPlaylist("urlA", "Album A", MakeSong("song1", title: "Song Title", artist: "Some Artist"));
            var downloads = new FakeDownloadService();
            var trackMetadata = new FakeTrackMetadataService();
            trackMetadata.AddMatch("Some Artist", "Song Title", new TrackMetadataResult("", "", null));

            var vm = new MainViewModel(playlists, downloads, trackMetadata);
            vm.PlaylistUrl = "urlA";
            await vm.LoadPlaylistCommand.ExecuteAsync(null).WaitAsync(Timeout);
            var song = vm.Songs.Single();

            var run = vm.DownloadSongCommand.ExecuteAsync(song);
            await downloads.WaitUntilStartedAsync(song.Url).WaitAsync(Timeout);
            downloads.Complete(song.Url);
            await run.WaitAsync(Timeout);

            var metadata = downloads.CompletedCalls.Single().Metadata;
            Assert.Equal("Album A", metadata.Album);
            Assert.Null(metadata.CoverArt);
        });

    [Fact]
    public Task LoadPlaylist_SeedsNewSongs_WithSelectedDownloadMode() => AvaloniaTestHelper.RunAsync(async () =>
    {
        var playlists = new FakePlaylistService();
        playlists.AddPlaylist("urlA", "Album A", MakeSong("song1"));
        playlists.AddPlaylist("urlB", "Album B", MakeSong("song2"));

        var vm = new MainViewModel(playlists, new FakeDownloadService(), new FakeTrackMetadataService());

        // Default mode (Audio): no regression to existing pre-video-feature behavior.
        vm.PlaylistUrl = "urlA";
        await vm.LoadPlaylistCommand.ExecuteAsync(null).WaitAsync(Timeout);
        Assert.Equal(DownloadMode.Audio, vm.Songs.Single(s => s.Id == "song1").DownloadMode);

        // Switching the load-button dropdown to Video only affects songs loaded afterward.
        vm.SelectedDownloadMode = DownloadMode.Video;
        vm.PlaylistUrl = "urlB";
        await vm.LoadPlaylistCommand.ExecuteAsync(null).WaitAsync(Timeout);
        Assert.Equal(DownloadMode.Video, vm.Songs.Single(s => s.Id == "song2").DownloadMode);
        Assert.Equal(DownloadMode.Audio, vm.Songs.Single(s => s.Id == "song1").DownloadMode);
    });

    [Fact]
    public Task Download_WhenSongModeIsAudio_UsesMp3Path_AndLooksUpMetadata() =>
        AvaloniaTestHelper.RunAsync(async () =>
        {
            var playlists = new FakePlaylistService();
            playlists.AddPlaylist("urlA", "Album A", MakeSong("song1", title: "Song Title", artist: "Some Artist"));
            var downloads = new FakeDownloadService();
            var trackMetadata = new FakeTrackMetadataService();

            var vm = new MainViewModel(playlists, downloads, trackMetadata);
            vm.PlaylistUrl = "urlA";
            await vm.LoadPlaylistCommand.ExecuteAsync(null).WaitAsync(Timeout);
            var song = vm.Songs.Single();
            Assert.Equal(DownloadMode.Audio, song.DownloadMode);

            var run = vm.DownloadSongCommand.ExecuteAsync(song);
            await downloads.WaitUntilStartedAsync(song.Url).WaitAsync(Timeout);
            downloads.Complete(song.Url);
            await run.WaitAsync(Timeout);

            Assert.Equal(DownloadStatus.Completed, song.Status);
            Assert.Single(downloads.CompletedCalls);
            Assert.Empty(downloads.CompletedVideoCalls);
            Assert.Contains(("Some Artist", "Song Title"), trackMetadata.Calls);
        });

    [Fact]
    public Task Download_WhenSongModeIsVideo_UsesVideoPath_AndSkipsMetadataLookup() =>
        AvaloniaTestHelper.RunAsync(async () =>
        {
            var playlists = new FakePlaylistService();
            playlists.AddPlaylist("urlA", "Album A", MakeSong("song1", title: "Song Title", artist: "Some Artist"));
            var downloads = new FakeDownloadService();
            var trackMetadata = new FakeTrackMetadataService();

            var vm = new MainViewModel(playlists, downloads, trackMetadata);
            vm.SelectedDownloadMode = DownloadMode.Video;
            vm.PlaylistUrl = "urlA";
            await vm.LoadPlaylistCommand.ExecuteAsync(null).WaitAsync(Timeout);
            var song = vm.Songs.Single();
            Assert.Equal(DownloadMode.Video, song.DownloadMode);

            var run = vm.DownloadSongCommand.ExecuteAsync(song);
            await downloads.WaitUntilStartedAsync(song.Url).WaitAsync(Timeout);
            downloads.Complete(song.Url);
            await run.WaitAsync(Timeout);

            Assert.Equal(DownloadStatus.Completed, song.Status);
            Assert.Single(downloads.CompletedVideoCalls);
            Assert.Empty(downloads.CompletedCalls);
            Assert.Empty(trackMetadata.Calls);
        });

    [Fact]
    public Task Download_UsesPerSongDownloadMode_NotTheGlobalSelectedMode() =>
        AvaloniaTestHelper.RunAsync(async () =>
        {
            // The row-level dropdown lets a user flip an individual song to Video after it was loaded
            // while the global "next load" selector was still Audio (and vice versa) -- the per-song
            // value, not SelectedDownloadMode, must govern which download path actually runs.
            var playlists = new FakePlaylistService();
            playlists.AddPlaylist("urlA", "Album A", MakeSong("song1"));
            var downloads = new FakeDownloadService();

            var vm = new MainViewModel(playlists, downloads, new FakeTrackMetadataService());
            vm.PlaylistUrl = "urlA";
            await vm.LoadPlaylistCommand.ExecuteAsync(null).WaitAsync(Timeout);
            var song = vm.Songs.Single();
            Assert.Equal(DownloadMode.Audio, song.DownloadMode);

            // Simulate the per-row dropdown being switched to Video; SelectedDownloadMode is untouched.
            song.DownloadMode = DownloadMode.Video;

            var run = vm.DownloadSongCommand.ExecuteAsync(song);
            await downloads.WaitUntilStartedAsync(song.Url).WaitAsync(Timeout);
            downloads.Complete(song.Url);
            await run.WaitAsync(Timeout);

            Assert.Equal(DownloadMode.Audio, vm.SelectedDownloadMode);
            Assert.Single(downloads.CompletedVideoCalls);
            Assert.Empty(downloads.CompletedCalls);
        });

    [Fact]
    public Task Download_RoutesEachModeToItsOwnOutputDirectory_NotASharedOne() =>
        AvaloniaTestHelper.RunAsync(async () =>
        {
            // Regression guard: an Audio-mode song must land in AudioOutputDirectory and a Video-mode
            // song must land in VideoOutputDirectory -- not both silently sharing one directory (e.g.
            // from a flipped ternary or a future refactor hoisting a single shared directory back out),
            // which the previous single-OutputDirectory test coverage would never have caught.
            var playlists = new FakePlaylistService();
            playlists.AddPlaylist("urlA", "Album A", MakeSong("audioSong"));
            playlists.AddPlaylist("urlB", "Album B", MakeSong("videoSong"));
            var downloads = new FakeDownloadService();

            var vm = new MainViewModel(playlists, downloads, new FakeTrackMetadataService());

            vm.PlaylistUrl = "urlA";
            await vm.LoadPlaylistCommand.ExecuteAsync(null).WaitAsync(Timeout);
            var audioSong = vm.Songs.Single(s => s.Id == "audioSong");
            Assert.Equal(DownloadMode.Audio, audioSong.DownloadMode);

            vm.SelectedDownloadMode = DownloadMode.Video;
            vm.PlaylistUrl = "urlB";
            await vm.LoadPlaylistCommand.ExecuteAsync(null).WaitAsync(Timeout);
            var videoSong = vm.Songs.Single(s => s.Id == "videoSong");
            Assert.Equal(DownloadMode.Video, videoSong.DownloadMode);

            var audioRun = vm.DownloadSongCommand.ExecuteAsync(audioSong);
            await downloads.WaitUntilStartedAsync(audioSong.Url).WaitAsync(Timeout);
            downloads.Complete(audioSong.Url);
            await audioRun.WaitAsync(Timeout);

            var videoRun = vm.DownloadSongCommand.ExecuteAsync(videoSong);
            await downloads.WaitUntilStartedAsync(videoSong.Url).WaitAsync(Timeout);
            downloads.Complete(videoSong.Url);
            await videoRun.WaitAsync(Timeout);

            Assert.Equal(MainViewModel.AudioOutputDirectory, downloads.CompletedCalls.Single().OutputDirectory);
            Assert.Equal(MainViewModel.VideoOutputDirectory, downloads.CompletedVideoCalls.Single().OutputDirectory);
            Assert.NotEqual(MainViewModel.AudioOutputDirectory, MainViewModel.VideoOutputDirectory);
        });

    [Fact]
    public Task SelectedDownloadMode_DrivesIsAudioAndIsVideoModeSelected_MutuallyExclusively() =>
        AvaloniaTestHelper.RunAsync(async () =>
        {
            var vm = new MainViewModel(new FakePlaylistService(), new FakeDownloadService(), new FakeTrackMetadataService());

            // Default mode is Audio.
            Assert.Equal(DownloadMode.Audio, vm.SelectedDownloadMode);
            Assert.True(vm.IsAudioModeSelected);
            Assert.False(vm.IsVideoModeSelected);

            vm.SelectedDownloadMode = DownloadMode.Video;
            Assert.False(vm.IsAudioModeSelected);
            Assert.True(vm.IsVideoModeSelected);

            vm.SelectedDownloadMode = DownloadMode.Audio;
            Assert.True(vm.IsAudioModeSelected);
            Assert.False(vm.IsVideoModeSelected);

            await Task.CompletedTask;
        });

    [Fact]
    public Task DefaultSettings_MatchDocumentedDefaults() => AvaloniaTestHelper.RunAsync(async () =>
    {
        var vm = new MainViewModel(new FakePlaylistService(), new FakeDownloadService(), new FakeTrackMetadataService());

        Assert.Equal(192, vm.SelectedAudioBitrateKbps);
        Assert.Equal(MainViewModel.VideoResolutionOptions[0], vm.SelectedVideoResolutionOption);
        Assert.Equal(VideoResolution.Best, vm.SelectedVideoResolutionOption.Value);

        await Task.CompletedTask;
    });

    [Fact]
    public Task Download_InAudioMode_UsesSelectedAudioBitrate() => AvaloniaTestHelper.RunAsync(async () =>
    {
        var playlists = new FakePlaylistService();
        playlists.AddPlaylist("urlA", "Album A", MakeSong("song1"));
        var downloads = new FakeDownloadService();

        var vm = new MainViewModel(playlists, downloads, new FakeTrackMetadataService());
        vm.PlaylistUrl = "urlA";
        await vm.LoadPlaylistCommand.ExecuteAsync(null).WaitAsync(Timeout);
        var song = vm.Songs.Single();

        vm.SelectedAudioBitrateKbps = 320;

        var run = vm.DownloadSongCommand.ExecuteAsync(song);
        await downloads.WaitUntilStartedAsync(song.Url).WaitAsync(Timeout);
        downloads.Complete(song.Url);
        await run.WaitAsync(Timeout);

        Assert.Equal(320, downloads.CompletedCalls.Single().BitrateKbps);
    });

    [Fact]
    public Task Download_InVideoMode_UsesSelectedVideoResolution() => AvaloniaTestHelper.RunAsync(async () =>
    {
        var playlists = new FakePlaylistService();
        playlists.AddPlaylist("urlA", "Album A", MakeSong("song1"));
        var downloads = new FakeDownloadService();

        var vm = new MainViewModel(playlists, downloads, new FakeTrackMetadataService());
        vm.SelectedDownloadMode = DownloadMode.Video;
        vm.PlaylistUrl = "urlA";
        await vm.LoadPlaylistCommand.ExecuteAsync(null).WaitAsync(Timeout);
        var song = vm.Songs.Single();

        vm.SelectedVideoResolutionOption = MainViewModel.VideoResolutionOptions.Single(o => o.Value == VideoResolution.R720);

        var run = vm.DownloadSongCommand.ExecuteAsync(song);
        await downloads.WaitUntilStartedAsync(song.Url).WaitAsync(Timeout);
        downloads.Complete(song.Url);
        await run.WaitAsync(Timeout);

        Assert.Equal(VideoResolution.R720, downloads.CompletedVideoCalls.Single().Resolution);
    });

    [Fact]
    public Task Download_UsesSettingsValueAtDownloadTime_NotAtLoadTime() => AvaloniaTestHelper.RunAsync(async () =>
    {
        // Unlike DownloadMode (seeded per-song at load time), the audio/video settings are read live
        // right before the download starts -- changing them after a song is loaded, but before it's
        // downloaded, must affect that download.
        var playlists = new FakePlaylistService();
        playlists.AddPlaylist("urlA", "Album A", MakeSong("song1"));
        var downloads = new FakeDownloadService();

        var vm = new MainViewModel(playlists, downloads, new FakeTrackMetadataService());
        vm.PlaylistUrl = "urlA";
        await vm.LoadPlaylistCommand.ExecuteAsync(null).WaitAsync(Timeout);
        var song = vm.Songs.Single();

        // Setting in effect at load time is the default (192kbps); change it afterward.
        Assert.Equal(192, vm.SelectedAudioBitrateKbps);
        vm.SelectedAudioBitrateKbps = 256;

        var run = vm.DownloadSongCommand.ExecuteAsync(song);
        await downloads.WaitUntilStartedAsync(song.Url).WaitAsync(Timeout);
        downloads.Complete(song.Url);
        await run.WaitAsync(Timeout);

        Assert.Equal(256, downloads.CompletedCalls.Single().BitrateKbps);
    });

    [Fact]
    public Task SongCommands_CanExecute_ReflectsSongState() => AvaloniaTestHelper.RunAsync(async () =>
    {
        var playlists = new FakePlaylistService();
        playlists.AddPlaylist("urlA", "Album A", MakeSong("song1"));
        var downloads = new FakeDownloadService();

        var vm = new MainViewModel(playlists, downloads, new FakeTrackMetadataService());
        vm.PlaylistUrl = "urlA";
        await vm.LoadPlaylistCommand.ExecuteAsync(null).WaitAsync(Timeout);
        var song = vm.Songs.Single();

        // Pending: can download and remove, cannot cancel.
        Assert.True(vm.DownloadSongCommand.CanExecute(song));
        Assert.False(vm.CancelDownloadCommand.CanExecute(song));
        Assert.True(vm.RemoveSongCommand.CanExecute(song));

        var run = vm.DownloadSongCommand.ExecuteAsync(song);
        await downloads.WaitUntilStartedAsync(song.Url).WaitAsync(Timeout);

        // Downloading: cannot download again or be removed, but can be cancelled.
        Assert.False(vm.DownloadSongCommand.CanExecute(song));
        Assert.True(vm.CancelDownloadCommand.CanExecute(song));
        Assert.False(vm.RemoveSongCommand.CanExecute(song));

        downloads.Complete(song.Url);
        await run.WaitAsync(Timeout);

        // Completed: cannot download again, cannot cancel, can be removed.
        Assert.False(vm.DownloadSongCommand.CanExecute(song));
        Assert.False(vm.CancelDownloadCommand.CanExecute(song));
        Assert.True(vm.RemoveSongCommand.CanExecute(song));
    });

    [Fact]
    public Task ClearDownloaded_RemovesOnlyCompletedSongs() => AvaloniaTestHelper.RunAsync(async () =>
    {
        var playlists = new FakePlaylistService();
        playlists.AddPlaylist(
            "urlA", "Album A", MakeSong("song1"), MakeSong("song2"), MakeSong("song3"), MakeSong("song4"));
        var downloads = new FakeDownloadService();
        downloads.UrlsThatShouldFail.Add("https://youtube.com/watch?v=song3");

        var vm = new MainViewModel(playlists, downloads, new FakeTrackMetadataService());
        vm.PlaylistUrl = "urlA";
        await vm.LoadPlaylistCommand.ExecuteAsync(null).WaitAsync(Timeout);

        // song1: completed. song2: still downloading. song3: failed. song4: pending (untouched).
        var run1 = vm.DownloadSongCommand.ExecuteAsync(vm.Songs.Single(s => s.Id == "song1"));
        await downloads.WaitUntilStartedAsync("https://youtube.com/watch?v=song1").WaitAsync(Timeout);
        downloads.Complete("https://youtube.com/watch?v=song1");
        await run1.WaitAsync(Timeout);

        var run2 = vm.DownloadSongCommand.ExecuteAsync(vm.Songs.Single(s => s.Id == "song2"));
        await downloads.WaitUntilStartedAsync("https://youtube.com/watch?v=song2").WaitAsync(Timeout);

        await vm.DownloadSongCommand.ExecuteAsync(vm.Songs.Single(s => s.Id == "song3")).WaitAsync(Timeout);

        Assert.Equal(DownloadStatus.Completed, vm.Songs.Single(s => s.Id == "song1").Status);
        Assert.Equal(DownloadStatus.Downloading, vm.Songs.Single(s => s.Id == "song2").Status);
        Assert.Equal(DownloadStatus.Failed, vm.Songs.Single(s => s.Id == "song3").Status);
        Assert.Equal(DownloadStatus.Pending, vm.Songs.Single(s => s.Id == "song4").Status);

        vm.ClearDownloadedCommand.Execute(null);

        Assert.Equal(["song2", "song3", "song4"], vm.Songs.Select(s => s.Id));

        downloads.Complete("https://youtube.com/watch?v=song2");
        await run2.WaitAsync(Timeout);
    });

    [Fact]
    public Task ClearDownloadedCommand_CanExecute_BecomesTrueOnceASongCompletes() =>
        AvaloniaTestHelper.RunAsync(async () =>
        {
            var playlists = new FakePlaylistService();
            playlists.AddPlaylist("urlA", "Album A", MakeSong("song1"));
            var downloads = new FakeDownloadService();

            var vm = new MainViewModel(playlists, downloads, new FakeTrackMetadataService());
            vm.PlaylistUrl = "urlA";
            await vm.LoadPlaylistCommand.ExecuteAsync(null).WaitAsync(Timeout);
            var song = vm.Songs.Single();

            Assert.False(vm.ClearDownloadedCommand.CanExecute(null));

            var run = vm.DownloadSongCommand.ExecuteAsync(song);
            await downloads.WaitUntilStartedAsync(song.Url).WaitAsync(Timeout);
            Assert.False(vm.ClearDownloadedCommand.CanExecute(null));

            downloads.Complete(song.Url);
            await run.WaitAsync(Timeout);

            Assert.True(vm.ClearDownloadedCommand.CanExecute(null));

            vm.ClearDownloadedCommand.Execute(null);
            Assert.Empty(vm.Songs);
        });

    [Fact]
    public Task SelectedAudioFormat_DrivesIsMp3AudioFormatSelected() => AvaloniaTestHelper.RunAsync(async () =>
    {
        var vm = new MainViewModel(new FakePlaylistService(), new FakeDownloadService(), new FakeTrackMetadataService());

        // Default format is Mp3.
        Assert.Equal(AudioFormat.Mp3, vm.SelectedAudioFormat);
        Assert.True(vm.IsMp3AudioFormatSelected);

        vm.SelectedAudioFormat = AudioFormat.Wav;
        Assert.False(vm.IsMp3AudioFormatSelected);

        vm.SelectedAudioFormat = AudioFormat.Mp3;
        Assert.True(vm.IsMp3AudioFormatSelected);

        await Task.CompletedTask;
    });

    [Fact]
    public Task Download_WhenWavFormatSelected_PassesWavFormatThrough_ToDownloadService() =>
        AvaloniaTestHelper.RunAsync(async () =>
        {
            // Regression guard: a stray hardcoded AudioFormat.Mp3 anywhere along the DownloadOneAsync
            // path would silently ignore the user's WAV choice, and nothing else here would catch it.
            var playlists = new FakePlaylistService();
            playlists.AddPlaylist("urlA", "Album A", MakeSong("song1"));
            var downloads = new FakeDownloadService();

            var vm = new MainViewModel(playlists, downloads, new FakeTrackMetadataService());
            vm.PlaylistUrl = "urlA";
            await vm.LoadPlaylistCommand.ExecuteAsync(null).WaitAsync(Timeout);
            var song = vm.Songs.Single();

            vm.SelectedAudioFormat = AudioFormat.Wav;

            var run = vm.DownloadSongCommand.ExecuteAsync(song);
            await downloads.WaitUntilStartedAsync(song.Url).WaitAsync(Timeout);
            downloads.Complete(song.Url);
            await run.WaitAsync(Timeout);

            Assert.Equal(AudioFormat.Wav, downloads.CompletedCalls.Single().Format);
        });
}
