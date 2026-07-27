namespace MusicDownloader.Models;

public sealed record TrackMetadataResult(string? Album, string? Genre, byte[]? CoverArt);
