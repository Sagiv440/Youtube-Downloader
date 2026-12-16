; Inno Setup script for Youtube Downloader.
; Compile with the Inno Setup Compiler (ISCC.exe): https://jrsoftware.org/isdl.php
; Expects a self-contained single-file win-x64 publish to already exist at ..\..\publish\win-x64,
; a bundled ffmpeg.exe (+ LICENSE) at .\ffmpeg\, and yt-dlp.exe + deno.exe (+ licenses) at .\tools\ --
; build.ps1 produces all of it in one step.

#define MyAppName "Youtube Downloader"
#ifndef MyAppVersion
  #define MyAppVersion "1.0.0"
#endif
#define MyAppPublisher "Sagiv Reuben"
#define MyAppExeName "YoutubeDownloader.exe"
#define MyAppIcon "..\..\src\MusicDownloader\Assets\play.ico"
#define PublishDir "..\..\publish\win-x64"
#define FfmpegDir "ffmpeg"
#define ToolsDir "tools"

[Setup]
AppId={{4A6C1F2E-6C9B-4C8A-9B2E-7B1D6E9F3C21}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher={#MyAppPublisher}
DefaultDirName={autopf}\{#MyAppName}
DefaultGroupName={#MyAppName}
DisableProgramGroupPage=yes
UninstallDisplayIcon={app}\{#MyAppExeName}
OutputDir=output
OutputBaseFilename=YoutubeDownloaderSetup-{#MyAppVersion}
SetupIconFile={#MyAppIcon}
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
; Lets a non-admin choose a per-user install instead of requiring elevation.
PrivilegesRequiredOverridesAllowed=dialog
; Use "x64" instead of "x64compatible" if compiling with Inno Setup older than 6.3.
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[InstallDelete]
; The exe was renamed from MusicDownloader.exe to YoutubeDownloader.exe. AppId (above) is unchanged
; so upgrades install in place over the old {app} folder rather than a clean reinstall -- without
; this, the old exe would be left behind orphaned alongside the new one after an upgrade.
Type: files; Name: "{app}\MusicDownloader.exe"

[Files]
; Excludes *.pdb: DebugType=none (see build.ps1) suppresses pdb generation for our own assembly, but
; libSkiaSharp/libHarfBuzzSharp ship their own pdbs as NuGet content -- ~100 MB combined of debug
; symbols nobody but us would ever use, excluded here rather than fighting publish flags for them.
Source: "{#PublishDir}\*"; DestDir: "{app}"; Excludes: "*.pdb"; Flags: ignoreversion recursesubdirs createallsubdirs
; Bundled so users don't have to separately install ffmpeg -- DownloadService looks for ffmpeg.exe
; next to the app's exe before falling back to PATH (see ResolveFfmpegPath in DownloadService.cs).
Source: "{#FfmpegDir}\ffmpeg.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#FfmpegDir}\LICENSE"; DestDir: "{app}"; DestName: "ffmpeg-LICENSE.txt"; Flags: ignoreversion
Source: "FFMPEG-NOTICE.txt"; DestDir: "{app}"; Flags: ignoreversion
; yt-dlp does the YouTube downloading and needs Deno to run; YtDlpClient looks for both next to the exe.
Source: "{#ToolsDir}\yt-dlp.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#ToolsDir}\deno.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#ToolsDir}\*.txt"; DestDir: "{app}"; Flags: ignoreversion
Source: "YTDLP-DENO-NOTICE.txt"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{group}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"
Name: "{group}\Uninstall {#MyAppName}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "{cm:LaunchProgram,{#MyAppName}}"; Flags: nowait postinstall skipifsilent
