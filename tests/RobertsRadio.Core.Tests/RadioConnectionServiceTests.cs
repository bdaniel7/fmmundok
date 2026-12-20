using Microsoft.Extensions.Logging.Abstractions;
using RobertsRadio.Core.FsApi;
using RobertsRadio.Core.Models;
using RobertsRadio.Core.Services;

namespace RobertsRadio.Core.Tests;

public class RadioConnectionServiceTests
{
    [Test]
    public async Task ReconnectAsync_ReusesLastDeviceAndPin()
    {
        var clients = new List<FakeClient>();
        var service = new RadioConnectionService(
            NullLogger<RadioConnectionService>.Instance,
            uri =>
            {
                var client = new FakeClient(uri);
                clients.Add(client);
                return client;
            });

        await service.ConnectAsync(RadioDevice.FromHost("10.0.0.36"), "1234");
        await service.ReconnectAsync();

        Assert.That(clients, Has.Count.EqualTo(2));
        Assert.That(clients[0].Sessions, Is.EqualTo(new[] { "1234" }));
        Assert.That(clients[1].Sessions, Is.EqualTo(new[] { "1234" }));
        Assert.That(service.State.Status, Is.EqualTo(RadioConnectionStatus.Connected));
        Assert.That(service.LastDevice?.Host, Is.EqualTo("10.0.0.36"));
    }

    [Test]
    public async Task ReconnectAsync_WithoutPreviousConnection_Throws()
    {
        var service = new RadioConnectionService(
            NullLogger<RadioConnectionService>.Instance,
            uri => new FakeClient(uri));

        Assert.ThrowsAsync<InvalidOperationException>(() => service.ReconnectAsync());
    }

    [Test]
    public async Task ReconnectAndDispose_DoNotDisposeInjectedHttpClient()
    {
        var http = new TrackingHttpClient();
        var service = new RadioConnectionService(
            NullLogger<RadioConnectionService>.Instance,
            httpClient: http);

        await service.ConnectAsync(RadioDevice.FromHost("10.0.0.36"), "1234");
        await service.ReconnectAsync();
        await service.DisconnectAsync();
        service.Dispose();

        Assert.That(http.DisposeCount, Is.Zero);
    }

    sealed class TrackingHttpClient : HttpClient
    {
        public int DisposeCount { get; private set; }

        protected override void Dispose(bool disposing)
        {
            if (disposing) DisposeCount++;
            base.Dispose(disposing);
        }
    }

    sealed class FakeClient(Uri baseUri) : IFsApiClient
    {
        public List<string> Sessions { get; } = new();

        public Uri BaseUri => baseUri;
        public string? SessionId => "1";

        public Task<string> CreateSessionAsync(string pin, CancellationToken ct = default)
        {
            Sessions.Add(pin);
            return Task.FromResult("1");
        }

        public Task<FsApiValue?> GetAsync(string node, CancellationToken ct = default)
            => Task.FromResult<FsApiValue?>(new FsApiValue("c8_array", "Roberto"));

        public Task SetAsync(string node, string value, CancellationToken ct = default) => Task.CompletedTask;
        public Task SetAsync(string node, int value, CancellationToken ct = default) => Task.CompletedTask;
        public Task<FsApiListResponse> ListGetNextAsync(string node, int startIndex = -1, int maxItems = 20, CancellationToken ct = default)
            => Task.FromResult(new FsApiListResponse("FS_OK", Array.Empty<FsApiListItem>(), new System.Xml.Linq.XElement("fsapiResponse")));
    }
}
