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
}
