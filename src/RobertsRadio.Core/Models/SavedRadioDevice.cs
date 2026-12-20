namespace RobertsRadio.Core.Models;

public sealed record SavedRadioDevice(string Name, string Host, int Port, string Pin)
{
  public RadioDevice ToDevice() => RadioDevice.FromHost(Host, Port, Name);
}
