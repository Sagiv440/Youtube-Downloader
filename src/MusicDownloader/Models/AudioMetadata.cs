namespace MusicDownloader.Models;

public sealed record AudioMetadata(string Title, string Artist, string? Album, string? Genre, byte[]? CoverArt);
