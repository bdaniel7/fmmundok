using System.Xml.Linq;

namespace RobertsRadio.Core.FsApi;

public sealed record FsApiResponse(string Status, FsApiValue? Value, XElement Root)
{
    public bool IsOk => string.Equals(Status, FsApiStatus.OK, StringComparison.OrdinalIgnoreCase);

    public static FsApiResponse Parse(string xml)
    {
        var doc = XDocument.Parse(xml);
        var root = doc.Root ?? throw new FsApiException("FSAPI response had no root element.");
        var status = root.Element("status")?.Value?.Trim() ?? string.Empty;
        var valueElement = root.Element("value");
        FsApiValue? value = valueElement is null ? null : FsApiValue.FromValueElement(valueElement);
        return new FsApiResponse(status, value, root);
    }

    public void EnsureOk(string? node = null)
    {
        if (IsOk) return;
        if (Status is FsApiStatus.NODE_BLOCKED or FsApiStatus.NODE_DOES_NOT_EXIST)
            throw new FsApiNodeException($"FSAPI node error: {Status} ({node ?? "unknown node"})", Status, node);
        if (Status is FsApiStatus.FAIL)
            throw new FsApiException($"FSAPI call failed: {Status} ({node ?? "unknown node"})", Status, node);
        throw new FsApiException($"FSAPI call returned {Status} ({node ?? "unknown node"})", Status, node);
    }
}

public sealed record FsApiListItem(string Key, IReadOnlyDictionary<string, FsApiValue> Fields);

public sealed record FsApiListResponse(string Status, IReadOnlyList<FsApiListItem> Items, XElement Root)
{
    public bool IsOk => string.Equals(Status, FsApiStatus.OK, StringComparison.OrdinalIgnoreCase);
    public bool IsEnd => string.Equals(Status, FsApiStatus.LIST_END, StringComparison.OrdinalIgnoreCase);

    public static FsApiListResponse Parse(string xml)
    {
        var doc = XDocument.Parse(xml);
        var root = doc.Root ?? throw new FsApiException("FSAPI list response had no root element.");
        var status = root.Element("status")?.Value?.Trim() ?? string.Empty;

        var items = new List<FsApiListItem>();
        // FSAPI list responses typically contain <item key="0"> <field name="..."><c8_array>..</c8_array></field> ...</item>
        foreach (var item in root.Descendants("item"))
        {
            var key = (string?)item.Attribute("key") ?? string.Empty;
            var fields = new Dictionary<string, FsApiValue>(StringComparer.OrdinalIgnoreCase);
            foreach (var field in item.Elements("field"))
            {
                var name = (string?)field.Attribute("name") ?? string.Empty;
                if (string.IsNullOrEmpty(name)) continue;
                // field contains a typed value element
                var typed = field.Elements().FirstOrDefault();
                fields[name] = typed is null
                    ? new FsApiValue("string", field.Value)
                    : new FsApiValue(typed.Name.LocalName, typed.Value);
            }
            // Some responses also encode label/value directly; capture raw fallback.
            if (fields.Count == 0)
            {
                foreach (var el in item.Elements())
                {
                    if (el.Name.LocalName == "field") continue;
                    fields[el.Name.LocalName] = new FsApiValue(el.Name.LocalName, el.Value);
                }
            }
            items.Add(new FsApiListItem(key, fields));
        }

        return new FsApiListResponse(status, items, root);
    }
}
