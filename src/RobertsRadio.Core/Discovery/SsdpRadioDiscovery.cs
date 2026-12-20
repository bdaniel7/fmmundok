using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Microsoft.Extensions.Logging;
using RobertsRadio.Core.Models;

namespace RobertsRadio.Core.Discovery;

public sealed class SsdpRadioDiscovery : IDeviceDiscovery
{
  static readonly IPEndPoint ssdpEndPoint = new(IPAddress.Parse("239.255.255.250"), 1900);

  static readonly string[] searchTargets =
    [
        "urn:schemas-frontier-silicon-com:fs_reference:fsapi:1",
        "ssdp:all"
    ];

  readonly ILogger<SsdpRadioDiscovery> logger;
  readonly HttpClient                  http;

    public SsdpRadioDiscovery(ILogger<SsdpRadioDiscovery> logger, HttpClient? httpClient = null)
    {
        this.logger = logger;
        http = httpClient ?? new HttpClient { Timeout = TimeSpan.FromSeconds(3) };
    }

    public async IAsyncEnumerable<RadioDevice> DiscoverAsync(TimeSpan? timeout = null, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct = default)
    {
        var duration = timeout ?? TimeSpan.FromSeconds(4);
        var deadline = DateTime.UtcNow + duration;
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        using var udp = new UdpClient(AddressFamily.InterNetwork);
        udp.EnableBroadcast = true;
        udp.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
        udp.Client.Bind(new IPEndPoint(IPAddress.Any, 0));

        foreach (var st in searchTargets)
        {
            var request =
                "M-SEARCH * HTTP/1.1\r\n" +
                $"HOST: 239.255.255.250:1900\r\n" +
                "MAN: \"ssdp:discover\"\r\n" +
                "MX: 2\r\n" +
                $"ST: {st}\r\n" +
                "\r\n";
            var bytes = Encoding.ASCII.GetBytes(request);
            await udp.SendAsync(bytes, bytes.Length, ssdpEndPoint).ConfigureAwait(false);
        }

        while (DateTime.UtcNow < deadline && !ct.IsCancellationRequested)
        {
            var remaining = deadline - DateTime.UtcNow;
            if (remaining <= TimeSpan.Zero) yield break;

            UdpReceiveResult result;
            try
            {
                var receiveTask = udp.ReceiveAsync();
                var completed = await Task.WhenAny(receiveTask, Task.Delay(remaining, ct)).ConfigureAwait(false);
                if (completed != receiveTask) yield break;
                result = await receiveTask.ConfigureAwait(false);
            }
            catch (OperationCanceledException) { yield break; }
            catch (ObjectDisposedException) { yield break; }
            catch (SocketException ex)
            {
                logger.LogDebug(ex, "SSDP receive failed");
                continue;
            }

            var response = Encoding.UTF8.GetString(result.Buffer);
            var headers = parseHeaders(response);
            if (!headers.TryGetValue("location", out var location)) continue;
            if (!Uri.TryCreate(location, UriKind.Absolute, out var locationUri)) continue;

            var host = locationUri.Host;
            if (!seen.Add(host)) continue;

            // Heuristic: keep FS devices, or anything that exposes /fsapi on probe.
            var stHeader = headers.TryGetValue("st", out var stv) ? stv : string.Empty;
            var isFs = stHeader.Contains("frontier-silicon", StringComparison.OrdinalIgnoreCase)
                       || stHeader.Contains("fsapi", StringComparison.OrdinalIgnoreCase)
                       || location.Contains("fsapi", StringComparison.OrdinalIgnoreCase);

            RadioDevice? device = null;
            try
            {
                device = await probeDeviceAsync(host, locationUri, ct).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                logger.LogDebug(ex, "Failed to probe SSDP candidate {Host}", host);
            }

            if (device is null && isFs)
                device = RadioDevice.FromHost(host, 80, host);

            if (device is not null)
                yield return device;
        }
    }

    async Task<RadioDevice?> probeDeviceAsync(string host, Uri locationUri, CancellationToken ct)
    {
        // Try /device first (confirmed on Roberts 93i).
        var deviceUri = new UriBuilder("http", host, 80, "/device").Uri;
        try
        {
            using var resp = await http.GetAsync(deviceUri, ct).ConfigureAwait(false);
            if (resp.IsSuccessStatusCode)
            {
                var xml = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
                var doc = XDocument.Parse(xml);
                var name = doc.Descendants("friendlyName").FirstOrDefault()?.Value?.Trim();
                var webfsapi = doc.Descendants("webfsapi").FirstOrDefault()?.Value?.Trim();
                Uri api = !string.IsNullOrWhiteSpace(webfsapi) && Uri.TryCreate(webfsapi, UriKind.Absolute, out var parsed)
                    ? parsed
                    : new UriBuilder("http", host, 80, "/fsapi").Uri;
                return new RadioDevice(string.IsNullOrWhiteSpace(name) ? host : name, host, api.Port, api);
            }
        }
        catch
        {
            // ignore, fall back
        }

        // Fall back: if LOCATION looks like fsapi device, return host.
        if (locationUri.AbsolutePath.Contains("fsapi", StringComparison.OrdinalIgnoreCase) ||
            locationUri.AbsolutePath.Contains("device", StringComparison.OrdinalIgnoreCase))
        {
            return RadioDevice.FromHost(host);
        }

        return null;
    }

    static Dictionary<string, string> parseHeaders(string response)
    {
        var dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var line in response.Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries))
        {
            var idx = line.IndexOf(':');
            if (idx <= 0) continue;
            var key = line[..idx].Trim();
            var value = line[(idx + 1)..].Trim();
            if (key.Length > 0) dict[key] = value;
        }
        return dict;
    }
}
