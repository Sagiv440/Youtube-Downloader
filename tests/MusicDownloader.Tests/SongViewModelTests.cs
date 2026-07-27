using MusicDownloader.Models;
using MusicDownloader.ViewModels;

namespace MusicDownloader.Tests;

public class SongViewModelTests
{
    private static SongViewModel CreateViewModel(TimeSpan? duration = null) =>
        new(new Song("id", "https://youtube.com/watch?v=id", "Title", "Artist", duration, null));

    [Fact]
    public void LengthDisplay_ShowsPlaceholder_WhenDurationIsNull()
    {
        var vm = CreateViewModel(duration: null);

        Assert.Equal("—", vm.LengthDisplay);
    }

    [Fact]
    public void LengthDisplay_FormatsMinutesAndSeconds_UnderAnHour()
    {
        var vm = CreateViewModel(TimeSpan.FromSeconds(185)); // 3:05

        Assert.Equal("3:05", vm.LengthDisplay);
    }

    [Fact]
    public void LengthDisplay_FormatsHoursMinutesSeconds_OverAnHour()
    {
        var vm = CreateViewModel(new TimeSpan(1, 2, 3));

        Assert.Equal("1:02:03", vm.LengthDisplay);
    }

    [Fact]
    public void PublishDateDisplay_ShowsPlaceholder_WhenNull()
    {
        var vm = CreateViewModel();

        Assert.Equal("—", vm.PublishDateDisplay);
    }

    [Fact]
    public void PublishDateDisplay_FormatsAsIsoDate_WhenSet()
    {
        var vm = CreateViewModel();

        vm.PublishDate = new DateTimeOffset(2022, 6, 28, 12, 0, 0, TimeSpan.Zero);

        Assert.Equal("2022-06-28", vm.PublishDateDisplay);
    }

    [Fact]
    public void StatusDisplay_ShowsFailureReason_WhenFailed()
    {
        var vm = CreateViewModel();

        vm.Status = DownloadStatus.Failed;
        vm.ErrorMessage = "network error";

        Assert.Equal("Failed: network error", vm.StatusDisplay);
    }

    [Fact]
    public void StatusDisplay_ShowsDone_WhenCompleted()
    {
        var vm = CreateViewModel();

        vm.Status = DownloadStatus.Completed;

        Assert.Equal("Done", vm.StatusDisplay);
    }

    [Fact]
    public void StatusDisplay_ShowsCancelled_WhenCancelled()
    {
        var vm = CreateViewModel();

        vm.Status = DownloadStatus.Cancelled;

        Assert.Equal("Cancelled", vm.StatusDisplay);
    }

    [Theory]
    [InlineData(DownloadStatus.Pending, true)]
    [InlineData(DownloadStatus.Failed, true)]
    [InlineData(DownloadStatus.Cancelled, true)]
    [InlineData(DownloadStatus.Downloading, false)]
    [InlineData(DownloadStatus.Converting, false)]
    [InlineData(DownloadStatus.Completed, false)]
    public void CanDownload_ReflectsStatus(DownloadStatus status, bool expected)
    {
        var vm = CreateViewModel();

        vm.Status = status;

        Assert.Equal(expected, vm.CanDownload);
    }

    [Theory]
    [InlineData(DownloadStatus.Downloading, true)]
    [InlineData(DownloadStatus.Converting, true)]
    [InlineData(DownloadStatus.Pending, false)]
    [InlineData(DownloadStatus.Failed, false)]
    [InlineData(DownloadStatus.Cancelled, false)]
    [InlineData(DownloadStatus.Completed, false)]
    public void IsActive_ReflectsStatus(DownloadStatus status, bool expected)
    {
        var vm = CreateViewModel();

        vm.Status = status;

        Assert.Equal(expected, vm.IsActive);
    }
}
