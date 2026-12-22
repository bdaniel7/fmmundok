using System.Globalization;
using System.Text.Json;

namespace RobertsRadio.Core.Services;

public interface IFmPresetNameStore
{
    string? GetName(string frequency);
    void Remember(string frequency, string stationName);
    IReadOnlyDictionary<string, string> GetAll();
}

public sealed class JsonFmPresetNameStore : IFmPresetNameStore
{
    readonly string path;
    readonly object gate = new();
    readonly Dictionary<string, string> names = new(StringComparer.OrdinalIgnoreCase);
    static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public JsonFmPresetNameStore(string path)
    {
        this.path = path;
        Load();
    }

    public string? GetName(string frequency)
    {
        var key = NormalizeFmFrequency(frequency);
        if (string.IsNullOrWhiteSpace(key)) return null;
        lock (gate)
            return names.GetValueOrDefault(key);
    }

    public void Remember(string frequency, string stationName)
    {
        var key = NormalizeFmFrequency(frequency);
        stationName = stationName?.Trim() ?? "";
        if (string.IsNullOrWhiteSpace(key) || string.IsNullOrWhiteSpace(stationName)) return;
        if (LooksLikeFrequency(stationName)) return;
        if (string.Equals(key, NormalizeFmFrequency(stationName), StringComparison.OrdinalIgnoreCase)) return;

        lock (gate)
        {
            if (names.TryGetValue(key, out var existing) &&
                string.Equals(existing, stationName, StringComparison.Ordinal)) return;
            names[key] = stationName;
            Save();
        }
    }

    public IReadOnlyDictionary<string, string> GetAll()
    {
        lock (gate)
            return new Dictionary<string, string>(names, StringComparer.OrdinalIgnoreCase);
    }

    void Load()
    {
        try
        {
            if (!File.Exists(path)) return;
            var json = File.ReadAllText(path);
            var data = JsonSerializer.Deserialize<Dictionary<string, string>>(json);
            if (data is null) return;
            foreach (var kv in data)
            {
                var key = NormalizeFmFrequency(kv.Key);
                var value = kv.Value?.Trim();
                if (!string.IsNullOrWhiteSpace(key) && !string.IsNullOrWhiteSpace(value) && !LooksLikeFrequency(value))
                    names[key] = value;
            }
        }
        catch
        {
            // Corrupt/locked file should not affect app startup.
        }
    }

    void Save()
    {
        try
        {
            var dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrWhiteSpace(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(path, JsonSerializer.Serialize(names, Json));
        }
        catch
        {
            // Best-effort persistence.
        }
    }

    public static string? NormalizeFmFrequency(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var v = new string(value.Trim().Where(c => !char.IsWhiteSpace(c)).ToArray()).Replace(',', '.');
        var hadMHz = v.EndsWith("MHz", StringComparison.OrdinalIgnoreCase);
        if (hadMHz) v = v[..^3];
        if (!double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var n)) return null;
        if (n <= 0) return null;
        // FSAPI reports kHz as integer like 101300.
        if (!hadMHz && n > 1000) n = n / 1000.0;
        return n.ToString("0.###", CultureInfo.InvariantCulture) + "MHz";
    }

    public static bool LooksLikeFrequency(string? value)
        => NormalizeFmFrequency(value) is not null && IsFrequencyText(value);

    static bool IsFrequencyText(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return false;
        var v = new string(value.Trim().Where(c => !char.IsWhiteSpace(c)).ToArray()).Replace(',', '.');
        if (v.EndsWith("MHz", StringComparison.OrdinalIgnoreCase)) return true;
        return double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out _);
    }
}
