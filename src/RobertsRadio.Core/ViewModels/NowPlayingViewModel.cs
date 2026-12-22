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
  readonly IFmPresetNameStore?     fmNames;
  CancellationTokenSource?         pollCts;
  CancellationTokenSource?         sleepCts;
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
    [ObservableProperty] bool    isPoweredOn = true;
    [ObservableProperty] string  powerText = "Radio on";
    [ObservableProperty] string? error;
    [ObservableProperty] bool    isPlaying;
    [ObservableProperty] string  playPauseText = "Play";
    [ObservableProperty] bool    isSleepTimerActive;
    [ObservableProperty] string  sleepTimerText = "";

    public NowPlayingViewModel(IRadioConnectionService connection, IRadioService radio, IFmPresetNameStore? fmNames = null)
    {
        this.connection = connection;
        this.radio      = radio;
        this.fmNames    = fmNames;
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

    public void StartSleepTimer(TimeSpan duration)
    {
        CancelSleepTimer();
        sleepCts = new CancellationTokenSource();
        IsSleepTimerActive = true;
        SleepTimerText = formatRemaining(duration);
        _ = sleepLoopAsync(duration, sleepCts.Token);
    }

    public void CancelSleepTimer()
    {
        sleepCts?.Cancel();
        sleepCts?.Dispose();
        sleepCts = null;
        IsSleepTimerActive = false;
        SleepTimerText = "";
    }

    async Task sleepLoopAsync(TimeSpan duration, CancellationToken ct)
    {
        var completed = false;
        try
        {
            var end = DateTimeOffset.UtcNow + duration;
            while (!ct.IsCancellationRequested)
            {
                var remaining = end - DateTimeOffset.UtcNow;
                if (remaining <= TimeSpan.Zero) break;
                SleepTimerText = formatRemaining(remaining);
                var delay = remaining > TimeSpan.FromSeconds(15) ? TimeSpan.FromSeconds(5) : TimeSpan.FromSeconds(1);
                if (delay > remaining) delay = remaining;
                await Task.Delay(delay, ct).ConfigureAwait(false);
            }

            if (ct.IsCancellationRequested) return;
            completed = true;
            SleepTimerText = "0:00";
            await safeAsync(async () =>
            {
                // Best-effort stop, then power off (as requested).
                try { await radio.StopAsync(ct).ConfigureAwait(false); }
                catch (Exception ex) { Diagnostics.Log("Sleep timer stop failed: " + ex); }
                await radio.SetPowerAsync(false, ct).ConfigureAwait(false);
                IsPoweredOn = false;
                PowerText = "Radio off";
                StatusText = "Standby";
                IsPlaying = false;
                PlayPauseText = "Play";
                StationOrTrack = "(standby)";
            }).ConfigureAwait(false);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            Diagnostics.Log("Sleep timer failed: " + ex);
            Error = ex.Message;
        }
        finally
        {
            // Clear only when this timer finished or was cancelled without being replaced.
            if (completed || (sleepCts is not null && ReferenceEquals(sleepCts.Token, ct)))
            {
                if (completed)
                {
                    IsSleepTimerActive = false;
                    SleepTimerText = "";
                    sleepCts?.Dispose();
                    sleepCts = null;
                }
            }
        }
    }

    static string formatRemaining(TimeSpan ts)
    {
        if (ts < TimeSpan.Zero) ts = TimeSpan.Zero;
        var totalMinutes = (int)Math.Ceiling(ts.TotalMinutes);
        if (ts.TotalHours >= 1)
        {
            var hours = (int)ts.TotalHours;
            var minutes = ts.Minutes;
            return minutes == 0 ? $"{hours}h" : $"{hours}h {minutes}m";
        }
        return $"{totalMinutes} min";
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
            return;
        }

        try
        {
            Error = null;
            var power = await radio.GetPowerAsync();
            if (power == false)
            {
                IsPoweredOn = false;
                PowerText = "Radio off";
                StatusText = "Standby";
                IsPlaying = false;
                PlayPauseText = "Play";
                StationOrTrack = "(standby)";
                return;
            }
            IsPoweredOn = true;
            PowerText = "Radio on";
            var now = await radio.GetNowPlayingAsync();
            var volume = await radio.GetVolumeAsync();
            // Mode rarely changes; poll it occasionally and refresh on every source switch instead.
            var mode = includeMode ? await radio.GetCurrentModeAsync() : null;
            applyNowPlaying(now, mode?.Label ?? mode?.Id ?? (includeMode ? now.ModeId : null) ?? ModeLabel, volume);
        }
        catch (Exception ex)
        {
            Diagnostics.Log("Now-playing failed: " + ex);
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
        Subtitle = "";
        ExtraText = "";
        ArtworkUri = "";
        StreamUrl = null;
        Bitrate = null;
        Format = null;
        DurationMs = 0;
        PositionMs = 0;
        DurationText = "0:00";
        PositionText = "0:00";
        CanSeek = false;
        Error = null;
        StatusText = "Loading...";
    }

    public void BeginScrub() => isScrubbing = true;

    public void ScrubTo(double positionMs)
    {
        PositionMs = Math.Clamp(positionMs, 0, DurationMs);
        PositionText = formatTime(TimeSpan.FromMilliseconds(PositionMs));
    }

    public async Task EndScrubAsync(double positionMs)
    {
        ScrubTo(positionMs);
        try
        {
            await radio.SeekAsync(TimeSpan.FromMilliseconds(PositionMs));
        }
        catch (Exception ex)
        {
            Error = ex.Message;
        }
        finally
        {
            isScrubbing = false;
        }
    }

    [RelayCommand] public Task PlayAsync() => safeAsync(async () =>
    {
        stoppedViaStop = false;
        await sendPlayAsync();
    });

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
            await sendPlayAsync(status);
    });

    async Task sendPlayAsync(int? knownStatus = null)
    {
        var status = knownStatus ?? await radio.GetPlayStatusAsync();
        // 93i Internet Radio: after Stop the radio reports status 6 ("idle") and
        // play.control=1 does not resume. Sending play.control=0 (Stop) in this
        // stopped-idle state starts playback again.
        if (status == FsApiNodes.PlayStatusValue.IDLE)
        {
            await radio.StopAsync();
            return;
        }

        await radio.PlayAsync();
    }
    [RelayCommand] public Task NextAsync() => safeAsync(() => radio.NextAsync());
    [RelayCommand] public Task PreviousAsync() => safeAsync(() => radio.PreviousAsync());
    [RelayCommand] public Task VolumeUpAsync() => safeAsync(async () => { Volume = Math.Min(FsApiNodes.Sys.Audio.VOLUME_MAX, Volume + 1); await radio.SetVolumeAsync(Volume); });
    [RelayCommand] public Task VolumeDownAsync() => safeAsync(async () => { Volume = Math.Max(FsApiNodes.Sys.Audio.VOLUME_MIN, Volume - 1); await radio.SetVolumeAsync(Volume); });
    [RelayCommand] public Task ToggleMuteAsync() => safeAsync(async () => { IsMuted = !IsMuted; await radio.SetMuteAsync(IsMuted); });

    [RelayCommand]
    public Task TogglePowerAsync() => safeAsync(async () =>
    {
        var current = IsPoweredOn;
        try
        {
            var real = await radio.GetPowerAsync();
            if (real is not null) current = real.Value;
        }
        catch { /* best-effort: use cached state */ }

        await radio.SetPowerAsync(!current);
        IsPoweredOn = !current;
        PowerText = IsPoweredOn ? "Radio on" : "Radio off";
        StatusText = IsPoweredOn ? "Starting..." : "Standby";
        if (!IsPoweredOn)
        {
            IsPlaying = false;
            PlayPauseText = "Play";
            StationOrTrack = "(standby)";
        }
    });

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
        catch (Exception ex)
        {
            Diagnostics.Log("Polling loop stopped: " + ex);
        }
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
        var stationName = now.Name ?? "";
        var frequency = formatFmFrequency(now.Frequency)
                        ?? (JsonFmPresetNameStore.LooksLikeFrequency(now.Name) ? JsonFmPresetNameStore.NormalizeFmFrequency(now.Name) : null);

        if (isFmMode(now.ModeId, modeLabel) && fmNames is not null && frequency is not null)
        {
            // If FSAPI ever provides a real station name (e.g. RDS PS) different from the
            // frequency, remember it. The 93i currently exposes only frequency.
            var candidate = firstNonFrequency(now.Text, now.Artist, now.Name);
            if (!string.IsNullOrWhiteSpace(candidate))
                fmNames.Remember(frequency, candidate);

            var saved = fmNames.GetName(frequency);
            stationName = !string.IsNullOrWhiteSpace(saved)
                ? $"{saved} ({frequency})"
                : frequency;
        }

        StationOrTrack = string.IsNullOrWhiteSpace(stationName) ? "(no track)" : stationName;
        Artist = now.Artist ?? "";
        Album = now.Album ?? "";
        ArtworkUri = now.GraphicUri ?? "";
        StreamUrl = now.StreamUrl;
        Bitrate = now.Bitrate;
        Format = now.Format;
        Subtitle = string.Join(" • ", new[] { now.Artist, now.Album, now.Text }.Where(s => !string.IsNullOrWhiteSpace(s)).Distinct());
        ExtraText = now.Text ?? "";
        Title = StationOrTrack;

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
            FsApiNodes.PlayStatusValue.STOPPED or FsApiNodes.PlayStatusValue.IDLE => "Stopped",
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
        }
        catch (Exception ex)
        {
            Diagnostics.Log("Now-playing failed: " + ex);
            Error = ex.Message;
            StatusText = $"Error: {ex.Message}";
        }
    }

    static string formatTime(TimeSpan ts)
        => ts.TotalHours >= 1 ? ts.ToString(@"h\:mm\:ss") : ts.ToString(@"m\:ss");

    static bool isFmMode(string? modeId, string? modeLabel)
        => string.Equals(modeId, "5", StringComparison.OrdinalIgnoreCase)
           || string.Equals(modeLabel, "FM", StringComparison.OrdinalIgnoreCase)
           || (modeLabel?.Contains("FM", StringComparison.OrdinalIgnoreCase) ?? false);

    static string? formatFmFrequency(string? value) => JsonFmPresetNameStore.NormalizeFmFrequency(value);

    static string? firstNonFrequency(params string?[] values)
    {
        foreach (var value in values)
        {
            var v = value?.Trim();
            if (string.IsNullOrWhiteSpace(v)) continue;
            if (JsonFmPresetNameStore.LooksLikeFrequency(v)) continue;
            return v;
        }
        return null;
    }

    public void Dispose()
    {
        CancelSleepTimer();
        StopPolling();
    }
}






