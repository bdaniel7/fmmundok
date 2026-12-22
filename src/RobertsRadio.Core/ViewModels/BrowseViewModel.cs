using CommunityToolkit.Mvvm.ComponentModel;
using RobertsRadio.Core.FsApi;
using RobertsRadio.Core.Models;
using RobertsRadio.Core.Services;

namespace RobertsRadio.Core.ViewModels;

/// <summary>
/// UI-facing wrapper around the shared browse state. M2 uses it for Internet Radio;
/// M3 uses the same state for USB/other Media Player sources, and M4 will reuse it for DLNA.
/// </summary>
public sealed partial class BrowseViewModel : ObservableObject
{
  readonly IBrowseService      browse;
  readonly IRadioService       radio;
  readonly NowPlayingViewModel nowPlaying;
  readonly IFmPresetNameStore? fmNames;

    [ObservableProperty] IReadOnlyList<NavItem> items      = Array.Empty<NavItem>();
    [ObservableProperty] IReadOnlyList<NavItem> presets    = Array.Empty<NavItem>();
    [ObservableProperty] string                 modeLabel  = "";
    [ObservableProperty] string                 breadcrumb = "";
    [ObservableProperty] string                 statusText = "Choose a source.";
    [ObservableProperty] string?                error;
    [ObservableProperty] bool                   isBusy;
    [ObservableProperty] bool                   isPresetsView;
    [ObservableProperty] bool                   canGoBack;
    [ObservableProperty] bool                   canLoadMore;
    [ObservableProperty] bool                   canShowPresets;
    [ObservableProperty] BrowseState            state = BrowseState.Idle;

    public BrowseViewModel(IBrowseService browse, IRadioService radio, NowPlayingViewModel nowPlaying, IFmPresetNameStore? fmNames = null)
    {
        this.browse     = browse;
        this.radio      = radio;
        this.nowPlaying = nowPlaying;
        this.fmNames    = fmNames;
    }

    public Task OpenInternetRadioAsync()
        => runAsync(async () =>
        {
            await browse.OpenAsync(FsApiNodes.ModeKeys.INTERNET_RADIO);
            ModeLabel = "Internet Radio";
            CanShowPresets = true;
            await loadPresetsAsync();
            IsPresetsView = false;
        }, refreshNowPlaying: true);

    public Task OpenFmAsync()
        => runAsync(async () =>
        {
            await radio.SetModeAsync(FsApiNodes.ModeKeys.FM);
            ModeLabel = "FM Radio";
            Items = Array.Empty<NavItem>();
            CanShowPresets = true;
            await loadPresetsAsync();
            IsPresetsView = true;
            Breadcrumb = "FM Radio";
            StatusText = Presets.Count == 0 ? "No FM presets found." : $"{Presets.Count} preset(s)";
        }, refreshNowPlaying: true);

    public Task OpenMusicPlayerAsync()
        => runAsync(async () =>
        {
            await browse.OpenAsync(FsApiNodes.ModeKeys.MUSIC_PLAYER);
            ModeLabel = "USB / Media Player";
            Presets = Array.Empty<NavItem>();
            CanShowPresets = false;
            IsPresetsView = false;
        }, refreshNowPlaying: true);

    public Task OpenDlnaAsync()
        => runAsync(async () =>
        {
            await browse.OpenAsync(FsApiNodes.ModeKeys.MUSIC_PLAYER);
            ModeLabel = "DLNA / Shared media";
            Presets = Array.Empty<NavItem>();
            CanShowPresets = false;
            IsPresetsView = false;

            // On the 93i, DLNA servers live under the "Shared media" folder in MP nav.
            // Resolve by name instead of hardcoding its key (firmware/discovery may change it).
            var source = browse.Items.FirstOrDefault(i => i.IsContainer &&
                (i.Name.Contains("shared media", StringComparison.OrdinalIgnoreCase) ||
                 i.Name.Contains("dlna", StringComparison.OrdinalIgnoreCase)));
            if (source is null)
            {
                Error = "DLNA / Shared media was not listed by the radio. Check that a media server is available.";
                return;
            }

            await browse.SelectAsync(source);
        }, refreshNowPlaying: true);

    public Task RefreshAsync()
        => runAsync(async () =>
        {
            if (IsPresetsView)
                await loadPresetsAsync();
            else
                await browse.RefreshAsync();
        });

    public Task LoadMoreAsync()
        => runAsync(() => browse.LoadMoreAsync());

    public Task SelectAsync(NavItem item)
        => runAsync(() => browse.SelectAsync(item), refreshNowPlaying: true);

    public Task BackAsync()
        => runAsync(() => browse.BackAsync());

    public Task ShowBrowseAsync()
        => runAsync(() =>
        {
            IsPresetsView = false;
            return Task.CompletedTask;
        });

    public Task ShowPresetsAsync()
        => runAsync(loadPresetsAsync);

    public Task PlayPresetAsync(int key)
        => runAsync(() => browse.SelectPresetAsync(key), refreshNowPlaying: true);

    async Task loadPresetsAsync()
    {
        var items = await browse.GetPresetsAsync();
        Presets = decorateFmPresets(items);
        IsPresetsView = true;
    }

    IReadOnlyList<NavItem> decorateFmPresets(IReadOnlyList<NavItem> items)
    {
        if (fmNames is null || items.Count == 0) return items;

        // Only decorate when the list looks like FM presets (frequencies).
        var looksFm = items.Any(i => JsonFmPresetNameStore.LooksLikeFrequency(i.Name));
        if (!looksFm) return items;

        return items.Select(i =>
        {
            var freq = i.Name?.Trim() ?? "";
            var station = fmNames.GetName(freq);
            if (string.IsNullOrWhiteSpace(station)) return i;
            if (string.Equals(freq, station, StringComparison.OrdinalIgnoreCase)) return i;
            return new NavItem(i.Key, $"{station} ({freq})", i.Type, i.SubType);
        }).ToList();
    }

    async Task runAsync(Func<Task> action, bool refreshNowPlaying = false)
    {
        if (IsBusy) return;

        IsBusy = true;
        Error = null;
        try
        {
            await action();
            if (refreshNowPlaying)
                await nowPlaying.RefreshAsync();
        }
        catch (Exception ex)
        {
            Error = ex.Message;
            StatusText = ex.Message;
        }
        finally
        {
            IsBusy = false;
            syncFromBrowse();
        }
    }

    void syncFromBrowse()
    {
        Items = IsPresetsView ? Presets : browse.Items;
        Breadcrumb = IsPresetsView
            ? (Breadcrumb.Contains("/ Presets", StringComparison.Ordinal) ? Breadcrumb : $"{(string.IsNullOrWhiteSpace(Breadcrumb) ? ModeLabel : Breadcrumb)} / Presets")
            : browse.Breadcrumb;
        StatusText = string.IsNullOrWhiteSpace(Error)
            ? (IsPresetsView ? (Presets.Count == 0 ? "No presets found." : $"{Presets.Count} preset(s)") : browse.StatusText)
            : Error;
        State = browse.State;
        CanGoBack = !IsPresetsView && browse.CanGoBack;
        CanLoadMore = !IsPresetsView && browse.CanLoadMore;
    }
}


