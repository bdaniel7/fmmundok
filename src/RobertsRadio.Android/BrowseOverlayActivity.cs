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
  public const string ModePresets = "presets";

  BrowseViewModel browseVm      = null!;
  NowPlayingViewModel nowPlayingVm = null!;

  View         dimArea          = null!;
  Button       closeButton      = null!;
  TextView     titleText        = null!;
  TextView     breadcrumbText   = null!;
  TextView     statusText       = null!;
  Button       backButton       = null!;
  Button       refreshButton    = null!;
  Button       moreButton       = null!;
  TextView     emptyText        = null!;
  ListView     listView         = null!;

  ArrayAdapter<string>          adapter = null!;
  readonly List<NavItem>        rows   = new();
  PropertyChangedEventHandler?  handler;
  string mode = ModeUsb;

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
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
        titleText = FindViewById<TextView>(Resource.Id.browseOverlayTitleText)!;
        breadcrumbText = FindViewById<TextView>(Resource.Id.browseOverlayBreadcrumbText)!;
        statusText = FindViewById<TextView>(Resource.Id.browseOverlayStatusText)!;
        backButton = FindViewById<Button>(Resource.Id.browseOverlayBackButton)!;
        refreshButton = FindViewById<Button>(Resource.Id.browseOverlayRefreshButton)!;
        moreButton = FindViewById<Button>(Resource.Id.browseOverlayMoreButton)!;
        emptyText = FindViewById<TextView>(Resource.Id.browseOverlayEmptyText)!;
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
            if (mode is ModeInternetRadio or ModePresets)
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

        titleText.Text = browseVm.IsPresetsView
            ? GetString(Resource.String.presets)
            : mode == ModeDlna
                ? GetString(Resource.String.available_servers)
                : GetString(Resource.String.usb_files);
        breadcrumbText.Text = browseVm.IsPresetsView ? browseVm.Breadcrumb + " / Presets" : browseVm.Breadcrumb;
        statusText.Text = string.IsNullOrWhiteSpace(browseVm.Error) ? browseVm.StatusText : browseVm.Error;

        emptyText.Visibility = rows.Count == 0 ? ViewStates.Visible : ViewStates.Gone;
        listView.Visibility = rows.Count == 0 ? ViewStates.Gone : ViewStates.Visible;
        backButton.Enabled = browseVm.CanGoBack && !browseVm.IsPresetsView;
        moreButton.Enabled = browseVm.CanLoadMore && !browseVm.IsPresetsView;
    }
}
