using System.Text.Encodings.Web;
using System.Text.Json;

namespace WotCompanion.Core.Bundling;

public static class BundleValidator
{
    /// <summary>Problems found in the bundle; empty means valid.</summary>
    public static IReadOnlyList<string> Validate(Bundle b, int apiTotal)
    {
        var problems = new List<string>();
        if (b.Index.Tanks.Count != apiTotal)
            problems.Add($"tank count {b.Index.Tanks.Count} differs from the API total {apiTotal}");

        var ids = b.Index.Tanks.Select(t => t.Id.ToString()).ToHashSet();
        foreach (var t in b.Index.Tanks)
            foreach (var other in t.NextTanks.Keys.Concat(t.PricesXp.Keys).Where(id => !ids.Contains(id)))
                problems.Add($"{t.Name} ({t.Id}) links to unknown tank {other}");

        foreach (var (nation, tank) in b.Nations.SelectMany(n => n.Tanks.Select(t => (n.Nation, t))))
            if (tank.Value.Profiles.Stock is null)
                problems.Add($"{nation}/{tank.Key} has no stock profile");

        return problems;
    }
}

public static class BundleWriter
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = false,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    /// <summary>Writes the bundle's files to <paramref name="outDir"/> and removes files from an older bundle that no longer belong.</summary>
    public static void Write(Bundle b, string outDir)
    {
        var nationsDir = Path.Combine(outDir, "nations");
        Directory.CreateDirectory(nationsDir);

        Save(Path.Combine(outDir, "manifest.json"), b.Manifest);
        Save(Path.Combine(outDir, "index.json"), b.Index);
        Save(Path.Combine(outDir, "icons.json"), b.Icons);
        foreach (var n in b.Nations)
            Save(Path.Combine(nationsDir, n.Nation + ".json"), n);

        var accountPath = Path.Combine(outDir, "account.json");
        if (b.Account is not null) Save(accountPath, b.Account);
        else if (File.Exists(accountPath)) File.Delete(accountPath);

        var keep = b.Nations.Select(n => n.Nation + ".json").ToHashSet();
        foreach (var stale in Directory.GetFiles(nationsDir, "*.json").Where(f => !keep.Contains(Path.GetFileName(f))))
            File.Delete(stale);
    }

    private static void Save<T>(string path, T value)
    {
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(value, Options));
        File.Move(tmp, path, overwrite: true);
    }
}
