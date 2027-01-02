using RobertsRadio.Core.Models;

namespace RobertsRadio.Core.Services;

public interface IRadioService
{
    Task<IReadOnlyList<RadioMode>> GetModesAsync(CancellationToken ct = default);
    Task<RadioMode?> GetCurrentModeAsync(CancellationToken ct = default);
    Task SetModeAsync(string modeIdOrKey, CancellationToken ct = default);
    Task<bool?> GetPowerAsync(CancellationToken ct = default);
    Task SetPowerAsync(bool on, CancellationToken ct = default);

    Task<NowPlaying> GetNowPlayingAsync(CancellationToken ct = default);
    Task<int> GetPlayStatusAsync(CancellationToken ct = default);
    Task<int> GetVolumeAsync(CancellationToken ct = default);
    Task SetVolumeAsync(int volume, CancellationToken ct = default);
    Task SetMuteAsync(bool muted, CancellationToken ct = default);

    Task PlayAsync(CancellationToken ct = default);
    Task PauseAsync(CancellationToken ct = default);
    Task StopAsync(CancellationToken ct = default);
    Task NextAsync(CancellationToken ct = default);
    Task PreviousAsync(CancellationToken ct = default);
    Task SeekAsync(TimeSpan position, CancellationToken ct = default);

    Task SetNavStateAsync(bool active, CancellationToken ct = default);
    Task<IReadOnlyList<NavItem>> GetNavListAsync(int start = -1, int maxItems = 50, CancellationToken ct = default);
    Task<NavPage> GetNavPageAsync(int start = -1, int maxItems = 50, CancellationToken ct = default);
    Task<int> GetNavNumItemsAsync(CancellationToken ct = default);
    Task SelectNavItemAsync(int key, CancellationToken ct = default);
    Task NavigateAsync(int value, CancellationToken ct = default);

    Task<IReadOnlyList<string>> GetPresetsAsync(CancellationToken ct = default);
    Task<IReadOnlyList<NavItem>> GetPresetItemsAsync(CancellationToken ct = default);
    Task SelectPresetAsync(int key, CancellationToken ct = default);

    // Radio network settings (hardware-UI settings exposed via FSAPI).
    Task<NetworkStatus> GetNetworkStatusAsync(CancellationToken ct = default);
    Task<IReadOnlyList<WifiNetwork>> ScanWifiNetworksAsync(CancellationToken ct = default);
    Task SetWifiNetworkAsync(int apKey, string? passphrase, StaticIpConfig? staticIp = null, CancellationToken ct = default);
    Task SetHiddenWifiNetworkAsync(string ssid, string? passphrase, bool secured = true, StaticIpConfig? staticIp = null, CancellationToken ct = default);
    Task SetIpConfigAsync(StaticIpConfig? staticIp, CancellationToken ct = default);
    Task SetWiredEnabledAsync(bool enabled, StaticIpConfig? staticIp = null, CancellationToken ct = default);
    Task StartWpsAsync(CancellationToken ct = default);
    Task CommitNetworkChangesAsync(CancellationToken ct = default);

    // Other hardware-UI settings exposed via FSAPI.
    Task<RadioSettings> GetRadioSettingsAsync(CancellationToken ct = default);
    Task SetFriendlyNameAsync(string name, CancellationToken ct = default);
    Task SetEqPresetAsync(int key, CancellationToken ct = default);
    Task SetSleepTimerAsync(int minutes, CancellationToken ct = default);
    Task SetClock24HourAsync(bool is24Hour, CancellationToken ct = default);
}
