using System.Globalization;
using RobertsRadio.Core.FsApi;
using RobertsRadio.Core.Models;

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

