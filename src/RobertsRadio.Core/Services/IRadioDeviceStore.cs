using RobertsRadio.Core.Models;

namespace RobertsRadio.Core.Services;

public interface IRadioDeviceStore
{
  Task<IReadOnlyList<SavedRadioDevice>> LoadAsync(CancellationToken ct = default);
  Task SaveAsync(IReadOnlyList<SavedRadioDevice> devices, CancellationToken ct = default);
}
