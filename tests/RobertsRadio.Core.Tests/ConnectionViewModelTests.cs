using RobertsRadio.Core.Discovery;
using RobertsRadio.Core.FsApi;
using RobertsRadio.Core.Models;
using RobertsRadio.Core.Services;
using RobertsRadio.Core.ViewModels;

namespace RobertsRadio.Core.Tests;

public class ConnectionViewModelTests
{
    [Test]
    public async Task ConnectAsync_ManualHostWinsOverStaleDiscoveredDevice()
    {
        var connection = new FakeConnection();
        var vm = new ConnectionViewModel(connection, new FakeDiscovery());

        // Simulate a bogus SSDP result auto-selected in the devices spinner.
        vm.SelectedDevice = RadioDevice.FromHost("10.0.0.101", name: "Other device");
        vm.Host = "10.0.0.36";
        vm.Pin = "1234";

        await vm.ConnectAsync();

        Assert.That(connection.ConnectedHost, Is.EqualTo("10.0.0.36"));
        Assert.That(vm.Status, Does.StartWith("Connected"));
    }

    [Test]
    public async Task ConnectAsync_ErrorReportsTargetHost()
    {
        var connection = new FakeConnection { Fail = true };
        var vm = new ConnectionViewModel(connection, new FakeDiscovery())
        {
            Host = "10.0.0.36",
            Pin = "1234"
        };

        await vm.ConnectAsync();

        Assert.That(vm.Status, Does.Contain("10.0.0.36"));
    }

    sealed class FakeConnection : IRadioConnectionService
    {
        public bool Fail { get; set; }
        public string? ConnectedHost { get; private set; }
        public RadioConnectionState State { get; private set; } = new(RadioConnectionStatus.Disconnected);
        public IFsApiClient? Client => null;
        public RadioDevice? CurrentDevice => ConnectedHost is null ? null : RadioDevice.FromHost(ConnectedHost);
        public RadioDevice? LastDevice => CurrentDevice;
        public event EventHandler<RadioConnectionState>? StateChanged;

        public Task ConnectAsync(RadioDevice device, string pin, CancellationToken ct = default)
        {
            if (Fail) throw new HttpRequestException("Failed to connect to /10.0.0.36:80");
            ConnectedHost = device.Host;
            State = new RadioConnectionState(RadioConnectionStatus.Connected, device, "Connected");
            StateChanged?.Invoke(this, State);
            return Task.CompletedTask;
        }

        public Task ReconnectAsync(CancellationToken ct = default)
            => LastDevice is null
                ? throw new InvalidOperationException("No previous connection")
                : ConnectAsync(LastDevice, "1234", ct);

        public Task DisconnectAsync() => Task.CompletedTask;
    }

    sealed class FakeDiscovery : IDeviceDiscovery
    {
        public async IAsyncEnumerable<RadioDevice> DiscoverAsync(TimeSpan? timeout = null, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct = default)
        {
            await Task.CompletedTask;
            yield break;
        }
    }
}
