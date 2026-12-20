using RobertsRadio.Core.FsApi;
using RobertsRadio.Core.Models;
using RobertsRadio.Core.Services;

namespace RobertsRadio.Core.Tests;

public class RadioServiceTests
{
    [Test]
    public async Task SetModeAsync_ResolvesModeIdToNumericKey()
    {
        var client = new FakeClient();
        var service = new RadioService(new FakeConnection(client));

        await service.SetModeAsync("IR");

        Assert.That(client.SetCalls, Has.Count.EqualTo(1));
        Assert.That(client.SetCalls[0].Node, Is.EqualTo(FsApiNodes.Sys.Mode.CURRENT));
        Assert.That(client.SetCalls[0].Value, Is.EqualTo("0"));
    }

    [Test]
    public async Task GetPresetItemsAsync_ReadsNamesAndKeys()
    {
        var client = new FakeClient();
        var service = new RadioService(new FakeConnection(client));

        var presets = await service.GetPresetItemsAsync();

        Assert.That(presets.Select(p => p.Key), Is.EqualTo(new[] { 0, 1 }));
        Assert.That(presets.Select(p => p.Name), Is.EqualTo(new[] { "Magic FM", "Radio Clasic Jazz" }));
    }

    [Test]
    public async Task SeekAsync_SendsMilliseconds()
    {
        var client = new FakeClient();
        var service = new RadioService(new FakeConnection(client));

        await service.SeekAsync(TimeSpan.FromSeconds(30));

        Assert.That(client.SetCalls, Has.Count.EqualTo(1));
        Assert.That(client.SetCalls[0].Node, Is.EqualTo(FsApiNodes.Play.POSITION));
        Assert.That(client.SetCalls[0].Value, Is.EqualTo("30000"));
    }

    [Test]
    public async Task SeekAsync_ClampsNegativeToZero()
    {
        var client = new FakeClient();
        var service = new RadioService(new FakeConnection(client));

        await service.SeekAsync(TimeSpan.FromSeconds(-5));

        Assert.That(client.SetCalls[0].Value, Is.EqualTo("0"));
    }

    [Test]
    public async Task SetVolumeAsync_ClampsToRadioRange()
    {
        var low = new FakeClient();
        await new RadioService(new FakeConnection(low)).SetVolumeAsync(-5);
        Assert.That(low.SetCalls[0].Value, Is.EqualTo("0"));

        var high = new FakeClient();
        await new RadioService(new FakeConnection(high)).SetVolumeAsync(99);
        Assert.That(high.SetCalls[0].Value, Is.EqualTo("32"));
    }

    [Test]
    public async Task TransportCommands_UseFsApiPlayControlValues()
    {
        var client = new FakeClient();
        var service = new RadioService(new FakeConnection(client));

        await service.PlayAsync();
        await service.PauseAsync();
        await service.StopAsync();
        await service.NextAsync();
        await service.PreviousAsync();

        Assert.That(client.SetCalls.Select(c => c.Value), Is.EqualTo(new[] { "1", "2", "0", "3", "4" }));
        Assert.That(client.SetCalls.All(c => c.Node == FsApiNodes.Play.CONTROL), Is.True);
    }

    [Test]
    public async Task StopAsync_UsesPauseForUsbMusicPlayerMode()
    {
        var client = new FakeClient();
        client.GetValues[FsApiNodes.Sys.Mode.CURRENT] = new FsApiValue("u32", "3");
        var service = new RadioService(new FakeConnection(client));

        await service.StopAsync();

        Assert.That(client.SetCalls, Has.Count.EqualTo(1));
        Assert.That(client.SetCalls[0].Node, Is.EqualTo(FsApiNodes.Play.CONTROL));
        // Firmware rejects control=0 in MP mode; 2 pauses the file without FS_FAIL.
        Assert.That(client.SetCalls[0].Value, Is.EqualTo("2"));
    }

    [Test]
    public async Task StopAsync_UsesRealStopForInternetRadioMode()
    {
        var client = new FakeClient();
        client.GetValues[FsApiNodes.Sys.Mode.CURRENT] = new FsApiValue("u32", "0");
        var service = new RadioService(new FakeConnection(client));

        await service.StopAsync();

        Assert.That(client.SetCalls[0].Value, Is.EqualTo("0"));
    }

    [Test]
    public async Task StopAsync_DoesNothingForFmMode()
    {
        var client = new FakeClient();
        client.GetValues[FsApiNodes.Sys.Mode.CURRENT] = new FsApiValue("u32", "5");
        var service = new RadioService(new FakeConnection(client));

        await service.StopAsync();

        // FM is a live broadcast: the firmware rejects Stop/Pause, so no command is sent.
        Assert.That(client.SetCalls, Is.Empty);
    }

    sealed record SetCall(string Node, string Value);

    sealed class FakeConnection(IFsApiClient client) : IRadioConnectionService
    {
        public RadioConnectionState State => new(RadioConnectionStatus.Connected);
        public IFsApiClient? Client => client;
        public RadioDevice? CurrentDevice => RadioDevice.FromHost("10.0.0.36");
        public event EventHandler<RadioConnectionState>? StateChanged { add { } remove { } }
        public RadioDevice? LastDevice => null;
        public Task ConnectAsync(RadioDevice device, string pin, CancellationToken ct = default) => Task.CompletedTask;
        public Task ReconnectAsync(CancellationToken ct = default) => Task.CompletedTask;
        public Task DisconnectAsync() => Task.CompletedTask;
    }

    sealed class FakeClient : IFsApiClient
    {
        public List<SetCall> SetCalls { get; } = new();
        public Dictionary<string, FsApiValue> GetValues { get; } = new();

        public Uri BaseUri => new("http://10.0.0.36/fsapi/");
        public string? SessionId => "1";

        public Task<string> CreateSessionAsync(string pin, CancellationToken ct = default)
            => Task.FromResult("1");

        public Task<FsApiValue?> GetAsync(string node, CancellationToken ct = default)
            => Task.FromResult(GetValues.TryGetValue(node, out var value) ? value : null);

        public Task SetAsync(string node, int value, CancellationToken ct = default)
            => SetAsync(node, value.ToString(System.Globalization.CultureInfo.InvariantCulture), ct);

        public Task SetAsync(string node, string value, CancellationToken ct = default)
        {
            SetCalls.Add(new SetCall(node, value));
            return Task.CompletedTask;
        }

        public Task<FsApiListResponse> ListGetNextAsync(string node, int startIndex = -1, int maxItems = 20, CancellationToken ct = default)
        {
            var xml = node switch
            {
                FsApiNodes.Sys.Mode.VALID_MODES => """
                    <fsapiResponse><status>FS_OK</status>
                      <item key="0"><field name="id"><c8_array>IR</c8_array></field><field name="label"><c8_array>Internet radio</c8_array></field><field name="selectable"><u8>1</u8></field></item>
                      <item key="3"><field name="id"><c8_array>MP</c8_array></field><field name="label"><c8_array>Music player</c8_array></field><field name="selectable"><u8>1</u8></field></item>
                      <item key="5"><field name="id"><c8_array>FM</c8_array></field><field name="label"><c8_array>FM</c8_array></field><field name="selectable"><u8>1</u8></field></item>
                    </fsapiResponse>
                    """,
                FsApiNodes.Nav.Presets.LIST => """
                    <fsapiResponse><status>FS_OK</status>
                      <item key="0"><field name="name"><c8_array>Magic FM</c8_array></field></item>
                      <item key="1"><field name="name"><c8_array>Radio Clasic Jazz</c8_array></field></item>
                    </fsapiResponse>
                    """,
                _ => "<fsapiResponse><status>FS_LIST_END</status></fsapiResponse>"
            };
            return Task.FromResult(FsApiListResponse.Parse(xml));
        }
    }
}
