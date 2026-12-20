namespace RobertsRadio.Core.Models;

public enum RadioConnectionStatus
{
    Disconnected,
    Discovering,
    Connecting,
    Connected,
    Error
}

public sealed record RadioConnectionState(
    RadioConnectionStatus Status,
    RadioDevice? Device = null,
    string? Message = null);
