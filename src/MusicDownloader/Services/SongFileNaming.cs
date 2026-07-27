namespace MusicDownloader.Services;

public static class SongFileNaming
{
    /// <summary>
    /// Builds the base (extension-less) file name for a song. Official music video titles on
    /// YouTube usually already contain the artist name, so the artist is only prefixed when it
    /// isn't already present in the title.
    /// </summary>
    public static string BuildBaseFileName(string title, string artist)
    {
        if (string.IsNullOrWhiteSpace(artist) || title.Contains(artist, StringComparison.OrdinalIgnoreCase))
            return title;

        return $"{artist} - {title}";
    }
}
