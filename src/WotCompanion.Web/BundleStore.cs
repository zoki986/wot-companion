using System.Text.Json;
using System.Text.RegularExpressions;

namespace WotCompanion.Web;

/// <summary>
/// Refreshed bundles live in dated folders under DataDir; current.txt names the one being served.
/// Switching is a rewrite of current.txt, never a folder rename (which fails on Windows while a file is open).
/// </summary>
public sealed partial class BundleStore(string dataDir)
{
    private const string Pointer = "current.txt";
    private static readonly string[] LegacyFiles = ["manifest.json", "index.json", "icons.json", "account.json"];
    private readonly object _lock = new();
    private (DateTime Stamp, string? Dir, DateTime? Generated) _cached = (DateTime.MinValue, null, null);

    public string DataDir { get; } = Path.GetFullPath(dataDir);

    /// <summary>The folder being served, or null when there is no complete refreshed bundle.</summary>
    public string? CurrentDir => Read().Dir;
    public bool HasBundle => CurrentDir is not null;
    /// <summary>generatedUtc from the served bundle's manifest.</summary>
    public DateTime? GeneratedUtc => Read().Generated;

    public string NewVersionDir(DateTime nowUtc)
    {
        var name = nowUtc.ToString("yyyyMMdd-HHmmss");
        var path = Path.Combine(DataDir, name);
        for (int i = 2; Directory.Exists(path); i++) path = Path.Combine(DataDir, $"{name}-{i}");
        return Directory.CreateDirectory(path).FullName;
    }

    /// <summary>Serves <paramref name="versionDir"/> from now on; removes older versions except the previous one.</summary>
    public void Publish(string versionDir)
    {
        var previous = CurrentDir;
        var pointer = Path.Combine(DataDir, Pointer);
        File.WriteAllText(pointer + ".tmp", Path.GetFileName(versionDir));
        lock (_lock)
        {
            // Under the lock: a reader never sees the pointer between its replacement and the cache reset.
            File.Move(pointer + ".tmp", pointer, overwrite: true);
            _cached = (DateTime.MinValue, null, null);
        }

        var keep = new[] { Path.GetFullPath(versionDir), previous }.OfType<string>().ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var dir in Directory.GetDirectories(DataDir).Where(d => VersionName().IsMatch(Path.GetFileName(d)) && !keep.Contains(d)))
            TryDelete(() => Directory.Delete(dir, recursive: true));
        // A flat bundle written by older versions of the host is never served again.
        foreach (var f in LegacyFiles) TryDelete(() => File.Delete(Path.Combine(DataDir, f)));
        TryDelete(() => { if (Directory.Exists(Path.Combine(DataDir, "nations"))) Directory.Delete(Path.Combine(DataDir, "nations"), true); });
    }

    private (DateTime Stamp, string? Dir, DateTime? Generated) Read()
    {
        var pointer = Path.Combine(DataDir, Pointer);
        var stamp = File.Exists(pointer) ? File.GetLastWriteTimeUtc(pointer) : DateTime.MinValue;
        lock (_lock)
        {
            if (stamp == _cached.Stamp && stamp != DateTime.MinValue) return _cached;
            string? dir = null;
            DateTime? generated = null;
            try
            {
                var name = stamp == DateTime.MinValue ? "" : File.ReadAllText(pointer).Trim();
                var candidate = Path.GetFullPath(Path.Combine(DataDir, name));
                if (name.Length > 0 && VersionName().IsMatch(name) && File.Exists(Path.Combine(candidate, "manifest.json")))
                {
                    dir = candidate;
                    using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(candidate, "manifest.json")));
                    if (doc.RootElement.TryGetProperty("generatedUtc", out var g) && g.TryGetDateTime(out var when))
                        generated = when.ToUniversalTime();
                }
            }
            catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException) { }
            _cached = (stamp, dir, generated);
            return _cached;
        }
    }

    private static void TryDelete(Action delete)
    {
        try { delete(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* in use; next publish retries */ }
    }

    [GeneratedRegex(@"^\d{8}-\d{6}(-\d+)?$")]
    private static partial Regex VersionName();
}
