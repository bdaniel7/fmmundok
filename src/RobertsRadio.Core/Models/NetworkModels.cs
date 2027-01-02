using System.Globalization;
using System.Net;
using System.Text;

namespace RobertsRadio.Core.Models;

/// <summary>
/// Current network configuration reported by the radio's FSAPI nodes.
/// </summary>
public sealed record NetworkStatus(
    string? ConnectedSsid,
    int Rssi,
    string? IpAddress,
    string? SubnetMask,
    string? Gateway,
    string? DnsPrimary,
    string? DnsSecondary,
    bool Dhcp,
    bool WlanEnabled,
    bool WiredEnabled,
    string? WlanMac,
    string? WiredMac);

/// <summary>
/// An access point returned by netRemote.sys.net.wlan.scanList. Key is the value for selectAP.
/// </summary>
public sealed record WifiNetwork(
    int Key,
    string Ssid,
    bool Secured,
    bool WpsCapable,
    int Rssi = 0);

/// <summary>
/// Static IP settings to stage on the radio (null Dhcp means leave DHCP setting unchanged).
/// Addresses are dotted-quad strings; DnsSecondary may be null/empty.
/// </summary>
public sealed record StaticIpConfig(
    string Address,
    string SubnetMask,
    string Gateway,
    string DnsPrimary,
    string? DnsSecondary = null)
{
    public bool IsValid =>
        IpAddressConverter.TryToUInt32(Address, out _) &&
        IpAddressConverter.TryToUInt32(SubnetMask, out _) &&
        IpAddressConverter.TryToUInt32(Gateway, out _) &&
        IpAddressConverter.TryToUInt32(DnsPrimary, out _) &&
        (string.IsNullOrWhiteSpace(DnsSecondary) || IpAddressConverter.TryToUInt32(DnsSecondary, out _));
}

/// <summary>
/// FSAPI encodes IPv4 addresses as unsigned 32-bit integers (big-endian dotted quad) and
/// WLAN SSIDs as hex-encoded byte arrays.
/// </summary>
public static class IpAddressConverter
{
    public static bool TryToUInt32(string? text, out uint value)
    {
        value = 0;
        if (string.IsNullOrWhiteSpace(text)) return false;
        if (!IPAddress.TryParse(text.Trim(), out var ip) || ip.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork)
            return false;
        var bytes = ip.GetAddressBytes();
        value = ((uint)bytes[0] << 24) | ((uint)bytes[1] << 16) | ((uint)bytes[2] << 8) | bytes[3];
        return true;
    }

    public static string? FromUInt32(string? raw)
    {
        if (raw is null) return null;
        if (!uint.TryParse(raw.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value))
            return null;
        return FromUInt32(value);
    }

    public static string FromUInt32(uint value)
        => $"{(value >> 24) & 0xFF}.{(value >> 16) & 0xFF}.{(value >> 8) & 0xFF}.{value & 0xFF}";

    /// <summary>
    /// Decodes an FSAPI &lt;array&gt; hex string (e.g. 6d61747a3069643234 => matz0id24).
    /// Plain text values are returned unchanged.
    /// </summary>
    public static string DecodeHexOrText(string? raw)
    {
        var text = raw?.Trim();
        if (string.IsNullOrEmpty(text)) return "";
        if (text.Length % 2 != 0 || !text.All(Uri.IsHexDigit)) return text;
        try
        {
            var bytes = Convert.FromHexString(text);
            var decoded = Encoding.UTF8.GetString(bytes);
            return decoded.All(c => c >= 0x20 && c != 0x7F) ? decoded : text;
        }
        catch (FormatException)
        {
            return text;
        }
    }
}
