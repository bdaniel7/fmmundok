namespace RobertsRadio.Core;

/// <summary>
/// Optional log sink so platform code can receive diagnostics from Core without
/// Core taking a dependency on any logging framework. No-op until a sink is set.
/// </summary>
public static class Diagnostics
{
    public static Action<string>? Sink { get; set; }

    public static void Log(string message)
    {
        try { Sink?.Invoke(message); } catch { }
    }
}
