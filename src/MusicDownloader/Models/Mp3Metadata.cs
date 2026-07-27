namespace MusicDownloader.Models;

public sealed record Mp3Metadata(string Title, string Artist, string? Album, string? Genre, byte[]? CoverArt);
