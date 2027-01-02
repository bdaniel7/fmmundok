namespace RobertsRadio.Core.Models;

/// <summary>
/// An equalizer preset offered by the radio (netRemote.sys.caps.eqPresets).
/// </summary>
public sealed record EqPresetOption(int Key, string Label);

/// <summary>
/// Radio settings that are otherwise only reachable from the hardware menu.
/// </summary>
public sealed record RadioSettings(
    string? FriendlyName,
    int EqPreset,
    IReadOnlyList<EqPresetOption> EqPresets,
    int SleepSeconds,
    bool Clock24Hour,
    bool Muted);
