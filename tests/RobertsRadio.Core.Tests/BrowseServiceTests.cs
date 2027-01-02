using RobertsRadio.Core.Models;
using RobertsRadio.Core.Services;

namespace RobertsRadio.Core.Tests;

public class BrowseServiceTests
{
    [Test]
    public async Task OpenAsync_ActivatesNavAndLoadsRoot()
    {
        var radio = new FakeRadioService();
        radio.Modes.Add(new RadioMode("IR", "Internet Radio", 0, true));
        radio.Pages.Enqueue(page(new NavItem(0, "Stations", 0, 0), new NavItem(1, "Magic FM", 1, 3)));
        var service = new BrowseService(radio);

        await service.OpenAsync("IR");

        Assert.That(radio.SetModeCalls, Is.EqualTo(new[] { "IR" }));
        Assert.That(radio.NavStates, Is.EqualTo(new[] { true }));
        Assert.That(service.State, Is.EqualTo(BrowseState.Ready));
        Assert.That(service.Items.Select(i => i.Name), Is.EqualTo(new[] { "Stations", "Magic FM" }));
        Assert.That(service.Breadcrumb, Is.EqualTo("Internet Radio"));
    }

    [Test]
    public async Task OpenAsync_UsesLastItemKeyAsNextPageCursorAndLoadsAllRows()
    {
        var radio = new FakeRadioService();
        radio.Modes.Add(new RadioMode("MP", "Music player", 3, true));
        radio.Pages.Enqueue(pageWith(20, false, keys(0, 10).ToArray()));
        radio.Pages.Enqueue(pageWith(20, true, keys(10, 20).ToArray()));
        var service = new BrowseService(radio);

        await service.OpenAsync("MP");

        // The 93i's LIST_GET_NEXT start is the last key returned (exclusive), not a row count.
        Assert.That(radio.NavPageStarts, Is.EqualTo(new[] { -1, 9 }));
        Assert.That(service.Items.Select(i => i.Key), Is.EqualTo(Enumerable.Range(0, 20)));
        Assert.That(service.CanLoadMore, Is.False);
    }

    [Test]
    public async Task NextPageAtEndKeepsRowsAndIsNotAnError()
    {
        var radio = new FakeRadioService();
        radio.Modes.Add(new RadioMode("MP", "Music player", 3, true));
        radio.Pages.Enqueue(pageWith(10, false, keys(0, 10).ToArray()));
        radio.Pages.Enqueue(new NavPage(Array.Empty<NavItem>(), "FS_FAIL", "", 10, false));
        var service = new BrowseService(radio);

        await service.OpenAsync("MP");

        Assert.That(service.State, Is.EqualTo(BrowseState.Ready));
        Assert.That(service.Items.Count, Is.EqualTo(10));
        Assert.That(service.CanLoadMore, Is.False);
        Assert.That(service.StatusText, Does.Not.Contain("fail"));
    }

    [Test]
    public async Task OverlappingPageDoesNotDuplicateRows()
    {
        var radio = new FakeRadioService();
        radio.Modes.Add(new RadioMode("MP", "Music player", 3, true));
        radio.Pages.Enqueue(pageWith(20, false, keys(0, 10).ToArray()));
        radio.Pages.Enqueue(pageWith(20, true, keys(9, 20).ToArray()));
        var service = new BrowseService(radio);

        await service.OpenAsync("MP");

        Assert.That(service.Items.Select(i => i.Key), Is.EqualTo(Enumerable.Range(0, 20)));
    }

    [Test]
    public async Task SelectContainer_UsesNavigateWithItemKey()
    {
        var radio = new FakeRadioService();
        radio.Modes.Add(new RadioMode("MP", "Music player", 3, true));
        var root = page(new NavItem(0, "USB playback", 0, 0));
        var child = page(new NavItem(3, "track.mp3", 1, 3));
        radio.Pages.Enqueue(root);
        radio.Pages.Enqueue(child);
        var service = new BrowseService(radio);

        await service.OpenAsync("MP");
        await service.SelectAsync(service.Items[0]);

        Assert.That(radio.SelectItemKeys, Is.Empty, "Folders must use navigate, not selectItem.");
        Assert.That(radio.NavigateValues, Is.EqualTo(new[] { 0 }));
        Assert.That(service.Items.Select(i => i.Name), Is.EqualTo(new[] { "track.mp3" }));
        Assert.That(service.Breadcrumb, Is.EqualTo("Music Player (USB/DLNA) / USB playback"));
    }

    [Test]
    public async Task BackAsync_ReplaysRemainingFolderKeys()
    {
        var radio = new FakeRadioService();
        radio.Modes.Add(new RadioMode("MP", "Music player", 3, true));
        radio.Pages.Enqueue(page(new NavItem(0, "USB playback", 0, 0)));
        radio.Pages.Enqueue(page(new NavItem(1, "Boot", 0, 0)));
        radio.Pages.Enqueue(page(new NavItem(3, "track.mp3", 1, 3)));
        radio.Pages.Enqueue(page(new NavItem(3, "track.mp3", 1, 3)));
        var service = new BrowseService(radio);

        await service.OpenAsync("MP");
        await service.SelectAsync(service.Items[0]); // USB playback
        await service.SelectAsync(service.Items[0]); // Boot
        await service.BackAsync();

        Assert.That(radio.NavigateValues, Is.EqualTo(new[] { 0, 1, 0 }));
        Assert.That(radio.NavStates, Is.EqualTo(new[] { true, false, true }));
        Assert.That(service.CanGoBack, Is.True);
        Assert.That(service.Breadcrumb, Is.EqualTo("Music Player (USB/DLNA) / USB playback"));
    }

    [Test]
    public async Task SelectPlayable_DoesNotNavigate()
    {
        var radio = new FakeRadioService();
        radio.Modes.Add(new RadioMode("IR", "Internet Radio", 0, true));
        radio.Pages.Enqueue(page(new NavItem(3, "Magic FM", 1, 3)));
        var service = new BrowseService(radio);

        await service.OpenAsync("IR");
        await service.SelectAsync(service.Items[0]);

        Assert.That(radio.SelectItemKeys, Is.EqualTo(new[] { 3 }));
        Assert.That(radio.NavigateValues, Is.Empty);
    }

    [Test]
    public async Task SelectPreset_DelegatesWithKey()
    {
        var radio = new FakeRadioService();
        var service = new BrowseService(radio);

        await service.SelectPresetAsync(4);

        Assert.That(radio.SelectPresetKeys, Is.EqualTo(new[] { 4 }));
    }

    static NavPage page(params NavItem[] items)
        => new(items, "FS_OK", "", items.Length, true);

    static NavPage pageWith(int numItems, bool isEnd, params NavItem[] items)
        => new(items, "FS_OK", "", numItems, isEnd);

    static IEnumerable<NavItem> keys(int fromInclusive, int toExclusive)
        => Enumerable.Range(fromInclusive, toExclusive - fromInclusive)
                      .Select(i => new NavItem(i, $"item{i}", 1, 3));

    sealed class FakeRadioService : IRadioService
    {
        public List<RadioMode> Modes { get; } = new();
        public Queue<NavPage> Pages { get; } = new();
        public List<string> SetModeCalls { get; } = new();
        public List<bool> NavStates { get; } = new();
        public List<int> SelectItemKeys { get; } = new();
        public List<int> NavigateValues { get; } = new();
        public List<int> SelectPresetKeys { get; } = new();
        public List<int> NavPageStarts { get; } = new();

        public Task<IReadOnlyList<RadioMode>> GetModesAsync(CancellationToken ct = default)
            => Task.FromResult<IReadOnlyList<RadioMode>>(Modes);

        public Task<RadioMode?> GetCurrentModeAsync(CancellationToken ct = default)
            => Task.FromResult<RadioMode?>(Modes.FirstOrDefault());

        public Task SetModeAsync(string modeIdOrKey, CancellationToken ct = default)
        {
            SetModeCalls.Add(modeIdOrKey);
            return Task.CompletedTask;
        }

        public Task<bool?> GetPowerAsync(CancellationToken ct = default) => Task.FromResult<bool?>(true);
        public Task SetPowerAsync(bool on, CancellationToken ct = default) => Task.CompletedTask;
        public Task<NowPlaying> GetNowPlayingAsync(CancellationToken ct = default)
            => Task.FromResult(new NowPlaying("MP", 2, "track.mp3", null, null, null, null, null, null, 509));
        public Task<int> GetPlayStatusAsync(CancellationToken ct = default) => Task.FromResult(2);
        public Task<int> GetVolumeAsync(CancellationToken ct = default) => Task.FromResult(10);
        public Task SetVolumeAsync(int volume, CancellationToken ct = default) => Task.CompletedTask;
        public Task SetMuteAsync(bool muted, CancellationToken ct = default) => Task.CompletedTask;
        public Task PlayAsync(CancellationToken ct = default) => Task.CompletedTask;
        public Task PauseAsync(CancellationToken ct = default) => Task.CompletedTask;
        public Task StopAsync(CancellationToken ct = default) => Task.CompletedTask;
        public Task NextAsync(CancellationToken ct = default) => Task.CompletedTask;
        public Task PreviousAsync(CancellationToken ct = default) => Task.CompletedTask;
        public Task SeekAsync(TimeSpan position, CancellationToken ct = default) => Task.CompletedTask;

        public Task SetNavStateAsync(bool active, CancellationToken ct = default)
        {
            NavStates.Add(active);
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<NavItem>> GetNavListAsync(int start = -1, int maxItems = 50, CancellationToken ct = default)
            => Task.FromResult<IReadOnlyList<NavItem>>(Pages.Count > 0 ? Pages.Dequeue().Items : Array.Empty<NavItem>());

        public Task<NavPage> GetNavPageAsync(int start = -1, int maxItems = 50, CancellationToken ct = default)
        {
            NavPageStarts.Add(start);
            return Task.FromResult(Pages.Count > 0 ? Pages.Dequeue() : page());
        }

        public Task<int> GetNavNumItemsAsync(CancellationToken ct = default) => Task.FromResult(0);

        public Task SelectNavItemAsync(int key, CancellationToken ct = default)
        {
            SelectItemKeys.Add(key);
            return Task.CompletedTask;
        }

        public Task NavigateAsync(int value, CancellationToken ct = default)
        {
            NavigateValues.Add(value);
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<string>> GetPresetsAsync(CancellationToken ct = default)
            => Task.FromResult<IReadOnlyList<string>>(Array.Empty<string>());

        public Task<IReadOnlyList<NavItem>> GetPresetItemsAsync(CancellationToken ct = default)
            => Task.FromResult<IReadOnlyList<NavItem>>(Array.Empty<NavItem>());

        public Task SelectPresetAsync(int key, CancellationToken ct = default)
        {
            SelectPresetKeys.Add(key);
            return Task.CompletedTask;
        }

        public Task<NetworkStatus> GetNetworkStatusAsync(CancellationToken ct = default)
            => Task.FromResult(new NetworkStatus(null, 0, null, null, null, null, null, true, true, false, null, null));
        public Task<IReadOnlyList<WifiNetwork>> ScanWifiNetworksAsync(CancellationToken ct = default)
            => Task.FromResult<IReadOnlyList<WifiNetwork>>(Array.Empty<WifiNetwork>());
        public Task SetWifiNetworkAsync(int apKey, string? passphrase, StaticIpConfig? staticIp = null, CancellationToken ct = default)
            => Task.CompletedTask;
        public Task SetHiddenWifiNetworkAsync(string ssid, string? passphrase, bool secured = true, StaticIpConfig? staticIp = null, CancellationToken ct = default)
            => Task.CompletedTask;
        public Task SetIpConfigAsync(StaticIpConfig? staticIp, CancellationToken ct = default) => Task.CompletedTask;
        public Task SetWiredEnabledAsync(bool enabled, StaticIpConfig? staticIp = null, CancellationToken ct = default) => Task.CompletedTask;
        public Task StartWpsAsync(CancellationToken ct = default) => Task.CompletedTask;
        public Task CommitNetworkChangesAsync(CancellationToken ct = default) => Task.CompletedTask;
        public Task<RadioSettings> GetRadioSettingsAsync(CancellationToken ct = default)
            => Task.FromResult(new RadioSettings(null, 0, Array.Empty<EqPresetOption>(), 0, false, false));
        public Task SetFriendlyNameAsync(string name, CancellationToken ct = default) => Task.CompletedTask;
        public Task SetEqPresetAsync(int key, CancellationToken ct = default) => Task.CompletedTask;
        public Task SetSleepTimerAsync(int minutes, CancellationToken ct = default) => Task.CompletedTask;
        public Task SetClock24HourAsync(bool is24Hour, CancellationToken ct = default) => Task.CompletedTask;

        static NavPage page() => new(Array.Empty<NavItem>(), "FS_OK", "", 0, true);
    }
}

