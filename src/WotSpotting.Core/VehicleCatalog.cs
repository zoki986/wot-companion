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
            var turret = v.DefaultProfile?.Turret;
            string? turretName = turret?.Name;
            int? viewRange = turret?.ViewRange;

            if (topTurret && v.Turrets is { Count: > 1 })
            {
                foreach (var turretId in v.Turrets)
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
                v.Type ?? "", v.IsPremium, turretName ?? "", viewRange, v.DefaultProfile?.SignalRange));
        }

        return result;
    }
}
