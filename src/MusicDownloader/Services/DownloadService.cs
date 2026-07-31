using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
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

    public async Task DownloadAsAudioAsync(
        string videoUrl,
        string outputDirectory,
        string fileNameWithoutExtension,
        AudioMetadata metadata,
        AudioFormat format = AudioFormat.Mp3,
        int bitrateKbps = 192,
        TimeSpan? duration = null,
        IProgress<double>? progress = null,
        CancellationToken ct = default)
    {
        var streamManifest = await GetManifestWithRetryAsync(videoUrl, ct);
        var audioStreamInfo = streamManifest.GetAudioOnlyStreams().GetWithHighestBitrate()
            ?? throw new InvalidOperationException("No audio stream available for this video.");

        Directory.CreateDirectory(outputDirectory);

        var extension = format == AudioFormat.Wav ? "wav" : "mp3";
        var safeName = SanitizeFileName(fileNameWithoutExtension);
        var finalPath = Path.Combine(outputDirectory, $"{safeName}.{extension}");

        // Downloads now run concurrently (up to MaxConcurrentDownloads), so two different videos that
        // sanitize to the same base name (e.g. identical title/artist, different video IDs) must not
        // share working files while in flight. Scope the temp/working paths with a unique suffix and
        // only materialize finalPath via an atomic move once everything has fully succeeded.
        var uniqueSuffix = Guid.NewGuid().ToString("N");
        var tempPath = Path.Combine(outputDirectory, $"{safeName}.{uniqueSuffix}.{audioStreamInfo.Container.Name}.tmp");
        var tempOutputPath = Path.Combine(outputDirectory, $"{safeName}.{uniqueSuffix}.{extension}.tmp");

        try
        {
            await _youtube.Videos.Streams.DownloadAsync(audioStreamInfo, tempPath, progress, ct);
            // Reuses the same progress instance: once the download above reports 1.0, MainViewModel
            // flips the UI to "Converting" — RunFfmpegAsync then keeps reporting further via ffmpeg's
            // own "time=" output (values > 1) so that state shows live progress instead of sitting frozen.
            await ConvertToAudioAsync(tempPath, tempOutputPath, format, bitrateKbps, progress, duration, ct);
            WriteTags(tempOutputPath, format, metadata);
            File.Move(tempOutputPath, finalPath, overwrite: true);
        }
        finally
        {
            if (File.Exists(tempPath))
                File.Delete(tempPath);
            if (File.Exists(tempOutputPath))
                File.Delete(tempOutputPath);
        }
    }

    // Resolution caps to their target pixel height; Best (unconstrained) has no entry here.
    private static readonly Dictionary<VideoResolution, int> ResolutionHeights = new()
    {
        [VideoResolution.R2160] = 2160,
        [VideoResolution.R1440] = 1440,
        [VideoResolution.R1080] = 1080,
        [VideoResolution.R720] = 720,
        [VideoResolution.R480] = 480,
        [VideoResolution.R360] = 360,
    };

    public async Task DownloadAsVideoAsync(
        string videoUrl,
        string outputDirectory,
        string fileNameWithoutExtension,
        VideoResolution resolution = VideoResolution.Best,
        TimeSpan? duration = null,
        IProgress<double>? progress = null,
        CancellationToken ct = default)
    {
        var streamManifest = await GetManifestWithRetryAsync(videoUrl, ct);

        var videoStreamInfo = SelectVideoStream(streamManifest, resolution);
        var audioStreamInfo = streamManifest.GetAudioOnlyStreams().Where(s => s.Container == Container.Mp4).GetWithHighestBitrate()
            ?? streamManifest.GetAudioOnlyStreams().GetWithHighestBitrate()
            ?? throw new InvalidOperationException("No audio stream available for this video.");

        Directory.CreateDirectory(outputDirectory);

        var safeName = SanitizeFileName(fileNameWithoutExtension);
        var finalPath = Path.Combine(outputDirectory, $"{safeName}.mp4");

        // Same working-file scheme as DownloadAsAudioAsync: unique suffix per call so concurrent
        // downloads that sanitize to the same base name can't collide, atomic move into finalPath
        // only once mux fully succeeds.
        var uniqueSuffix = Guid.NewGuid().ToString("N");
        var tempVideoPath = Path.Combine(outputDirectory, $"{safeName}.{uniqueSuffix}.{videoStreamInfo.Container.Name}.video.tmp");
        var tempAudioPath = Path.Combine(outputDirectory, $"{safeName}.{uniqueSuffix}.{audioStreamInfo.Container.Name}.audio.tmp");
        var tempMp4Path = Path.Combine(outputDirectory, $"{safeName}.{uniqueSuffix}.mp4.tmp");

        try
        {
            // Video download is weighted 0-0.6 and audio 0.6-0.9 of reported progress (video streams
            // are typically much larger than audio); the remaining 0.1-1.0 range plus the >=1 check
            // that flips the UI to "Converting" is left for the mux step below.
            var videoProgress = new Progress<double>(p => progress?.Report(p * 0.6));
            await _youtube.Videos.Streams.DownloadAsync(videoStreamInfo, tempVideoPath, videoProgress, ct);

            var audioProgress = new Progress<double>(p => progress?.Report(0.6 + p * 0.3));
            await _youtube.Videos.Streams.DownloadAsync(audioStreamInfo, tempAudioPath, audioProgress, ct);

            progress?.Report(1);
            await MuxToMp4Async(tempVideoPath, tempAudioPath, tempMp4Path,
                reencode: videoStreamInfo.Container != Container.Mp4 || audioStreamInfo.Container != Container.Mp4,
                progress, duration, ct);
            File.Move(tempMp4Path, finalPath, overwrite: true);
        }
        finally
        {
            if (File.Exists(tempVideoPath))
                File.Delete(tempVideoPath);
            if (File.Exists(tempAudioPath))
                File.Delete(tempAudioPath);
            if (File.Exists(tempMp4Path))
                File.Delete(tempMp4Path);
        }
    }

    // Prefer mp4/m4a streams so the two can be remuxed with "-c copy" (fast, no quality loss).
    // YoutubeExplode's video-only/audio-only streams aren't capped at 720p the way muxed streams are,
    // so this gets meaningfully better quality than picking a pre-muxed stream would. When a specific
    // resolution is requested but this video doesn't actually offer it, falls back to the best quality
    // the video does have rather than failing outright.
    private static IVideoStreamInfo SelectVideoStream(StreamManifest streamManifest, VideoResolution resolution)
    {
        var videoOnly = streamManifest.GetVideoOnlyStreams();

        if (ResolutionHeights.TryGetValue(resolution, out var targetHeight))
        {
            var exactMatch = videoOnly.Where(s => s.Container == Container.Mp4 && s.VideoResolution.Height == targetHeight).GetWithHighestVideoQuality()
                ?? videoOnly.Where(s => s.VideoResolution.Height == targetHeight).GetWithHighestVideoQuality();
            if (exactMatch is not null)
                return exactMatch;
        }

        return videoOnly.Where(s => s.Container == Container.Mp4).GetWithHighestVideoQuality()
            ?? videoOnly.GetWithHighestVideoQuality()
            ?? throw new InvalidOperationException("No video stream available for this video.");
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

    private static void WriteTags(string audioPath, AudioFormat format, AudioMetadata metadata)
    {
        // audioPath is a ".mp3.tmp"/".wav.tmp" working file (see DownloadAsAudioAsync), so TagLib
        // can't infer the format from the extension the way it normally would — tell it explicitly.
        var mimetype = format == AudioFormat.Wav ? "taglib/wav" : "taglib/mp3";
        using var file = TagLib.File.Create(audioPath, mimetype, TagLib.ReadStyle.None);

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

    // Matches ffmpeg's periodic progress lines on stderr, e.g.
    // "frame= 120 fps=25 q=-1.0 size= 256kB time=00:00:04.80 bitrate= 437.0kbits/s speed=1.2x".
    private static readonly Regex FfmpegTimeRegex = new(@"time=(\d+):(\d+):(\d+\.\d+)", RegexOptions.Compiled);

    private static Task ConvertToAudioAsync(
        string inputPath, string outputPath, AudioFormat format, int bitrateKbps,
        IProgress<double>? progress, TimeSpan? duration, CancellationToken ct)
    {
        // Force the output format explicitly rather than letting ffmpeg infer it from outputPath's
        // extension — the working path ends in ".tmp" so extension-sniffing would otherwise fail.
        // WAV is uncompressed PCM, so bitrateKbps (an MP3-only, lossy-compression concept) doesn't
        // apply to it — 16-bit/44.1kHz/stereo is the standard "CD quality" PCM baseline.
        var args = format == AudioFormat.Wav
            ? new[]
            {
                "-y", "-nostdin", "-i", inputPath, "-vn",
                "-ar", "44100", "-ac", "2", "-c:a", "pcm_s16le",
                "-f", "wav", outputPath,
            }
            : new[]
            {
                "-y", "-nostdin", "-i", inputPath, "-vn",
                "-ar", "44100", "-ac", "2", "-b:a", $"{bitrateKbps}k",
                "-f", "mp3", outputPath,
            };
        return RunFfmpegAsync(args, progress, duration, ct);
    }

    // reencode: true re-encodes to h264/aac (needed when a source stream isn't already mp4-native,
    // e.g. the webm/vp9+opus streams YoutubeExplode falls back to when no mp4 stream is available at
    // that quality); false does a fast "-c copy" remux with no quality loss or re-encode time.
    private static Task MuxToMp4Async(
        string videoPath, string audioPath, string outputPath, bool reencode,
        IProgress<double>? progress, TimeSpan? duration, CancellationToken ct)
    {
        var codecArgs = reencode
            ? new[] { "-c:v", "libx264", "-preset", "veryfast", "-c:a", "aac", "-b:a", "192k" }
            : new[] { "-c:v", "copy", "-c:a", "copy" };

        var args = new[] { "-y", "-nostdin", "-i", videoPath, "-i", audioPath }
            .Concat(codecArgs)
            .Append("-f").Append("mp4")
            .Append(outputPath)
            .ToArray();
        return RunFfmpegAsync(args, progress, duration, ct);
    }

    // progress/duration are optional: when both are supplied, progress is reported as 1 + fraction
    // (fraction = ffmpeg's reported encoded time / duration) while ffmpeg runs, on top of whatever the
    // caller already reported for the download phase (which tops out at 1) — MainViewModel treats any
    // value >= 1 as "Converting" and still keeps climbing, instead of sitting frozen at a flat 1.0 for
    // the entire conversion. When duration is unknown (e.g. it couldn't be fetched at load time), no
    // further progress is reported and the UI just shows a static "Converting…" as before.
    private static async Task RunFfmpegAsync(
        IReadOnlyList<string> arguments, IProgress<double>? progress, TimeSpan? duration, CancellationToken ct)
    {
        var ffmpegPath = ResolveFfmpegPath();
        var startInfo = new ProcessStartInfo(ffmpegPath)
        {
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        foreach (var arg in arguments)
            startInfo.ArgumentList.Add(arg);

        using var process = Process.Start(startInfo)
            ?? throw new InvalidOperationException($"Failed to start ffmpeg ('{ffmpegPath}'). Is it installed and on PATH?");

        var stderrBuffer = new StringBuilder();
        var stderrTask = ReadStderrAsync(process.StandardError, stderrBuffer, progress, duration, ct);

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

        // Not cancelled: let the reader finish draining so the buffer is complete before either
        // reporting it in the exception message below or returning successfully.
        await stderrTask;

        if (process.ExitCode != 0)
            throw new InvalidOperationException($"ffmpeg failed (exit code {process.ExitCode}): {stderrBuffer}");
    }

    private static async Task ReadStderrAsync(
        StreamReader reader, StringBuilder buffer, IProgress<double>? progress, TimeSpan? duration, CancellationToken ct)
    {
        string? line;
        while ((line = await reader.ReadLineAsync(ct)) is not null)
        {
            buffer.AppendLine(line);

            if (progress is null || duration is not { } total || total <= TimeSpan.Zero)
                continue;

            var match = FfmpegTimeRegex.Match(line);
            if (!match.Success)
                continue;

            var elapsed = new TimeSpan(0, int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture),
                    int.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture), 0)
                + TimeSpan.FromSeconds(double.Parse(match.Groups[3].Value, CultureInfo.InvariantCulture));
            var fraction = Math.Clamp(elapsed.TotalSeconds / total.TotalSeconds, 0, 1);
            progress.Report(1 + fraction);
        }
    }

    // The Windows installer bundles ffmpeg.exe next to the app's own exe so end users don't have to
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
