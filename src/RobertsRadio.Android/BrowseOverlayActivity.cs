using Android.App;
using Android.Content;
using Android.OS;
using Android.Views;
using Android.Widget;
using System.ComponentModel;
using RobertsRadio.Core.Models;
using RobertsRadio.Core.ViewModels;

namespace RobertsRadio.Android;

/// <summary>
/// Modal file browser shown on top of the playing item. Folders keep the browser open;
/// selecting a playable file closes the browser and opens the file-details screen.
/// </summary>
[Activity(Label = "@string/browse_files", Theme = "@style/BrowseOverlayTheme")]
public class BrowseOverlayActivity : Activity
{
  public const string ExtraMode = "browse_mode";
  public const string ModeUsb = "usb";
  public const string ModeDlna = "dlna";
  public const string ModeInternetRadio = "ir";
  public const string ModeFm = "fm";
  public const string ModePresets = "presets";

  BrowseViewModel browseVm      = null!;
  NowPlayingViewModel nowPlayingVm = null!;

  View         dimArea          = null!;
  Button       closeButton      = null!;
  TextView     headerText       = null!;
  TextView     titleText        = null!;
  TextView     breadcrumbText   = null!;
  TextView     statusText       = null!;
  View         actionsRow       = null!;
  Button       backButton       = null!;
  Button       refreshButton    = null!;
  Button       moreButton       = null!;
  TextView     emptyText        = null!;
  View         emptyPanel       = null!;
  Button       emptyRefreshButton = null!;
  ListView     listView         = null!;

  ArrayAdapter<string>          adapter = null!;
  readonly List<NavItem>        rows   = new();
  PropertyChangedEventHandler?  handler;
  string mode = ModeUsb;

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        Diag.I("BrowseOverlayActivity.OnCreate");
        SetContentView(Resource.Layout.activity_browse_overlay);

        browseVm = AppServices.Get<BrowseViewModel>();
        nowPlayingVm = AppServices.Get<NowPlayingViewModel>();

        bindViews();
        wireEvents();

        handler = (_, _) => RunOnUiThread(update);
        browseVm.PropertyChanged += handler;

        mode = Intent?.GetStringExtra(ExtraMode) ?? ModeUsb;
        update();
        _ = openAsync(mode);
    }

    protected override void OnDestroy()
    {
        if (handler is not null) browseVm.PropertyChanged -= handler;
        base.OnDestroy();
    }

    public override void OnBackPressed()
    {
        if (browseVm.CanGoBack && !browseVm.IsPresetsView)
            _ = browseVm.BackAsync();
        else
            base.OnBackPressed();
    }

    void bindViews()
    {
        dimArea = FindViewById<View>(Resource.Id.browseDimArea)!;
        closeButton = FindViewById<Button>(Resource.Id.browseCloseButton)!;
        headerText = FindViewById<TextView>(Resource.Id.browseOverlayHeaderText)!;
        titleText = FindViewById<TextView>(Resource.Id.browseOverlayTitleText)!;
        breadcrumbText = FindViewById<TextView>(Resource.Id.browseOverlayBreadcrumbText)!;
        statusText = FindViewById<TextView>(Resource.Id.browseOverlayStatusText)!;
        actionsRow = FindViewById(Resource.Id.browseOverlayActions)!;
        backButton = FindViewById<Button>(Resource.Id.browseOverlayBackButton)!;
        refreshButton = FindViewById<Button>(Resource.Id.browseOverlayRefreshButton)!;
        moreButton = FindViewById<Button>(Resource.Id.browseOverlayMoreButton)!;
        emptyText = FindViewById<TextView>(Resource.Id.browseOverlayEmptyText)!;
        emptyPanel = FindViewById(Resource.Id.browseOverlayEmptyPanel)!;
        emptyRefreshButton = FindViewById<Button>(Resource.Id.browseOverlayEmptyRefreshButton)!;
        listView = FindViewById<ListView>(Resource.Id.browseOverlayListView)!;

        adapter = new ArrayAdapter<string>(this, Resource.Layout.spinner_item, new List<string>());
        listView.Adapter = adapter;
    }

    void wireEvents()
    {
        closeButton.Click += (_, _) => Finish();
        dimArea.Click += (_, _) => Finish();
        backButton.Click += async (_, _) => await browseVm.BackAsync();
        refreshButton.Click += async (_, _) => await browseVm.RefreshAsync();
        moreButton.Click += async (_, _) => await browseVm.LoadMoreAsync();
        emptyRefreshButton.Click += async (_, _) =>
        {
            // Re-run DLNA discovery from the Music Player root; Refresh would only
            // reload the current (empty) container.
            if (mode == ModeDlna)
                await browseVm.OpenDlnaAsync();
            else
                await browseVm.RefreshAsync();
            RunOnUiThread(update);
        };

        listView.ItemClick += async (_, e) =>
        {
            if (e.Position < 0 || e.Position >= rows.Count) return;
            var item = rows[e.Position];

            if (browseVm.IsPresetsView)
            {
                await browseVm.PlayPresetAsync(item.Key);
                Finish();
                return;
            }

            // Seed the name first so the details screen never flashes the previous track.
            if (!item.IsContainer) nowPlayingVm.ShowSelectedFile(item.Name);
            await browseVm.SelectAsync(item);

            if (item.IsContainer || browseVm.Error is not null) return;
            if (mode is ModeInternetRadio or ModePresets or ModeFm)
            {
                Finish();
                return;
            }

            var source = mode == ModeDlna
                ? GetString(Resource.String.menu_dlna)
                : GetString(Resource.String.menu_usb);
            var details = new Intent(this, typeof(FilePlayerActivity));
            details.PutExtra(FilePlayerActivity.ExtraSource, source);
            details.PutExtra(FilePlayerActivity.ExtraFileName, item.Name);
            StartActivity(details);
            Finish();
        };
    }

    async Task openAsync(string requestedMode)
    {
        // The player may still be opening the same mode when this activity starts.
        for (var i = 0; i < 40 && browseVm.IsBusy; i++)
            await Task.Delay(50);

        switch (requestedMode)
        {
            case ModeUsb:
                await browseVm.OpenMusicPlayerAsync();
                var usb = browseVm.Items.FirstOrDefault(i => i.IsContainer &&
                    i.Name.Contains("usb", StringComparison.OrdinalIgnoreCase));
                if (usb is not null) await browseVm.SelectAsync(usb);
                break;
            case ModeDlna:
                await browseVm.OpenDlnaAsync();
                break;
            case ModeFm:
                await browseVm.OpenFmAsync();
                break;
            case ModePresets:
                await browseVm.OpenInternetRadioAsync();
                await browseVm.ShowPresetsAsync();
                break;
            default:
                await browseVm.OpenInternetRadioAsync();
                break;
        }

        RunOnUiThread(update);
    }

    void update()
    {
        rows.Clear();
        rows.AddRange(browseVm.IsPresetsView ? browseVm.Presets : browseVm.Items);

        adapter.Clear();
        foreach (var item in rows)
        {
            var prefix = browseVm.IsPresetsView ? "☆ " : item.IsContainer ? "▸ " : "  ";
            adapter.Add(prefix + item.Name);
        }
        adapter.NotifyDataSetChanged();

        headerText.Text = browseVm.IsPresetsView
            ? (mode == ModeFm ? GetString(Resource.String.fm_presets) : GetString(Resource.String.presets))
            : mode switch
            {
                ModeDlna => GetString(Resource.String.menu_dlna),
                ModeUsb => GetString(Resource.String.menu_usb),
                ModeInternetRadio => GetString(Resource.String.menu_internet_radio),
                ModeFm => GetString(Resource.String.menu_fm),
                _ => GetString(Resource.String.browse_files)
            };
        titleText.Text = browseVm.IsPresetsView
            ? (mode == ModeFm ? GetString(Resource.String.fm_presets) : GetString(Resource.String.presets))
            : mode == ModeDlna
                ? GetString(Resource.String.available_servers)
                : GetString(Resource.String.usb_files);
        breadcrumbText.Text = browseVm.IsPresetsView ? browseVm.Breadcrumb + " / Presets" : browseVm.Breadcrumb;
        statusText.Text = string.IsNullOrWhiteSpace(browseVm.Error) ? browseVm.StatusText : browseVm.Error;

        // DLNA-Empty.svg: when the DLNA browser has no servers, replace the list with
        // the dedicated empty state (icon + message + centered Refresh button).
        var isDlnaEmpty = mode == ModeDlna && !browseVm.IsPresetsView && rows.Count == 0;
        emptyPanel.Visibility = isDlnaEmpty ? ViewStates.Visible : ViewStates.Gone;
        emptyText.Visibility = !isDlnaEmpty && rows.Count == 0 ? ViewStates.Visible : ViewStates.Gone;
        emptyText.Text = string.IsNullOrWhiteSpace(browseVm.Error)
            ? browseVm.IsPresetsView
                ? GetString(Resource.String.no_presets_found)
                : mode == ModeUsb
                    ? GetString(Resource.String.no_usb_files)
                    : GetString(Resource.String.no_dlna_servers)
            : browseVm.Error;
        listView.Visibility = rows.Count == 0 ? ViewStates.Gone : ViewStates.Visible;
        actionsRow.Visibility = isDlnaEmpty ? ViewStates.Gone : ViewStates.Visible;
        breadcrumbText.Visibility = isDlnaEmpty ? ViewStates.Gone : ViewStates.Visible;
        statusText.Visibility = isDlnaEmpty && string.IsNullOrWhiteSpace(browseVm.Error) ? ViewStates.Gone : ViewStates.Visible;
        emptyRefreshButton.Enabled = !browseVm.IsBusy;

        backButton.Enabled = browseVm.CanGoBack && !browseVm.IsPresetsView;
        moreButton.Enabled = browseVm.CanLoadMore && !browseVm.IsPresetsView;
    }
}


