# Youtube Downloader

A desktop app for downloading YouTube Music playlists and videos — as tagged MP3s or as MP4 video
files. Paste a playlist or single-video URL, review the queue, and download.

![Screenshot](docs/screenshot.png)

## Features

- **Playlists or single videos** — paste either kind of URL into the same box. Loading is
  additive, so pasting another URL adds to the existing queue instead of replacing it.
- **Audio or video downloads**, picked per load:
  - **Audio** → MP3, selectable bitrate (128/192/256/320 kbps).
  - **Video** → MP4, selectable resolution up to the best available (4K/1440p/1080p/720p/480p/360p,
    falling back automatically if a video doesn't offer the exact resolution picked).
- **Real ID3 tags on audio downloads** — title, artist, album, genre, and cover art. Album/genre/
  art are looked up from [TheAudioDB](https://www.theaudiodb.com) when a confident match exists,
  falling back to YouTube-derived guesses (playlist name as album, video thumbnail as art)
  otherwise.
- **Per-song control** — download, cancel, or remove any row individually; concurrent downloads are
  capped so a big playlist doesn't hammer YouTube.
- **Browser extension companion** (Chrome) — adds a button to YouTube video pages, and to embedded
  YouTube players on other sites, to send a video straight to the app's queue. See
  [`browser-extension/README.md`](browser-extension/README.md).

## Requirements

- [`ffmpeg`](https://ffmpeg.org) on your `PATH` (used for audio conversion). Not required if you
  use the Windows installer, which bundles it.

## Download

Pick whichever build matches your platform — self-contained, no .NET install required:

- **Windows**: `installer/windows` produces a proper installer (`setup.exe`) that also bundles
  `ffmpeg`, so nothing else needs installing. See below to build it yourself.
- **Windows / Linux (portable)**: build a self-contained single-file executable directly (see
  Building, below) — no installer, just an exe/binary you can run in place.

## Usage

1. Paste a YouTube Music playlist or video URL, choose **Audio** or **Video** mode, and click
   **Load**.
2. Once songs appear, click **Download** on a row, or **Download All** to start everything
   eligible at once.
3. Files are saved under your Music folder in a `MusicDownloader` subfolder.

## Building

Requires the .NET 10 SDK.

Build and run from source:
```
dotnet build src/MusicDownloader/MusicDownloader.csproj
dotnet run --project src/MusicDownloader
```

Run the test suite:
```
dotnet test tests/MusicDownloader.Tests
```

Publish a self-contained single-file build (swap `linux-x64` for `win-x64` on Windows):
```
dotnet publish src/MusicDownloader/MusicDownloader.csproj -c Release -r linux-x64 \
  --self-contained true -p:UseAppHost=true -p:PublishSingleFile=true -o publish/linux-x64
```

Build the Windows installer (run on Windows, requires the .NET SDK and
[Inno Setup](https://jrsoftware.org/isdl.php)):
```
pwsh installer/windows/build.ps1
```

## Project layout

- `src/MusicDownloader` — the app (Avalonia UI, .NET, MVVM).
- `tests/MusicDownloader.Tests` — xUnit test suite.
- `browser-extension` — the companion Chrome extension.
- `installer/windows` — Inno Setup installer script and build script.

See [`CLAUDE.md`](CLAUDE.md) for a detailed architecture write-up.
