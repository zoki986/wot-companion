using System.Text.Json.Nodes;

namespace WotCompanion.Core;

/// <summary>Chooses a tank's top (fully researched) configuration from its modules tree.</summary>
public static class TopConfigSelector
{
    private const string Turret = "vehicleTurret", Gun = "vehicleGun", Engine = "vehicleEngine",
        Chassis = "vehicleChassis", Radio = "vehicleRadio";

    /// <summary>Highest-tier module of each type; ties go to the higher research XP. Unknown tier counts as 0.</summary>
    public static ModuleSet TopModules(IReadOnlyDictionary<long, ModuleNode> tree, IReadOnlyDictionary<long, int> tiers)
    {
        long? Best(string type) => tree.Values
            .Where(m => m.Type == type)
            .OrderByDescending(m => tiers.GetValueOrDefault(m.ModuleId))
            .ThenByDescending(m => m.PriceXp ?? 0)
            .Select(m => (long?)m.ModuleId)
            .FirstOrDefault();

        return new ModuleSet(Best(Turret), Best(Gun), Best(Engine), Best(Chassis), Best(Radio));
    }

    /// <summary>True when the tank has exactly one module of every type (top = stock).</summary>
    public static bool IsSingleConfig(IReadOnlyDictionary<long, ModuleNode> tree) =>
        tree.Values.GroupBy(m => m.Type).All(g => g.Count() <= 1);

    /// <summary>
    /// The top set once per gun worth trying, guns ordered by tier (desc) then research XP (desc).
    /// Includes guns one tier below the top gun, which may be the only ones that fit the top turret.
    /// </summary>
    public static IReadOnlyList<ModuleSet> GunCandidates(ModuleSet top, IReadOnlyDictionary<long, ModuleNode> tree,
        IReadOnlyDictionary<long, int> tiers)
    {
        int topTier = top.GunId is long g ? tiers.GetValueOrDefault(g) : 0;
        return tree.Values
            .Where(m => m.Type == Gun && tiers.GetValueOrDefault(m.ModuleId) >= topTier - 1)
            .OrderByDescending(m => tiers.GetValueOrDefault(m.ModuleId))
            .ThenByDescending(m => m.PriceXp ?? 0)
            .Select(m => top with { GunId = m.ModuleId })
            .ToList();
    }

    /// <summary>Best accepted configuration: highest gun tier, then highest average damage × average penetration of the first shell.</summary>
    public static (ModuleSet Set, JsonObject Profile) PickBest(IEnumerable<(ModuleSet Set, JsonObject Profile)> accepted) =>
        accepted.OrderByDescending(a => GunTier(a.Profile)).ThenByDescending(a => DamageTimesPen(a.Profile)).First();

    public static int GunTier(JsonObject profile) => (int)Num(profile["gun"]?["tier"]);

    /// <summary>Any JSON number (int or double, parsed or constructed) as double; 0 when missing.</summary>
    public static double Num(JsonNode? node) =>
        node is JsonValue v && double.TryParse(v.ToJsonString(), System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture, out var d) ? d : 0;

    /// <summary>ammo[0] average damage × average penetration; the API's arrays are [min, average, max].</summary>
    public static double DamageTimesPen(JsonObject profile)
    {
        var shell = profile["ammo"]?.AsArray().FirstOrDefault();
        double Avg(string key) => shell?[key] is JsonArray a && a.Count > 1 ? Num(a[1]) : 0;
        return Avg("damage") * Avg("penetration");
    }
}
