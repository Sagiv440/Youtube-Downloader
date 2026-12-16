using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace MusicDownloader.Services;

// Fetches a single YouTube stream to a file by running yt-dlp (https://github.com/yt-dlp/yt-dlp).
// YouTube changes its bot checks often; yt-dlp is maintained to keep up with them, so when downloads
// start failing the fix is normally to update yt-dlp rather than to change this app.
// yt-dlp also needs a JavaScript runtime (Deno, or Node.js) installed to solve YouTube's challenges.
public sealed class YtDlpClient
{
    private const string ProgressMarker = "YTDL-PROGRESS ";
    private const string CodecMarker = "YTDL-CODEC ";

    // Returns the downloaded stream's codec (e.g. "avc1.640028", "vp9", "mp4a.40.2", "opus").
    public async Task<string> DownloadAsync(
        string videoId, string formatSelector, string? formatSort, string codecField, string outputPath,
        IProgress<double>? progress = null, CancellationToken ct = default)
    {
        var startInfo = new ProcessStartInfo(ResolvePath())
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
            UseShellExecute = false,
            CreateNoWindow = true,
        };

        string[] args =
        [
            "--ignore-config", "--no-playlist", "--no-part", "--force-overwrites", "--fixup", "never",
            // The default is to skip missing fragments, which would silently produce a file with gaps.
            "--abort-on-unavailable-fragments",
            "--encoding", "utf-8",
            "--js-runtimes", DenoRuntimeArgument(), "--js-runtimes", "node",
            // --print implies --quiet, so progress has to be asked for explicitly.
            "--no-simulate", "--progress", "--newline",
            "--print", $"before_dl:{CodecMarker}%({codecField})s",
            "--progress-template",
            $"download:{ProgressMarker}%(progress.downloaded_bytes)s %(progress.total_bytes)s %(progress.total_bytes_estimate)s",
            "-f", formatSelector,
            // "%" introduces a template field in yt-dlp's output path.
            "-o", outputPath.Replace("%", "%%"),
        ];
        foreach (var arg in args)
            startInfo.ArgumentList.Add(arg);
        if (formatSort is not null)
        {
            startInfo.ArgumentList.Add("-S");
            startInfo.ArgumentList.Add(formatSort);
        }
        startInfo.ArgumentList.Add("--");
        startInfo.ArgumentList.Add($"https://www.youtube.com/watch?v={videoId}");

        using var process = StartProcess(startInfo);

        var codec = "";
        var stdoutTask = ReadLinesAsync(process.StandardOutput, line =>
        {
            if (line.StartsWith(CodecMarker, StringComparison.Ordinal))
                codec = line[CodecMarker.Length..].Trim();
            else if (ParseProgress(line) is { } fraction)
                progress?.Report(fraction);
        });
        var stderr = new StringBuilder();
        var stderrTask = ReadLinesAsync(process.StandardError, line => stderr.AppendLine(line));

        try
        {
            await process.WaitForExitAsync(ct);
        }
        catch (OperationCanceledException)
        {
            try { process.Kill(entireProcessTree: true); } catch { /* already exited */ }
            // Wait for it to be gone so the caller can delete the partial file. yt-dlp.exe does its work in
            // a child process, which is only known to be gone once the output pipes close.
            try
            {
                await process.WaitForExitAsync(CancellationToken.None);
                await Task.WhenAll(stdoutTask, stderrTask).WaitAsync(TimeSpan.FromSeconds(5));
            }
            catch { /* best-effort */ }
            throw;
        }

        await Task.WhenAll(stdoutTask, stderrTask);

        if (process.ExitCode != 0)
            throw new InvalidOperationException($"yt-dlp failed (exit code {process.ExitCode}): {stderr.ToString().Trim()}");

        return codec;
    }

    // Returns the completed fraction (0-1), or null when the line isn't progress or the size is unknown.
    public static double? ParseProgress(string line)
    {
        if (!line.StartsWith(ProgressMarker, StringComparison.Ordinal))
            return null;

        // Unknown values are printed as "NA".
        var parts = line[ProgressMarker.Length..].Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length != 3 || !TryParse(parts[0], out var downloaded))
            return null;
        if (!TryParse(parts[1], out var total) && !TryParse(parts[2], out total))
            return null;

        return total > 0 ? Math.Clamp(downloaded / total, 0, 1) : null;

        static bool TryParse(string text, out double value) =>
            double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value);
    }

    private static async Task ReadLinesAsync(StreamReader reader, Action<string> onLine)
    {
        while (await reader.ReadLineAsync() is { } line)
            onLine(line);
    }

    private static Process StartProcess(ProcessStartInfo startInfo)
    {
        try
        {
            return Process.Start(startInfo) ?? throw new InvalidOperationException("Failed to start yt-dlp.");
        }
        catch (Win32Exception ex)
        {
            throw new InvalidOperationException(
                $"yt-dlp was not found. Install it on PATH or put it in '{ToolsDirectory}'.", ex);
        }
    }

    private static string ResolvePath() => FindTool("yt-dlp") ?? "yt-dlp";

    // "deno:PATH" names an exact binary; plain "deno" makes yt-dlp look on PATH.
    private static string DenoRuntimeArgument() => FindTool("deno") is { } path ? $"deno:{path}" : "deno";

    // A per-user copy wins because it can be updated in place ("yt-dlp -U"), unlike the one the
    // installer puts next to the app under Program Files. Null means: rely on PATH.
    private static string? FindTool(string name)
    {
        var exeName = OperatingSystem.IsWindows() ? $"{name}.exe" : name;
        string[] candidates = [Path.Combine(ToolsDirectory, exeName), Path.Combine(AppContext.BaseDirectory, exeName)];
        return candidates.FirstOrDefault(File.Exists);
    }

    private static string ToolsDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.Create),
        "Youtube Downloader", "tools");
}
