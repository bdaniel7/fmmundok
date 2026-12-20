using RobertsRadio.Core.FsApi;
using RobertsRadio.Core.Models;

namespace RobertsRadio.Core.Services;

public interface IRadioConnectionService
{
    RadioConnectionState State { get; }
    IFsApiClient? Client { get; }
    RadioDevice? CurrentDevice { get; }
    RadioDevice? LastDevice { get; }
    event EventHandler<RadioConnectionState>? StateChanged;

    Task ConnectAsync(RadioDevice device, string pin, CancellationToken ct = default);
    Task ReconnectAsync(CancellationToken ct = default);
    Task DisconnectAsync();
}
