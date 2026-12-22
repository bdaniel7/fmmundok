namespace RobertsRadio.Core.Models;

public sealed record NowPlaying(
    string? ModeId,
    int Status,
    string? Name,
    string? Text,
    string? Artist,
    string? Album,
    string? GraphicUri,
    TimeSpan? Duration,
    TimeSpan? Position,
    int? Caps,
    string? StreamUrl = null,
    string? Bitrate = null,
    string? Format = null,
    string? Frequency = null)
{
    public bool IsPlaying => Status == 2 /* observed playing */ || Status == 1;
    public bool IsPaused => Status == 0 || Status == 3; // TBD confirm mapping
    public bool CanSeek => Duration.HasValue && Duration.Value > TimeSpan.Zero;
}
