using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RobertsRadio.Core.Discovery;
using RobertsRadio.Core.Models;
using RobertsRadio.Core.Services;

namespace RobertsRadio.Core.ViewModels;

public sealed partial class ConnectionViewModel : ObservableObject
{
  readonly IRadioConnectionService connection;
  readonly IDeviceDiscovery        discovery;
  readonly IRadioDeviceStore?      store;

    [ObservableProperty] string       host = "";
    [ObservableProperty] string       pin  = "1234";
    [ObservableProperty] bool         isBusy;
    [ObservableProperty] string       status = "Disconnected";
    [ObservableProperty] RadioDevice? selectedDevice;
    [ObservableProperty] RadioDevice? connectedDevice;
    [ObservableProperty] bool         hasConnectedDevice;
    [ObservableProperty] bool         isAddRadioVisible;

    public ObservableCollection<RadioDevice> Devices { get; } = new();
    public ObservableCollection<SavedRadioDevice> SavedRadios { get; } = new();

    public ConnectionViewModel(IRadioConnectionService connection, IDeviceDiscovery discovery, IRadioDeviceStore? store = null)
    {
        this.connection = connection;
        this.discovery  = discovery;
        this.store      = store;
        this.connection.StateChanged += (_, state) =>
                                        {
                                          Status = state.Message ?? state.Status.ToString();
                                          IsBusy = state.Status is RadioConnectionStatus.Connecting or RadioConnectionStatus.Discovering;
                                          ConnectedDevice = state.Status == RadioConnectionStatus.Connected ? state.Device : null;
                                          HasConnectedDevice = ConnectedDevice is not null;
                                        };
    }

    public async Task LoadSavedAsync()
    {
        if (store is null) return;
        var saved = await store.LoadAsync();
        SavedRadios.Clear();
        Devices.Clear();
        foreach (var item in saved)
        {
            SavedRadios.Add(item);
            Devices.Add(item.ToDevice());
        }
        if (SavedRadios.Count > 0)
        {
            var first = SavedRadios[0];
            Host = first.Host;
            Pin = first.Pin;
            SelectedDevice = Devices[0];
            IsAddRadioVisible = false;
        }
        else
        {
            IsAddRadioVisible = true;
        }
    }

    [RelayCommand]
    public async Task DiscoverAsync()
    {
        if (IsBusy) return;
        try
        {
            IsBusy = true;
            Status = "Discovering radios...";
            Devices.Clear();
            await foreach (var device in discovery.DiscoverAsync(TimeSpan.FromSeconds(4)))
            {
                if (Devices.All(d => d.Host != device.Host))
                    Devices.Add(device);
            }
            Status = Devices.Count == 0 ? "No radios found. Enter IP manually." : $"Found {Devices.Count} device(s).";
            if (Devices.Count == 0) IsAddRadioVisible = true;
        }
        catch (Exception ex)
        {
            Status = $"Discovery failed: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    public void ShowAddRadio()
    {
        IsAddRadioVisible = true;
        Status = "Enter radio IP and PIN, then tap Connect.";
    }

    [RelayCommand]
    public void ToggleAddRadio()
    {
        IsAddRadioVisible = !IsAddRadioVisible;
        if (IsAddRadioVisible)
            Status = "Enter radio IP and PIN, then tap Connect.";
    }

    [RelayCommand]
    public Task ConnectAsync()
        => connectToAsync(resolveManualTarget(), Pin, "Connecting");

    [RelayCommand]
    public Task ReconnectAsync()
        => connectToAsync(
            resolveManualTarget() ?? connection.LastDevice ?? SelectedDevice,
            Pin,
            "Reconnecting");

    RadioDevice? resolveManualTarget()
    {
        var typed = string.IsNullOrWhiteSpace(Host) ? null : RadioDevice.FromHost(Host.Trim());
        // A manually entered IP always wins over a stale spinner/discovery selection.
        if (typed is not null &&
            (SelectedDevice is null || !string.Equals(SelectedDevice.Host, typed.Host, StringComparison.OrdinalIgnoreCase)))
            return typed;
        return SelectedDevice ?? typed;
    }

    async Task connectToAsync(RadioDevice? target, string pin, string verb)
    {
        if (IsBusy) return;
        if (target is null)
        {
            Status = "Enter a radio IP/host.";
            return;
        }

        try
        {
            IsBusy = true;
            Status = $"{verb} to {target.Host}...";
            await connection.ConnectAsync(target, pin);
            var connected = connection.CurrentDevice ?? target;
            ConnectedDevice = connected;
            HasConnectedDevice = ConnectedDevice is not null;
            Status = $"Connected to {connection.CurrentDevice?.Name ?? target.Host}";
            await saveRadioAsync(connected, pin);
            IsAddRadioVisible = false;
        }
        catch (Exception ex)
        {
            var detail = ex.GetBaseException().Message;
            Status = $"{verb} to {target.Host} failed: {detail}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    async Task saveRadioAsync(RadioDevice device, string pin)
    {
        if (store is null) return;
        var saved = new SavedRadioDevice(device.Name, device.Host, device.Port, pin ?? "");
        var list = SavedRadios.ToList();
        var existing = list.FindIndex(r => string.Equals(r.Host, saved.Host, StringComparison.OrdinalIgnoreCase) && r.Port == saved.Port);
        if (existing >= 0) list[existing] = saved;
        else list.Add(saved);

        // keep most recently connected first for autoconnect
        if (existing > 0)
        {
            var item = list[existing];
            list.RemoveAt(existing);
            list.Insert(0, item);
        }
        else if (existing < 0)
        {
            var item = list[^1];
            list.RemoveAt(list.Count - 1);
            list.Insert(0, item);
        }

        SavedRadios.Clear();
        Devices.Clear();
        foreach (var item in list)
        {
            SavedRadios.Add(item);
            Devices.Add(item.ToDevice());
        }
        SelectedDevice = Devices.FirstOrDefault();
        Host = device.Host;
        Pin = pin ?? "";
        await store.SaveAsync(list);
    }
}
