using Android.App;
using Android.Content;
using Android.OS;
using Android.Views;
using Android.Widget;
using System.ComponentModel;
using RobertsRadio.Core.FsApi;
using RobertsRadio.Core.Models;
using RobertsRadio.Core.Services;
using RobertsRadio.Core.ViewModels;

namespace RobertsRadio.Android;

[Activity(Label = "Player")]
public class PlayerActivity : Activity
{
  public const string ExtraMode = "player_mode";
  public const string ModeInternetRadio = "ir";
  public const string ModeFm = "fm";
  public const string ModeUsb = "usb";
  public const string ModeDlna = "dlna";
  public const string ModePresets = "presets";

  ConnectionViewModel connectionVm = null!;
  NowPlayingViewModel nowPlayingVm = null!;
  BrowseViewModel browseVm = null!;
  IRadioService radio = null!;

  ImageButton playerBackButton = null!;
  TextView playerRadioNameText = null!;
  TextView playerModeText = null!;
  ImageButton sleepTimerButton = null!;
  ImageButton listButton = null!;
  ImageButton playerMenuButton = null!;

  View playerNowPlayingPanel = null!;
  ImageView stationArtImage = null!;
  TextView stationLogoText = null!;
  View streamInfoPanel = null!;
  TextView streamUrlText = null!;
  TextView streamBitrateText = null!;
  TextView streamFormatText = null!;
  TextView playerTrackText = null!;
  TextView playerSubtitleText = null!;
  TextView qualityChipText = null!;
  TextView formatChipText = null!;
  View connectingPanel = null!;
  ImageButton playerPlayPauseButton = null!;
  TextView playerActionText = null!;
  ImageButton playerStopButton = null!;
  Button playerPrevButton = null!;
  Button playerNextButton = null!;
  View seekPanel = null!;
  SeekBar playerSeekBar = null!;
  TextView playerPositionText = null!;
  TextView playerDurationText = null!;
  TextView playerStatusText = null!;
  global::Android.Views.View playerPowerButton = null!;
  global::Android.Views.View playerPowerDot = null!;
  TextView playerPowerText = null!;

  View playerListPanel = null!;
  TextView playerListTitleText = null!;
  TextView playerListBreadcrumbText = null!;
  ListView playerListView = null!;
  TextView playerEmptyText = null!;
  Button playerListBackButton = null!;
  Button playerRefreshButton = null!;
  Button playerMoreButton = null!;

  ImageButton muteButton = null!;
  Button playerVolumeDownButton = null!;
  SeekBar playerVolumeBar = null!;
  Button playerVolumeUpButton = null!;
  TextView playerVolumePercentText = null!;

  ArrayAdapter<string> adapter = null!;
  readonly List<NavItem> visibleItems = new();
  PropertyChangedEventHandler? connectionHandler;
  PropertyChangedEventHandler? nowPlayingHandler;
  PropertyChangedEventHandler? browseHandler;
  string mode = ModeInternetRadio;
  string loadedArtworkUri = "";
  int artworkLoadGeneration;
  bool scrubbing;

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        Diag.I("PlayerActivity.OnCreate");
        SetContentView(Resource.Layout.activity_player);

        connectionVm = AppServices.Get<ConnectionViewModel>();
        nowPlayingVm = AppServices.Get<NowPlayingViewModel>();
        browseVm = AppServices.Get<BrowseViewModel>();
        radio = AppServices.Get<IRadioService>();

        bindViews();
        wireEvents();
        subscribe();

        // No mode extra means this is a plain connect/navigation: adopt the radio's
        // current mode read-only instead of forcing Internet Radio on it.
        var requestedMode = Intent?.GetStringExtra(ExtraMode);
        mode = requestedMode ?? ModeInternetRadio;
        applyModeChrome();
        update();

        if (connectionVm.ConnectedDevice is null && connectionVm.SavedRadios.Count > 0)
            connectionVm.SelectedDevice = connectionVm.SavedRadios[0].ToDevice();
        _ = initAsync(requestedMode);
    }

    protected override void OnResume()
    {
        base.OnResume();
        nowPlayingVm.StartPolling();
    }

    protected override void OnPause()
    {
        nowPlayingVm.StopPolling();
        base.OnPause();
    }

    protected override void OnDestroy()
    {
        unsubscribe();
        base.OnDestroy();
    }

    void bindViews()
    {
        playerBackButton = FindViewById<ImageButton>(Resource.Id.playerBackButton)!;
        playerRadioNameText = FindViewById<TextView>(Resource.Id.playerRadioNameText)!;
        playerModeText = FindViewById<TextView>(Resource.Id.playerModeText)!;
        sleepTimerButton = FindViewById<ImageButton>(Resource.Id.sleepTimerButton)!;
        listButton = FindViewById<ImageButton>(Resource.Id.listButton)!;
        playerMenuButton = FindViewById<ImageButton>(Resource.Id.playerMenuButton)!;
        playerNowPlayingPanel = FindViewById(Resource.Id.playerNowPlayingPanel)!;
        stationArtImage = FindViewById<ImageView>(Resource.Id.stationArtImage)!;
        stationLogoText = FindViewById<TextView>(Resource.Id.stationLogoText)!;
        streamInfoPanel = FindViewById(Resource.Id.streamInfoPanel)!;
        streamUrlText = FindViewById<TextView>(Resource.Id.streamUrlText)!;
        streamBitrateText = FindViewById<TextView>(Resource.Id.streamBitrateText)!;
        streamFormatText = FindViewById<TextView>(Resource.Id.streamFormatText)!;
        playerTrackText = FindViewById<TextView>(Resource.Id.playerTrackText)!;
        playerSubtitleText = FindViewById<TextView>(Resource.Id.playerSubtitleText)!;
        qualityChipText = FindViewById<TextView>(Resource.Id.qualityChipText)!;
        formatChipText = FindViewById<TextView>(Resource.Id.formatChipText)!;
        connectingPanel = FindViewById(Resource.Id.connectingPanel)!;
        playerPlayPauseButton = FindViewById<ImageButton>(Resource.Id.playerPlayPauseButton)!;
        playerActionText = FindViewById<TextView>(Resource.Id.playerActionText)!;
        playerStopButton = FindViewById<ImageButton>(Resource.Id.playerStopButton)!;
        playerPrevButton = FindViewById<Button>(Resource.Id.playerPrevButton)!;
        playerNextButton = FindViewById<Button>(Resource.Id.playerNextButton)!;
        seekPanel = FindViewById(Resource.Id.seekPanel)!;
        playerSeekBar = FindViewById<SeekBar>(Resource.Id.playerSeekBar)!;
        playerPositionText = FindViewById<TextView>(Resource.Id.playerPositionText)!;
        playerDurationText = FindViewById<TextView>(Resource.Id.playerDurationText)!;
        playerStatusText = FindViewById<TextView>(Resource.Id.playerStatusText)!;
        playerPowerButton = FindViewById(Resource.Id.playerPowerButton)!;
        playerPowerDot = FindViewById(Resource.Id.playerPowerDot)!;
        playerPowerText = FindViewById<TextView>(Resource.Id.playerPowerText)!;
        playerListPanel = FindViewById(Resource.Id.playerListPanel)!;
        playerListTitleText = FindViewById<TextView>(Resource.Id.playerListTitleText)!;
        playerListBreadcrumbText = FindViewById<TextView>(Resource.Id.playerListBreadcrumbText)!;
        playerListView = FindViewById<ListView>(Resource.Id.playerListView)!;
        playerEmptyText = FindViewById<TextView>(Resource.Id.playerEmptyText)!;
        playerListBackButton = FindViewById<Button>(Resource.Id.playerListBackButton)!;
        playerRefreshButton = FindViewById<Button>(Resource.Id.playerRefreshButton)!;
        playerMoreButton = FindViewById<Button>(Resource.Id.playerMoreButton)!;
        muteButton = FindViewById<ImageButton>(Resource.Id.muteButton)!;
        playerVolumeDownButton = FindViewById<Button>(Resource.Id.playerVolumeDownButton)!;
        playerVolumeBar = FindViewById<SeekBar>(Resource.Id.playerVolumeBar)!;
        playerVolumeUpButton = FindViewById<Button>(Resource.Id.playerVolumeUpButton)!;
        playerVolumePercentText = FindViewById<TextView>(Resource.Id.playerVolumePercentText)!;

        playerVolumeBar.Max = FsApiNodes.Sys.Audio.VOLUME_MAX;
        adapter = new ArrayAdapter<string>(this, Resource.Layout.spinner_item, new List<string>());
        playerListView.Adapter = adapter;
    }

    void wireEvents()
    {
        playerBackButton.Click += (_, _) => Finish();

        sleepTimerButton.Click += (_, _) => showSleepTimerDialog();
        listButton.Click += (_, _) => openBrowseOverlay();

        playerMenuButton.Click += (_, _) => showMenu();

        playerPlayPauseButton.Click += async (_, _) =>
        {
            await nowPlayingVm.PlayPauseAsync();
            RunOnUiThread(update);
        };
        playerStopButton.Click += async (_, _) =>
        {
            await nowPlayingVm.StopAsync();
            RunOnUiThread(update);
        };
        playerPrevButton.Click += async (_, _) =>
        {
            await nowPlayingVm.PreviousAsync();
            RunOnUiThread(update);
        };
        playerNextButton.Click += async (_, _) =>
        {
            await nowPlayingVm.NextAsync();
            RunOnUiThread(update);
        };
        playerPowerButton.Click += async (_, _) =>
        {
            await nowPlayingVm.TogglePowerAsync();
            RunOnUiThread(update);
        };

        playerSeekBar.StartTrackingTouch += (_, _) => { scrubbing = true; nowPlayingVm.BeginScrub(); };
        playerSeekBar.StopTrackingTouch += async (_, e) =>
        {
            scrubbing = false;
            if (e.SeekBar is null) return;
            await nowPlayingVm.EndScrubAsync(e.SeekBar.Progress);
            RunOnUiThread(update);
        };

        muteButton.Click += async (_, _) => { await nowPlayingVm.ToggleMuteAsync(); RunOnUiThread(update); };
        playerVolumeDownButton.Click += async (_, _) => { await nowPlayingVm.VolumeDownAsync(); RunOnUiThread(update); };
        playerVolumeUpButton.Click += async (_, _) => { await nowPlayingVm.VolumeUpAsync(); RunOnUiThread(update); };
        playerVolumeBar.StopTrackingTouch += async (_, e) =>
        {
            await nowPlayingVm.SetVolumeAsync(e.SeekBar?.Progress ?? 0);
            RunOnUiThread(update);
        };

        playerListView.ItemClick += async (_, e) =>
        {
            if (e.Position < 0 || e.Position >= visibleItems.Count) return;
            var item = visibleItems[e.Position];
            if (mode == ModePresets)
            {
                await browseVm.PlayPresetAsync(item.Key);
            }
            else
                await browseVm.SelectAsync(item);
            RunOnUiThread(update);
        };

        playerListBackButton.Click += async (_, _) =>
        {
            if (mode == ModePresets) await openModeAsync(ModeInternetRadio);
            else await browseVm.BackAsync();
            RunOnUiThread(update);
        };
        playerRefreshButton.Click += async (_, _) => { await browseVm.RefreshAsync(); RunOnUiThread(update); };
        playerMoreButton.Click += async (_, _) => { await browseVm.LoadMoreAsync(); RunOnUiThread(update); };
    }

    void subscribe()
    {
        connectionHandler = (_, _) => RunOnUiThread(update);
        nowPlayingHandler = (_, _) => RunOnUiThread(update);
        browseHandler = (_, _) => RunOnUiThread(update);
        connectionVm.PropertyChanged += connectionHandler;
        nowPlayingVm.PropertyChanged += nowPlayingHandler;
        browseVm.PropertyChanged += browseHandler;
    }

    void unsubscribe()
    {
        if (connectionHandler is not null) connectionVm.PropertyChanged -= connectionHandler;
        if (nowPlayingHandler is not null) nowPlayingVm.PropertyChanged -= nowPlayingHandler;
        if (browseHandler is not null) browseVm.PropertyChanged -= browseHandler;
    }

    void showMenu()
    {
        var menu = new PopupMenu(this, playerMenuButton);
        menu.Inflate(Resource.Menu.main_menu);
        menu.MenuItemClick += (_, args) =>
        {
            if (args.Item?.ItemId == Resource.Id.menu_network_settings)
            {
                StartActivity(new Intent(this, typeof(NetworkSettingsActivity)));
                return;
            }
            if (args.Item?.ItemId == Resource.Id.menu_radio_settings)
            {
                StartActivity(new Intent(this, typeof(RadioSettingsActivity)));
                return;
            }
            var next = args.Item?.ItemId switch
            {
                Resource.Id.menu_internet_radio => ModeInternetRadio,
                Resource.Id.menu_fm => ModeFm,
                Resource.Id.menu_dlna => ModeDlna,
                Resource.Id.menu_usb => ModeUsb,
                _ => mode
            };
            _ = openModeAsync(next);
        };
        menu.Show();
    }

    void showSleepTimerDialog()
    {
        var options = new (string label, int minutes)[]
        {
            (GetString(Resource.String.sleep_5_min), 5),
            (GetString(Resource.String.sleep_10_min), 10),
            (GetString(Resource.String.sleep_15_min), 15),
            (GetString(Resource.String.sleep_30_min), 30),
            (GetString(Resource.String.sleep_45_min), 45),
            (GetString(Resource.String.sleep_60_min), 60),
        };

        var labels = options.Select(o => o.label).ToList();
        if (nowPlayingVm.IsSleepTimerActive)
            labels.Insert(0, GetString(Resource.String.sleep_timer_off));

        new AlertDialog.Builder(this)!
            .SetTitle(Resource.String.sleep_timer)!
            .SetItems(labels.ToArray(), (_, e) =>
            {
                if (nowPlayingVm.IsSleepTimerActive)
                {
                    if (e.Which == 0)
                    {
                        nowPlayingVm.CancelSleepTimer();
                        RunOnUiThread(update);
                        Toast.MakeText(this, Resource.String.sleep_timer_off, ToastLength.Short)?.Show();
                        return;
                    }
                    var idx = e.Which - 1;
                    var choice = options[idx];
                    nowPlayingVm.StartSleepTimer(TimeSpan.FromMinutes(choice.minutes));
                    RunOnUiThread(update);
                    Toast.MakeText(this, GetString(Resource.String.sleep_timer_set) + ": " + choice.label, ToastLength.Short)?.Show();
                    return;
                }

                var choice2 = options[e.Which];
                nowPlayingVm.StartSleepTimer(TimeSpan.FromMinutes(choice2.minutes));
                RunOnUiThread(update);
                Toast.MakeText(this, GetString(Resource.String.sleep_timer_set) + ": " + choice2.label, ToastLength.Short)?.Show();
            })!
            .SetNegativeButton(global::Android.Resource.String.Cancel, (EventHandler<DialogClickEventArgs>?)null)
            .Show();
    }

    async Task initAsync(string? requestedMode)
    {
        if (!string.IsNullOrWhiteSpace(requestedMode))
        {
            // Explicit mode chosen from the menu: switching is intended.
            await openModeAsync(requestedMode);
            return;
        }

        // Connect/navigation must leave the radio where it is. Only read the mode.
        mode = await detectCurrentModeAsync();
        RunOnUiThread(() =>
        {
            applyModeChrome();
            update();
        });
    }

    async Task<string> detectCurrentModeAsync()
    {
        try
        {
            var current = await radio.GetCurrentModeAsync();
            if (current is null) return ModeInternetRadio;
            if (current.IsInternetRadio) return ModeInternetRadio;
            if (current.IsFm) return ModeFm;
            if (current.IsMusicPlayer) return ModeUsb;
            // DAB/FM/AUX/Spotify are not browsable here; keep the player UI on its
            // now-playing panel but do not issue a SET for the radio's mode.
            return ModeInternetRadio;
        }
        catch
        {
            return ModeInternetRadio;
        }
    }

    async Task openModeAsync(string next)
    {
        if (browseVm.IsBusy) return;
        mode = next;
        applyModeChrome();
        update();

        try
        {
            switch (mode)
            {
                case ModeFm:
                    // FM is a live tuner: switch the radio, then show its station details.
                    // FM has presets (no nav folder browser), loaded on demand.
                    await browseVm.OpenFmAsync();
                    break;
                case ModeUsb:
                    await browseVm.OpenMusicPlayerAsync();
                    // The MP root also contains DLNA ("Shared media"); in USB mode go
                    // straight into "USB playback" so files/folders are visible immediately.
                    var usb = browseVm.Items.FirstOrDefault(i => i.IsContainer &&
                        i.Name.Contains("usb", StringComparison.OrdinalIgnoreCase));
                    if (usb is not null)
                        await browseVm.SelectAsync(usb);
                    break;
                case ModeDlna:
                    await browseVm.OpenDlnaAsync();
                    break;
                case ModePresets:
                    await browseVm.OpenInternetRadioAsync();
                    await browseVm.ShowPresetsAsync();
                    break;
                default:
                    mode = ModeInternetRadio;
                    await browseVm.OpenInternetRadioAsync();
                    break;
            }
        }
        finally
        {
            applyModeChrome();
            update();
            // Browsing lives in its own sheet above the player: opening USB/DLNA
            // immediately presents the file browser over the playing item. FM opens
            // the preset list (FM has presets but no folder browser).
            if (mode is ModeUsb or ModeDlna or ModeFm)
                RunOnUiThread(openBrowseOverlay);
        }
    }

    void openBrowseOverlay()
    {
        var intent = new Intent(this, typeof(BrowseOverlayActivity));
        intent.PutExtra(BrowseOverlayActivity.ExtraMode, mode);
        StartActivity(intent);
    }

    void applyModeChrome()
    {
        var label = mode switch
        {
            ModeUsb => GetString(Resource.String.menu_usb),
            ModeFm => GetString(Resource.String.menu_fm),
            ModeDlna => GetString(Resource.String.menu_dlna),
            ModePresets => GetString(Resource.String.presets),
            _ => GetString(Resource.String.menu_internet_radio)
        };
        playerModeText.Text = label;

        // FM is a live tuner (no nav browser), but it does have presets.
        // Pause/Stop are not supported by this firmware in FM mode.
        var isFm = mode == ModeFm;
        listButton.Visibility = ViewStates.Visible;
        playerPrevButton.Visibility = isFm ? ViewStates.Visible : ViewStates.Gone;
        playerNextButton.Visibility = isFm ? ViewStates.Visible : ViewStates.Gone;
        playerStopButton.Visibility = isFm ? ViewStates.Gone : ViewStates.Visible;
        // The player always shows the currently playing item; browsing is a separate overlay.
        playerNowPlayingPanel.Visibility = ViewStates.Visible;
        playerListPanel.Visibility = ViewStates.Gone;
    }

    void update()
    {
        playerRadioNameText.Text = connectionVm.ConnectedDevice?.Name
                                   ?? connectionVm.SelectedDevice?.Name
                                   ?? GetString(Resource.String.app_name);

        playerNowPlayingPanel.Visibility = ViewStates.Visible;
        playerListPanel.Visibility = ViewStates.Gone;
        updateNowPlaying();
    }

    void updateNowPlaying()
    {
        playerTrackText.Text = string.IsNullOrWhiteSpace(nowPlayingVm.StationOrTrack)
            ? GetString(Resource.String.no_track)
            : nowPlayingVm.StationOrTrack;
        playerSubtitleText.Text = nowPlayingVm.Subtitle;

        streamInfoPanel.Visibility = ViewStates.Visible;
        streamUrlText.Text = string.IsNullOrWhiteSpace(nowPlayingVm.StreamUrl)
            ? GetString(Resource.String.not_provided)
            : nowPlayingVm.StreamUrl;
        streamBitrateText.Text = string.IsNullOrWhiteSpace(nowPlayingVm.Bitrate)
            ? GetString(Resource.String.not_provided)
            : nowPlayingVm.Bitrate;
        streamFormatText.Text = string.IsNullOrWhiteSpace(nowPlayingVm.Format)
            ? GetString(Resource.String.not_provided)
            : nowPlayingVm.Format;
        _ = loadArtwork(nowPlayingVm.ArtworkUri);

        qualityChipText.Text = nowPlayingVm.CanSeek ? GetString(Resource.String.file) : GetString(Resource.String.live);
        formatChipText.Text = string.IsNullOrWhiteSpace(nowPlayingVm.ModeLabel)
            ? GetString(Resource.String.stream)
            : nowPlayingVm.ModeLabel;

        connectingPanel.Visibility = browseVm.IsBusy ? ViewStates.Visible : ViewStates.Gone;
        playerPlayPauseButton.Visibility = browseVm.IsBusy ? ViewStates.Gone : ViewStates.Visible;
        // Only Music Player files can be paused; live modes (FM/IR) use this as Play.
        var pauseCapable = mode is ModeUsb or ModeDlna;
        var scanning = mode == ModeFm;
        playerPrevButton.Visibility = browseVm.IsBusy || !scanning ? ViewStates.Gone : ViewStates.Visible;
        playerNextButton.Visibility = browseVm.IsBusy || !scanning ? ViewStates.Gone : ViewStates.Visible;
        playerStopButton.Visibility = browseVm.IsBusy || scanning ? ViewStates.Gone : ViewStates.Visible;
        var showPause = pauseCapable && nowPlayingVm.IsPlaying;
        playerPlayPauseButton.SetImageResource(showPause ? Resource.Drawable.ic_pause : Resource.Drawable.ic_play);
        playerPlayPauseButton.ContentDescription = GetString(showPause ? Resource.String.pause : Resource.String.play);
        playerActionText.Text = pauseCapable ? nowPlayingVm.PlayPauseText : GetString(Resource.String.play);

        seekPanel.Visibility = nowPlayingVm.CanSeek ? ViewStates.Visible : ViewStates.Gone;
        if (!scrubbing)
        {
            playerPositionText.Text = nowPlayingVm.PositionText;
            playerDurationText.Text = nowPlayingVm.DurationText;
            playerSeekBar.Max = Math.Max(1, (int)nowPlayingVm.DurationMs);
            playerSeekBar.Progress = Math.Min(playerSeekBar.Max, (int)nowPlayingVm.PositionMs);
        }
        playerSeekBar.Enabled = nowPlayingVm.CanSeek;

        playerPowerDot.SetBackgroundResource(nowPlayingVm.IsPoweredOn ? Resource.Drawable.power_dot_on : Resource.Drawable.power_dot_off);
        playerPowerText.Text = GetString(nowPlayingVm.IsPoweredOn ? Resource.String.power_off : Resource.String.power_on);
        playerStatusText.Text = string.IsNullOrWhiteSpace(nowPlayingVm.Error)
            ? nowPlayingVm.StatusText
            : $"{nowPlayingVm.StatusText} | {nowPlayingVm.Error}";
        updateVolume();
    }

    void updateList()
    {
        var presets = mode == ModePresets;
        var items = presets ? browseVm.Presets.ToList() : browseVm.Items.ToList();
        visibleItems.Clear();
        visibleItems.AddRange(items);

        playerListTitleText.Text = presets
            ? $"{items.Count} {GetString(Resource.String.saved_stations)}"
            : mode == ModeUsb
                ? GetString(Resource.String.usb_files)
                : GetString(Resource.String.available_servers);
        playerListBreadcrumbText.Text = presets ? "" : browseVm.Breadcrumb;

        adapter.Clear();
        foreach (var item in items)
        {
            var current = item.Name.Equals(nowPlayingVm.StationOrTrack, StringComparison.OrdinalIgnoreCase);
            var prefix = presets ? (current ? "★ NOW PLAYING  " : "☆ ") : item.IsContainer ? "▸ " : current ? "★ " : "  ";
            adapter.Add(prefix + item.Name);
        }
        adapter.NotifyDataSetChanged();

        playerEmptyText.Text = string.IsNullOrWhiteSpace(browseVm.Error)
            ? mode == ModeUsb ? GetString(Resource.String.no_usb_files) : GetString(Resource.String.no_dlna_servers)
            : browseVm.Error;
        playerEmptyText.Visibility = items.Count == 0 ? ViewStates.Visible : ViewStates.Gone;
        playerListView.Visibility = items.Count == 0 ? ViewStates.Gone : ViewStates.Visible;
        playerListBreadcrumbText.Visibility = presets ? ViewStates.Gone : ViewStates.Visible;

        playerListBackButton.Enabled = browseVm.CanGoBack || presets;
        playerMoreButton.Enabled = browseVm.CanLoadMore && !presets;
        playerStatusText.Text = string.IsNullOrWhiteSpace(browseVm.Error) ? browseVm.StatusText : browseVm.Error;
        updateVolume();
    }

    void updateVolume()
    {
        if (!scrubbing) playerVolumeBar.Progress = nowPlayingVm.Volume;
        playerVolumePercentText.Text = $"{Math.Min(100, Math.Round(nowPlayingVm.Volume / (double)FsApiNodes.Sys.Audio.VOLUME_MAX * 100))}%";
        muteButton.SetImageResource(nowPlayingVm.IsMuted ? Resource.Drawable.ic_volume_off : Resource.Drawable.ic_volume);
    }

    async Task loadArtwork(string uri)
    {
        if (string.Equals(uri, loadedArtworkUri, StringComparison.Ordinal)) return;
        loadedArtworkUri = uri;
        var generation = ++artworkLoadGeneration;

        var bitmap = await ArtworkLoader.LoadAsync(uri);
        if (generation != artworkLoadGeneration) return;

        RunOnUiThread(() =>
        {
            if (bitmap is not null)
            {
                stationArtImage.SetImageBitmap(bitmap);
                stationArtImage.Visibility = ViewStates.Visible;
                stationLogoText.Visibility = ViewStates.Gone;
            }
            else
            {
                stationArtImage.SetImageResource(Resource.Drawable.ic_music);
                stationArtImage.Visibility = ViewStates.Gone;
                stationLogoText.Visibility = ViewStates.Visible;
            }
        });
    }

}













