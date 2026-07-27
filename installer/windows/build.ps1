# Publishes MusicDownloader as a self-contained single-file win-x64 build, then
# compiles it into a setup.exe with Inno Setup. Run on Windows with the .NET SDK
# and Inno Setup (https://jrsoftware.org/isdl.php) installed.
#
# Usage: pwsh installer\windows\build.ps1 [-Version 1.2.0]

param(
    [string]$Version = "1.0.0"
)

$ErrorActionPreference = "Stop"

$repoRoot = Resolve-Path "$PSScriptRoot\..\.."
$publishDir = Join-Path $repoRoot "publish\win-x64"

# Clean any previous publish output first so stale files from an earlier build
# (e.g. a prior non-self-contained or non-single-file publish) can't get swept
# into [Files] and bundled into the installer alongside the current build.
if (Test-Path $publishDir) {
    Remove-Item -Recurse -Force $publishDir
}

Write-Host "Publishing self-contained win-x64 build..."
# UseAppHost=true overrides the csproj default (set to false only to work around the restore-time
# NU1101 issue described in CLAUDE.md's "Environment quirk") -- self-contained/single-file publish
# requires an apphost and fails with NETSDK1067 without this override. DebugType=none suppresses
# .pdb generation; without it, dotnet emits full portable pdbs for every native dependency
# (libSkiaSharp.pdb alone is ~84 MB) that are useless to end users and would roughly double the
# installer size for no benefit.
dotnet publish "$repoRoot\src\MusicDownloader\MusicDownloader.csproj" `
    -c Release -r win-x64 --self-contained `
    -p:PublishSingleFile=true -p:UseAppHost=true -p:DebugType=none `
    -o "$publishDir"
if ($LASTEXITCODE -ne 0) {
    throw "dotnet publish failed with exit code $LASTEXITCODE"
}

# Bundle ffmpeg so end users don't have to install it separately (DownloadService looks for
# ffmpeg.exe next to MusicDownloader.exe before falling back to PATH). Cached under
# installer/windows/ffmpeg/ (gitignored, like publish/) so this only downloads once; delete
# that folder to pull a newer ffmpeg build later.
$ffmpegDir = Join-Path $PSScriptRoot "ffmpeg"
$ffmpegExe = Join-Path $ffmpegDir "ffmpeg.exe"
$ffmpegLicense = Join-Path $ffmpegDir "LICENSE"
# Check both the exe and the LICENSE file, not just the exe: if a previous run downloaded and
# copied ffmpeg.exe but then failed before/while copying the LICENSE (e.g. archive layout changed),
# a stale ffmpeg.exe would otherwise make later runs skip re-downloading and leave LICENSE missing,
# which then fails at ISCC time instead of here.
if (-not (Test-Path $ffmpegExe) -or -not (Test-Path $ffmpegLicense)) {
    Write-Host "ffmpeg.exe/LICENSE not found in $ffmpegDir -- downloading a Windows build to bundle..."
    New-Item -ItemType Directory -Force -Path $ffmpegDir | Out-Null

    $tempDir = Join-Path ([System.IO.Path]::GetTempPath()) ("musicdownloader-ffmpeg-" + [guid]::NewGuid())
    New-Item -ItemType Directory -Force -Path $tempDir | Out-Null
    $zipPath = Join-Path $tempDir "ffmpeg.zip"

    try {
        # Redirects to the latest "essentials" build; the extracted folder name is version-specific,
        # so locate ffmpeg.exe/LICENSE by searching rather than assuming a fixed path.
        Invoke-WebRequest -Uri "https://www.gyan.dev/ffmpeg/builds/ffmpeg-release-essentials.zip" -OutFile $zipPath -TimeoutSec 120
        Expand-Archive -Path $zipPath -DestinationPath $tempDir -Force

        $extractedExe = Get-ChildItem -Path $tempDir -Recurse -Filter "ffmpeg.exe" | Select-Object -First 1
        if (-not $extractedExe) {
            throw "Could not find ffmpeg.exe inside the downloaded archive."
        }
        Copy-Item $extractedExe.FullName $ffmpegExe -Force

        $extractedLicense = Get-ChildItem -Path $tempDir -Recurse -File |
            Where-Object { $_.Name -eq "LICENSE" -or $_.Name -eq "LICENSE.txt" } |
            Select-Object -First 1
        if (-not $extractedLicense) {
            throw "Could not find a LICENSE file inside the downloaded archive -- required for redistribution, refusing to bundle ffmpeg without it."
        }
        Copy-Item $extractedLicense.FullName $ffmpegLicense -Force
    }
    finally {
        Remove-Item -Recurse -Force $tempDir -ErrorAction SilentlyContinue
    }

    Write-Host "Bundled ffmpeg into $ffmpegDir."
}

$isccCmd = Get-Command ISCC.exe -ErrorAction SilentlyContinue
if ($isccCmd) {
    $iscc = $isccCmd.Source
} else {
    $candidate = "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe"
    if (Test-Path $candidate) {
        $iscc = $candidate
    } else {
        throw "Inno Setup Compiler (ISCC.exe) not found on PATH or in the default install location. Install it from https://jrsoftware.org/isdl.php."
    }
}

Write-Host "Building installer (version $Version)..."
& $iscc "/DMyAppVersion=$Version" "$PSScriptRoot\MusicDownloader.iss"
if ($LASTEXITCODE -ne 0) {
    throw "ISCC.exe failed with exit code $LASTEXITCODE"
}

Write-Host "Done. Installer written to $PSScriptRoot\output\MusicDownloaderSetup-$Version.exe"
