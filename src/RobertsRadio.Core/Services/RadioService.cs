using System.Globalization;
using System.Net.Http;
using RobertsRadio.Core.FsApi;
using RobertsRadio.Core.Models;
using WlanNodes = RobertsRadio.Core.FsApi.FsApiNodes.Sys.Net.Wlan;
using WiredNodes = RobertsRadio.Core.FsApi.FsApiNodes.Sys.Net.Wired;
using IpNodes = RobertsRadio.Core.FsApi.FsApiNodes.Sys.Net.IpConfig;
using NetNodes = RobertsRadio.Core.FsApi.FsApiNodes.Sys.Net;

namespace RobertsRadio.Core.Services;

public sealed class RadioService : IRadioService
{
  readonly IRadioConnectionService connection;

    public RadioService(IRadioConnectionService connection)
    {
        this.connection = connection;
    }

    IFsApiClient client => connection.Client ?? throw new InvalidOperationException("Not connected to a radio.");

    public async Task<IReadOnlyList<RadioMode>> GetModesAsync(CancellationToken ct = default)
    {
        var list = await client.ListGetNextAsync(FsApiNodes.Sys.Mode.VALID_MODES, -1, 50, ct).ConfigureAwait(false);
        var modes = new List<RadioMode>();
        foreach (var item in list.Items)
        {
            var id = getField(item, "id") ?? getField(item, "label") ?? item.Key;
            var label = getField(item, "label") ?? id;
            var key = int.TryParse(item.Key, NumberStyles.Integer, CultureInfo.InvariantCulture, out var k) ? k : -1;
            var selectable = getFieldInt(item, "selectable") == 1;
            var streamable = getFieldInt(item, "streamable") == 1;
            var modeType = getFieldInt(item, "modetype");
            modes.Add(new RadioMode(id, label, key, selectable, streamable, modeType));
        }
        return modes;
    }

    public async Task<RadioMode?> GetCurrentModeAsync(CancellationToken ct = default)
    {
        var modes = await GetModesAsync(ct).ConfigureAwait(false);
        var current = await client.GetAsync(FsApiNodes.Sys.Mode.CURRENT, ct).ConfigureAwait(false);
        if (current is null) return null;
        var raw = current.AsString();
        // 93i reports numeric key (e.g. "3"); also accept id.
        if (int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var key))
            return modes.FirstOrDefault(m => m.Key == key) ?? modes.FirstOrDefault(m => string.Equals(m.Id, raw, StringComparison.OrdinalIgnoreCase));
        return modes.FirstOrDefault(m => string.Equals(m.Id, raw, StringComparison.OrdinalIgnoreCase));
    }

    public async Task SetModeAsync(string modeIdOrKey, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(modeIdOrKey)) throw new ArgumentException("Mode is required.", nameof(modeIdOrKey));

        var value = modeIdOrKey;
        if (!int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out _))
        {
            // The 93i accepts numeric mode keys on SET (e.g. 0 = IR, 3 = MP), not "IR"/"MP".
            var modes = await GetModesAsync(ct).ConfigureAwait(false);
            var mode = modes.FirstOrDefault(m => string.Equals(m.Id, value, StringComparison.OrdinalIgnoreCase))
                       ?? modes.FirstOrDefault(m => string.Equals(m.Label, value, StringComparison.OrdinalIgnoreCase))
                       ?? throw new ArgumentException($"Unknown radio mode: {value}", nameof(modeIdOrKey));
            value = mode.Key.ToString(CultureInfo.InvariantCulture);
        }

        await client.SetAsync(FsApiNodes.Sys.Mode.CURRENT, value, ct).ConfigureAwait(false);
    }

    public async Task<bool?> GetPowerAsync(CancellationToken ct = default)
        => (await tryGetInt(FsApiNodes.Sys.POWER, ct).ConfigureAwait(false)) switch
        {
            1 => true,
            0 => false,
            _ => null
        };

    public Task SetPowerAsync(bool on, CancellationToken ct = default)
        => client.SetAsync(FsApiNodes.Sys.POWER, on ? 1 : 0, ct);

    public async Task<NowPlaying> GetNowPlayingAsync(CancellationToken ct = default)
    {
        // Fetch sequentially (radio dislikes concurrency) but keep it small.
        var status = await tryGetInt(FsApiNodes.Play.STATUS, ct).ConfigureAwait(false) ?? 0;
        var name = await tryGetString(FsApiNodes.Play.Info.NAME, ct).ConfigureAwait(false);
        var text = await tryGetString(FsApiNodes.Play.Info.TEXT, ct).ConfigureAwait(false);
        var artist = await tryGetString(FsApiNodes.Play.Info.ARTIST, ct).ConfigureAwait(false);
        var album = await tryGetString(FsApiNodes.Play.Info.ALBUM, ct).ConfigureAwait(false);
        var graphic = await tryGetString(FsApiNodes.Play.Info.GRAPHIC_URI, ct).ConfigureAwait(false);
        var durationMs = await tryGetLong(FsApiNodes.Play.Info.DURATION, ct).ConfigureAwait(false);
        var positionMs = await tryGetLong(FsApiNodes.Play.POSITION, ct).ConfigureAwait(false);
        var caps = await tryGetInt(FsApiNodes.Play.CAPS, ct).ConfigureAwait(false);
        var mode = await tryGetString(FsApiNodes.Sys.Mode.CURRENT, ct).ConfigureAwait(false);
        var frequency = await tryGetString(FsApiNodes.Play.FREQUENCY, ct).ConfigureAwait(false);

        // Firmware-dependent: the 93i does not expose these, but newer FSAPI versions do.
        var streamUrl = await tryGetString(FsApiNodes.Play.Info.URL, ct).ConfigureAwait(false);
        var bitrate = await tryGetString(FsApiNodes.Play.Info.BITRATE, ct).ConfigureAwait(false);
        var format = await tryGetString(FsApiNodes.Play.Info.FORMAT, ct).ConfigureAwait(false);

        return new NowPlaying(
            ModeId: mode,
            Status: status,
            Name: nullIfEmpty(name),
            Text: nullIfEmpty(text),
            Artist: nullIfEmpty(artist),
            Album: nullIfEmpty(album),
            GraphicUri: nullIfEmpty(graphic),
            Duration: durationMs is > 0 ? TimeSpan.FromMilliseconds(durationMs.Value) : null,
            Position: positionMs is >= 0 ? TimeSpan.FromMilliseconds(positionMs.Value) : null,
            Caps: caps,
            StreamUrl: nullIfEmpty(streamUrl),
            Bitrate: nullIfEmpty(bitrate),
            Format: nullIfEmpty(format),
            Frequency: nullIfEmpty(frequency));
    }

    public async Task<int> GetVolumeAsync(CancellationToken ct = default)
        => (await client.GetAsync(FsApiNodes.Sys.Audio.VOLUME, ct).ConfigureAwait(false))?.AsInt32() ?? 0;

    public Task SetVolumeAsync(int volume, CancellationToken ct = default)
        => client.SetAsync(
            FsApiNodes.Sys.Audio.VOLUME,
            Math.Clamp(volume, FsApiNodes.Sys.Audio.VOLUME_MIN, FsApiNodes.Sys.Audio.VOLUME_MAX),
            ct);

    public Task SetMuteAsync(bool muted, CancellationToken ct = default)
        => client.SetAsync(FsApiNodes.Sys.Audio.MUTE, muted ? 1 : 0, ct);

    public async Task<int> GetPlayStatusAsync(CancellationToken ct = default)
        => await tryGetInt(FsApiNodes.Play.STATUS, ct).ConfigureAwait(false) ?? 0;

    public Task PlayAsync(CancellationToken ct = default) => client.SetAsync(FsApiNodes.Play.CONTROL, FsApiNodes.PlayControl.PLAY, ct);
    public Task PauseAsync(CancellationToken ct = default) => client.SetAsync(FsApiNodes.Play.CONTROL, FsApiNodes.PlayControl.PAUSE, ct);
    public async Task StopAsync(CancellationToken ct = default)
    {
        // The 93i reports FS_FAIL for control=0 in Music Player (USB/DLNA) mode;
        // Pause is the only supported way to halt file playback there. Live tuner
        // modes (FM/DAB/AUX) do not support Stop at all, so do not send a failing
        // command for them.
        var control = FsApiNodes.PlayControl.STOP_INTERNET_RADIO;
        try
        {
            var mode = await GetCurrentModeAsync(ct).ConfigureAwait(false);
            if (mode is not null)
            {
                if (mode.IsMusicPlayer)
                    control = FsApiNodes.PlayControl.STOP_MUSIC_PLAYER;
                else if (!mode.IsInternetRadio)
                    return;
            }
        }
        catch (Exception)
        {
            // Keep the standard Stop action if the mode cannot be read.
        }

        await client.SetAsync(FsApiNodes.Play.CONTROL, control, ct).ConfigureAwait(false);
    }
    public Task NextAsync(CancellationToken ct = default) => client.SetAsync(FsApiNodes.Play.CONTROL, FsApiNodes.PlayControl.NEXT, ct);
    public Task PreviousAsync(CancellationToken ct = default) => client.SetAsync(FsApiNodes.Play.CONTROL, FsApiNodes.PlayControl.PREVIOUS, ct);

    public Task SeekAsync(TimeSpan position, CancellationToken ct = default)
    {
        var ms = Math.Max(0, (long)position.TotalMilliseconds);
        return client.SetAsync(FsApiNodes.Play.POSITION, ms.ToString(CultureInfo.InvariantCulture), ct);
    }

    public Task SetNavStateAsync(bool active, CancellationToken ct = default)
        => client.SetAsync(FsApiNodes.Nav.STATE, active ? 1 : 0, ct);

    public async Task<IReadOnlyList<NavItem>> GetNavListAsync(int start = -1, int maxItems = 50, CancellationToken ct = default)
        => (await GetNavPageAsync(start, maxItems, ct).ConfigureAwait(false)).Items;

    public async Task<NavPage> GetNavPageAsync(int start = -1, int maxItems = 50, CancellationToken ct = default)
    {
        var list = await client.ListGetNextAsync(FsApiNodes.Nav.LIST, start, maxItems, ct).ConfigureAwait(false);
        var error = await tryGetString(FsApiNodes.Nav.ERROR_STR, ct).ConfigureAwait(false) ?? "";
        var numItems = await tryGetInt(FsApiNodes.Nav.NUM_ITEMS, ct).ConfigureAwait(false) ?? -1;
        return new NavPage(parseNavItems(list), list.Status, error, numItems, list.IsEnd);
    }

    public async Task<int> GetNavNumItemsAsync(CancellationToken ct = default)
        => (await client.GetAsync(FsApiNodes.Nav.NUM_ITEMS, ct).ConfigureAwait(false))?.AsInt32() ?? -1;

    public Task SelectNavItemAsync(int key, CancellationToken ct = default)
        => client.SetAsync(FsApiNodes.Nav.Action.SELECT_ITEM, key, ct);

    public Task NavigateAsync(int value, CancellationToken ct = default)
        => client.SetAsync(FsApiNodes.Nav.Action.NAVIGATE, value, ct);

    public async Task<IReadOnlyList<string>> GetPresetsAsync(CancellationToken ct = default)
        => (await GetPresetItemsAsync(ct).ConfigureAwait(false)).Select(p => p.Name).ToList();

    public async Task<IReadOnlyList<NavItem>> GetPresetItemsAsync(CancellationToken ct = default)
    {
        // 93i FM presets are exposed via nav.presets but only when nav.state is active.
        // Try the direct read first (works in some modes), then activate nav.state and retry.
        var list = await client.ListGetNextAsync(FsApiNodes.Nav.Presets.LIST, -1, 40, ct).ConfigureAwait(false);
        if (!list.IsOk && !list.IsEnd)
        {
            try
            {
                await SetNavStateAsync(true, ct).ConfigureAwait(false);
                await Task.Delay(250, ct).ConfigureAwait(false);
                list = await client.ListGetNextAsync(FsApiNodes.Nav.Presets.LIST, -1, 40, ct).ConfigureAwait(false);
            }
            catch
            {
                // Keep the original empty result.
            }
        }

        if (!list.IsOk && !list.IsEnd) return Array.Empty<NavItem>();
        return parseNavItems(list).Where(i => !string.IsNullOrWhiteSpace(i.Name)).ToList();
    }

    public async Task SelectPresetAsync(int key, CancellationToken ct = default)
    {
        try
        {
            await client.SetAsync(FsApiNodes.Nav.Presets.SELECT, key, ct).ConfigureAwait(false);
        }
        catch (FsApiNodeException ex) when (ex.Status == FsApiStatus.NODE_DOES_NOT_EXIST || ex.Status == FsApiStatus.NODE_BLOCKED)
        {
            // Firmware-dependent: some devices/modes expose preset playback through selectItem instead.
            try
            {
                await SetNavStateAsync(true, ct).ConfigureAwait(false);
                await Task.Delay(150, ct).ConfigureAwait(false);
            }
            catch { }
            await client.SetAsync(FsApiNodes.Nav.Action.SELECT_ITEM, key, ct).ConfigureAwait(false);
        }
    }

    public async Task<NetworkStatus> GetNetworkStatusAsync(CancellationToken ct = default)
    {
        return new NetworkStatus(
            ConnectedSsid: nullIfEmpty(IpAddressConverter.DecodeHexOrText(await tryGetString(WlanNodes.CONNECTED_SSID, ct).ConfigureAwait(false))),
            Rssi: await tryGetInt(WlanNodes.RSSI, ct).ConfigureAwait(false) ?? 0,
            IpAddress: IpAddressConverter.FromUInt32(await tryGetString(IpNodes.ADDRESS, ct).ConfigureAwait(false)),
            SubnetMask: IpAddressConverter.FromUInt32(await tryGetString(IpNodes.SUBNET_MASK, ct).ConfigureAwait(false)),
            Gateway: IpAddressConverter.FromUInt32(await tryGetString(IpNodes.GATEWAY, ct).ConfigureAwait(false)),
            DnsPrimary: IpAddressConverter.FromUInt32(await tryGetString(IpNodes.DNS_PRIMARY, ct).ConfigureAwait(false)),
            DnsSecondary: IpAddressConverter.FromUInt32(await tryGetString(IpNodes.DNS_SECONDARY, ct).ConfigureAwait(false)),
            Dhcp: (await tryGetInt(IpNodes.DHCP, ct).ConfigureAwait(false) ?? 1) == 1,
            WlanEnabled: (await tryGetInt(WlanNodes.INTERFACE_ENABLE, ct).ConfigureAwait(false) ?? 0) == 1,
            WiredEnabled: (await tryGetInt(WiredNodes.INTERFACE_ENABLE, ct).ConfigureAwait(false) ?? 0) == 1,
            WlanMac: nullIfEmpty(await tryGetString(WlanNodes.MAC_ADDRESS, ct).ConfigureAwait(false)),
            WiredMac: nullIfEmpty(await tryGetString(WiredNodes.MAC_ADDRESS, ct).ConfigureAwait(false)));
    }

    public async Task<IReadOnlyList<WifiNetwork>> ScanWifiNetworksAsync(CancellationToken ct = default)
    {
        await client.SetAsync(WlanNodes.SCAN, 1, ct).ConfigureAwait(false);
        // The 93i clears scan back to 0 once the survey finishes (usually a few seconds).
        for (var i = 0; i < 20; i++)
        {
            await Task.Delay(1000, ct).ConfigureAwait(false);
            if (await tryGetInt(WlanNodes.SCAN, ct).ConfigureAwait(false) == 0) break;
        }

        var results = new List<WifiNetwork>();
        var start = -1;
        for (var page = 0; page < 10; page++)
        {
            var list = await client.ListGetNextAsync(WlanNodes.SCAN_LIST, start, 20, ct).ConfigureAwait(false);
            if (!list.IsOk && !list.IsEnd) break;
            if (list.Items.Count == 0) break;

            foreach (var item in list.Items)
            {
                var ssid = IpAddressConverter.DecodeHexOrText(getField(item, "ssid"));
                if (string.IsNullOrWhiteSpace(ssid)) continue;
                if (!int.TryParse(item.Key, NumberStyles.Integer, CultureInfo.InvariantCulture, out var key)) continue;
                results.Add(new WifiNetwork(
                    Key: key,
                    Ssid: ssid,
                    Secured: getFieldInt(item, "privacy") != 0,
                    WpsCapable: getFieldInt(item, "wpscapability") != 0,
                    Rssi: getFieldInt(item, "rssi")));
            }

            if (list.IsEnd || !int.TryParse(list.Items[^1].Key, NumberStyles.Integer, CultureInfo.InvariantCulture, out start))
                break;
        }

        return results;
    }

    public async Task SetWifiNetworkAsync(int apKey, string? passphrase, StaticIpConfig? staticIp = null, CancellationToken ct = default)
    {
        if (apKey < 0) throw new ArgumentOutOfRangeException(nameof(apKey));
        await client.SetAsync(WlanNodes.SELECT_AP, apKey, ct).ConfigureAwait(false);
        if (!string.IsNullOrEmpty(passphrase))
            await setEncryptedPassphraseAsync(passphrase, ct).ConfigureAwait(false);
        if (staticIp is not null)
            await stageStaticIpAsync(staticIp, ct).ConfigureAwait(false);
        await CommitNetworkChangesAsync(ct).ConfigureAwait(false);
    }

    public async Task SetHiddenWifiNetworkAsync(string ssid, string? passphrase, bool secured = true, StaticIpConfig? staticIp = null, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(ssid)) throw new ArgumentException("SSID is required.", nameof(ssid));
        await client.SetAsync(WlanNodes.SET_SSID, ssid.Trim(), ct).ConfigureAwait(false);
        await client.SetAsync(WlanNodes.SET_AUTH_TYPE, secured ? 3 : 0, ct).ConfigureAwait(false);
        await client.SetAsync(WlanNodes.SET_ENC_TYPE, secured ? 3 : 0, ct).ConfigureAwait(false);
        if (secured && !string.IsNullOrEmpty(passphrase))
            await setEncryptedPassphraseAsync(passphrase, ct).ConfigureAwait(false);
        if (staticIp is not null)
            await stageStaticIpAsync(staticIp, ct).ConfigureAwait(false);
        await CommitNetworkChangesAsync(ct).ConfigureAwait(false);
    }

    public async Task SetIpConfigAsync(StaticIpConfig? staticIp, CancellationToken ct = default)
    {
        if (staticIp is not null)
        {
            if (!staticIp.IsValid) throw new ArgumentException("Static IP settings are incomplete or invalid.", nameof(staticIp));
            await stageStaticIpAsync(staticIp, ct).ConfigureAwait(false);
        }
        else
            await client.SetAsync(IpNodes.DHCP, 1, ct).ConfigureAwait(false);

        await CommitNetworkChangesAsync(ct).ConfigureAwait(false);
    }

    public async Task SetWiredEnabledAsync(bool enabled, StaticIpConfig? staticIp = null, CancellationToken ct = default)
    {
        await client.SetAsync(WiredNodes.INTERFACE_ENABLE, enabled ? 1 : 0, ct).ConfigureAwait(false);
        if (enabled && staticIp is not null)
            await stageStaticIpAsync(staticIp, ct).ConfigureAwait(false);
        await CommitNetworkChangesAsync(ct).ConfigureAwait(false);
    }

    public async Task StartWpsAsync(CancellationToken ct = default)
    {
        if (await tryGetInt(WlanNodes.PERFORM_WPS, ct).ConfigureAwait(false) != 1)
            await client.SetAsync(WlanNodes.PERFORM_WPS, 1, ct).ConfigureAwait(false);
    }

    public async Task CommitNetworkChangesAsync(CancellationToken ct = default)
    {
        try
        {
            await client.SetAsync(FsApiNodes.Sys.Net.COMMIT_CHANGES, 1, ct).ConfigureAwait(false);
        }
        catch (FsApiException ex) when (ex.InnerException is HttpRequestException or IOException
                                        || ex.Message.StartsWith("Cannot reach radio at", StringComparison.Ordinal)
                                        || ex.Message.StartsWith("FSAPI request timed out", StringComparison.Ordinal))
        {
            // The radio can switch networks immediately on commit, so the HTTP response is
            // often lost even though the staged settings were applied.
        }
    }

    public async Task<RadioSettings> GetRadioSettingsAsync(CancellationToken ct = default)
    {
        var friendlyName = await tryGetString(FsApiNodes.Sys.FRIENDLY_NAME, ct).ConfigureAwait(false);
        var eqPreset = await tryGetInt(FsApiNodes.Sys.Audio.EQ_PRESET, ct).ConfigureAwait(false) ?? 0;
        var sleepSeconds = await tryGetInt(FsApiNodes.Sys.SLEEP, ct).ConfigureAwait(false) ?? 0;
        var clockMode = await tryGetInt(FsApiNodes.Sys.Clock.MODE, ct).ConfigureAwait(false) ?? 0;
        var mute = await tryGetInt(FsApiNodes.Sys.Audio.MUTE, ct).ConfigureAwait(false) ?? 0;
        var eqPresets = await getEqPresetsAsync(ct).ConfigureAwait(false);

        return new RadioSettings(
            FriendlyName: nullIfEmpty(friendlyName),
            EqPreset: eqPreset,
            EqPresets: eqPresets,
            SleepSeconds: Math.Max(0, sleepSeconds),
            Clock24Hour: clockMode == 1,
            Muted: mute == 1);
    }

    public Task SetFriendlyNameAsync(string name, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("Radio name is required.", nameof(name));
        return client.SetAsync(FsApiNodes.Sys.FRIENDLY_NAME, name.Trim(), ct);
    }

    public Task SetEqPresetAsync(int key, CancellationToken ct = default)
        => client.SetAsync(FsApiNodes.Sys.Audio.EQ_PRESET, key, ct);

    public Task SetSleepTimerAsync(int minutes, CancellationToken ct = default)
        => client.SetAsync(FsApiNodes.Sys.SLEEP, Math.Max(0, minutes) * 60, ct);

    public Task SetClock24HourAsync(bool is24Hour, CancellationToken ct = default)
        => client.SetAsync(FsApiNodes.Sys.Clock.MODE, is24Hour ? 1 : 0, ct);

    async Task<IReadOnlyList<EqPresetOption>> getEqPresetsAsync(CancellationToken ct)
    {
        try
        {
            var list = await client.ListGetNextAsync(FsApiNodes.Sys.Caps.EQ_PRESETS, -1, 20, ct).ConfigureAwait(false);
            var presets = new List<EqPresetOption>();
            foreach (var item in list.Items)
            {
                if (!int.TryParse(item.Key, NumberStyles.Integer, CultureInfo.InvariantCulture, out var key)) continue;
                var label = getField(item, "label") ?? getField(item, "name") ?? item.Key;
                presets.Add(new EqPresetOption(key, label));
            }
            if (presets.Count > 0) return presets;
        }
        catch (Exception)
        {
            // Not all firmware exposes eqPresets; fall back to the known 93i preset map.
        }

        return new[]
        {
            new EqPresetOption(0, "My EQ"),
            new EqPresetOption(1, "Normal"),
            new EqPresetOption(2, "Jazz"),
            new EqPresetOption(3, "Rock"),
            new EqPresetOption(4, "Movie"),
            new EqPresetOption(5, "Classic"),
            new EqPresetOption(6, "Pop"),
            new EqPresetOption(7, "News"),
        };
    }

    async Task setEncryptedPassphraseAsync(string passphrase, CancellationToken ct)
    {
        // RSA key generation can take a moment right after boot.
        var status = await tryGetInt(FsApiNodes.Sys.Rsa.STATUS, ct).ConfigureAwait(false);
        for (var i = 0; i < 10 && status == 0; i++)
        {
            await Task.Delay(500, ct).ConfigureAwait(false);
            status = await tryGetInt(FsApiNodes.Sys.Rsa.STATUS, ct).ConfigureAwait(false);
        }

        var publicKey = await tryGetString(FsApiNodes.Sys.Rsa.PUBLIC_KEY, ct).ConfigureAwait(false);
        var encrypted = RsaPassphrase.Encrypt(publicKey ?? "", passphrase);
        await client.SetAsync(FsApiNodes.Sys.Net.Wlan.SET_PASSPHRASE, encrypted, ct).ConfigureAwait(false);
    }

    async Task stageStaticIpAsync(StaticIpConfig config, CancellationToken ct)
    {
        if (!config.IsValid) throw new ArgumentException("Static IP settings are incomplete or invalid.", nameof(config));
        await client.SetAsync(IpNodes.DHCP, 0, ct).ConfigureAwait(false);
        await client.SetAsync(IpNodes.ADDRESS, ipNumber(config.Address), ct).ConfigureAwait(false);
        await client.SetAsync(IpNodes.SUBNET_MASK, ipNumber(config.SubnetMask), ct).ConfigureAwait(false);
        await client.SetAsync(IpNodes.GATEWAY, ipNumber(config.Gateway), ct).ConfigureAwait(false);
        await client.SetAsync(IpNodes.DNS_PRIMARY, ipNumber(config.DnsPrimary), ct).ConfigureAwait(false);
        await client.SetAsync(IpNodes.DNS_SECONDARY, string.IsNullOrWhiteSpace(config.DnsSecondary) ? "0" : ipNumber(config.DnsSecondary), ct).ConfigureAwait(false);
    }

    static string ipNumber(string text)
        => IpAddressConverter.TryToUInt32(text, out var number)
            ? number.ToString(CultureInfo.InvariantCulture)
            : throw new ArgumentException($"Invalid IPv4 address: {text}", nameof(text));

    static IReadOnlyList<NavItem> parseNavItems(FsApiListResponse list)
    {
        var items = new List<NavItem>();
        foreach (var item in list.Items)
        {
            var name = getField(item, "name") ?? getField(item, "label") ?? item.Key;
            var type = getFieldInt(item, "type");
            var subType = getFieldInt(item, "subtype");
            var key = int.TryParse(item.Key, NumberStyles.Integer, CultureInfo.InvariantCulture, out var k) ? k : -1;
            items.Add(new NavItem(key, name, type, subType));
        }
        return items;
    }

    async Task<string?> tryGetString(string node, CancellationToken ct)
    {
        try { return (await client.GetAsync(node, ct).ConfigureAwait(false))?.AsString(); }
        catch { return null; }
    }

    async Task<int?> tryGetInt(string node, CancellationToken ct)
    {
        try { return (await client.GetAsync(node, ct).ConfigureAwait(false))?.AsInt32(); }
        catch { return null; }
    }

    async Task<long?> tryGetLong(string node, CancellationToken ct)
    {
        try { return (await client.GetAsync(node, ct).ConfigureAwait(false))?.AsInt64(); }
        catch { return null; }
    }

    static string? getField(FsApiListItem item, string name)
        => item.Fields.TryGetValue(name, out var value) ? value.AsString() : null;

    static int getFieldInt(FsApiListItem item, string name)
        => item.Fields.TryGetValue(name, out var value) && int.TryParse(value.Raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var i) ? i : 0;

    static string? nullIfEmpty(string? value) => string.IsNullOrWhiteSpace(value) ? null : value;
}

