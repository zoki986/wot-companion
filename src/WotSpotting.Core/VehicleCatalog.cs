using System.Text.Json;

namespace WotSpotting.Core;

/// <summary>A vehicle with the data the spotting calculator needs.</summary>
public sealed record VehicleRecord(
    long TankId,
    string Name,
    string ShortName,
    string Nation,
    int Tier,
    string Type,
    bool IsPremium,
    string Turret,
    int? ViewRange,
    int? SignalRange);

/// <summary>Loads the Tankopedia and resolves each vehicle's view range.</summary>
public sealed class VehicleCatalog(WgApiClient client)
{
    private static readonly JsonSerializerOptions JsonOpts = new() { PropertyNameCaseInsensitive = true };

    /// <param name="topTurret">
    /// When true, checks every turret and keeps the best view range (one extra request per turret).
    /// When false, uses the stock (default profile) turret.
    /// </param>
    public async Task<List<VehicleRecord>> LoadAsync(
        bool topTurret, int? tier = null, string language = "en", CancellationToken ct = default)
    {
        var vehicles = await client.GetAllVehiclesAsync(language, ct);
        if (tier is int t)
            vehicles = vehicles.Where(v => v.Tier == t).ToList();

        var result = new List<VehicleRecord>(vehicles.Count);
        foreach (var v in vehicles.OrderBy(v => v.Tier).ThenBy(v => v.Nation).ThenBy(v => v.Name))
        {
            var turret = v.DefaultProfileRaw?["turret"]?.Deserialize<TurretInfo>(JsonOpts);
            string? turretName = turret?.Name;
            int? viewRange = turret?.ViewRange;

            var turrets = v.ModulesTree?.Values.Where(m => m.Type == "vehicleTurret").Select(m => m.ModuleId).ToList();
            if (topTurret && turrets is { Count: > 1 })
            {
                foreach (var turretId in turrets)
                {
                    var candidate = await client.GetTurretAsync(v.TankId, turretId, ct);
                    if (candidate?.ViewRange is int vr && (viewRange is null || vr > viewRange))
                    {
                        viewRange = vr;
                        turretName = candidate.Name;
                    }
                }
            }

            result.Add(new VehicleRecord(v.TankId, v.Name ?? "", v.ShortName ?? "", v.Nation ?? "", v.Tier,
                v.Type ?? "", v.IsPremium, turretName ?? "", viewRange, v.DefaultProfileRaw?["signal_range"]?.GetValue<int?>()));
        }

        return result;
    }
}
