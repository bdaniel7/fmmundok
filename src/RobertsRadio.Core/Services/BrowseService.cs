using RobertsRadio.Core.FsApi;
using RobertsRadio.Core.Models;

namespace RobertsRadio.Core.Services;

/// <summary>
/// Drives netRemote.nav.* through IRadioService. The radio's nav nodes are stateful: nav must be
/// activated with nav.state=1 before nav.list works, containers are entered with
/// nav.action.navigate?value=&lt;item key&gt;, and playable items use nav.action.selectItem.
/// </summary>
public sealed class BrowseService : IBrowseService
{
  static readonly TimeSpan navSettleTimeout = TimeSpan.FromSeconds(5);
  static readonly TimeSpan navSettlePoll    = TimeSpan.FromMilliseconds(250);
  static readonly TimeSpan actionSettle     = TimeSpan.FromMilliseconds(200);
  const int                 PageSize        = 50;

  readonly IRadioService     radio;
  readonly List<BrowseLevel> levels = new();
  NavPage                    page   = new(Array.Empty<NavItem>(), "", "", -1, false);

    public BrowseService(IRadioService radio)
    {
        this.radio = radio;
    }

    public BrowseState State { get; private set; } = BrowseState.Idle;
    public string ModeId { get; private set; } = "";
    public IReadOnlyList<NavItem> Items => page.Items;
    public string Breadcrumb { get; private set; } = "";
    public string StatusText { get; private set; } = "Not browsing.";
    public bool CanGoBack => levels.Count > 0;
    public bool CanLoadMore => State == BrowseState.Ready && page.CanLoadMore;

    public async Task OpenAsync(string modeIdOrKey, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(modeIdOrKey)) throw new ArgumentException("Mode is required.", nameof(modeIdOrKey));

        State = BrowseState.Loading;
        StatusText = "Switching mode...";
        await radio.SetModeAsync(modeIdOrKey, ct).ConfigureAwait(false);

        ModeId = modeIdOrKey;
        levels.Clear();
        await radio.SetNavStateAsync(true, ct).ConfigureAwait(false);

        var page = await waitForNavAsync(ct).ConfigureAwait(false);
        applyPage(page);
        updateBreadcrumb();
        await LoadAllAsync(ct: ct).ConfigureAwait(false);
    }

    public async Task RefreshAsync(CancellationToken ct = default)
    {
        ensureOpen();
        State = BrowseState.Loading;
        StatusText = "Refreshing...";
        var page = await waitForNavAsync(ct).ConfigureAwait(false);
        applyPage(page);
        await LoadAllAsync(ct: ct).ConfigureAwait(false);
    }

    public async Task LoadMoreAsync(CancellationToken ct = default)
    {
        ensureOpen();
        if (!page.CanLoadMore) return;

        State = BrowseState.Loading;
        StatusText = "Loading more...";

        // LIST_GET_NEXT/<node>/<start> is exclusive: <start> is the key of the last row already
        // received, not the number of rows received. Using Items.Count skips a row and can walk
        // past the end of the list, where the 93i answers FS_FAIL instead of FS_LIST_END.
        var start = page.Items.Count == 0 ? -1 : page.Items[^1].Key;
        var next = await radio.GetNavPageAsync(start, PageSize, ct).ConfigureAwait(false);

        if (next.Items.Count == 0 || !next.IsReady)
        {
            // An FS_FAIL/empty response to a next-page request means "no more rows".
            // Keep the rows already loaded and retire the button rather than showing an error.
            page = page with
            {
                Status = next.IsReady ? next.Status : "FS_LIST_END",
                Error = "",
                IsEnd = true
            };
            State = BrowseState.Ready;
            StatusText = describe(page);
            return;
        }

        // De-duplicate: firmware may echo the boundary row even with the exclusive cursor.
        var merged = new Dictionary<int, NavItem>();
        foreach (var item in page.Items) merged[item.Key] = item;
        foreach (var item in next.Items) merged[item.Key] = item;

        page = page with
        {
            Items = merged.Values.OrderBy(i => i.Key).ToList(),
            Status = next.Status,
            Error = next.Error,
            NumItems = Math.Max(page.NumItems, next.NumItems),
            IsEnd = next.IsEnd
        };
        State = BrowseState.Ready;
        StatusText = describe(page);
    }

    public async Task LoadAllAsync(int maxPages = 10, CancellationToken ct = default)
    {
        ensureOpen();
        for (var i = 0; i < maxPages && CanLoadMore; i++)
            await LoadMoreAsync(ct).ConfigureAwait(false);
    }

    public async Task SelectAsync(NavItem item, CancellationToken ct = default)
    {
        ensureOpen();
        State = BrowseState.Loading;
        StatusText = $"Opening {item.Name}...";

        if (!item.IsContainer)
        {
            await radio.SelectNavItemAsync(item.Key, ct).ConfigureAwait(false);
            State = BrowseState.Ready;
            StatusText = $"Selected {item.Name}";
            return;
        }

        // On the 93i, selectItem is for playable rows and returns FS_FAIL for folders.
        // navigate takes the item key and enters that container.
        await radio.NavigateAsync(item.Key, ct).ConfigureAwait(false);
        levels.Add(new BrowseLevel(item.Name, item.Key));

        await Task.Delay(actionSettle, ct).ConfigureAwait(false);
        var page = await waitForNavAsync(ct).ConfigureAwait(false);
        applyPage(page);
        updateBreadcrumb();
        await LoadAllAsync(ct: ct).ConfigureAwait(false);
    }

    public async Task BackAsync(CancellationToken ct = default)
    {
        ensureOpen();
        if (levels.Count == 0) return;

        State = BrowseState.Loading;
        StatusText = "Going back...";
        levels.RemoveAt(levels.Count - 1);

        // No reliable "up" action is exposed on this firmware. Re-enter nav at the root and
        // replay the remaining container keys; this also keeps radio state and breadcrumb aligned.
        await radio.SetNavStateAsync(false, ct).ConfigureAwait(false);
        await Task.Delay(actionSettle, ct).ConfigureAwait(false);
        await radio.SetNavStateAsync(true, ct).ConfigureAwait(false);

        foreach (var level in levels)
        {
            await Task.Delay(actionSettle, ct).ConfigureAwait(false);
            await radio.NavigateAsync(level.Key, ct).ConfigureAwait(false);
        }

        await Task.Delay(actionSettle, ct).ConfigureAwait(false);
        var page = await waitForNavAsync(ct).ConfigureAwait(false);
        applyPage(page);
        await LoadAllAsync(ct: ct).ConfigureAwait(false);
        StatusText = levels.Count == 0 ? "Back at root." : $"Back to {levels[^1].Label}";
        updateBreadcrumb();
    }

    public Task<IReadOnlyList<NavItem>> GetPresetsAsync(CancellationToken ct = default)
        => radio.GetPresetItemsAsync(ct);

    public Task SelectPresetAsync(int key, CancellationToken ct = default)
        => radio.SelectPresetAsync(key, ct);

    async Task<NavPage> waitForNavAsync(CancellationToken ct)
    {
        var deadline = DateTime.UtcNow + navSettleTimeout;
        NavPage page = new(Array.Empty<NavItem>(), "", "", -1, false);
        do
        {
            try
            {
                page = await radio.GetNavPageAsync(-1, PageSize, ct).ConfigureAwait(false);
                // OK/LIST_END is ready. FS_FAIL with an error string is also a terminal answer:
                // surfacing it is more useful than polling until timeout.
                if (page.IsReady || page.IsFailed || (!string.IsNullOrWhiteSpace(page.Error) && page.Items.Count == 0))
                    return page;
            }
            catch (FsApiException ex)
            {
                page = new NavPage(Array.Empty<NavItem>(), "FS_FAIL", ex.Message, -1, false);
                if (!isTransient(ex)) return page;
            }

            await Task.Delay(navSettlePoll, ct).ConfigureAwait(false);
        } while (DateTime.UtcNow < deadline);

        return page.Status.Length == 0
            ? new NavPage(Array.Empty<NavItem>(), "FS_FAIL", "Navigation did not become ready.", -1, false)
            : page;
    }

    static bool isTransient(FsApiException ex)
        => ex.Status is FsApiStatus.NODE_BLOCKED or FsApiStatus.FAIL or FsApiStatus.PACKET_BAD;

    void applyPage(NavPage page)
    {
        this.page = page;
        StatusText = describe(page);
        State = page.IsReady ? BrowseState.Ready : BrowseState.Error;
    }

    static string describe(NavPage page)
    {
        if (!string.IsNullOrWhiteSpace(page.Error))
            return page.Error;
        if (page.IsReady)
            return page.Items.Count == 0 ? "No items." : $"{page.Items.Count} item(s)";
        if (page.IsBlocked)
            return "Navigation is blocked by the radio. Try Refresh.";
        if (page.IsFailed)
            return "Navigation failed. Try Refresh.";
        return $"Navigation status: {page.Status}";
    }

    void updateBreadcrumb()
    {
        var parts = new List<string> { labelForMode(ModeId) };
        parts.AddRange(levels.Select(l => l.Label));
        Breadcrumb = string.Join(" / ", parts);
    }

    static string labelForMode(string modeId) => modeId switch
                                                 {
                                                   FsApiNodes.ModeKeys.INTERNET_RADIO => "Internet Radio",
                                                   FsApiNodes.ModeKeys.MUSIC_PLAYER => "Music Player (USB/DLNA)",
                                                   FsApiNodes.ModeKeys.DAB => "DAB",
                                                   FsApiNodes.ModeKeys.FM => "FM",
                                                   FsApiNodes.ModeKeys.AUX_IN => "AUX IN",
                                                   FsApiNodes.ModeKeys.SPOTIFY => "Spotify",
                                                   _ => string.IsNullOrWhiteSpace(modeId) ? "Browse" : modeId
                                                 };

    void ensureOpen()
    {
        if (string.IsNullOrWhiteSpace(ModeId))
            throw new InvalidOperationException("Open a mode before browsing.");
    }

    sealed record BrowseLevel(string Label, int Key);
}
