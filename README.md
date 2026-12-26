# Youtube Downloader

I'm so sick of all these YouTube-to-mp3 websites that make you pay if you, god forbid, need to download more than one video.
Here is an app that can download whatever video you want and convert it to whatever format you want.

![Screenshot](docs/screenshot.png)

## Setup

### Windows
Download the setup file from the [**releases page**](https://github.com/Sagiv440/Youtube-Downloader/releases) and run it.
It includes everything the app needs (ffmpeg, yt-dlp and Deno), so there is nothing else to install.

To run the plain Windows binary instead, first install the tools it uses. Open **PowerShell** and run:
```
winget install Gyan.FFmpeg
winget install yt-dlp.yt-dlp
winget install DenoLand.Deno
```
Then download the Windows binary from the [**releases page**](https://github.com/Sagiv440/Youtube-Downloader/releases) and run it.

### Linux
Install the tools the app uses:
- [**ffmpeg**](https://ffmpeg.org), which converts the downloads into usable files:<br/>
  Ubuntu: `sudo apt install ffmpeg`<br/>
  Fedora: `sudo dnf install ffmpeg`<br/>
  Arch: `sudo pacman -S ffmpeg`
- [**yt-dlp**](https://github.com/yt-dlp/yt-dlp), which does the downloading. Distribution packages are often too old to
  work with YouTube, so install it from its own [installation guide](https://github.com/yt-dlp/yt-dlp/wiki/Installation)
  (for example `pipx install yt-dlp`).
- [**Deno**](https://deno.com) (or Node.js), which yt-dlp needs: `curl -fsSL https://deno.land/install.sh | sh`

Then download the latest Linux binary from the [**releases page**](https://github.com/Sagiv440/Youtube-Downloader/releases).

## How to Use
- **Find a video** - open YouTube, find a video or playlist you want, and copy its URL.
- **Load it into the app** - paste the URL into the field at the top of the app, select *Audio* or *Video*, and press **Load**.
  Loading another URL adds to the list instead of replacing it.
- **Sort through** - the app lists every video in that URL. **It can load whole playlists at once.**
- **Download** - press **Download All** and watch it do its magic, or download specific videos one by one.
  **Clear Downloaded** tidies finished videos out of the list (the files stay on disk).

Audio goes to `Music/Youtube Downloader` and video goes to `Videos/Youtube Downloader` in your user folder.

## What can it do?
### Audio
- **Download whole playlists** - load a whole playlist from YouTube Music and download all of it.
- **Format/Compression** - MP3 (128/192/256/320 kbps) or WAV (uncompressed).
- **Real ID3 tags** - title, artist, album, genre and cover art. Album, genre and art are looked up from
  [TheAudioDB](https://www.theaudiodb.com) when a confident match exists, falling back to YouTube-derived guesses
  (playlist name as album, video thumbnail as art) otherwise.

### Video
- **Download whole video playlists** - like courses and multipart tutorials.
- **Resolution limit** - choose the highest resolution to download (up to the best available), saved as MP4.

**One-click browser extension companion (Chrome)** - send videos from YouTube to the app with one
[`click`](https://github.com/Sagiv440/Youtube-Downloader/releases/latest/download/YoutubeDownloader-Chrome-extension.zip).

## Troubleshooting
- **Downloads suddenly fail** - YouTube changes often, and an old yt-dlp stops working. Update it:
  `winget upgrade yt-dlp.yt-dlp` on Windows, or `pipx upgrade yt-dlp` on Linux. With the Windows setup, install the
  latest release, or put a newer [`yt-dlp.exe`](https://github.com/yt-dlp/yt-dlp/releases/latest) in
  `%LOCALAPPDATA%\Youtube Downloader\tools` (the app uses a copy there first).
- **Nothing loads at all** - check that YouTube opens in your browser. A firewall, VPN or content filter that blocks
  YouTube blocks the app too.

## Building

Requires the .NET 10 SDK, plus the tools listed under Setup to actually download.

Build and run from source:
```
dotnet build src/MusicDownloader/MusicDownloader.csproj
dotnet run --project src/MusicDownloader
```

Run the tests:
```
dotnet test tests/MusicDownloader.Tests
```

Publish a self-contained single-file build. The output contains only the app, not the tools it needs.

**Windows** (output: `publish/win-x64/YoutubeDownloader.exe`)
```
dotnet publish src/MusicDownloader/MusicDownloader.csproj -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -p:UseAppHost=true -p:DebugType=none -o publish/win-x64
```
**Linux** (output: `publish/linux-x64/YoutubeDownloader`)
```
dotnet publish src/MusicDownloader/MusicDownloader.csproj -c Release -r linux-x64 --self-contained -p:PublishSingleFile=true -p:UseAppHost=true -p:DebugType=none -o publish/linux-x64
```

Build the Windows installer (on Windows, with [Inno Setup](https://jrsoftware.org/isdl.php) installed). Run from
the repository folder, replacing `1.5.0` with the release's version:
```
powershell -ExecutionPolicy Bypass -File installer\windows\build.ps1 -Version 1.5.0
```
This publishes the app, downloads ffmpeg, the latest yt-dlp and Deno (each checked against its published checksum),
and writes `installer/windows/output/YoutubeDownloaderSetup-1.5.0.exe`.

To publish a release, push a version tag (`git tag v1.5.0`, then `git push origin v1.5.0`) or run the **Release**
workflow from the Actions tab. It builds the installer, the Windows and Linux zips and the browser extension zip,
and creates a draft release with them for you to review and publish.
