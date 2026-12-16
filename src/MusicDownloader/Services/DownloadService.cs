using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using MusicDownloader.Models;
using YoutubeExplode.Videos;

namespace MusicDownloader.Services;

public sealed class DownloadService : IDownloadService
{
    private readonly YtDlpClient _ytDlp = new();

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
        var videoId = VideoId.Parse(videoUrl).Value;

        Directory.CreateDirectory(outputDirectory);

        var extension = format == AudioFormat.Wav ? "wav" : "mp3";
        var safeName = SanitizeFileName(fileNameWithoutExtension);
        var finalPath = Path.Combine(outputDirectory, $"{safeName}.{extension}");

        // Downloads now run concurrently (up to MaxConcurrentDownloads), so two different videos that
        // sanitize to the same base name (e.g. identical title/artist, different video IDs) must not
        // share working files while in flight. Give the temp/working paths a unique name and
        // only materialize finalPath via an atomic move once everything has fully succeeded.
        // The title is left out of them: yt-dlp expands "$NAME" in its output path as an environment variable.
        var workName = Guid.NewGuid().ToString("N");
        var tempPath = Path.Combine(outputDirectory, $"{workName}.source.tmp");
        var tempOutputPath = Path.Combine(outputDirectory, $"{workName}.{extension}.tmp");

        try
        {
            await _ytDlp.DownloadAsync(videoId, "ba/b", null, "acodec", tempPath, progress, ct);
            progress?.Report(1);
            // Reuses the same progress instance: once the download above reports 1.0, MainViewModel
            // flips the UI to "Converting" — RunFfmpegAsync then keeps reporting further via ffmpeg's
            // own "time=" output (values > 1) so that state shows live progress instead of sitting frozen.
            await ConvertToAudioAsync(tempPath, tempOutputPath, format, bitrateKbps, progress, duration, ct);
            WriteTags(tempOutputPath, format, metadata);
            File.Move(tempOutputPath, finalPath, overwrite: true);
        }
        finally
        {
            DeleteWorkingFiles(outputDirectory, workName);
        }
    }

    public async Task DownloadAsVideoAsync(
        string videoUrl,
        string outputDirectory,
        string fileNameWithoutExtension,
        VideoResolution resolution = VideoResolution.Best,
        TimeSpan? duration = null,
        IProgress<double>? progress = null,
        CancellationToken ct = default)
    {
        var videoId = VideoId.Parse(videoUrl).Value;

        Directory.CreateDirectory(outputDirectory);

        var safeName = SanitizeFileName(fileNameWithoutExtension);
        var finalPath = Path.Combine(outputDirectory, $"{safeName}.mp4");

        // Same working-file scheme as DownloadAsAudioAsync: unique name per call so concurrent
        // downloads that sanitize to the same base name can't collide, atomic move into finalPath
        // only once mux fully succeeds.
        var workName = Guid.NewGuid().ToString("N");
        var tempVideoPath = Path.Combine(outputDirectory, $"{workName}.video.tmp");
        var tempAudioPath = Path.Combine(outputDirectory, $"{workName}.audio.tmp");
        var tempMp4Path = Path.Combine(outputDirectory, $"{workName}.mp4.tmp");

        try
        {
            // Video download is weighted 0-0.6 and audio 0.6-0.9 of reported progress (video streams
            // are typically much larger than audio); the remaining 0.1-1.0 range plus the >=1 check
            // that flips the UI to "Converting" is left for the mux step below.
            var videoProgress = new Progress<double>(p => progress?.Report(p * 0.6));
            var (videoSelector, videoSort) = BuildVideoFormat(resolution);
            var videoCodec = await _ytDlp.DownloadAsync(
                videoId, videoSelector, videoSort, "vcodec", tempVideoPath, videoProgress, ct);

            var audioProgress = new Progress<double>(p => progress?.Report(0.6 + p * 0.3));
            // AAC can go into the mp4 as-is; anything else has to be converted.
            var audioCodec = await _ytDlp.DownloadAsync(
                videoId, "ba[acodec^=mp4a]/ba/b", null, "acodec", tempAudioPath, audioProgress, ct);

            progress?.Report(1);
            await MuxToMp4Async(tempVideoPath, tempAudioPath, tempMp4Path,
                copyVideo: videoCodec.StartsWith("avc1", StringComparison.Ordinal)
                    || videoCodec.StartsWith("av01", StringComparison.Ordinal),
                copyAudio: audioCodec.StartsWith("mp4a", StringComparison.Ordinal),
                progress, duration, ct);
            File.Move(tempMp4Path, finalPath, overwrite: true);
        }
        finally
        {
            DeleteWorkingFiles(outputDirectory, workName);
        }
    }

    // Matches by prefix because yt-dlp puts its own files next to the output of a fragmented stream
    // ("<output>.ytdl", "<output>-Frag3") and leaves them behind when it is killed. A failed delete must not
    // replace the original error/cancellation, or fail a download that already succeeded.
    internal static void DeleteWorkingFiles(string outputDirectory, string workName)
    {
        foreach (var path in Directory.GetFiles(outputDirectory, $"{workName}.*"))
        {
            try { File.Delete(path); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* best-effort */ }
        }
    }

    // Resolution and frame rate decide first. On a tie, prefer direct mp4 streams (h264/av1), which can be
    // copied, over vp9, which would need a slow, lossy re-encode.
    private const string VideoSort = "res,fps,proto,vext,vcodec";

    // Prefers codecs that can be copied into an mp4 at the requested height, then the best quality not
    // above it. Returns a yt-dlp format selector and an optional sort order.
    public static (string Selector, string? Sort) BuildVideoFormat(VideoResolution resolution)
    {
        int? height = resolution switch
        {
            VideoResolution.R2160 => 2160,
            VideoResolution.R1440 => 1440,
            VideoResolution.R1080 => 1080,
            VideoResolution.R720 => 720,
            VideoResolution.R480 => 480,
            VideoResolution.R360 => 360,
            _ => null,
        };
        return height is { } h
            ? ($"bv[height={h}][vcodec^=avc1]/bv[height={h}][vcodec^=av01]/bv[height<={h}]/bv/b", VideoSort)
            : ("bv/b", VideoSort);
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

    // Streams already in an mp4-friendly codec are copied (fast, lossless); others (vp9, opus) are
    // re-encoded to h264/aac for player compatibility.
    private static Task MuxToMp4Async(
        string videoPath, string audioPath, string outputPath, bool copyVideo, bool copyAudio,
        IProgress<double>? progress, TimeSpan? duration, CancellationToken ct)
    {
        string[] codecArgs =
        [
            // Explicit mapping: a muxed fallback stream would bring its own audio along.
            "-map", "0:v:0", "-map", "1:a:0",
            .. copyVideo ? new[] { "-c:v", "copy" } : ["-c:v", "libx264", "-preset", "veryfast"],
            .. copyAudio ? new[] { "-c:a", "copy" } : ["-c:a", "aac", "-b:a", "192k"],
        ];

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
            // Wait for it to be gone so the caller can delete the partial file.
            try { await process.WaitForExitAsync(CancellationToken.None); } catch { /* best-effort */ }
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
