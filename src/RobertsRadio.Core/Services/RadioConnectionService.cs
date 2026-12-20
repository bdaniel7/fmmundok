using Microsoft.Extensions.Logging;
using RobertsRadio.Core.FsApi;
using RobertsRadio.Core.Models;

namespace RobertsRadio.Core.Services;

public sealed class RadioConnectionService : IRadioConnectionService, IDisposable
{
  readonly ILogger<RadioConnectionService> logger;
  readonly Func<Uri, IFsApiClient>         clientFactory;
  readonly HttpClient?                     sharedHttp;
  readonly bool                            ownsHttp;
  FsApiClient?                             currentClient;
  RadioDevice?                             lastDevice;
  string                                   pin = string.Empty;

    public RadioConnectionService(
        ILogger<RadioConnectionService> logger,
        Func<Uri, IFsApiClient>? clientFactory = null,
        HttpClient? httpClient = null)
    {
        this.logger = logger;
        if (clientFactory is not null)
        {
            this.clientFactory = clientFactory;
        }
        else
        {
            // One HttpClient is reused for every reconnect; only per-session state is discarded.
            sharedHttp        = httpClient ?? new HttpClient { Timeout = TimeSpan.FromSeconds(8) };
            ownsHttp          = httpClient is null;
            this.clientFactory = uri => new FsApiClient(uri, sharedHttp);
        }
    }

    public RadioConnectionState State { get; private set; } = new(RadioConnectionStatus.Disconnected);
    public IFsApiClient? Client { get; private set; }
    public RadioDevice? CurrentDevice { get; private set; }
    public RadioDevice? LastDevice => lastDevice;
    public event EventHandler<RadioConnectionState>? StateChanged;

    public async Task ConnectAsync(RadioDevice device, string pin, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(device);
        lastDevice = device;
        this.pin   = pin;
        setState(new RadioConnectionState(RadioConnectionStatus.Connecting, device, "Connecting..."));

        try
        {
            disconnectClient();
            var client = clientFactory(device.ApiBaseUri);
            if (client is FsApiClient fsApiClient) currentClient = fsApiClient;
            Client = client;
            CurrentDevice = device;

            await client.CreateSessionAsync(pin, ct).ConfigureAwait(false);

            // Read friendly name as a connectivity check and better label.
            string? friendly = null;
            try
            {
                var value = await client.GetAsync(FsApiNodes.Sys.FRIENDLY_NAME, ct).ConfigureAwait(false);
                friendly = value?.AsString();
            }
            catch (Exception ex)
            {
                logger.LogDebug(ex, "Failed to read friendly name after connect");
            }

            var connectedDevice = device with { Name = string.IsNullOrWhiteSpace(friendly) ? device.Name : friendly };
            CurrentDevice = connectedDevice;
            lastDevice = connectedDevice;
            setState(new RadioConnectionState(RadioConnectionStatus.Connected, connectedDevice, "Connected"));
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Failed to connect to radio {Device}", device);
            disconnectClient();
            CurrentDevice = null;
            setState(new RadioConnectionState(RadioConnectionStatus.Error, device, ex.Message));
            throw;
        }
    }

    public Task ReconnectAsync(CancellationToken ct = default)
    {
        if (lastDevice is null || string.IsNullOrWhiteSpace(pin))
            throw new InvalidOperationException("No previous radio connection to reconnect to.");
        return ConnectAsync(lastDevice, pin, ct);
    }

    public Task DisconnectAsync()
    {
        disconnectClient();
        CurrentDevice = null;
        setState(new RadioConnectionState(RadioConnectionStatus.Disconnected));
        return Task.CompletedTask;
    }

    void disconnectClient()
    {
        Client = null;
        // Disposing FsApiClient releases its semaphore. With a shared HttpClient it does NOT
        // dispose the HttpClient itself (see FsApiClient._ownsHttp).
        currentClient?.Dispose();
        currentClient = null;
    }

    public void Dispose()
    {
        disconnectClient();
        if (ownsHttp) sharedHttp?.Dispose();
    }

    void setState(RadioConnectionState state)
    {
        State = state;
        StateChanged?.Invoke(this, state);
    }
}
