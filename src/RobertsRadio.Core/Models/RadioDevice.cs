namespace RobertsRadio.Core.Models;

public sealed record RadioDevice(
    string Name,
    string Host,
    int Port,
    Uri ApiBaseUri,
    string? DeviceId = null)
{
    public static RadioDevice FromHost(string host, int port = 80, string? name = null)
    {
        var api = new UriBuilder("http", host, port, "/fsapi").Uri;
        return new RadioDevice(name ?? host, host, port, api);
    }

    public override string ToString() => $"{Name} ({Host}:{Port})";
}
