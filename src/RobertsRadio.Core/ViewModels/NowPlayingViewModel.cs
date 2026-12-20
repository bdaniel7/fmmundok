using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RobertsRadio.Core.FsApi;
using RobertsRadio.Core.Models;
using RobertsRadio.Core.Services;

namespace RobertsRadio.Core.ViewModels;

public sealed partial class NowPlayingViewModel : ObservableObject, IDisposable
{
  readonly IRadioConnectionService connection;
  readonly IRadioService           radio;
  CancellationTokenSource?         pollCts;
  bool                             isScrubbing;
  bool                             stoppedViaStop;
  int                              pollTicks;

    [ObservableProperty] string  title          = "Not connected";
    [ObservableProperty] string  subtitle       = "";
    [ObservableProperty] string  stationOrTrack = "";
    [ObservableProperty] string  artist         = "";
    [ObservableProperty] string  album          = "";
    [ObservableProperty] string  extraText      = "";
    [ObservableProperty] string  artworkUri     = "";
    [ObservableProperty] string? streamUrl      = null;
    [ObservableProperty] string? bitrate        = null;
    [ObservableProperty] string? format         = null;
    [ObservableProperty] string  modeLabel      = "";
    [ObservableProperty] string  statusText     = "";
    [ObservableProperty] double  durationMs;
    [ObservableProperty] double  positionMs;
    [ObservableProperty] string  positionText = "0:00";
    [ObservableProperty] string  durationText = "0:00";
    [ObservableProperty] bool    canSeek;
    [ObservableProperty] int     volume;
    [ObservableProperty] string  volumeText = "Volume: 0";
    [ObservableProperty] bool    isMuted;
    [ObservableProperty] string? error;
    [ObservableProperty] bool    isPlaying;
    [ObservableProperty] string  playPauseText = "Play";

    public NowPlayingViewModel(IRadioConnectionService connection, IRadioService radio)
    {
        this.connection = connection;
        this.radio      = radio;
    }

    public void StartPolling()
    {
        StopPolling();
        pollCts = new CancellationTokenSource();
        _ = pollLoopAsync(pollCts.Token);
    }

    public void StopPolling()
    {
        pollCts?.Cancel();
        pollCts?.Dispose();
        pollCts = null;
    }

    [RelayCommand]
    public Task RefreshAsync() => refreshCoreAsync(includeMode: true);

    [RelayCommand]
    public async Task ReconnectAsync()
    {
        if (connection.LastDevice is null)
        {
            Error = "No radio to reconnect to.";
            return;
        }

        try
        {
            Error = null;
            StatusText = "Reconnecting...";
            await connection.ReconnectAsync();
            await refreshCoreAsync(includeMode: true);
        }
        catch (Exception ex)
        {
            Error = ex.Message;
            StatusText = $"Reconnect failed: {ex.Message}";
        }
    }

    async Task refreshCoreAsync(bool includeMode)
    {
        if (connection.Client is null)
        {
            Title = "Not connected";
            StatusText = "Connect to a radio first.";
            Error = null;
            return;
        }

        try
        {
            Error = null;
            var now = await radio.GetNowPlayingAsync();
            var volume = await radio.GetVolumeAsync();
            // Mode rarely changes; poll it occasionally and refresh on every source switch instead.
            var mode = includeMode ? await radio.GetCurrentModeAsync() : null;
            applyNowPlaying(now, mode?.Label ?? mode?.Id ?? (includeMode ? now.ModeId : null) ?? ModeLabel, volume);
        }
        catch (Exception ex)
        {
            Error = ex.Message;
            StatusText = $"Error: {ex.Message}";
        }
    }

    /// <summary>
    /// Immediately after a nav.selectItem action the radio can still report metadata for the
    /// previous track. Seed the view model with the selected file name so the file-playing
    /// screen never shows the wrong details while the first poll catches up.
    /// </summary>
    public void ShowSelectedFile(string name)
    {
        StationOrTrack = name ?? "";
        Title = StationOrTrack;
        Artist = "";
        Album = "";
        ExtraText = "";
        Subtitle = "";
        ArtworkUri = "";
        StreamUrl = null;
        Bitrate = null;
        Format = null;
        DurationMs = 0;
        PositionMs = 0;
        PositionText = "0:00";
        DurationText = "0:00";
        CanSeek = false;
        StatusText = "Loading file...";
        Error = null;
    }

    public void BeginScrub() => isScrubbing = true;

    public async Task EndScrubAsync(double positionMs)
    {
        isScrubbing = false;
        if (connection.Client is null) return;
        try
        {
            await radio.SeekAsync(TimeSpan.FromMilliseconds(positionMs));
            PositionMs = positionMs;
            PositionText = formatTime(TimeSpan.FromMilliseconds(positionMs));
        }
        catch (Exception ex)
        {
            Error = ex.Message;
        }
    }

    [RelayCommand] public Task PlayAsync()
    {
        stoppedViaStop = false;
        return safeAsync(() => radio.PlayAsync());
    }

    [RelayCommand] public Task PauseAsync()
    {
        stoppedViaStop = false;
        return safeAsync(() => radio.PauseAsync());
    }

    [RelayCommand] public Task StopAsync() => safeAsync(async () =>
    {
        await radio.StopAsync();
        // USB/DLNA Stop is implemented as Pause on the 93i; show the user's intent
        // until they explicitly play or pause again.
        stoppedViaStop = true;
    });

    [RelayCommand]
    public Task PlayPauseAsync() => safeAsync(async () =>
    {
        stoppedViaStop = false;
        // Live modes (Internet Radio, FM, DAB, AUX) cannot pause a broadcast. Only
        // Music Player (USB/DLNA) supports Pause; elsewhere this button is Play.
        bool canPause;
        try
        {
            var mode = await radio.GetCurrentModeAsync();
            canPause = mode?.IsMusicPlayer ?? true;
        }
        catch
        {
            canPause = true;
        }

        // Read the radio's current play status right before toggling. The cached IsPlaying
        // value can be stale (polling is deliberately slow when idle), which made a Pause tap
        // send Play instead.
        var status = await radio.GetPlayStatusAsync();
        if (canPause && (status is FsApiNodes.PlayStatusValue.PLAYING or FsApiNodes.PlayStatusValue.LOADING))
            await radio.PauseAsync();
        else
            await radio.PlayAsync();
    });
    [RelayCommand] public Task NextAsync() => safeAsync(() => radio.NextAsync());
    [RelayCommand] public Task PreviousAsync() => safeAsync(() => radio.PreviousAsync());
    [RelayCommand] public Task VolumeUpAsync() => safeAsync(async () => { Volume = Math.Min(FsApiNodes.Sys.Audio.VOLUME_MAX, Volume + 1); await radio.SetVolumeAsync(Volume); });
    [RelayCommand] public Task VolumeDownAsync() => safeAsync(async () => { Volume = Math.Max(FsApiNodes.Sys.Audio.VOLUME_MIN, Volume - 1); await radio.SetVolumeAsync(Volume); });
    [RelayCommand] public Task ToggleMuteAsync() => safeAsync(async () => { IsMuted = !IsMuted; await radio.SetMuteAsync(IsMuted); });

    public async Task SetVolumeAsync(int value)
    {
        Volume = Math.Clamp(value, FsApiNodes.Sys.Audio.VOLUME_MIN, FsApiNodes.Sys.Audio.VOLUME_MAX);
        await safeAsync(() => radio.SetVolumeAsync(Volume));
    }

    async Task pollLoopAsync(CancellationToken ct)
    {
        try
        {
            while (!ct.IsCancellationRequested)
            {
                await refreshCoreAsync(includeMode: pollTicks % 10 == 0).ConfigureAwait(false);
                pollTicks++;
                await Task.Delay(pollDelay(), ct).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) { }
    }

    TimeSpan pollDelay()
    {
        // Keep 1s position updates for seekable files, but ease off for live streams or failures.
        if (connection.Client is null || !string.IsNullOrWhiteSpace(Error)) return TimeSpan.FromSeconds(5);
        return CanSeek ? TimeSpan.FromSeconds(1) : TimeSpan.FromSeconds(3);
    }

    void applyNowPlaying(NowPlaying now, string? modeLabel, int volume)
    {
        // A Pause that followed a Stop tap is presented as Stopped; any other
        // status means the user actually resumed playback.
        if (now.Status != FsApiNodes.PlayStatusValue.PAUSED) stoppedViaStop = false;

        ModeLabel = modeLabel ?? "";
        StationOrTrack = now.Name ?? "(no track)";
        Artist = now.Artist ?? "";
        Album = now.Album ?? "";
        ExtraText = now.Text ?? "";
        var parts = new[] { Artist, Album, ExtraText }.Where(s => !string.IsNullOrWhiteSpace(s)).ToArray();
        Subtitle = parts.Length > 0 ? string.Join(" • ", parts) : "";
        Title = StationOrTrack;
        ArtworkUri = now.GraphicUri ?? "";
        StreamUrl = now.StreamUrl;
        Bitrate = now.Bitrate;
        Format = now.Format;

        DurationMs = now.Duration?.TotalMilliseconds ?? 0;
        if (!isScrubbing)
        {
            PositionMs = now.Position?.TotalMilliseconds ?? 0;
            PositionText = formatTime(now.Position ?? TimeSpan.Zero);
        }
        DurationText = formatTime(now.Duration ?? TimeSpan.Zero);
        CanSeek = now.CanSeek;

        Volume = volume;
        VolumeText = $"Volume: {volume}";
        IsPlaying = now.Status is FsApiNodes.PlayStatusValue.LOADING or FsApiNodes.PlayStatusValue.PLAYING;
        PlayPauseText = IsPlaying ? "Pause" : "Play";
        StatusText = now.Status switch
        {
            FsApiNodes.PlayStatusValue.LOADING or FsApiNodes.PlayStatusValue.PLAYING => "Playing",
            FsApiNodes.PlayStatusValue.PAUSED => stoppedViaStop ? "Stopped" : "Paused",
            FsApiNodes.PlayStatusValue.STOPPED => "Stopped",
            _ => $"Status {now.Status}"
        };
    }

    async Task safeAsync(Func<Task> action)
    {
        if (connection.Client is null) { StatusText = "Not connected"; return; }
        try
        {
            Error = null;
            await action();
            await RefreshAsync();
        }
        catch (Exception ex)
        {
            Error = ex.Message;
            StatusText = $"Error: {ex.Message}";
        }
    }

    static string formatTime(TimeSpan ts)
    {
        if (ts.TotalHours >= 1) return ts.ToString(@"h\:mm\:ss");
        return ts.ToString(@"m\:ss");
    }

    public void Dispose() => StopPolling();
}
