using MusicDownloader.Models;

namespace MusicDownloader.ViewModels;

// Pairs a VideoResolution with a human-readable label for the settings dropdown; ComboBox has no
// ItemTemplate for this list, so its default ToString()-based display is what's shown (raw enum
// member names like "R1080" wouldn't read well on their own).
public sealed record VideoResolutionOption(VideoResolution Value, string Label)
{
    public override string ToString() => Label;
}
