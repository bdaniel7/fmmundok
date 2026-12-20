using System.Globalization;
using System.Xml.Linq;

namespace RobertsRadio.Core.FsApi;

/// <summary>
/// Represents a typed FSAPI value element (u8/u32/s32/c8_array etc.).
/// </summary>
public sealed record FsApiValue(string Type, string? Raw)
{
    public static FsApiValue FromValueElement(XElement valueElement)
    {
        // <value><u32>123</u32></value> or <value><c8_array>text</c8_array></value>
        var child = valueElement.Elements().FirstOrDefault();
        if (child is null)
            return new FsApiValue("string", valueElement.Value);
        return new FsApiValue(child.Name.LocalName, child.Value);
    }

    public string AsString() => Raw ?? string.Empty;

    public int AsInt32()
    {
        if (int.TryParse(Raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var v)) return v;
        throw new FsApiException($"FSAPI value '{Raw}' (type {Type}) is not an Int32.");
    }

    public long AsInt64()
    {
        if (long.TryParse(Raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var v)) return v;
        throw new FsApiException($"FSAPI value '{Raw}' (type {Type}) is not an Int64.");
    }

    public bool AsBool()
    {
        if (Raw is "1" or "true" or "True") return true;
        if (Raw is "0" or "false" or "False") return false;
        if (int.TryParse(Raw, out var i)) return i != 0;
        throw new FsApiException($"FSAPI value '{Raw}' (type {Type}) is not a bool.");
    }
}
