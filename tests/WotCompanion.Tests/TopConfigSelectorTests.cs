using System.Text.Json.Nodes;
using WotCompanion.Core;
using static WotCompanion.Tests.TestKit;

namespace WotCompanion.Tests;

public static class TopConfigSelectorTests
{
    private static ModuleNode N(long id, string type, int? xp = null, bool isDefault = false) =>
        new() { ModuleId = id, Name = $"m{id}", Type = type, PriceXp = xp, IsDefault = isDefault };

    // Shaped like the fixture T-34: 2 turrets, 3 guns (tiers 4/5/6), 2 of each other type.
    private static readonly Dictionary<long, ModuleNode> T34Tree = new[]
    {
        N(110, "vehicleTurret", null, true), N(113, "vehicleTurret", 4500),
        N(111, "vehicleGun", null, true), N(112, "vehicleGun", 2300), N(114, "vehicleGun", 9400),
        N(115, "vehicleEngine", null, true), N(116, "vehicleEngine", 6600),
        N(117, "vehicleChassis", null, true), N(118, "vehicleChassis", 3400),
        N(119, "vehicleRadio", null, true), N(120, "vehicleRadio", 3500),
    }.ToDictionary(n => n.ModuleId);

    private static readonly Dictionary<long, int> T34Tiers = new()
    {
        [110] = 4, [113] = 5, [111] = 4, [112] = 5, [114] = 6, [115] = 5, [116] = 6, [117] = 5, [118] = 6, [119] = 5, [120] = 6
    };

    private static JsonObject Profile(int gunTier, int avgDamage, int avgPen) => new()
    {
        ["gun"] = new JsonObject { ["tier"] = gunTier },
        ["ammo"] = new JsonArray(new JsonObject
        {
            ["damage"] = new JsonArray(avgDamage * 3 / 4, avgDamage, avgDamage * 5 / 4),
            ["penetration"] = new JsonArray(avgPen * 3 / 4, avgPen, avgPen * 5 / 4)
        })
    };

    public static void Register()
    {
        Test("TopModules_Picks_Highest_Tier_Per_Type", () =>
        {
            var top = TopConfigSelector.TopModules(T34Tree, T34Tiers);
            Equal(new ModuleSet(113, 114, 116, 118, 120), top);
            return Task.CompletedTask;
        });

        Test("TopModules_Tie_On_Tier_Prefers_Higher_PriceXp", () =>
        {
            var tree = new Dictionary<long, ModuleNode>(T34Tree) { [121] = N(121, "vehicleEngine", 9000) };
            var tiers = new Dictionary<long, int>(T34Tiers) { [121] = 6 };
            Equal(121L, TopConfigSelector.TopModules(tree, tiers).EngineId);
            return Task.CompletedTask;
        });

        Test("TopModules_Single_Config_Equals_Defaults", () =>
        {
            var tree = new[] { N(1, "vehicleTurret", null, true), N(2, "vehicleGun", null, true), N(3, "vehicleEngine", null, true),
                               N(4, "vehicleChassis", null, true), N(5, "vehicleRadio", null, true) }.ToDictionary(n => n.ModuleId);
            var tiers = tree.Keys.ToDictionary(k => k, _ => 3);
            Equal(new ModuleSet(1, 2, 3, 4, 5), TopConfigSelector.TopModules(tree, tiers));
            True(TopConfigSelector.IsSingleConfig(tree), "single config detected");
            True(!TopConfigSelector.IsSingleConfig(T34Tree), "T-34 is not single config");
            return Task.CompletedTask;
        });

        Test("TopModules_Missing_Tier_Treated_As_Zero", () =>
        {
            var tiers = new Dictionary<long, int>(T34Tiers);
            tiers.Remove(114);
            Equal(112L, TopConfigSelector.TopModules(T34Tree, tiers).GunId);
            return Task.CompletedTask;
        });

        Test("GunCandidates_Ordered_By_Tier_Desc_Includes_One_Tier_Below", () =>
        {
            var top = TopConfigSelector.TopModules(T34Tree, T34Tiers);
            var guns = TopConfigSelector.GunCandidates(top, T34Tree, T34Tiers).Select(c => c.GunId).ToList();
            Equal("114,112", string.Join(",", guns));
            var turrets = TopConfigSelector.GunCandidates(top, T34Tree, T34Tiers).Select(c => c.TurretId).Distinct().Single();
            Equal<long?>(113, turrets);
            return Task.CompletedTask;
        });

        Test("PickBest_Prefers_Tier_Then_AvgDamageTimesAvgPen", () =>
        {
            var s85 = new ModuleSet(1, 134, 3, 4, 5);
            var s122 = new ModuleSet(1, 135, 3, 4, 5);
            var low = new ModuleSet(1, 132, 3, 4, 5);
            var best = TopConfigSelector.PickBest([(s85, Profile(7, 160, 144)), (s122, Profile(7, 370, 175)), (low, Profile(6, 400, 300))]);
            Equal(s122, best.Set);
            return Task.CompletedTask;
        });
    }
}
