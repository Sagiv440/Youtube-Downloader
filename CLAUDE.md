# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## What this is

A desktop app (Avalonia UI, .NET 10, MVVM), branded "Youtube Downloader", that takes a YouTube Music playlist or
single-video URL, lists the songs (thumbnail, title, artist, length, publish date), and downloads them either as
audio (MP3 with a selectable bitrate, or WAV/uncompressed PCM) or as video (MP4 with a selectable resolution up to
the best available). Audio downloads get embedded ID3 tags (title, artist, album, genre, cover art — album/genre/art
are looked up from TheAudioDB.com when a confident match exists, falling back to YouTube-derived guesses otherwise).
Loading is additive — pasting another URL appends to the existing list rather than replacing it, so multiple
playlists/videos can coexist in one queue. Audio vs. video mode is picked per load (a dropdown next to the URL box)
and stored per-song (`SongViewModel.DownloadMode`), changeable per-row afterward; audio bitrate/WAV-vs-MP3 and video
resolution are "current settings" read live at download time from `MainViewModel`, not seeded per-song.

## Commands

Build and run the app:
```
dotnet build src/MusicDownloader/MusicDownloader.csproj
dotnet run --project src/MusicDownloader
```

Run tests:
```
dotnet test tests/MusicDownloader.Tests
```
Run a single test: `dotnet test tests/MusicDownloader.Tests --filter FullyQualifiedName~SongFileNamingTests`

Requires `ffmpeg` installed and on `PATH` (used to convert downloaded audio to mp3). Not bundled for `dotnet run`/
`dotnet build`, Linux, or the raw `publish/win-x64` output — only the Windows installer (see below) bundles it.

Also requires `yt-dlp` plus a JavaScript runtime it can use (Deno or Node.js, on `PATH`). `YtDlpClient` looks for
yt-dlp in `%LOCALAPPDATA%/Youtube Downloader/tools/`, then next to the app, then on `PATH`. When downloads start
failing with YouTube errors, update it first (`yt-dlp -U`). The Windows installer bundles both.

### Environment quirk

Both csproj files set `AllowMissingPrunePackageData=true` and `UseAppHost=false`. Without these, `dotnet restore`
fails on this SDK/runtime combination (SDK 10.0.110 paired with runtime 10.0.10) with `NETSDK1226` and an apphost
`NU1101` resolution error. Keep these properties when editing the csproj files or restore will break again.

`global.json` pins the SDK to .NET 10 (any 10.0.x feature band); GitHub's runners also carry newer SDKs.

Never set an environment variable named `VERSION` (or `Version`) around a build: MSBuild reads environment
variables as properties, so a value like `v1.5.0` becomes the package version and restore fails, on CI only with an
unhelpful `MSB4181: RestoreTask returned false but did not log an error`. The release workflow uses `RELEASE_VERSION`.

### Known issue: `dotnet test` can hang on a full run

Running the *entire* `MainViewModelTests` class (or the whole suite) in one `dotnet test` invocation can
occasionally hang forever partway through, with the process reporting nothing until killed. This is a confirmed
upstream race condition in `Avalonia.Headless`'s `HeadlessUnitTestSession`
([Avalonia#21770](https://github.com/AvaloniaUI/Avalonia/issues/21770)): if an exception escapes during a
dispatched work item's cleanup stage, the session's internal dispatch consumer loop silently dies, and every
subsequent `AvaloniaTestHelper.RunAsync`-based test dispatched afterward hangs forever with no error reported —
not specific to any one test, not caused by test ordering, and reproduced with completely different subsets of
tests hanging on different runs. A fix ([Avalonia#21781](https://github.com/AvaloniaUI/Avalonia/pull/21781)) was
merged 2026-07-20 and backported to the `12.1.x` branch 2026-07-29, but no NuGet release containing it existed as
of 2026-08-22 (`Avalonia`/`Avalonia.Headless` were on `12.1.1`, the newest published version, which still exhibits
the hang) — re-check NuGet for a newer `12.1.x` patch and bump both csproj files' `Avalonia*` package versions in
lockstep when one ships, which should resolve this outright. Until then, if a full run hangs, either re-run it
(it's a race, not deterministic) or split it into smaller `--filter FullyQualifiedName~...` batches (non-`MainViewModelTests`
classes don't use the headless dispatcher at all and are unaffected).

### Windows installer

`installer/windows/` builds a `setup.exe` for Windows via Inno Setup. Run `installer/windows/build.ps1` on Windows
(requires the .NET SDK and the Inno Setup Compiler — https://jrsoftware.org/isdl.php — either on `PATH` or at its
default install location); it publishes a self-contained single-file win-x64 build to `publish/win-x64` and feeds
it to `MusicDownloader.iss`, which installs to Program Files (or per-user without elevation, via the installer's
own privilege prompt), adds a Start Menu group, an optional desktop shortcut, and an uninstaller.

Unlike every other distribution path, this installer bundles ffmpeg so end users don't have to install it
separately: `build.ps1` downloads gyan.dev's "essentials" Windows build the first time it's run, caching it (plus
its LICENSE) under `installer/windows/ffmpeg/` (gitignored, like `publish/` — delete the folder to pull a newer
ffmpeg later) since the extracted folder name is version-specific and the script locates `ffmpeg.exe`/`LICENSE` by
searching rather than assuming a fixed path. `MusicDownloader.iss` installs `ffmpeg.exe` directly alongside
`YoutubeDownloader.exe` (the app is branded "Youtube Downloader" and its compiled exe is named accordingly via
`<AssemblyName>` in `MusicDownloader.csproj`, even though the project/folder itself keeps the `MusicDownloader`
name), and `DownloadService.ResolveFfmpegPath` prefers a copy sitting next to the running exe over one on `PATH` —
so the bundled installer just works, while dev/Linux/raw-zip builds fall back to `PATH` exactly as
before. ffmpeg is GPL-licensed; the installer also carries `ffmpeg-LICENSE.txt` and a checked-in
`FFMPEG-NOTICE.txt` (pointing at the upstream/build source) into `{app}` to satisfy redistribution requirements —
`build.ps1` deliberately fails the build rather than bundling ffmpeg without a LICENSE file if one somehow isn't in
the downloaded archive.

`build.ps1` also bundles yt-dlp and Deno via `installer/windows/tools/` (gitignored), verifying each against its
published SHA-256. yt-dlp is re-downloaded on every build so a release never ships a stale one; Deno is cached.

## Architecture

- **Services/IPlaylistService, PlaylistService** — wraps `YoutubeExplode` to enumerate a playlist's videos (title,
  artist, duration, thumbnail come from the flat playlist listing), fetch a single video (for the single-video URL
  path), fetch a video's upload date, and fetch a playlist's title (used as the mp3 Album tag). `IsPlaylistUrl` /
  `IsVideoUrl` are thin wrappers around YoutubeExplode's `PlaylistId.TryParse` / `VideoId.TryParse`, used by
  `MainViewModel` to decide which load path a pasted URL takes. Interface exists so tests can substitute a fake
  instead of hitting the network.
- **Services/YtDlpClient** — runs `yt-dlp` to fetch one stream to a file, reporting progress and returning the codec.
  Deno is looked up in the same places and passed explicitly. Don't reintroduce in-app stream resolution: a
  hand-rolled InnerTube client plus hidden-browser PO tokens was tried and kept getting HTTP 403 partway through.
- **Services/IDownloadService, DownloadService** — downloads the best stream(s) for a video via `YtDlpClient` and
  shells out to `ffmpeg` to produce the final file:
  - `DownloadAsAudioAsync` takes an `AudioFormat` (`Mp3` or `Wav`). MP3 encodes at the caller-supplied bitrate
    (`-b:a {kbps}k -f mp3`); WAV is uncompressed PCM (`-ar 44100 -ac 2 -c:a pcm_s16le -f wav`, no bitrate — that's a
    lossy-compression concept that doesn't apply to PCM) — verified live for both: real download → TagLib readback
    → independent `ffprobe`, confirming correct codec/sample-rate/tags in each case. Writes ID3 tags
    (title/artist/album/genre/cover art) via TagLibSharp afterward (`WriteTags`).
  - `DownloadAsVideoAsync` takes a `VideoResolution` cap (`Best` or a specific height); downloads video-only and
    audio-only streams separately and muxes them into one `.mp4`. h264/av1 video and AAC audio are copied; any other
    codec is re-encoded (`libx264`/`aac`), decided per stream.
  - Both paths share the same working-file scheme: downloads can run concurrently (see below), so working files are
    named with a per-call GUID (no title: yt-dlp expands `$NAME` in output paths) and the public `{name}.{ext}` is only materialized via an atomic `File.Move`
    once conversion/muxing (and tagging, for audio) fully succeed — never written to directly, so a crash or
    cancellation mid-conversion can't leave a corrupt or half-written file at the public path. Both the ffmpeg
    invocation (`-f mp3`/`-f wav`/`-f mp4`) and, for audio, the TagLib call (`"taglib/mp3"`/`"taglib/wav"` mimetype
    override) explicitly force the format rather than inferring it from the working path's extension — the working
    path ends in `.tmp`, which none of ffmpeg/TagLib recognize by extension alone. Cancellation kills the ffmpeg
    child process (`Kill(entireProcessTree: true)`) and cleans up any partial output rather than leaving a zombie
    process or corrupt file. `ResolveFfmpegPath` prefers an `ffmpeg(.exe)` sitting next to the running executable
    over one on `PATH` — the Windows installer bundles ffmpeg there (see below); everywhere else nothing is
    bundled, so it falls through to `PATH` unchanged.
- **Services/SongFileNaming** — pure function that builds the output file name, deliberately kept separate from
  `DownloadService` so it stays unit-testable without touching the network or ffmpeg. Official YouTube music video
  titles usually already contain the artist name, so it only prefixes the artist when the title doesn't already
  contain it (avoids "Artist - Artist - Song.mp3").
- **Services/SongTitleCleaner** — pure function that strips a leading "{artist} - " prefix and repeatedly strips
  trailing "(...)"/"[...]" qualifiers (e.g. "(Official Video)", "[4K Remaster]") from a YouTube title, with a guard
  that returns the original title if stripping would leave it blank. Exists because TheAudioDB's search (see below)
  is exact-match, not fuzzy — verified live that searching with "(Official Video)" still in the title returns zero
  results.
- **Services/ITrackMetadataService, TrackMetadataService** — looks up real Album/Genre/cover art from TheAudioDB.com's
  free public API (`searchtrack.php`, shared test key `"123"`, no signup needed — 30 req/min, which is fine for a
  single-user desktop app). YouTube has no genuine genre or album data for a video; this is the only source of
  actually-correct (rather than best-guess) tags. Called lazily per-song right before each download, not during
  playlist load, so API calls are only spent on songs actually downloaded. Returns null on no match (common for
  non-mainstream tracks) rather than throwing, and the artist/track params are cleaned via `SongTitleCleaner` and
  `Uri.EscapeDataString`-encoded before the request.
- **ViewModels/MainViewModel.BuildMetadataAsync** — called from `DownloadOneAsync` right before
  `IDownloadService.DownloadAsAudioAsync` (only for audio downloads; video downloads skip this entirely). Starts
  from the YouTube-derived fallbacks (playlist-name Album, video-frame thumbnail as cover art, no genre), then calls
  `ITrackMetadataService.LookupAsync` in a try/catch (best-effort, same pattern as every other enrichment call in
  this file) and overrides Album/CoverArt only when the match's value is actually non-blank — TheAudioDB returns
  `""` rather than omitting the field for tracks with no known album, so a plain null-check isn't enough; check for
  blank/empty explicitly or a real fallback silently gets clobbered with nothing. Genre has no fallback (YouTube
  never had one) so it's taken from the match unconditionally. Returns an `AudioMetadata` (Title/Artist/Album/
  Genre/CoverArt) — named generically rather than "Mp3Metadata" since it now backs both MP3 and WAV output.
- **ViewModels/MainViewModel** — orchestrates load and download. Takes `IPlaylistService`/`IDownloadService`/
  `ITrackMetadataService` via a constructor (a parameterless ctor wires up the real implementations for the app;
  tests inject fakes). Loading is
  additive: `LoadPlaylistAsync` dispatches to `LoadFromPlaylistAsync` or `LoadSingleVideoAsync` based on the URL
  shape, appends to `Songs` rather than clearing it, and dedupes by song ID against the *whole* list (not just the
  new batch). A playlist's title is fetched once per load and assigned only to the songs added in that call (each
  `SongViewModel` carries its own `Album`) — this is deliberate: an earlier version used one shared field for the
  album, which caused songs from a playlist still downloading in the background to get mistagged if a second
  playlist was loaded before the first finished. Downloads are per-song (`DownloadOneAsync`), funnels both
  `DownloadAllCommand` (starts every `Pending`/`Failed`/`Cancelled` song) and the per-row `DownloadSongCommand`
  through a shared `SemaphoreSlim(2)` so overlapping downloads stay bounded instead of hammering YouTube.
  `CancelDownloadCommand` cancels one song's `CancellationTokenSource` without touching the others.
  `ClearDownloadedCommand` (the "Clear Downloaded" button next to "Download All") removes every `Completed` song
  from `Songs` — same as the per-row Remove button, this only tidies the queue and never deletes the actual
  downloaded file from disk. Output goes to a `Youtube Downloader` subfolder of the OS's Music or Videos library
  folder depending on `DownloadMode` (`AudioOutputDirectory`/`VideoOutputDirectory`, computed from
  `SpecialFolder.MyMusic`/`SpecialFolder.MyVideos`) — e.g. `%USERPROFILE%\Music\Youtube Downloader` and
  `%USERPROFILE%\Videos\Youtube Downloader` on Windows — rather than a shared folder under Downloads.
- **ViewModels/SongViewModel** — per-row state (thumbnail bitmap, download status/progress, per-song `Album` and
  `DownloadCts`). Exposes computed display strings (`LengthDisplay`, `PublishDateDisplay`, `StatusDisplay`) and
  computed booleans (`CanDownload`, `IsActive`) that drive which of the Download/Cancel/Remove buttons a row shows;
  all are re-raised via the CommunityToolkit `On<Prop>Changed` partial-method hooks whenever their underlying source
  property changes.
- Uses CommunityToolkit.Mvvm source generators (`[ObservableProperty]` on partial properties, `[RelayCommand]`,
  including parameterized `[RelayCommand]`s taking a `SongViewModel`) — don't hand-write backing fields or
  `INotifyPropertyChanged` boilerplate that the generator already produces.
- **Views/MainWindow.axaml** — per-row Download/Cancel/Remove buttons bind to `MainViewModel` commands from inside
  the `ItemsControl`'s `SongViewModel`-typed `DataTemplate` via `#RootWindow.DataContext.<Command>` with
  `x:CompileBindings="False"` on that button `StackPanel` — compiled bindings can't statically resolve through
  `DataContext` (typed `object`), so that one subtree falls back to classic/reflection binding.
- Tests that touch `MainViewModel` need `Avalonia.Headless` (see `tests/MusicDownloader.Tests/TestAppBuilder.cs` /
  `AvaloniaTestHelper.cs`) because `MainViewModel` posts to `Dispatcher.UIThread` for thumbnail/upload-date/progress
  updates, which deadlocks under a plain xUnit `[Fact]` with no Avalonia app pumping the dispatcher.
- **Services/LocalApiServer** — loopback-only `HttpListener` (`127.0.0.1:8642`) started from `App.axaml.cs` after
  `MainViewModel` is constructed. `POST /add` with `{"url": "..."}` calls `MainViewModel.AddFromExternalUrlAsync`,
  which is how `browser-extension/` (a separate Chrome extension, not part of the .NET solution) hands off a video
  URL without needing filesystem or process-launch access from the browser. `AddFromExternalUrlAsync` explicitly
  dispatches onto `Dispatcher.UIThread` and double-awaits (`await Dispatcher.UIThread.InvokeAsync<Task>(...)` then
  `await task`) rather than passing an async lambda directly to `InvokeAsync` — Avalonia's `InvokeAsync` resolves an
  async lambda to its `Action`-based overload, silently discarding the inner `Task` and returning as soon as the
  dispatch begins rather than when the work finishes; verified this the hard way, don't revert it. The HTTP response
  always reports success once the app accepts the URL, even if it turns out to be a duplicate already in the list —
  same no-op-on-duplicate behavior as pasting a URL into the app's own box, not treated as an error.

## Release workflow

Every new feature must go through this pipeline before it is considered done or released:

1. Implement the feature.
2. Run the `code_auditer` subagent to audit the changed code (correctness, security, robustness, consistency) and
   fix any issues it finds.
3. Run the `code_tester` subagent to add missing tests and run the full test suite. The feature is not release-ready
   until this passes.

Do not skip straight from implementation to "done" — always route through code_auditer then code_tester first.

Note: these are project-level subagents defined in `.claude/agents/`. A Claude Code session only discovers
`.claude/agents/*.md` files that existed when it started — if they were added mid-session they won't show up in that
session's available agent list. Start a new session to pick up newly added or changed agent definitions.
