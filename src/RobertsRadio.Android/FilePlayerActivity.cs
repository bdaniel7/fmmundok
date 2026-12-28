using Android.App;
using Android.OS;
using Android.Views;
using Android.Widget;
using System.ComponentModel;
using RobertsRadio.Core.FsApi;
using RobertsRadio.Core.ViewModels;

namespace RobertsRadio.Android;

/// <summary>
/// Full-screen details for a file selected from USB or DLNA browse. Metadata comes from
/// the radio's now-playing nodes, which are refreshed after the nav.selectItem action.
/// </summary>
[Activity(Label = "@string/file_playing")]
public class FilePlayerActivity : Activity
{
  public const string ExtraSource = "file_source";
  public const string ExtraFileName = "file_name";

  NowPlayingViewModel nowPlayingVm = null!;

  ImageButton fileBackButton = null!;
  ImageButton fileSleepTimerButton = null!;
  ImageView fileArtImage = null!;
  TextView fileArtPlaceholder = null!;
  TextView fileSourceChipText = null!;
  TextView fileTitleText = null!;
  TextView fileSubtitleText = null!;
  TextView fileStatusChipText = null!;
  TextView fileFormatChipText = null!;
  TextView fileDetailNameText = null!;
  TextView fileDetailArtistText = null!;
  TextView fileDetailAlbumText = null!;
  TextView fileDetailSourceText = null!;
  SeekBar fileSeekBar = null!;
  TextView filePositionText = null!;
  TextView fileDurationText = null!;
  TextView fileStatusText = null!;
  TextView fileErrorText = null!;
  ImageButton filePlayPauseButton = null!;
  TextView fileActionText = null!;
  ImageButton fileMuteButton = null!;
  SeekBar fileVolumeBar = null!;
  TextView fileVolumePercentText = null!;

  PropertyChangedEventHandler? handler;
  string sourceLabel = "";
  string selectedFileName = "";
  string loadedArtworkUri = "";
  int artworkLoadGeneration;
  bool scrubbing;
  bool volumeScrubbing;

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        Diag.I("FilePlayerActivity.OnCreate");
        SetContentView(Resource.Layout.activity_file_player);

        nowPlayingVm = AppServices.Get<NowPlayingViewModel>();
        sourceLabel = Intent?.GetStringExtra(ExtraSource) ?? GetString(Resource.String.menu_usb);
        selectedFileName = Intent?.GetStringExtra(ExtraFileName) ?? "";

        bindViews();
        wireEvents();

        fileSourceChipText.Text = sourceLabel;
        fileDetailSourceText.Text = sourceLabel;
        fileVolumeBar.Max = FsApiNodes.Sys.Audio.VOLUME_MAX;

        handler = (_, _) => RunOnUiThread(update);
        nowPlayingVm.PropertyChanged += handler;
        update();
    }

    protected override void OnResume()
    {
        base.OnResume();
        nowPlayingVm.StartPolling();
        update();
    }

    protected override void OnPause()
    {
        nowPlayingVm.StopPolling();
        base.OnPause();
    }

    protected override void OnDestroy()
    {
        if (handler is not null) nowPlayingVm.PropertyChanged -= handler;
        base.OnDestroy();
    }

    void bindViews()
    {
        fileBackButton = FindViewById<ImageButton>(Resource.Id.fileBackButton)!;
        fileSleepTimerButton = FindViewById<ImageButton>(Resource.Id.fileSleepTimerButton)!;
        fileArtImage = FindViewById<ImageView>(Resource.Id.fileArtImage)!;
        fileArtPlaceholder = FindViewById<TextView>(Resource.Id.fileArtPlaceholder)!;
        fileSourceChipText = FindViewById<TextView>(Resource.Id.fileSourceChipText)!;
        fileTitleText = FindViewById<TextView>(Resource.Id.fileTitleText)!;
        fileSubtitleText = FindViewById<TextView>(Resource.Id.fileSubtitleText)!;
        fileStatusChipText = FindViewById<TextView>(Resource.Id.fileStatusChipText)!;
        fileFormatChipText = FindViewById<TextView>(Resource.Id.fileFormatChipText)!;
        fileDetailNameText = FindViewById<TextView>(Resource.Id.fileDetailNameText)!;
        fileDetailArtistText = FindViewById<TextView>(Resource.Id.fileDetailArtistText)!;
        fileDetailAlbumText = FindViewById<TextView>(Resource.Id.fileDetailAlbumText)!;
        fileDetailSourceText = FindViewById<TextView>(Resource.Id.fileDetailSourceText)!;
        fileSeekBar = FindViewById<SeekBar>(Resource.Id.fileSeekBar)!;
        filePositionText = FindViewById<TextView>(Resource.Id.filePositionText)!;
        fileDurationText = FindViewById<TextView>(Resource.Id.fileDurationText)!;
        fileStatusText = FindViewById<TextView>(Resource.Id.fileStatusText)!;
        fileErrorText = FindViewById<TextView>(Resource.Id.fileErrorText)!;
        filePlayPauseButton = FindViewById<ImageButton>(Resource.Id.filePlayPauseButton)!;
        fileActionText = FindViewById<TextView>(Resource.Id.fileActionText)!;
        fileMuteButton = FindViewById<ImageButton>(Resource.Id.fileMuteButton)!;
        fileVolumeBar = FindViewById<SeekBar>(Resource.Id.fileVolumeBar)!;
        fileVolumePercentText = FindViewById<TextView>(Resource.Id.fileVolumePercentText)!;
    }

    void wireEvents()
    {
        fileBackButton.Click += (_, _) => Finish();
        fileSleepTimerButton.Click += (_, _) => showSleepTimerDialog();

        filePlayPauseButton.Click += async (_, _) =>
        {
            await nowPlayingVm.PlayPauseAsync();
            RunOnUiThread(update);
        };
        FindViewById<Button>(Resource.Id.fileStopButton)!.Click += async (_, _) =>
        {
            await nowPlayingVm.StopAsync();
            RunOnUiThread(update);
        };
        FindViewById<Button>(Resource.Id.filePrevButton)!.Click += async (_, _) =>
        {
            await nowPlayingVm.PreviousAsync();
            RunOnUiThread(update);
        };
        FindViewById<Button>(Resource.Id.fileNextButton)!.Click += async (_, _) =>
        {
            await nowPlayingVm.NextAsync();
            RunOnUiThread(update);
        };

        fileSeekBar.StartTrackingTouch += (_, _) =>
        {
            scrubbing = true;
            nowPlayingVm.BeginScrub();
        };
        fileSeekBar.StopTrackingTouch += async (_, e) =>
        {
            scrubbing = false;
            if (e.SeekBar is null) return;
            await nowPlayingVm.EndScrubAsync(e.SeekBar.Progress);
            RunOnUiThread(update);
        };

        fileMuteButton.Click += async (_, _) =>
        {
            await nowPlayingVm.ToggleMuteAsync();
            RunOnUiThread(update);
        };
        FindViewById<Button>(Resource.Id.fileVolumeDownButton)!.Click += async (_, _) =>
        {
            await nowPlayingVm.VolumeDownAsync();
            RunOnUiThread(update);
        };
        FindViewById<Button>(Resource.Id.fileVolumeUpButton)!.Click += async (_, _) =>
        {
            await nowPlayingVm.VolumeUpAsync();
            RunOnUiThread(update);
        };
        fileVolumeBar.StartTrackingTouch += (_, _) => volumeScrubbing = true;
        fileVolumeBar.StopTrackingTouch += async (_, e) =>
        {
            volumeScrubbing = false;
            await nowPlayingVm.SetVolumeAsync(e.SeekBar?.Progress ?? 0);
            RunOnUiThread(update);
        };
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
                fileArtImage.SetImageBitmap(bitmap);
                fileArtImage.Visibility = ViewStates.Visible;
                fileArtPlaceholder.Visibility = ViewStates.Gone;
            }
            else
            {
                fileArtImage.Visibility = ViewStates.Gone;
                fileArtPlaceholder.Visibility = ViewStates.Visible;
            }
        });
    }

    void update()
    {
        var name = string.IsNullOrWhiteSpace(nowPlayingVm.StationOrTrack)
            ? selectedFileName
            : nowPlayingVm.StationOrTrack;
        fileTitleText.Text = string.IsNullOrWhiteSpace(name)
            ? GetString(Resource.String.no_file_selected)
            : name;
        fileDetailNameText.Text = string.IsNullOrWhiteSpace(name) ? GetString(Resource.String.unknown) : name;

        var artist = nowPlayingVm.Artist;
        var album = nowPlayingVm.Album;
        fileDetailArtistText.Text = string.IsNullOrWhiteSpace(artist) ? GetString(Resource.String.unknown) : artist;
        fileDetailAlbumText.Text = string.IsNullOrWhiteSpace(album) ? GetString(Resource.String.unknown) : album;

        var extra = new[] { artist, album, nowPlayingVm.ExtraText }
            .Where(s => !string.IsNullOrWhiteSpace(s))
            .ToArray();
        fileSubtitleText.Text = extra.Length == 0 ? "" : string.Join(" • ", extra);

        fileStatusChipText.Text = string.IsNullOrWhiteSpace(nowPlayingVm.StatusText)
            ? GetString(Resource.String.status)
            : nowPlayingVm.StatusText;
        fileFormatChipText.Text = nowPlayingVm.IsSleepTimerActive
            ? GetString(Resource.String.sleep_timer) + " " + nowPlayingVm.SleepTimerText
            : string.IsNullOrWhiteSpace(nowPlayingVm.ModeLabel)
                ? GetString(Resource.String.file)
                : nowPlayingVm.ModeLabel;
        fileActionText.Text = nowPlayingVm.PlayPauseText;
        fileSleepTimerButton.Alpha = nowPlayingVm.IsSleepTimerActive ? 1.0f : 0.55f;
        _ = loadArtwork(nowPlayingVm.ArtworkUri);

        filePlayPauseButton.SetImageResource(nowPlayingVm.IsPlaying
            ? Resource.Drawable.ic_pause
            : Resource.Drawable.ic_play);
        filePlayPauseButton.ContentDescription = GetString(nowPlayingVm.IsPlaying
            ? Resource.String.pause
            : Resource.String.play);

        fileSeekBar.Enabled = nowPlayingVm.CanSeek;
        if (!scrubbing)
        {
            filePositionText.Text = nowPlayingVm.PositionText;
            fileDurationText.Text = nowPlayingVm.DurationText;
            fileSeekBar.Max = Math.Max(1, (int)nowPlayingVm.DurationMs);
            fileSeekBar.Progress = Math.Min(fileSeekBar.Max, (int)nowPlayingVm.PositionMs);
        }

        fileStatusText.Text = nowPlayingVm.StatusText;
        fileErrorText.Text = nowPlayingVm.Error ?? "";
        fileErrorText.Visibility = string.IsNullOrWhiteSpace(nowPlayingVm.Error)
            ? ViewStates.Gone
            : ViewStates.Visible;

        if (!volumeScrubbing) fileVolumeBar.Progress = nowPlayingVm.Volume;
        fileVolumePercentText.Text = $"{Math.Min(100, Math.Round(nowPlayingVm.Volume / (double)FsApiNodes.Sys.Audio.VOLUME_MAX * 100))}%";
        fileMuteButton.SetImageResource(nowPlayingVm.IsMuted
            ? Resource.Drawable.ic_volume_off
            : Resource.Drawable.ic_volume);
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
            labels.Insert(0, GetString(Resource.String.sleep_timer_off) ?? "");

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
            .SetNegativeButton(global::Android.Resource.String.Cancel, (EventHandler<global::Android.Content.DialogClickEventArgs>?)null)
            .Show();
    }
}









