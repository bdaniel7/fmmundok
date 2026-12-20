namespace RobertsRadio.Core.Models;

public sealed record RadioMode(string Id, string Label, int Key, bool Selectable, bool Streamable = false, int ModeType = 0)
{
    public bool IsInternetRadio => string.Equals(Id, "IR", StringComparison.OrdinalIgnoreCase);
    public bool IsMusicPlayer => string.Equals(Id, "MP", StringComparison.OrdinalIgnoreCase); // USB/DLNA on 93i
    public bool IsDab => string.Equals(Id, "DAB", StringComparison.OrdinalIgnoreCase);
    public bool IsFm => string.Equals(Id, "FM", StringComparison.OrdinalIgnoreCase);
    public bool IsAuxIn => string.Equals(Id, "AUXIN", StringComparison.OrdinalIgnoreCase);
}
