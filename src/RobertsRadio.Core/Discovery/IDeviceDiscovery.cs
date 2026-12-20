using RobertsRadio.Core.Models;

namespace RobertsRadio.Core.Discovery;

public interface IDeviceDiscovery
{
    /// <summary>
    /// Discovers Frontier Silicon radios on the local network via SSDP.
    /// </summary>
    IAsyncEnumerable<RadioDevice> DiscoverAsync(TimeSpan? timeout = null, CancellationToken ct = default);
}
