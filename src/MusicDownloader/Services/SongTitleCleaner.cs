using System.Text.RegularExpressions;

namespace MusicDownloader.Services;

public static partial class SongTitleCleaner
{
    // YouTube titles stack qualifiers at the end, e.g. "Song (Live) [4K Remaster]" — strip them
    // repeatedly so what's left is (hopefully) the bare track name a metadata lookup expects.
    [GeneratedRegex(@"\s*[\(\[][^\)\]]*[\)\]]\s*$")]
    private static partial Regex TrailingQualifierRegex();

    public static string CleanTrackTitle(string title, string artist)
    {
        var cleaned = title;

        if (!string.IsNullOrWhiteSpace(artist))
        {
            var prefix = $"{artist} - ";
            if (cleaned.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                cleaned = cleaned[prefix.Length..];
        }

        string previous;
        do
        {
            previous = cleaned;
            cleaned = TrailingQualifierRegex().Replace(cleaned, "").TrimEnd();
        } while (cleaned != previous && cleaned.Length > 0);

        // Guard against titles that are nothing but qualifiers (rare, but stripping everything
        // down to "" would send a blank track name to the lookup) — fall back to the original.
        return string.IsNullOrWhiteSpace(cleaned) ? title.Trim() : cleaned.Trim();
    }
}
