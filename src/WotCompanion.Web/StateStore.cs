using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace WotCompanion.Web;

/// <summary>
/// Personal state as one JSON file: key → value. One user, small data (a few KB),
/// so the whole file is rewritten atomically on each change.
/// </summary>
public sealed partial class StateStore
{
    public const int MaxValueBytes = 256 * 1024;

    private readonly string _path;
    private readonly object _lock = new();
    private readonly Dictionary<string, JsonNode?> _values;

    public StateStore(string path)
    {
        _path = path;
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        _values = Load(path);
    }

    public Dictionary<string, JsonNode?> GetAll()
    {
        lock (_lock)
            return _values.ToDictionary(kv => kv.Key, kv => kv.Value?.DeepClone());
    }

    /// <summary>Sets a value; null removes the key.</summary>
    public void Set(string key, JsonNode? value)
    {
        if (!KeyPattern().IsMatch(key ?? ""))
            throw new ArgumentException("Keys are 1–100 characters: letters, digits, _ - : .");
        if (value is not null && value.ToJsonString().Length > MaxValueBytes)
            throw new ArgumentException($"Value is larger than {MaxValueBytes / 1024} KB.");

        lock (_lock)
        {
            if (value is null) _values.Remove(key!);
            else _values[key!] = value.DeepClone();
            var tmp = _path + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(_values));
            File.Move(tmp, _path, overwrite: true);
        }
    }

    private static Dictionary<string, JsonNode?> Load(string path)
    {
        if (!File.Exists(path)) return [];
        try
        {
            return JsonSerializer.Deserialize<Dictionary<string, JsonNode?>>(File.ReadAllText(path)) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    [GeneratedRegex(@"^[A-Za-z0-9_:\-.]{1,100}$")]
    private static partial Regex KeyPattern();
}
