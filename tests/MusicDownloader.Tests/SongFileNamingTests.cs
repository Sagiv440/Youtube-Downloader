using MusicDownloader.Services;

namespace MusicDownloader.Tests;

public class SongFileNamingTests
{
    [Fact]
    public void PrefixesArtist_WhenTitleDoesNotContainIt()
    {
        var result = SongFileNaming.BuildBaseFileName("So Easy (To Fall In Love)", "Olivia Dean");

        Assert.Equal("Olivia Dean - So Easy (To Fall In Love)", result);
    }

    [Fact]
    public void DoesNotDuplicateArtist_WhenTitleAlreadyContainsIt()
    {
        var result = SongFileNaming.BuildBaseFileName("Alex Warren - Ordinary (Official Video)", "Alex Warren");

        Assert.Equal("Alex Warren - Ordinary (Official Video)", result);
    }

    [Fact]
    public void DoesNotDuplicateArtist_CaseInsensitive()
    {
        var result = SongFileNaming.BuildBaseFileName("alex warren - Ordinary (Official Video)", "Alex Warren");

        Assert.Equal("alex warren - Ordinary (Official Video)", result);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void UsesTitleOnly_WhenArtistIsBlank(string? artist)
    {
        var result = SongFileNaming.BuildBaseFileName("Some Title", artist!);

        Assert.Equal("Some Title", result);
    }
}
