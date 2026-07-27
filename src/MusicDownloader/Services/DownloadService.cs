using System.Diagnostics;
using MusicDownloader.Models;
using YoutubeExplode;
using YoutubeExplode.Exceptions;
using YoutubeExplode.Videos.Streams;

namespace MusicDownloader.Services;

public sealed class DownloadService : IDownloadService
{
    // YouTube's bot-detection layer intermittently (and falsely) reports videos that are actually
    // available as "unavailable" when fetching the streaming manifest; retrying almost always clears it.
    private const int MaxManifestAttempts = 4;

    private readonly YoutubeClient _youtube = new();

    public async Task DownloadAsMp3Async(
        string videoUrl,
        string outputDirectory,
        string fileNameWithoutExtension,
        Mp3Metadata metadata,
        IProgress<double>? progress = null,
        CancellationToken ct = default)
    {
        var streamManifest = await GetManifestWithRetryAsync(videoUrl, ct);
        var audioStreamInfo = streamManifest.GetAudioOnlyStreams().GetWithHighestBitrate()
            ?? throw new InvalidOperationException("No audio stream available for this video.");

        Directory.CreateDirectory(outputDirectory);

        var safeName = SanitizeFileName(fileNameWithoutExtension);
        var finalPath = Path.Combine(outputDirectory, $"{safeName}.mp3");

        // Downloads now run concurrently (up to MaxConcurrentDownloads), so two different videos that
        // sanitize to the same base name (e.g. identical title/artist, different video IDs) must not
        // share working files while in flight. Scope the temp/working paths with a unique suffix and
        // only materialize finalPath via an atomic move once everything has fully succeeded.
        var uniqueSuffix = Guid.NewGuid().ToString("N");
        var tempPath = Path.Combine(outputDirectory, $"{safeName}.{uniqueSuffix}.{audioStreamInfo.Container.Name}.tmp");
        var tempMp3Path = Path.Combine(outputDirectory, $"{safeName}.{uniqueSuffix}.mp3.tmp");

        try
        {
            await _youtube.Videos.Streams.DownloadAsync(audioStreamInfo, tempPath, progress, ct);
            await ConvertToMp3Async(tempPath, tempMp3Path, ct);
            WriteTags(tempMp3Path, metadata);
            File.Move(tempMp3Path, finalPath, overwrite: true);
        }
        finally
        {
            if (File.Exists(tempPath))
                File.Delete(tempPath);
            if (File.Exists(tempMp3Path))
                File.Delete(tempMp3Path);
        }
    }

    private async Task<StreamManifest> GetManifestWithRetryAsync(string videoUrl, CancellationToken ct)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return await _youtube.Videos.Streams.GetManifestAsync(videoUrl, ct);
            }
            catch (VideoUnavailableException) when (attempt < MaxManifestAttempts)
            {
                await Task.Delay(TimeSpan.FromSeconds(2 * attempt), ct);
            }
        }
    }

    private static void WriteTags(string mp3Path, Mp3Metadata metadata)
    {
        // mp3Path is a ".mp3.tmp" working file (see DownloadAsMp3Async), so TagLib can't infer the
        // format from the extension the way it normally would — tell it explicitly instead.
        using var file = TagLib.File.Create(mp3Path, "taglib/mp3", TagLib.ReadStyle.None);

        file.Tag.Title = metadata.Title;
        file.Tag.Performers = [metadata.Artist];
        file.Tag.AlbumArtists = [metadata.Artist];

        if (!string.IsNullOrWhiteSpace(metadata.Album))
            file.Tag.Album = metadata.Album;

        if (!string.IsNullOrWhiteSpace(metadata.Genre))
            file.Tag.Genres = [metadata.Genre];

        if (metadata.CoverArt is { Length: > 0 } coverArt)
        {
            file.Tag.Pictures =
            [
                new TagLib.Picture(new TagLib.ByteVector(coverArt))
                {
                    Type = TagLib.PictureType.FrontCover,
                    MimeType = "image/jpeg",
                },
            ];
        }

        file.Save();
    }

    private static async Task ConvertToMp3Async(string inputPath, string outputPath, CancellationToken ct)
    {
        var ffmpegPath = ResolveFfmpegPath();
        var startInfo = new ProcessStartInfo(ffmpegPath)
        {
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        startInfo.ArgumentList.Add("-y");
        startInfo.ArgumentList.Add("-nostdin");
        startInfo.ArgumentList.Add("-i");
        startInfo.ArgumentList.Add(inputPath);
        startInfo.ArgumentList.Add("-vn");
        startInfo.ArgumentList.Add("-ar");
        startInfo.ArgumentList.Add("44100");
        startInfo.ArgumentList.Add("-ac");
        startInfo.ArgumentList.Add("2");
        startInfo.ArgumentList.Add("-b:a");
        startInfo.ArgumentList.Add("192k");
        // Force the mp3 muxer explicitly rather than letting ffmpeg infer it from outputPath's
        // extension — the working path ends in ".tmp" so extension-sniffing would otherwise fail.
        startInfo.ArgumentList.Add("-f");
        startInfo.ArgumentList.Add("mp3");
        startInfo.ArgumentList.Add(outputPath);

        using var process = Process.Start(startInfo)
            ?? throw new InvalidOperationException($"Failed to start ffmpeg ('{ffmpegPath}'). Is it installed and on PATH?");

        var stderrTask = process.StandardError.ReadToEndAsync(ct);

        try
        {
            await process.WaitForExitAsync(ct);
        }
        catch (OperationCanceledException)
        {
            try { process.Kill(entireProcessTree: true); } catch { /* best-effort */ }
            // Observe stderrTask so its (expected) fault from the killed process doesn't surface as an
            // unobserved task exception later.
            try { await stderrTask; } catch { /* best-effort */ }
            throw;
        }

        if (process.ExitCode != 0)
        {
            var stderr = await stderrTask;
            throw new InvalidOperationException($"ffmpeg failed (exit code {process.ExitCode}): {stderr}");
        }
    }

    // The Windows installer bundles ffmpeg.exe next to MusicDownloader.exe so end users don't have to
    // install it separately; prefer that copy when present. Everywhere else (dev builds, Linux, the raw
    // published zip) ffmpeg is still expected on PATH, per CLAUDE.md.
    private static string ResolveFfmpegPath()
    {
        var exeName = OperatingSystem.IsWindows() ? "ffmpeg.exe" : "ffmpeg";
        var bundledPath = Path.Combine(AppContext.BaseDirectory, exeName);
        return File.Exists(bundledPath) ? bundledPath : "ffmpeg";
    }

    private static string SanitizeFileName(string name)
    {
        var sanitized = name;
        foreach (var c in Path.GetInvalidFileNameChars())
            sanitized = sanitized.Replace(c, '_');
        return sanitized.Trim();
    }
}
