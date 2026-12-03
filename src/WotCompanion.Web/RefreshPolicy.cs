using System.Text.Json;
using System.Text.Json.Serialization;

namespace WotCompanion.Web;

public enum RunOutcome { Running, Ok, Failed, Held }

/// <summary>The last refresh run. Attempts counts consecutive starts without an Ok.</summary>
public sealed record RunRecord(DateTime StartedUtc, DateTime? EndedUtc, RunOutcome Outcome, int Attempts);

/// <summary>Keeps the last run on disk so the rules below survive F1 sleeps and recycles.</summary>
public sealed class RunRecordStore(string path)
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    public RunRecord? Load()
    {
        try
        {
            return File.Exists(path) ? JsonSerializer.Deserialize<RunRecord>(File.ReadAllText(path), Options) : null;
        }
        catch (Exception ex) when (ex is JsonException or IOException)
        {
            return null;
        }
    }

    public void Save(RunRecord r)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(r, Options));
        File.Move(tmp, path, overwrite: true);
    }
}

/// <summary>When the host rebuilds tank data by itself. All thresholds live here.</summary>
public static class RefreshPolicy
{
    public static readonly TimeSpan DataMaxAge = TimeSpan.FromHours(24);
    public static readonly TimeSpan Backoff = TimeSpan.FromHours(6);
    public const int MaxAttempts = 3;
    public static readonly TimeSpan CheckInterval = TimeSpan.FromHours(1);

    public static bool ShouldStart(DateTime nowUtc, bool configured, bool running, DateTime? dataGeneratedUtc, RunRecord? last)
    {
        if (!configured || running) return false;
        if (dataGeneratedUtc is DateTime data && nowUtc - data < DataMaxAge) return false;
        if (last is null) return true;
        bool troubled = last.Outcome is RunOutcome.Failed or RunOutcome.Held
                        || (last.Attempts >= MaxAttempts && last.Outcome != RunOutcome.Ok);
        return !troubled || nowUtc - (last.EndedUtc ?? last.StartedUtc) >= Backoff;
    }

    public static RunRecord Begin(RunRecord? last, DateTime nowUtc) =>
        new(nowUtc, null, RunOutcome.Running, last is { Outcome: not RunOutcome.Ok } ? last.Attempts + 1 : 1);

    public static RunRecord End(RunRecord current, DateTime nowUtc, RunOutcome outcome) =>
        current with { EndedUtc = nowUtc, Outcome = outcome, Attempts = outcome == RunOutcome.Ok ? 0 : current.Attempts };
}
