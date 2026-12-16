# Youtube Downloader

I'm so sick of all these YouTube-to-mp3 websites that make you pay if you, god forbid, need to download more than one video.
Here is an app that can download whatever video you want and convert it to whatever format you want.

![Screenshot](docs/screenshot.png)

## Setup
### Windows <br/>
Go to the release page and download the Windows setup file [**here**](https://github.com/Sagiv440/Youtube-Downloader/releases). This will auto-install the app onto your computer.<br/>
If you want to install the app manually, you will need to install [**ffmpeg**](https://ffmpeg.org)<br/>
- launch **PowerShell** as Administrator and run `winget install ffmpeg`
- also install [**yt-dlp**](https://github.com/yt-dlp/yt-dlp) and [**Deno**](https://deno.com) (or Node.js), which handle the YouTube download itself
- download and run the Windows binary.


### Linux<br/>
- you will first need to install [**ffmpeg**](https://ffmpeg.org), the tool that converts the raw data to a usable file.<br/>
Ubuntu: `sudo apt install ffmpeg`<br/>
Fedora: `sudo dnf install ffmpeg`<br/>
Arch: `sudo pacman -S ffmpeg`<br/>
- also install an up-to-date [**yt-dlp**](https://github.com/yt-dlp/yt-dlp) and [**Deno**](https://deno.com) (or Node.js), which handle the YouTube download itself<br/>
- then download the latest Linux release binary [**here**](https://github.com/Sagiv440/Youtube-Downloader/releases).


## How to Use
- **Find a video** - just open YouTube and find a video you want to download and copy its URL.
- **Load to the App** - in the app, paste the video's URL in the URL field at the top of the app, select *Audio* or *Video*, and press **Load**
- **Sort Through** - now it will list all the available videos in this URL. **The app can load whole playlists at once**
- **Download** - now that all is set just press **Download all** and watch it do its magic. You can also download specific videos.<br/> Audio downloads go to `Music/Youtube Downloader`, video downloads go to `Videos/Youtube Downloader`.

## What can it do ?
### Audio
- **Download whole playlist** - load a whole playlist from YouTube Music directly into the app and auto-download all of them.
- **Format/Compression** - configure the type and quality of the file: MP3 (selectable bitrate: 128/192/256/320 kbps) or WAV (uncompressed).
- **Real ID3 tags on audio downloads** — title, artist, album, genre, and cover art. Album/genre/
  art are looked up from [TheAudioDB](https://www.theaudiodb.com) when a confident match exists,
  falling back to YouTube-derived guesses (playlist name as album, video thumbnail as art)
  otherwise.

### Video
- **Download whole video playlist** - load the whole playlist from YouTube, like courses and multipart tutorials.
- **Resolution constraint** - constrain the resolution of the video being downloaded.

**One-click Browser extension companion (Chrome)** - download your videos from YouTube with one [`click`](https://github.com/Sagiv440/Youtube-Downloader/releases/download/v1.2.0/YoutubeDownloader-Chrome-extension.zip).


## Building

Requires the .NET 10 SDK.

Build and run from source:
```
dotnet build src/MusicDownloader/MusicDownloader.csproj
dotnet run --project src/MusicDownloader
```

Publish a self-contained single-file build:<br/>
 **Windows** <br/>
```
dotnet publish src/MusicDownloader/MusicDownloader.csproj -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -p:UseAppHost=true -p:DebugType=none -o publish/win-x64
```
**Linux** <br/>
```
dotnet publish src/MusicDownloader/MusicDownloader.csproj -c Release -r linux-x64 --self-contained -p:PublishSingleFile=true -p:UseAppHost=true -p:DebugType=none -o publish/linux-x64
```

Build the Windows installer (run on Windows, requires the .NET SDK and
[Inno Setup](https://jrsoftware.org/isdl.php)):
```
pwsh installer/windows/build.ps1
```
