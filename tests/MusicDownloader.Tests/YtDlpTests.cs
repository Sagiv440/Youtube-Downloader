using MusicDownloader.Models;
using MusicDownloader.Services;

namespace MusicDownloader.Tests;

public class YtDlpTests
{
    [Theory]
    [InlineData("YTDL-PROGRESS 50 200 NA", 0.25)]
    [InlineData("YTDL-PROGRESS 50 NA 100.0", 0.5)]
    [InlineData("YTDL-PROGRESS 300 200 NA", 1.0)]
    public void ParseProgress_ReturnsFraction(string line, double expected) =>
        Assert.Equal(expected, YtDlpClient.ParseProgress(line));

    [Theory]
    [InlineData("YTDL-PROGRESS 50 NA NA")]
    [InlineData("YTDL-PROGRESS NA 200 NA")]
    [InlineData("YTDL-PROGRESS 0 0 NA")]
    [InlineData("YTDL-CODEC vp9")]
    [InlineData("")]
    public void ParseProgress_ReturnsNull_WhenUnknownOrNotProgress(string line) =>
        Assert.Null(YtDlpClient.ParseProgress(line));

    [Fact]
    public void BuildVideoFormat_CapsHeight_AndPrefersH264()
    {
        var (selector, sort) = DownloadService.BuildVideoFormat(VideoResolution.R720);
        Assert.StartsWith("bv[height=720][vcodec^=avc1]/", selector);
        Assert.Contains("bv[height<=720]", selector);
        Assert.StartsWith("res,", sort);
    }

    [Fact]
    public void BuildVideoFormat_Best_HasNoHeightCap()
    {
        var (selector, sort) = DownloadService.BuildVideoFormat(VideoResolution.Best);
        Assert.DoesNotContain("height", selector);
        Assert.StartsWith("res,", sort);
    }

    [Theory]
    [InlineData(VideoResolution.R2160, 2160)]
    [InlineData(VideoResolution.R1440, 1440)]
    [InlineData(VideoResolution.R1080, 1080)]
    [InlineData(VideoResolution.R720, 720)]
    [InlineData(VideoResolution.R480, 480)]
    [InlineData(VideoResolution.R360, 360)]
    public void BuildVideoFormat_TriesCopyableCodecsAtExactHeight_ThenAnythingBelow_ThenAnything(
        VideoResolution resolution, int height)
    {
        var (selector, sort) = DownloadService.BuildVideoFormat(resolution);

        Assert.Equal(
            $"bv[height={height}][vcodec^=avc1]/bv[height={height}][vcodec^=av01]/bv[height<={height}]/bv/b", selector);
        Assert.Equal("res,fps,proto,vext,vcodec", sort);
    }

    [Fact]
    public void DeleteWorkingFiles_RemovesOwnFilesAndYtDlpLeftovers_AndNothingElse() => WithTempDirectory(dir =>
    {
        string[] own =
        [
            "work1.source.tmp", "work1.mp3.tmp", "work1.video.tmp.ytdl", "work1.video.tmp-Frag3",
            "work1.video.tmp-Frag12.part",
        ];
        string[] others = ["work2.source.tmp", "work10.source.tmp", "Artist - Song.mp3", "other work1.source.tmp"];
        foreach (var name in own.Concat(others))
            File.WriteAllText(Path.Combine(dir, name), "x");

        DownloadService.DeleteWorkingFiles(dir, "work1");

        Assert.Equal(others.Order(), Directory.GetFiles(dir).Select(p => Path.GetFileName(p)!).Order());
    });

    [Fact]
    public void DeleteWorkingFiles_SkipsLockedFile_AndStillRemovesTheRest() => WithTempDirectory(dir =>
    {
        // Only Windows refuses to delete a file that is open.
        if (!OperatingSystem.IsWindows())
            return;

        var locked = Path.Combine(dir, "work1.b.tmp");
        // Files on both sides of the locked one, so one is still to be deleted when it is reached.
        File.WriteAllText(Path.Combine(dir, "work1.a.tmp"), "x");
        File.WriteAllText(Path.Combine(dir, "work1.c.tmp"), "x");
        using (new FileStream(locked, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            DownloadService.DeleteWorkingFiles(dir, "work1");

        Assert.Equal([locked], Directory.GetFiles(dir));
    });

    private static void WithTempDirectory(Action<string> test)
    {
        var dir = Directory.CreateTempSubdirectory("YtDlpTests-").FullName;
        try { test(dir); }
        finally { Directory.Delete(dir, recursive: true); }
    }
}
