using System.Security.Cryptography;
using System.Text;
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

    [Test]
    public void IpAddressConverter_RoundTripsDottedQuadAndHexSsid()
    {
        Assert.That(IpAddressConverter.TryToUInt32("10.0.0.36", out var ip), Is.True);
        Assert.That(ip, Is.EqualTo(167772196u));
        Assert.That(IpAddressConverter.FromUInt32("167772196"), Is.EqualTo("10.0.0.36"));
        Assert.That(IpAddressConverter.FromUInt32("4294967040"), Is.EqualTo("255.255.255.0"));
        Assert.That(IpAddressConverter.TryToUInt32("999.1.1.1", out _), Is.False);
        Assert.That(IpAddressConverter.DecodeHexOrText("6d61747a3069643234"), Is.EqualTo("matz0id24"));
        Assert.That(IpAddressConverter.DecodeHexOrText("plaintext"), Is.EqualTo("plaintext"));
    }

    [Test]
    public void RsaPassphrase_EncryptsForRadioPublicKey()
    {
        using var rsa = RSA.Create(1024);
        var p = rsa.ExportParameters(false);
        // The radio format is exponentHex:modulusHex (some firmware reverses the order).
        var key = Convert.ToHexString(p.Exponent!).ToLowerInvariant() + ":" +
                  Convert.ToHexString(p.Modulus!).ToLowerInvariant();

        var cipherHex = RsaPassphrase.Encrypt(key, "MySecretPass!");
        var plain = rsa.Decrypt(Convert.FromHexString(cipherHex), RSAEncryptionPadding.Pkcs1);

        Assert.That(Encoding.UTF8.GetString(plain), Is.EqualTo("MySecretPass!"));
        Assert.That(cipherHex, Is.EqualTo(cipherHex.ToLowerInvariant()));
    }

    [Test]
    public async Task GetNetworkStatusAsync_DecodesSsidAndIpAddresses()
    {
        var client = new FakeClient();
        client.GetValues[FsApiNodes.Sys.Net.Wlan.CONNECTED_SSID] = new FsApiValue("array", "6d61747a3069643234");
        client.GetValues[FsApiNodes.Sys.Net.Wlan.RSSI] = new FsApiValue("u8", "67");
        client.GetValues[FsApiNodes.Sys.Net.IpConfig.ADDRESS] = new FsApiValue("u32", "167772196");
        client.GetValues[FsApiNodes.Sys.Net.IpConfig.SUBNET_MASK] = new FsApiValue("u32", "4294967040");
        client.GetValues[FsApiNodes.Sys.Net.IpConfig.GATEWAY] = new FsApiValue("u32", "167772162");
        client.GetValues[FsApiNodes.Sys.Net.IpConfig.DHCP] = new FsApiValue("u8", "1");
        client.GetValues[FsApiNodes.Sys.Net.Wlan.INTERFACE_ENABLE] = new FsApiValue("u8", "1");

        var status = await new RadioService(new FakeConnection(client)).GetNetworkStatusAsync();

        Assert.That(status.ConnectedSsid, Is.EqualTo("matz0id24"));
        Assert.That(status.Rssi, Is.EqualTo(67));
        Assert.That(status.IpAddress, Is.EqualTo("10.0.0.36"));
        Assert.That(status.SubnetMask, Is.EqualTo("255.255.255.0"));
        Assert.That(status.Gateway, Is.EqualTo("10.0.0.2"));
        Assert.That(status.Dhcp, Is.True);
        Assert.That(status.WlanEnabled, Is.True);
    }

    [Test]
    public async Task ScanWifiNetworksAsync_DecodesHexSsidsAndPrivacy()
    {
        var client = new FakeClient();
        client.GetValues[FsApiNodes.Sys.Net.Wlan.SCAN] = new FsApiValue("u8", "0");

        var networks = await new RadioService(new FakeConnection(client)).ScanWifiNetworksAsync();

        Assert.That(client.SetCalls[0].Node, Is.EqualTo(FsApiNodes.Sys.Net.Wlan.SCAN));
        Assert.That(client.SetCalls[0].Value, Is.EqualTo("1"));
        Assert.That(networks.Select(n => n.Ssid), Is.EqualTo(new[] { "matz0id24", "OpenNet" }));
        Assert.That(networks[0].Secured, Is.True);
        Assert.That(networks[0].Key, Is.EqualTo(20));
        Assert.That(networks[1].Secured, Is.False);
    }

    [Test]
    public async Task SetWifiNetworkAsync_StagesPassphraseAndStaticIpThenCommits()
    {
        using var rsa = RSA.Create(1024);
        var p = rsa.ExportParameters(false);
        var key = Convert.ToHexString(p.Modulus!).ToLowerInvariant() + ":" + Convert.ToHexString(p.Exponent!).ToLowerInvariant();
        var client = new FakeClient();
        client.GetValues[FsApiNodes.Sys.Rsa.STATUS] = new FsApiValue("u8", "1");
        client.GetValues[FsApiNodes.Sys.Rsa.PUBLIC_KEY] = new FsApiValue("c8_array", key);

        var staticIp = new StaticIpConfig("10.0.0.50", "255.255.255.0", "10.0.0.2", "10.0.0.4");
        await new RadioService(new FakeConnection(client)).SetWifiNetworkAsync(20, "Secret123", staticIp);

        Assert.That(client.SetCalls.Select(c => c.Node), Is.EqualTo(new[]
        {
            FsApiNodes.Sys.Net.Wlan.SELECT_AP,
            FsApiNodes.Sys.Net.Wlan.SET_PASSPHRASE,
            FsApiNodes.Sys.Net.IpConfig.DHCP,
            FsApiNodes.Sys.Net.IpConfig.ADDRESS,
            FsApiNodes.Sys.Net.IpConfig.SUBNET_MASK,
            FsApiNodes.Sys.Net.IpConfig.GATEWAY,
            FsApiNodes.Sys.Net.IpConfig.DNS_PRIMARY,
            FsApiNodes.Sys.Net.IpConfig.DNS_SECONDARY,
            FsApiNodes.Sys.Net.COMMIT_CHANGES,
        }));
        Assert.That(client.SetCalls[0].Value, Is.EqualTo("20"));
        Assert.That(Encoding.UTF8.GetString(rsa.Decrypt(Convert.FromHexString(client.SetCalls[1].Value), RSAEncryptionPadding.Pkcs1)), Is.EqualTo("Secret123"));
        Assert.That(client.SetCalls[3].Value, Is.EqualTo("167772210")); // 10.0.0.50
        Assert.That(client.SetCalls[^1].Value, Is.EqualTo("1"));
    }

    [Test]
    public async Task SetIpConfigAsync_NullSelectsDhcpAndCommits()
    {
        var client = new FakeClient();
        await new RadioService(new FakeConnection(client)).SetIpConfigAsync(null);

        Assert.That(client.SetCalls.Select(c => c.Node), Is.EqualTo(new[]
        {
            FsApiNodes.Sys.Net.IpConfig.DHCP,
            FsApiNodes.Sys.Net.COMMIT_CHANGES,
        }));
        Assert.That(client.SetCalls[0].Value, Is.EqualTo("1"));
    }

    [Test]
    public async Task CommitNetworkChangesAsync_ToleratesRadioDroppingConnection()
    {
        var client = new FakeClient();
        client.SetThrowOnNode[FsApiNodes.Sys.Net.COMMIT_CHANGES] =
            new FsApiException("Cannot reach radio at http://10.0.0.36: Connection reset", inner: new HttpRequestException());

        await new RadioService(new FakeConnection(client)).CommitNetworkChangesAsync();

        Assert.That(client.SetCalls[^1].Node, Is.EqualTo(FsApiNodes.Sys.Net.COMMIT_CHANGES));
    }

    [Test]
    public async Task GetRadioSettingsAsync_ReadsFriendlyNameEqSleepClockAndMute()
    {
        var client = new FakeClient();
        client.GetValues[FsApiNodes.Sys.FRIENDLY_NAME] = new FsApiValue("c8_array", "Roberto");
        client.GetValues[FsApiNodes.Sys.Audio.EQ_PRESET] = new FsApiValue("u8", "2");
        client.GetValues[FsApiNodes.Sys.SLEEP] = new FsApiValue("u32", "900");
        client.GetValues[FsApiNodes.Sys.Clock.MODE] = new FsApiValue("u8", "1");
        client.GetValues[FsApiNodes.Sys.Audio.MUTE] = new FsApiValue("u8", "0");

        var settings = await new RadioService(new FakeConnection(client)).GetRadioSettingsAsync();

        Assert.That(settings.FriendlyName, Is.EqualTo("Roberto"));
        Assert.That(settings.EqPreset, Is.EqualTo(2));
        Assert.That(settings.SleepSeconds, Is.EqualTo(900));
        Assert.That(settings.Clock24Hour, Is.True);
        Assert.That(settings.Muted, Is.False);
        Assert.That(settings.EqPresets.Select(e => e.Label), Does.Contain("Jazz"));
    }

    [Test]
    public async Task HardwareSettingSetters_UseVerifiedNodesAndUnits()
    {
        var client = new FakeClient();
        var service = new RadioService(new FakeConnection(client));

        await service.SetFriendlyNameAsync("Kitchen Radio");
        await service.SetEqPresetAsync(5);
        await service.SetSleepTimerAsync(15);
        await service.SetSleepTimerAsync(0);
        await service.SetClock24HourAsync(true);
        await service.SetMuteAsync(true);

        Assert.That(client.SetCalls, Is.EqualTo(new[]
        {
            new SetCall(FsApiNodes.Sys.FRIENDLY_NAME, "Kitchen Radio"),
            new SetCall(FsApiNodes.Sys.Audio.EQ_PRESET, "5"),
            new SetCall(FsApiNodes.Sys.SLEEP, "900"),
            new SetCall(FsApiNodes.Sys.SLEEP, "0"),
            new SetCall(FsApiNodes.Sys.Clock.MODE, "1"),
            new SetCall(FsApiNodes.Sys.Audio.MUTE, "1"),
        }));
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
        public Dictionary<string, Exception> SetThrowOnNode { get; } = new();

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
            return SetThrowOnNode.TryGetValue(node, out var ex) ? Task.FromException(ex) : Task.CompletedTask;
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
                FsApiNodes.Sys.Caps.EQ_PRESETS => """
                    <fsapiResponse><status>FS_LIST_END</status>
                      <item key="0"><field name="label"><c8_array>My EQ</c8_array></field></item>
                      <item key="1"><field name="label"><c8_array>Normal</c8_array></field></item>
                      <item key="2"><field name="label"><c8_array>Jazz</c8_array></field></item>
                    </fsapiResponse>
                    """,
                FsApiNodes.Sys.Net.Wlan.SCAN_LIST => """
                    <fsapiResponse><status>FS_LIST_END</status>
                      <item key="20"><field name="ssid"><array>6d61747a3069643234</array></field><field name="privacy"><u8>1</u8></field><field name="wpscapability"><u8>0</u8></field></item>
                      <item key="21"><field name="ssid"><array>4f70656e4e6574</array></field><field name="privacy"><u8>0</u8></field><field name="wpscapability"><u8>1</u8></field></item>
                    </fsapiResponse>
                    """,
                _ => "<fsapiResponse><status>FS_LIST_END</status></fsapiResponse>"
            };
            return Task.FromResult(FsApiListResponse.Parse(xml));
        }
    }
}
