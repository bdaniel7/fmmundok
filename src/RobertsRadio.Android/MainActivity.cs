using Android.App;
using Android.Content;
using Android.OS;
using Android.Widget;
using System.ComponentModel;
using RobertsRadio.Core.FsApi;
using RobertsRadio.Core.Models;
using RobertsRadio.Core.ViewModels;

namespace RobertsRadio.Android;

[Activity(Label = "@string/app_name", MainLauncher = true)]
public class MainActivity : Activity
{
  ConnectionViewModel connectionVm = null!;
  NowPlayingViewModel nowPlayingVm = null!;

  EditText hostInput       = null!;
  EditText pinInput        = null!;
  Button   discoverButton  = null!;
  Button   connectButton   = null!;
  Button   reconnectButton = null!;
  TextView statusText      = null!;
  Spinner  devicesSpinner  = null!;
  ImageButton addRadioButton = null!;
  global::Android.Views.View? addRadioPanel = null!;
  global::Android.Views.View? emptyState = null!;
  global::Android.Views.View? homeState = null!;
  global::Android.Views.View? homeCard = null!;
  TextView savedRadioNameText = null!;
  TextView savedRadioHostText = null!;
  TextView savedRadioStatusText = null!;

  TextView modeText       = null!;
  TextView trackText      = null!;
  TextView subtitleText   = null!;
  TextView playStatusText = null!;
  TextView positionText   = null!;
  TextView durationText   = null!;
  SeekBar  seekBar        = null!;
  SeekBar  volumeBar      = null!;
  TextView volumeText     = null!;
  Button   prevButton     = null!;
  Button   playPauseButton = null!;
  Button   stopButton     = null!;
  Button   nextButton     = null!;
  Button   volumeDownButton = null!;
  Button   volumeUpButton = null!;
  Button   refreshButton  = null!;
  global::Android.Views.View homePowerButton = null!;
  global::Android.Views.View homePowerDot = null!;
  TextView homePowerText = null!;
  Button   browseButton   = null!;
  ImageButton menuButton  = null!;
  ImageView   radioImage  = null!;

  ArrayAdapter<string>?        devicesAdapter;
  readonly  List<RadioDevice>  devices = new();
  bool                         scrubbing;
  bool                         autoConnectAttempted;
  bool                         suppressSelection;
  PropertyChangedEventHandler? connectionHandler;
  PropertyChangedEventHandler? nowPlayingHandler;

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        Diag.I("MainActivity.OnCreate");
        SetContentView(Resource.Layout.activity_main);

        connectionVm = AppServices.Get<ConnectionViewModel>();
        nowPlayingVm = AppServices.Get<NowPlayingViewModel>();

        bindViews();
        wireEvents();
        syncFromViewModels();
        _ = startupAsync();
    }

    protected override void OnResume()
    {
        base.OnResume();
        Diag.I("MainActivity.OnResume");
        nowPlayingVm.StartPolling();
    }

    protected override void OnPause()
    {
        Diag.I("MainActivity.OnPause");
        nowPlayingVm.StopPolling();
        base.OnPause();
    }

    protected override void OnDestroy()
    {
        Diag.I("MainActivity.OnDestroy");
        if (connectionHandler is not null)
            connectionVm.PropertyChanged -= connectionHandler;
        if (nowPlayingHandler is not null)
            nowPlayingVm.PropertyChanged -= nowPlayingHandler;
        base.OnDestroy();
    }

    void bindViews()
    {
        hostInput = FindViewById<EditText>(Resource.Id.hostInput)!;
        pinInput = FindViewById<EditText>(Resource.Id.pinInput)!;
        discoverButton = FindViewById<Button>(Resource.Id.discoverButton)!;
        connectButton = FindViewById<Button>(Resource.Id.connectButton)!;
        reconnectButton = FindViewById<Button>(Resource.Id.reconnectButton)!;
        statusText = FindViewById<TextView>(Resource.Id.statusText)!;
        devicesSpinner = FindViewById<Spinner>(Resource.Id.devicesSpinner)!;

        modeText = FindViewById<TextView>(Resource.Id.modeText)!;
        trackText = FindViewById<TextView>(Resource.Id.trackText)!;
        subtitleText = FindViewById<TextView>(Resource.Id.subtitleText)!;
        playStatusText = FindViewById<TextView>(Resource.Id.playStatusText)!;
        positionText = FindViewById<TextView>(Resource.Id.positionText)!;
        durationText = FindViewById<TextView>(Resource.Id.durationText)!;
        seekBar = FindViewById<SeekBar>(Resource.Id.seekBar)!;
        volumeBar = FindViewById<SeekBar>(Resource.Id.volumeBar)!;
        volumeText = FindViewById<TextView>(Resource.Id.volumeText)!;
        prevButton = FindViewById<Button>(Resource.Id.prevButton)!;
        playPauseButton = FindViewById<Button>(Resource.Id.playPauseButton)!;
        stopButton = FindViewById<Button>(Resource.Id.stopButton)!;
        nextButton = FindViewById<Button>(Resource.Id.nextButton)!;
        volumeDownButton = FindViewById<Button>(Resource.Id.volumeDownButton)!;
        volumeUpButton = FindViewById<Button>(Resource.Id.volumeUpButton)!;
        refreshButton = FindViewById<Button>(Resource.Id.refreshButton)!;
        homePowerButton = FindViewById(Resource.Id.homePowerButton)!;
        homePowerDot = FindViewById(Resource.Id.homePowerDot)!;
        homePowerText = FindViewById<TextView>(Resource.Id.homePowerText)!;
        browseButton = FindViewById<Button>(Resource.Id.browseButton)!;
        menuButton = FindViewById<ImageButton>(Resource.Id.menuButton)!;
        radioImage = FindViewById<ImageView>(Resource.Id.radioImage)!;
        addRadioButton = FindViewById<ImageButton>(Resource.Id.addRadioButton)!;
        addRadioPanel = FindViewById(Resource.Id.addRadioPanel);
        emptyState = FindViewById(Resource.Id.emptyState);
        homeState = FindViewById(Resource.Id.homeState);
        homeCard = FindViewById(Resource.Id.homeCard);
        savedRadioNameText = FindViewById<TextView>(Resource.Id.savedRadioNameText)!;
        savedRadioHostText = FindViewById<TextView>(Resource.Id.savedRadioHostText)!;
        savedRadioStatusText = FindViewById<TextView>(Resource.Id.savedRadioStatusText)!;

        hostInput.Text = connectionVm.Host;
        pinInput.Text = connectionVm.Pin;
        volumeBar.Max = FsApiNodes.Sys.Audio.VOLUME_MAX;

        devicesAdapter = new ArrayAdapter<string>(this, Resource.Layout.spinner_item, new List<string> { "Manual IP" });
        devicesAdapter.SetDropDownViewResource(Resource.Layout.spinner_dropdown_item);
        devicesSpinner.Adapter = devicesAdapter;
    }

    void wireEvents()
    {
        discoverButton.Click += async (_, _) =>
        {
            connectionVm.Host = hostInput.Text ?? "";
            connectionVm.Pin = pinInput.Text ?? "";
            await connectionVm.DiscoverAsync();
            // Keep "Manual IP" selected when the user already typed an address.
            RunOnUiThread(() => refreshDevices(selectFirst: string.IsNullOrWhiteSpace(hostInput.Text?.Trim())));
        };

        connectButton.Click += async (_, _) =>
        {
            var typedHost = hostInput.Text?.Trim() ?? "";
            connectionVm.Host = typedHost;
            connectionVm.Pin = pinInput.Text ?? "";
            RadioDevice? chosen = null;
            if (devicesSpinner.SelectedItemPosition > 0 && devicesSpinner.SelectedItemPosition - 1 < devices.Count)
            {
                var candidate = devices[devicesSpinner.SelectedItemPosition - 1];
                // Never let an auto-selected discovery result override a manually typed IP.
                if (string.IsNullOrWhiteSpace(typedHost) ||
                    string.Equals(candidate.Host, typedHost, StringComparison.OrdinalIgnoreCase))
                    chosen = candidate;
            }
            connectionVm.SelectedDevice = chosen;

            await connectionVm.ConnectAsync();
            RunOnUiThread(() => { refreshDevices(selectFirst: true); hostInput.Text = connectionVm.Host; pinInput.Text = connectionVm.Pin; syncFromViewModels(); });
            await nowPlayingVm.RefreshAsync();
            RunOnUiThread(syncFromViewModels);
        };

        devicesSpinner.ItemSelected += async (_, e) =>
        {
            // When a known radio is selected from the list, connect to it directly.
            if (suppressSelection || !autoConnectAttempted) return;
            if (e.Position <= 0 || e.Position - 1 >= devices.Count) return;
            var device = devices[e.Position - 1];
            if (connectionVm.IsBusy) return;
            if (connectionVm.ConnectedDevice?.Host == device.Host) return;

            var saved = connectionVm.SavedRadios.FirstOrDefault(r => string.Equals(r.Host, device.Host, StringComparison.OrdinalIgnoreCase) && r.Port == device.Port);
            connectionVm.SelectedDevice = device;
            connectionVm.Host = device.Host;
            connectionVm.Pin = saved?.Pin ?? connectionVm.Pin;
            hostInput.Text = connectionVm.Host;
            pinInput.Text = connectionVm.Pin;
            await connectionVm.ConnectAsync();
            RunOnUiThread(() => { refreshDevices(selectFirst: true); syncFromViewModels(); });
            await nowPlayingVm.RefreshAsync();
            RunOnUiThread(syncFromViewModels);
        };

        reconnectButton.Click += async (_, _) =>
        {
            var typedHost = hostInput.Text?.Trim() ?? "";
            connectionVm.Host = typedHost;
            connectionVm.Pin = pinInput.Text ?? "";
            if (!string.IsNullOrWhiteSpace(typedHost) &&
                (connectionVm.SelectedDevice is null ||
                 !string.Equals(connectionVm.SelectedDevice.Host, typedHost, StringComparison.OrdinalIgnoreCase)))
                connectionVm.SelectedDevice = null;
            await connectionVm.ReconnectAsync();
            RunOnUiThread(() => { refreshDevices(selectFirst: true); syncFromViewModels(); });
            await nowPlayingVm.RefreshAsync();
            RunOnUiThread(syncFromViewModels);
        };

        refreshButton.Click += async (_, _) => { await nowPlayingVm.RefreshAsync(); RunOnUiThread(syncFromViewModels); };
        homePowerButton.Click += async (_, _) => { await nowPlayingVm.TogglePowerAsync(); RunOnUiThread(syncFromViewModels); };
        browseButton.Click += (_, _) => openPlayer();
        menuButton.Click += (_, _) => showMenu();
        addRadioButton.Click += (_, _) =>
        {
            connectionVm.ToggleAddRadio();
            RunOnUiThread(syncFromViewModels);
        };
        if (homeCard is not null)
            homeCard.Click += (_, _) => openPlayer();
        playPauseButton.Click += async (_, _) => { await nowPlayingVm.PlayPauseAsync(); RunOnUiThread(syncFromViewModels); };
        stopButton.Click += async (_, _) => { await nowPlayingVm.StopAsync(); RunOnUiThread(syncFromViewModels); };
        nextButton.Click += async (_, _) => { await nowPlayingVm.NextAsync(); RunOnUiThread(syncFromViewModels); };
        prevButton.Click += async (_, _) => { await nowPlayingVm.PreviousAsync(); RunOnUiThread(syncFromViewModels); };
        volumeDownButton.Click += async (_, _) => { await nowPlayingVm.VolumeDownAsync(); RunOnUiThread(syncFromViewModels); };
        volumeUpButton.Click += async (_, _) => { await nowPlayingVm.VolumeUpAsync(); RunOnUiThread(syncFromViewModels); };

        volumeBar.StopTrackingTouch += async (_, e) =>
        {
            await nowPlayingVm.SetVolumeAsync(e.SeekBar?.Progress ?? 0);
        };

        seekBar.StartTrackingTouch += (_, _) => { scrubbing = true; nowPlayingVm.BeginScrub(); };
        seekBar.StopTrackingTouch += async (_, e) =>
        {
            scrubbing = false;
            if (e.SeekBar is null) return;
            await nowPlayingVm.EndScrubAsync(e.SeekBar.Progress);
            RunOnUiThread(syncFromViewModels);
        };

        connectionHandler = (_, _) => RunOnUiThread(syncFromViewModels);
        nowPlayingHandler = (_, _) => RunOnUiThread(syncFromViewModels);
        connectionVm.PropertyChanged += connectionHandler;
        nowPlayingVm.PropertyChanged += nowPlayingHandler;
    }

    void refreshDevices(bool selectFirst = true)
    {
        suppressSelection = true;
        try
        {
            devices.Clear();
            devices.AddRange(connectionVm.Devices);
            devicesAdapter?.Clear();
            devicesAdapter?.Add("Manual IP");
            foreach (var d in devices)
                devicesAdapter?.Add($"{d.Name} ({d.Host})");
            devicesAdapter?.NotifyDataSetChanged();
            if (selectFirst && devices.Count > 0)
                devicesSpinner.SetSelection(1);
            else
                devicesSpinner.SetSelection(0);
        }
        finally
        {
            suppressSelection = false;
        }
    }

    async Task startupAsync()
    {
        await connectionVm.LoadSavedAsync();
        RunOnUiThread(() =>
        {
            refreshDevices(selectFirst: connectionVm.SavedRadios.Count > 0);
            hostInput.Text = connectionVm.Host;
            pinInput.Text = connectionVm.Pin;
            syncFromViewModels();
        });
        await tryAutoConnectAsync();
    }

    async Task tryAutoConnectAsync()
    {
        if (autoConnectAttempted) return;
        autoConnectAttempted = true;

        // If a radio was already added/saved, connect to it directly.
        if (connectionVm.SavedRadios.Count > 0)
        {
            var saved = connectionVm.SavedRadios[0];
            connectionVm.SelectedDevice = connectionVm.Devices.FirstOrDefault();
            connectionVm.Host = saved.Host;
            connectionVm.Pin = saved.Pin;
            RunOnUiThread(() =>
            {
                hostInput.Text = saved.Host;
                pinInput.Text = saved.Pin;
            });
            await connectionVm.ConnectAsync();
            RunOnUiThread(syncFromViewModels);
            await nowPlayingVm.RefreshAsync();
            RunOnUiThread(syncFromViewModels);
            return;
        }

        // No saved radios: show add panel and try discovery as a convenience.
        RunOnUiThread(() => { connectionVm.ShowAddRadio(); syncFromViewModels(); });
        await connectionVm.DiscoverAsync();
        RunOnUiThread(() => refreshDevices(selectFirst: true));
    }

    void showMenu()
    {
        var menu = new PopupMenu(this, menuButton);
        menu.Inflate(Resource.Menu.main_menu);
        menu.MenuItemClick += (_, args) =>
        {
            var mode = args.Item?.ItemId switch
            {
                Resource.Id.menu_internet_radio => PlayerActivity.ModeInternetRadio,
                Resource.Id.menu_fm => PlayerActivity.ModeFm,
                Resource.Id.menu_dlna => PlayerActivity.ModeDlna,
                Resource.Id.menu_usb => PlayerActivity.ModeUsb,
                Resource.Id.menu_network_settings => "network",
                Resource.Id.menu_radio_settings => "settings",
                _ => null
            };
            if (mode == "network")
                StartActivity(new Intent(this, typeof(NetworkSettingsActivity)));
            else if (mode == "settings")
                StartActivity(new Intent(this, typeof(RadioSettingsActivity)));
            else if (mode is not null) openPlayer(mode);
        };
        menu.Show();
    }

    void openPlayer(string? mode = null)
    {
        var intent = new Intent(this, typeof(PlayerActivity));
        if (!string.IsNullOrWhiteSpace(mode))
            intent.PutExtra(PlayerActivity.ExtraMode, mode);
        StartActivity(intent);
    }

    void syncFromViewModels()
    {
        var hasSaved = connectionVm.SavedRadios.Count > 0;
        if (emptyState is not null)
            emptyState.Visibility = hasSaved ? global::Android.Views.ViewStates.Gone : global::Android.Views.ViewStates.Visible;
        if (homeState is not null)
            homeState.Visibility = hasSaved ? global::Android.Views.ViewStates.Visible : global::Android.Views.ViewStates.Gone;

        var display = connectionVm.ConnectedDevice
                      ?? connectionVm.SelectedDevice
                      ?? (hasSaved ? connectionVm.SavedRadios[0].ToDevice() : null);
        if (display is not null)
        {
            savedRadioNameText.Text = display.Name;
            savedRadioHostText.Text = display.Host;
        }
        savedRadioStatusText.Text = connectionVm.HasConnectedDevice ? GetString(nowPlayingVm.IsPoweredOn ? Resource.String.connected : Resource.String.radio_standby) : connectionVm.Status;

        statusText.Text = connectionVm.Status;
        if (addRadioPanel is not null)
            addRadioPanel.Visibility = connectionVm.IsAddRadioVisible
                ? global::Android.Views.ViewStates.Visible
                : global::Android.Views.ViewStates.Gone;

        modeText.Text = string.IsNullOrWhiteSpace(nowPlayingVm.ModeLabel) ? "Mode: -" : $"Mode: {nowPlayingVm.ModeLabel}";
        trackText.Text = string.IsNullOrWhiteSpace(nowPlayingVm.StationOrTrack) ? "(no track)" : nowPlayingVm.StationOrTrack;
        subtitleText.Text = nowPlayingVm.Subtitle;
        playStatusText.Text = string.IsNullOrWhiteSpace(nowPlayingVm.Error)
            ? nowPlayingVm.StatusText
            : $"{nowPlayingVm.StatusText} | {nowPlayingVm.Error}";

        durationText.Text = nowPlayingVm.DurationText;
        if (!scrubbing)
        {
            positionText.Text = nowPlayingVm.PositionText;
            seekBar.Max = Math.Max(1, (int)nowPlayingVm.DurationMs);
            seekBar.Progress = Math.Min(seekBar.Max, (int)nowPlayingVm.PositionMs);
        }

        seekBar.Enabled = nowPlayingVm.CanSeek;
        playPauseButton.Text = nowPlayingVm.PlayPauseText;
        volumeBar.Progress = nowPlayingVm.Volume;
        volumeText.Text = nowPlayingVm.VolumeText;
        homePowerDot.SetBackgroundResource(nowPlayingVm.IsPoweredOn ? Resource.Drawable.power_dot_on : Resource.Drawable.power_dot_off);
        homePowerText.Text = GetString(nowPlayingVm.IsPoweredOn ? Resource.String.power_off : Resource.String.power_on);
    }
}



