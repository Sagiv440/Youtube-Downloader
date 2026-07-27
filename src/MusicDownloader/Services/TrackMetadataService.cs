using System.Net.Http.Json;
using System.Text.Json.Serialization;
using MusicDownloader.Models;

namespace MusicDownloader.Services;

// Looks up real Genre/Album/artwork from TheAudioDB (theaudiodb.com) — YouTube has none of these
// for a video, so this is the only source of genuinely-correct (rather than best-guess) tags.
public sealed class TrackMetadataService : ITrackMetadataService
{
    // TheAudioDB's shared free test key (30 req/min, 1 result per search) — plenty for a
    // single-user desktop app clicking downloads by hand. Swap for a paid Patreon key here if
    // that limit ever actually becomes a problem.
    private const string ApiKey = "123";

    private readonly HttpClient _httpClient = new();

    public async Task<TrackMetadataResult?> LookupAsync(string artist, string title, CancellationToken ct = default)
    {
        var cleanedTitle = SongTitleCleaner.CleanTrackTitle(title, artist);

        var url = "https://www.theaudiodb.com/api/v1/json/" + ApiKey + "/searchtrack.php" +
                   $"?s={Uri.EscapeDataString(artist)}&t={Uri.EscapeDataString(cleanedTitle)}";

        var payload = await _httpClient.GetFromJsonAsync<SearchTrackResponse>(url, ct);
        var track = payload?.Track?.FirstOrDefault();
        if (track is null)
            return null;

        byte[]? coverArt = null;
        if (!string.IsNullOrEmpty(track.StrTrackThumb))
        {
            try
            {
                coverArt = await _httpClient.GetByteArrayAsync(track.StrTrackThumb, ct);
            }
            catch
            {
                // Best-effort: missing artwork shouldn't drop the genre/album match we did get.
            }
        }

        return new TrackMetadataResult(track.StrAlbum, track.StrGenre, coverArt);
    }

    private sealed class SearchTrackResponse
    {
        [JsonPropertyName("track")]
        public List<TrackDto>? Track { get; set; }
    }

    private sealed class TrackDto
    {
        [JsonPropertyName("strAlbum")]
        public string? StrAlbum { get; set; }

        [JsonPropertyName("strGenre")]
        public string? StrGenre { get; set; }

        [JsonPropertyName("strTrackThumb")]
        public string? StrTrackThumb { get; set; }
    }
}
