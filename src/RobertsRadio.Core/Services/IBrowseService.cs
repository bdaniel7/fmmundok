using RobertsRadio.Core.Models;

namespace RobertsRadio.Core.Services;

public enum BrowseState
{
    Idle,
    Loading,
    Ready,
    Error
}

/// <summary>
/// Shared stateful FSAPI navigation model used by Internet Radio, USB and DLNA browse flows.
/// Keeps the nav stack in Core so every platform UI displays the same list/status.
/// </summary>
public interface IBrowseService
{
    BrowseState State { get; }
    string ModeId { get; }
    IReadOnlyList<NavItem> Items { get; }
    string Breadcrumb { get; }
    string StatusText { get; }
    bool CanGoBack { get; }
    bool CanLoadMore { get; }

    Task OpenAsync(string modeIdOrKey, CancellationToken ct = default);
    Task RefreshAsync(CancellationToken ct = default);
    Task LoadMoreAsync(CancellationToken ct = default);
    Task LoadAllAsync(int maxPages = 10, CancellationToken ct = default);
    Task SelectAsync(NavItem item, CancellationToken ct = default);
    Task BackAsync(CancellationToken ct = default);

    Task<IReadOnlyList<NavItem>> GetPresetsAsync(CancellationToken ct = default);
    Task SelectPresetAsync(int key, CancellationToken ct = default);
}
