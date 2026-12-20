using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RobertsRadio.Core.Models;
using RobertsRadio.Core.Services;

namespace RobertsRadio.Core.ViewModels;

public sealed partial class NowPlayingViewModel : ObservableObject, IDisposable
{
  readonly IRadioConnectionService connection;
  readonly IRadioService           radio;
  CancellationTokenSource?         pollCts;
  bool                             isScrubbing;
  int                              pollTicks;

    [ObservableProperty] string  title          = "Not connected";
    [ObservableProperty] string  subtitle       = "";
    [ObservableProperty] string  stationOrTrack = "";
    [ObservableProperty] string  artworkUri     = "";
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

    [RelayCommand] public Task PlayAsync() => safeAsync(() => radio.PlayAsync());
    [RelayCommand] public Task PauseAsync() => safeAsync(() => radio.PauseAsync());
    [RelayCommand] public Task StopAsync() => safeAsync(() => radio.StopAsync());
    [RelayCommand] public Task PlayPauseAsync() => safeAsync(() => IsPlaying ? radio.PauseAsync() : radio.PlayAsync());
    [RelayCommand] public Task NextAsync() => safeAsync(() => radio.NextAsync());
    [RelayCommand] public Task PreviousAsync() => safeAsync(() => radio.PreviousAsync());
    [RelayCommand] public Task VolumeUpAsync() => safeAsync(async () => { Volume = Math.Min(32, Volume + 1); await radio.SetVolumeAsync(Volume); });
    [RelayCommand] public Task VolumeDownAsync() => safeAsync(async () => { Volume = Math.Max(0, Volume - 1); await radio.SetVolumeAsync(Volume); });

    public async Task SetVolumeAsync(int value)
    {
        Volume = value;
        await safeAsync(() => radio.SetVolumeAsync(value));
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
        ModeLabel = modeLabel ?? "";
        StationOrTrack = now.Name ?? "(no track)";
        var parts = new[] { now.Artist, now.Album, now.Text }.Where(s => !string.IsNullOrWhiteSpace(s)).ToArray();
        Subtitle = parts.Length > 0 ? string.Join(" • ", parts) : "";
        Title = StationOrTrack;
        ArtworkUri = now.GraphicUri ?? "";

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
        IsPlaying = now.Status is 1 or 2;
        PlayPauseText = IsPlaying ? "Pause" : "Play";
        StatusText = now.Status switch
        {
            1 => "Playing",
            2 => "Playing",
            3 => "Paused",
            0 => "Stopped",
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
