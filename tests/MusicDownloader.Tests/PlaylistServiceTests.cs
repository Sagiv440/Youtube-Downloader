using MusicDownloader.Services;

namespace MusicDownloader.Tests;

public class PlaylistServiceTests
{
    private readonly PlaylistService _service = new();

    [Theory]
    [InlineData("https://www.youtube.com/playlist?list=PLxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx")]
    [InlineData("https://www.youtube.com/watch?v=dQw4w9WgXcQ&list=PLxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx")]
    public void IsPlaylistUrl_ReturnsTrue_ForPlaylistUrls(string url)
    {
        Assert.True(_service.IsPlaylistUrl(url));
    }

    [Theory]
    [InlineData("https://www.youtube.com/watch?v=dQw4w9WgXcQ")]
    [InlineData("https://youtu.be/dQw4w9WgXcQ")]
    public void IsPlaylistUrl_ReturnsFalse_ForBareVideoUrls(string url)
    {
        Assert.False(_service.IsPlaylistUrl(url));
    }

    [Theory]
    [InlineData("https://www.youtube.com/watch?v=dQw4w9WgXcQ")]
    [InlineData("https://youtu.be/dQw4w9WgXcQ")]
    public void IsVideoUrl_ReturnsTrue_ForVideoUrls(string url)
    {
        Assert.True(_service.IsVideoUrl(url));
    }

    [Fact]
    public void IsPlaylistUrl_ReturnsFalse_ForGarbageInput()
    {
        Assert.False(_service.IsPlaylistUrl("not a url at all"));
    }

    [Fact]
    public void IsVideoUrl_ReturnsFalse_ForGarbageInput()
    {
        Assert.False(_service.IsVideoUrl("not a url at all"));
    }
}
