using Android.App;
using Android.Content;
using Android.OS;
using Android.Text;
using Android.Views;
using Android.Widget;
using RobertsRadio.Core.Models;
using RobertsRadio.Core.Services;
using RobertsRadio.Core.ViewModels;

namespace RobertsRadio.Android;

[Activity(Label = "@string/network_settings")]
public class NetworkSettingsActivity : Activity
{
    readonly List<WifiNetwork> networks = new();

    ConnectionViewModel connectionVm = null!;
    IRadioService radio = null!;

    TextView netStatusText = null!;
    TextView netMessageText = null!;
    TextView wifiEmptyText = null!;
    Button scanWifiButton = null!;
    ListView wifiListView = null!;
    CheckBox staticIpCheck = null!;
    EditText ipAddressInput = null!;
    EditText subnetInput = null!;
    EditText gatewayInput = null!;
    EditText dns1Input = null!;
    EditText dns2Input = null!;
    CheckBox wiredEnabledCheck = null!;

    ArrayAdapter<string> adapter = null!;
    bool statusLoaded;

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        Diag.I("NetworkSettingsActivity.OnCreate");
        SetContentView(Resource.Layout.activity_network_settings);

        connectionVm = AppServices.Get<ConnectionViewModel>();
        radio = AppServices.Get<IRadioService>();

        netStatusText = FindViewById<TextView>(Resource.Id.netStatusText)!;
        netMessageText = FindViewById<TextView>(Resource.Id.netMessageText)!;
        wifiEmptyText = FindViewById<TextView>(Resource.Id.wifiEmptyText)!;
        scanWifiButton = FindViewById<Button>(Resource.Id.scanWifiButton)!;
        wifiListView = FindViewById<ListView>(Resource.Id.wifiListView)!;
        staticIpCheck = FindViewById<CheckBox>(Resource.Id.staticIpCheck)!;
        ipAddressInput = FindViewById<EditText>(Resource.Id.ipAddressInput)!;
        subnetInput = FindViewById<EditText>(Resource.Id.subnetInput)!;
        gatewayInput = FindViewById<EditText>(Resource.Id.gatewayInput)!;
        dns1Input = FindViewById<EditText>(Resource.Id.dns1Input)!;
        dns2Input = FindViewById<EditText>(Resource.Id.dns2Input)!;
        wiredEnabledCheck = FindViewById<CheckBox>(Resource.Id.wiredEnabledCheck)!;

        adapter = new ArrayAdapter<string>(this, Resource.Layout.spinner_item, new List<string>());
        wifiListView.Adapter = adapter;
        wifiListView.NestedScrollingEnabled = true;
        wifiListView.SetOnTouchListener(new ListTouchListener());
        wifiEmptyText.Text = GetString(Resource.String.network_no_wifi);

        wireEvents();
        _ = refreshStatusAsync(silent: false);
    }

    void wireEvents()
    {
        FindViewById(Resource.Id.netBackButton)!.Click += (_, _) => Finish();
        FindViewById(Resource.Id.netRefreshButton)!.Click += async (_, _) => await refreshStatusAsync(silent: false);
        scanWifiButton.Click += async (_, _) => await scanAsync();

        wifiListView.ItemClick += (_, e) =>
        {
            if (e.Position < 0 || e.Position >= networks.Count) return;
            var network = networks[e.Position];
            if (!network.Secured)
            {
                confirmAndApplyAsync(() => radio.SetWifiNetworkAsync(network.Key, null, getValidatedStaticIp()));
                return;
            }
            showPasswordDialog(network);
        };

        FindViewById(Resource.Id.hiddenNetworkButton)!.Click += (_, _) => showHiddenNetworkDialog();
        FindViewById(Resource.Id.wpsButton)!.Click += async (_, _) =>
        {
            if (!ensureConnected()) return;
            try
            {
                await radio.StartWpsAsync();
                showMessage(Resource.String.network_wps_started);
                Toast.MakeText(this, Resource.String.network_wps_started, ToastLength.Long)?.Show();
            }
            catch (Exception ex) { showError(ex); }
        };

        FindViewById(Resource.Id.applyIpButton)!.Click += (_, _) =>
        {
            var ip = getValidatedStaticIp();
            if (staticIpCheck.Checked && ip is null) return;
            confirmAndApplyAsync(() => radio.SetIpConfigAsync(ip));
        };

        FindViewById(Resource.Id.applyWiredButton)!.Click += (_, _) =>
        {
            var ip = getValidatedStaticIp();
            if (staticIpCheck.Checked && ip is null) return;
            confirmAndApplyAsync(() => radio.SetWiredEnabledAsync(wiredEnabledCheck.Checked, ip));
        };
    }

    bool ensureConnected()
    {
        if (connectionVm.HasConnectedDevice) return true;
        showMessage(Resource.String.network_not_connected);
        return false;
    }

    void showMessage(int resId) => RunOnUiThread(() => netMessageText.Text = GetString(resId));

    async Task refreshStatusAsync(bool silent)
    {
        if (!ensureConnected()) return;
        if (!silent) showMessage(Resource.String.network_refreshing);
        try
        {
            var status = await radio.GetNetworkStatusAsync();
            RunOnUiThread(() =>
            {
                applyStatus(status);
                if (!silent) netMessageText.Text = "";
            });
        }
        catch (Exception ex) when (silent) { Diag.I("NetworkSettings refresh: " + ex.Message); }
        catch (Exception ex) { RunOnUiThread(() => showError(ex)); }
    }

    void applyStatus(NetworkStatus status)
    {
        var lines = new List<string>
        {
            format(Resource.String.network_ssid, status.ConnectedSsid ?? GetString(Resource.String.network_not_provided) ?? ""),
            format(Resource.String.network_signal, status.Rssi),
            GetString(status.Dhcp ? Resource.String.network_dhcp_on : Resource.String.network_dhcp_off) ?? "",
            format(Resource.String.network_ip_line,
                status.IpAddress ?? "–", status.SubnetMask ?? "–", status.Gateway ?? "–"),
            format(Resource.String.network_dns_line,
                status.DnsPrimary ?? "–", status.DnsSecondary ?? "–"),
            GetString(status.WiredEnabled ? Resource.String.network_wired_on : Resource.String.network_wired_off) ?? ""
        };
        if (!string.IsNullOrWhiteSpace(status.WlanMac))
            lines.Add(format(Resource.String.network_wifi_mac, status.WlanMac));
        if (!string.IsNullOrWhiteSpace(status.WiredMac))
            lines.Add(format(Resource.String.network_wired_mac, status.WiredMac));
        netStatusText.Text = string.Join("\n", lines);

        if (!statusLoaded)
        {
            statusLoaded = true;
            staticIpCheck.Checked = !status.Dhcp;
            ipAddressInput.Text = status.IpAddress ?? "";
            subnetInput.Text = status.SubnetMask ?? "";
            gatewayInput.Text = status.Gateway ?? "";
            dns1Input.Text = status.DnsPrimary ?? "";
            dns2Input.Text = status.DnsSecondary ?? "";
        }
        wiredEnabledCheck.Checked = status.WiredEnabled;
    }

    async Task scanAsync()
    {
        if (!ensureConnected()) return;
        scanWifiButton.Enabled = false;
        showMessage(Resource.String.network_scanning);
        try
        {
            var found = await radio.ScanWifiNetworksAsync();
            RunOnUiThread(() => applyScanResults(found));
        }
        catch (Exception ex) { RunOnUiThread(() => showError(ex)); }
        finally { RunOnUiThread(() => scanWifiButton.Enabled = true); }
    }

    void applyScanResults(IReadOnlyList<WifiNetwork> found)
    {
        networks.Clear();
        networks.AddRange(found.OrderBy(n => n.Ssid, StringComparer.OrdinalIgnoreCase));
        adapter.Clear();
        foreach (var n in networks)
            adapter.Add((n.Secured ? "[WPA] " : "") + n.Ssid);
        adapter.NotifyDataSetChanged();
        wifiEmptyText.Visibility = networks.Count == 0 ? ViewStates.Visible : ViewStates.Gone;
        wifiListView.Visibility = networks.Count == 0 ? ViewStates.Gone : ViewStates.Visible;
        netMessageText.Text = networks.Count == 0 ? GetString(Resource.String.network_no_wifi) : "";
    }

    void showPasswordDialog(WifiNetwork network)
    {
        var input = new EditText(this)
        {
            InputType = InputTypes.ClassText | InputTypes.TextVariationPassword,
            Hint = GetString(Resource.String.network_password)
        };
        var padding = (int)(16 * Resources!.DisplayMetrics!.Density);
        input.SetPadding(padding, padding / 2, padding, padding / 2);

        var dialog = new AlertDialog.Builder(this)!;
        dialog.SetTitle(network.Ssid);
        dialog.SetMessage(Resource.String.network_password_required);
        dialog.SetView(input);
        dialog.SetPositiveButton(Resource.String.network_connect, (_, _) =>
            confirmAndApplyAsync(() =>
            {
                var ip = getValidatedStaticIp();
                if (staticIpCheck.Checked && ip is null) return Task.CompletedTask;
                return radio.SetWifiNetworkAsync(network.Key, input.Text, ip);
            }));
        dialog.SetNegativeButton(global::Android.Resource.String.Cancel, (EventHandler<DialogClickEventArgs>?)null!);
        dialog.Show();
    }

    void showHiddenNetworkDialog()
    {
        var layout = new LinearLayout(this) { Orientation = Orientation.Vertical };
        var padding = (int)(16 * Resources!.DisplayMetrics!.Density);
        layout.SetPadding(padding, padding / 2, padding, padding / 2);

        var ssid = new EditText(this) { Hint = GetString(Resource.String.network_ssid_hint) };
        var secured = new CheckBox(this) { Text = GetString(Resource.String.network_secured), Checked = true };
        var password = new EditText(this)
        {
            InputType = InputTypes.ClassText | InputTypes.TextVariationPassword,
            Hint = GetString(Resource.String.network_password)
        };
        layout.AddView(ssid);
        layout.AddView(secured);
        layout.AddView(password);

        var dialog = new AlertDialog.Builder(this)!;
        dialog.SetTitle(Resource.String.network_hidden);
        dialog.SetView(layout);
        dialog.SetPositiveButton(Resource.String.network_connect, (_, _) =>
        {
            var name = ssid.Text?.Trim() ?? "";
            if (string.IsNullOrEmpty(name))
            {
                showMessage(Resource.String.network_ssid_hint);
                return;
            }
            var ip = getValidatedStaticIp();
            if (staticIpCheck.Checked && ip is null) return;
            var isSecured = secured.Checked;
            confirmAndApplyAsync(() => radio.SetHiddenWifiNetworkAsync(name, password.Text, isSecured, ip));
        });
        dialog.SetNegativeButton(global::Android.Resource.String.Cancel, (EventHandler<DialogClickEventArgs>?)null!);
        dialog.Show();
    }

    StaticIpConfig? getValidatedStaticIp()
    {
        if (!staticIpCheck.Checked) return null;
        var config = new StaticIpConfig(
            ipAddressInput.Text?.Trim() ?? "",
            subnetInput.Text?.Trim() ?? "",
            gatewayInput.Text?.Trim() ?? "",
            dns1Input.Text?.Trim() ?? "",
            dns2Input.Text?.Trim());
        if (!config.IsValid)
        {
            showMessage(Resource.String.network_ip_invalid);
            return null;
        }
        return config;
    }

    void confirmAndApplyAsync(Func<Task> action)
    {
        if (!ensureConnected()) return;
        var dialog = new AlertDialog.Builder(this)!;
        dialog.SetTitle(Resource.String.network_connect_title);
        dialog.SetMessage(Resource.String.network_connect_warning);
        dialog.SetPositiveButton(Resource.String.network_connect, async (_, _) => await applyAsync(action));
        dialog.SetNegativeButton(global::Android.Resource.String.Cancel, (EventHandler<DialogClickEventArgs>?)null!);
        dialog.Show();
    }

    async Task applyAsync(Func<Task> action)
    {
        showMessage(Resource.String.connecting_ellipsis);
        try
        {
            await action();
            showMessage(Resource.String.network_applied);
            // The radio may be switching networks, so a status read can fail temporarily.
            await refreshStatusAsync(silent: true);
        }
        catch (Exception ex) { showError(ex); }
    }

    void showError(Exception ex)
    {
        Diag.I("NetworkSettings error: " + ex);
        RunOnUiThread(() =>
            netMessageText.Text = format(Resource.String.network_apply_failed, ex.Message));
    }

    sealed class ListTouchListener : Java.Lang.Object, View.IOnTouchListener
    {
        public bool OnTouch(View? v, MotionEvent? e)
        {
            if (v is null || e is null) return false;
            var disallow = e.ActionMasked == MotionEventActions.Down || e.ActionMasked == MotionEventActions.Move;
            if (disallow || e.ActionMasked == MotionEventActions.Up || e.ActionMasked == MotionEventActions.Cancel)
            {
                for (var p = v.Parent; p is not null; p = p.Parent)
                    p.RequestDisallowInterceptTouchEvent(disallow);
            }
            return false; // let ListView handle the scroll
        }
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
