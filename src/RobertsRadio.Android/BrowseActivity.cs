using Android.App;
using Android.OS;
using Android.Widget;
using System.ComponentModel;
using RobertsRadio.Core.Models;
using RobertsRadio.Core.ViewModels;

namespace RobertsRadio.Android;

[Activity(Label = "Browse")]
public class BrowseActivity : Activity
{
  public const string ExtraOpenMode = "open_mode";
  public const string ModeInternetRadio = "ir";
  public const string ModeDlna = "dlna";
  public const string ModeUsb = "usb";

  BrowseViewModel vm             = null!;
  TextView        modeText       = null!;
  TextView        breadcrumbText = null!;
  TextView        statusText     = null!;
  ListView        listView       = null!;
  Button          openIrButton   = null!;
  Button          openUsbButton  = null!;
  Button          openDlnaButton = null!;
  Button          backButton     = null!;
  Button          refreshButton  = null!;
  Button          presetsButton  = null!;
  Button          foldersButton  = null!;
  Button          loadMoreButton = null!;

  ArrayAdapter<string>         adapter      = null!;
  readonly List<NavItem>       visibleItems = new();
  PropertyChangedEventHandler? vmHandler;
  bool                         openedFromMenu;

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        SetContentView(Resource.Layout.activity_browse);

        vm = AppServices.Get<BrowseViewModel>();

        bindViews();
        wireEvents();
        vmHandler = (_, _) => RunOnUiThread(update);
        vm.PropertyChanged += vmHandler;
        update();

        var mode = Intent?.GetStringExtra(ExtraOpenMode);
        if (!string.IsNullOrWhiteSpace(mode))
        {
            openedFromMenu = true;
            _ = openModeAsync(mode);
        }
    }

    protected override void OnDestroy()
    {
        if (vmHandler is not null)
            vm.PropertyChanged -= vmHandler;
        base.OnDestroy();
    }

    void bindViews()
    {
        modeText = FindViewById<TextView>(Resource.Id.browseModeText)!;
        breadcrumbText = FindViewById<TextView>(Resource.Id.breadcrumbText)!;
        statusText = FindViewById<TextView>(Resource.Id.browseStatusText)!;
        listView = FindViewById<ListView>(Resource.Id.itemsListView)!;
        openIrButton = FindViewById<Button>(Resource.Id.openIrButton)!;
        openUsbButton = FindViewById<Button>(Resource.Id.openUsbButton)!;
        openDlnaButton = FindViewById<Button>(Resource.Id.openDlnaButton)!;
        backButton = FindViewById<Button>(Resource.Id.backButton)!;
        refreshButton = FindViewById<Button>(Resource.Id.refreshBrowseButton)!;
        presetsButton = FindViewById<Button>(Resource.Id.presetsButton)!;
        foldersButton = FindViewById<Button>(Resource.Id.foldersButton)!;
        loadMoreButton = FindViewById<Button>(Resource.Id.loadMoreButton)!;

        adapter = new ArrayAdapter<string>(this, Resource.Layout.spinner_item, new List<string>());
        adapter.SetDropDownViewResource(Resource.Layout.spinner_dropdown_item);
        listView.Adapter = adapter;
    }

    void wireEvents()
    {
        openIrButton.Click += async (_, _) => await vm.OpenInternetRadioAsync();
        openUsbButton.Click += async (_, _) => await vm.OpenMusicPlayerAsync();
        openDlnaButton.Click += async (_, _) => await vm.OpenDlnaAsync();
        backButton.Click += async (_, _) => await vm.BackAsync();
        refreshButton.Click += async (_, _) => await vm.RefreshAsync();
        presetsButton.Click += async (_, _) => await vm.ShowPresetsAsync();
        foldersButton.Click += async (_, _) => await vm.ShowBrowseAsync();
        loadMoreButton.Click += async (_, _) => await vm.LoadMoreAsync();

        listView.ItemClick += async (_, e) =>
        {
            if (e.Position < 0 || e.Position >= visibleItems.Count) return;
            var item = visibleItems[e.Position];
            if (vm.IsPresetsView)
                await vm.PlayPresetAsync(item.Key);
            else
                await vm.SelectAsync(item);
        };
    }

    async Task openModeAsync(string mode)
    {
        if (openedFromMenu)
        {
            // called from OnCreate; flag avoids duplicate open if lifecycle recreates oddly
            openedFromMenu = false;
        }
        switch (mode)
        {
            case ModeInternetRadio:
                await vm.OpenInternetRadioAsync();
                break;
            case ModeDlna:
                await vm.OpenDlnaAsync();
                break;
            case ModeUsb:
                await vm.OpenMusicPlayerAsync();
                break;
        }
    }

    void update()
    {
        visibleItems.Clear();
        visibleItems.AddRange(vm.Items);

        adapter.Clear();
        foreach (var item in visibleItems)
            adapter.Add(vm.IsPresetsView ? item.Name : rowLabel(item));
        adapter.NotifyDataSetChanged();

        modeText.Text = string.IsNullOrWhiteSpace(vm.ModeLabel) ? "Mode: -" : $"Mode: {vm.ModeLabel}";
        breadcrumbText.Text = vm.Breadcrumb;
        statusText.Text = string.IsNullOrWhiteSpace(vm.Error)
            ? vm.StatusText
            : $"{vm.StatusText} | {vm.Error}";

        backButton.Enabled = vm.CanGoBack && !vm.IsPresetsView;
        loadMoreButton.Enabled = vm.CanLoadMore && !vm.IsPresetsView;
        presetsButton.Enabled = vm.CanShowPresets && !vm.IsPresetsView;
        foldersButton.Enabled = vm.IsPresetsView;
    }

    static string rowLabel(NavItem item)
    {
        var marker = item.IsContainer ? "[folder] " : item.IsPlayable ? "[track] " : "";
        return $"{marker}{item.Name}";
    }
}
