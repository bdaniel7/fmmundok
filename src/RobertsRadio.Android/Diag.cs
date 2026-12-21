using Android.Util;

namespace RobertsRadio.Android;

/// <summary>
/// Minimal diagnostics: writes to Android logcat under the "RobertsRadio" tag.
/// Nothing here touches dependency injection, startup flow, or the filesystem,
/// so it cannot affect whether the app starts.
/// </summary>
public static class Diag
{
    public const string Tag = "RobertsRadio";

    static Diag()
    {
        RobertsRadio.Core.Diagnostics.Sink = message => I("Core: " + message);
    }

    public static void I(string message)
    {
        try { Log.Info(Tag, message); } catch { }
    }

    public static void W(string message, Exception? ex = null)
    {
        try { Log.Warn(Tag, ex is null ? message : $"{message}: {ex}"); } catch { }
    }

    public static void E(string message, Exception? ex = null)
    {
        try { Log.Error(Tag, ex is null ? message : $"{message}: {ex}"); } catch { }
    }
}
