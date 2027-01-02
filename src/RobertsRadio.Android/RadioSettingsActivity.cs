using Android.App;
using Android.Content;
using Android.OS;
using Android.Views;
using Android.Widget;
using RobertsRadio.Core.Models;
using RobertsRadio.Core.Services;
using RobertsRadio.Core.ViewModels;

namespace RobertsRadio.Android;

[Activity(Label = "@string/radio_settings")]
public class RadioSettingsActivity : Activity
{
    static readonly int[] sleepMinutesOptions = { 0, 15, 30, 45, 60, 90 };

    readonly List<EqPresetOption> eqPresets = new();

    ConnectionViewModel connectionVm = null!;
    IRadioService radio = null!;

    EditText radioNameInput = null!;
    Spinner eqPresetSpinner = null!;
    TextView sleepStatusText = null!;
    Spinner sleepSpinner = null!;
    Spinner clockSpinner = null!;
    CheckBox muteCheck = null!;
    TextView settingsMessageText = null!;

    ArrayAdapter<string> eqAdapter = null!;
    bool settingsLoaded;

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        Diag.I("RadioSettingsActivity.OnCreate");
        SetContentView(Resource.Layout.activity_radio_settings);

        connectionVm = AppServices.Get<ConnectionViewModel>();
        radio = AppServices.Get<IRadioService>();

        radioNameInput = FindViewById<EditText>(Resource.Id.radioNameInput)!;
        eqPresetSpinner = FindViewById<Spinner>(Resource.Id.eqPresetSpinner)!;
        sleepStatusText = FindViewById<TextView>(Resource.Id.sleepStatusText)!;
        sleepSpinner = FindViewById<Spinner>(Resource.Id.sleepSpinner)!;
        clockSpinner = FindViewById<Spinner>(Resource.Id.clockSpinner)!;
        muteCheck = FindViewById<CheckBox>(Resource.Id.muteCheck)!;
        settingsMessageText = FindViewById<TextView>(Resource.Id.settingsMessageText)!;

        eqAdapter = new ArrayAdapter<string>(this, Resource.Layout.spinner_item, new List<string>());
        eqPresetSpinner.Adapter = eqAdapter;
        var sleepAdapter = new ArrayAdapter<string>(this, Resource.Layout.spinner_item,
            sleepMinutesOptions.Select(m => m == 0
                ? GetString(Resource.String.radio_settings_sleep_off) ?? "Off"
                : format(Resource.String.radio_settings_sleep_minutes, m)).ToList());
        sleepSpinner.Adapter = sleepAdapter;

        wireEvents();
        _ = refreshAsync();
    }

    void wireEvents()
    {
        FindViewById(Resource.Id.settingsBackButton)!.Click += (_, _) => Finish();
        FindViewById(Resource.Id.settingsRefreshButton)!.Click += async (_, _) => await refreshAsync();

        FindViewById(Resource.Id.saveNameButton)!.Click += async (_, _) =>
            await applyAsync(() =>
            {
                var name = radioNameInput.Text?.Trim() ?? "";
                return string.IsNullOrEmpty(name) ? Task.CompletedTask : radio.SetFriendlyNameAsync(name);
            });

        FindViewById(Resource.Id.applyEqButton)!.Click += async (_, _) =>
        {
            var pos = eqPresetSpinner.SelectedItemPosition;
            if (pos < 0 || pos >= eqPresets.Count) return;
            await applyAsync(() => radio.SetEqPresetAsync(eqPresets[pos].Key));
        };

        FindViewById(Resource.Id.applySleepButton)!.Click += async (_, _) =>
        {
            var pos = sleepSpinner.SelectedItemPosition;
            if (pos < 0 || pos >= sleepMinutesOptions.Length) return;
            await applyAsync(() => radio.SetSleepTimerAsync(sleepMinutesOptions[pos]));
        };

        FindViewById(Resource.Id.applyClockButton)!.Click += async (_, _) =>
            await applyAsync(() => radio.SetClock24HourAsync(clockSpinner.SelectedItemPosition == 1));

        FindViewById(Resource.Id.applyMuteButton)!.Click += async (_, _) =>
            await applyAsync(() => radio.SetMuteAsync(muteCheck.Checked));
    }

    bool ensureConnected()
    {
        if (connectionVm.HasConnectedDevice) return true;
        settingsMessageText.Text = GetString(Resource.String.network_not_connected);
        return false;
    }

    async Task refreshAsync()
    {
        if (!ensureConnected()) return;
        try
        {
            var settings = await radio.GetRadioSettingsAsync();
            runOnUi(() => apply(settings));
        }
        catch (Exception ex) { runOnUi(() => showError(ex)); }
    }

    void apply(RadioSettings settings)
    {
        var firstLoad = !settingsLoaded;
        settingsLoaded = true;

        if (firstLoad)
        {
            radioNameInput.Text = settings.FriendlyName ?? "";
            eqPresets.Clear();
            eqPresets.AddRange(settings.EqPresets);
            eqAdapter.Clear();
            foreach (var p in eqPresets)
                eqAdapter.Add($"{p.Key + 1}. {p.Label}");
            eqAdapter.NotifyDataSetChanged();
            var eqIndex = eqPresets.FindIndex(p => p.Key == settings.EqPreset);
            if (eqIndex >= 0) eqPresetSpinner.SetSelection(eqIndex);
        }

        var remainingMinutes = (settings.SleepSeconds + 59) / 60;
        sleepStatusText.Text = remainingMinutes > 0
            ? format(Resource.String.radio_settings_sleep_active, remainingMinutes)
            : GetString(Resource.String.radio_settings_sleep_off);
        if (firstLoad)
        {
            var idx = Array.IndexOf(sleepMinutesOptions, Math.Min(remainingMinutes, 90));
            if (idx >= 0) sleepSpinner.SetSelection(idx);
        }

        clockSpinner.SetSelection(settings.Clock24Hour ? 1 : 0);
        muteCheck.Checked = settings.Muted;
        settingsMessageText.Text = "";
    }

    async Task applyAsync(Func<Task> action)
    {
        if (!ensureConnected()) return;
        try
        {
            await action();
            await refreshAsync();
            runOnUi(() => settingsMessageText.Text = GetString(Resource.String.radio_settings_saved));
        }
        catch (Exception ex) { runOnUi(() => showError(ex)); }
    }

    void showError(Exception ex)
    {
        Diag.I("RadioSettings error: " + ex);
        settingsMessageText.Text = format(Resource.String.radio_settings_failed, ex.Message);
    }

    void runOnUi(Action action)
    {
        if (Looper.MyLooper() == Looper.MainLooper) action();
        else RunOnUiThread(action);
    }

    string format(int resId, params object?[] args)
    {
        if (args is null || args.Length == 0) return GetString(resId) ?? "";
        var jargs = new Java.Lang.Object[args.Length];
        for (var i = 0; i < args.Length; i++)
        {
            jargs[i] = args[i] switch
            {
                int n => new Java.Lang.Integer(n),
                long n => new Java.Lang.Long(n),
                double n => new Java.Lang.Double(n),
                bool b => new Java.Lang.Boolean(b),
                Java.Lang.Object jo => jo,
                _ => new Java.Lang.String(args[i]?.ToString() ?? "")
            };
        }
        return GetString(resId, jargs) ?? "";
    }
}
