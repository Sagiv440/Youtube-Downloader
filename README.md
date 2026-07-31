# Youtube Downloader

I'm so sick of all this youtube to mp3 websites that make you pay if you god forbid need more the on video
here is an app that can download what video that you want and convert it to whatever you want.

![Screenshot](docs/screenshot.png)

## Setup
### Windows <br/>
Go to the release page and download the windows setup file [**here**](https://github.com/Sagiv440/Youtube-Downloader/releases). this will auto install the app on to your computer.<br/>
if you want to install the app manually you will need to install [**ffmpeg**](https://ffmpeg.org)<br/>
- launch **Power Shell** as Adminstrator and run `winget install ffmpeg`
- download and run the windows birary.


### Linux<br/>
- you will frist need to install [**ffmpeg**](https://ffmpeg.org) that the tool that convert the row data to usable file.<br/>
Ubuntu: `sudo apt install ffmpeg`<br/>
Fedora: `sudo dnf install ffmpeg`<br/>
Arch: `sudo pacman -S ffmpeg`<br/>
- then download the linux latest release binary [**here**](https://github.com/Sagiv440/Youtube-Downloader/releases).


## How to Use
- **Find a video** - just open youtube and find a video you want to download and copy it url.
- **Load to the App** - in the app paced the video's url in the url field at the top of the app, select: *Audio* or *Video* and press press **load**
- **Sort Through** - know the will list all the available videos in this url. **the app can load hole playlists at once**
- **Download** - know that all is set just press the **Download all** and watch it do it's magic. you can also download specific videos.<br/> All files are downloaded to `Downloads/Youtube Downloader` - audio goes in the `Music` folder, video goes in the `Video` folder.
## Features

- **Playlists or single videos** — paste either kind of URL into the same box. Loading is
  additive, so pasting another URL adds to the existing queue instead of replacing it.
- **Audio or video downloads**, picked per load:
  - **Audio** → MP3 (selectable bitrate: 128/192/256/320 kbps) or WAV (uncompressed).
  - **Video** → MP4, selectable resolution up to the best available (4K/1440p/1080p/720p/480p/360p,
    falling back automatically if a video doesn't offer the exact resolution picked).
- **Real ID3 tags on audio downloads** — title, artist, album, genre, and cover art. Album/genre/
  art are looked up from [TheAudioDB](https://www.theaudiodb.com) when a confident match exists,
  falling back to YouTube-derived guesses (playlist name as album, video thumbnail as art)
  otherwise.
- **Per-song control** — download, cancel, or remove any row individually; concurrent downloads are
  capped so a big playlist doesn't hammer YouTube. **Clear Downloaded** clears every finished row
  out of the queue in one click (doesn't touch the files already saved to disk).
- **Browser extension companion** (Chrome) — adds a button to YouTube video pages, and to embedded
  YouTube players on other sites, to send a video straight to the app's queue. See
  [`browser-extension/README.md`](browser-extension/README.md).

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
