using System.Text.Json;
using RobertsRadio.Core.Models;

namespace RobertsRadio.Core.Services;

public sealed class JsonRadioDeviceStore : IRadioDeviceStore
{
  readonly string path;
  static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };

  public JsonRadioDeviceStore(string path)
  {
    this.path = path;
  }

  public async Task<IReadOnlyList<SavedRadioDevice>> LoadAsync(CancellationToken ct = default)
  {
    if (!File.Exists(path)) return Array.Empty<SavedRadioDevice>();
    await using var s = File.OpenRead(path);
    return await JsonSerializer.DeserializeAsync<List<SavedRadioDevice>>(s, Json, ct).ConfigureAwait(false)
           ?? new List<SavedRadioDevice>();
  }

  public async Task SaveAsync(IReadOnlyList<SavedRadioDevice> devices, CancellationToken ct = default)
  {
    var dir = Path.GetDirectoryName(path);
    if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
    var tmp = path + ".tmp";
    await using (var s = File.Create(tmp))
      await JsonSerializer.SerializeAsync(s, devices, Json, ct).ConfigureAwait(false);
    File.Move(tmp, path, overwrite: true);
  }
}
