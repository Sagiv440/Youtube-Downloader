using MusicDownloader.Services;

namespace MusicDownloader.Tests;

public class SongTitleCleanerTests
{
    [Fact]
    public void StripsLeadingArtistPrefix_WhenPresent()
    {
        var result = SongTitleCleaner.CleanTrackTitle("Alex Warren - Ordinary", "Alex Warren");

        Assert.Equal("Ordinary", result);
    }

    [Fact]
    public void StripsLeadingArtistPrefix_CaseInsensitive()
    {
        var result = SongTitleCleaner.CleanTrackTitle("alex warren - Ordinary", "Alex Warren");

        Assert.Equal("Ordinary", result);
    }

    [Fact]
    public void StripsSingleTrailingQualifier()
    {
        var result = SongTitleCleaner.CleanTrackTitle("Ordinary (Official Video)", "Alex Warren");

        Assert.Equal("Ordinary", result);
    }

    [Fact]
    public void StripsMultipleStackedTrailingQualifiers()
    {
        var result = SongTitleCleaner.CleanTrackTitle("Song (Live) [4K Remaster]", "Artist");

        Assert.Equal("Song", result);
    }

    [Fact]
    public void CombinesArtistPrefixStrippingAndQualifierStripping()
    {
        var result = SongTitleCleaner.CleanTrackTitle("Artist - Song (Official Video) [HD]", "Artist");

        Assert.Equal("Song", result);
    }

    [Fact]
    public void ReturnsTitleUnchanged_WhenNoArtistPrefixAndNoQualifiers()
    {
        var result = SongTitleCleaner.CleanTrackTitle("Just A Plain Title", "Artist");

        Assert.Equal("Just A Plain Title", result);
    }

    [Fact]
    public void ReturnsOriginalTitle_WhenStrippingWouldLeaveItBlank()
    {
        // The whole title is a qualifier group -- stripping it would send a blank track name to the
        // lookup, so the guard should fall back to returning the original title instead.
        var result = SongTitleCleaner.CleanTrackTitle("(Official Video)", "Artist");

        Assert.Equal("(Official Video)", result);
    }
}
