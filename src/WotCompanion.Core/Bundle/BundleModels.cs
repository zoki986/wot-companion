using System.Text.Json.Nodes;

namespace WotCompanion.Core.Bundling;

// The JSON contract between the data tool and the artifact app. Serialized camelCase;
// profile objects are the API's raw snake_case JSON. Every document has SchemaVersion = 1.

public sealed record Bundle(Manifest Manifest, IndexDoc Index, List<NationDoc> Nations, AccountDoc? Account, IconsDoc Icons);

public sealed record Manifest(int SchemaVersion, string Region, bool Sample, DateTime GeneratedUtc,
    ManifestSources Sources, int TankCount, List<string> Nations, bool HasAccount);

public sealed record ManifestSources(ApiSource Api, JsonObject? GameFiles);

public sealed record ApiSource(DateTime FetchedUtc);

public sealed record IndexDoc(int SchemaVersion, List<IndexTank> Tanks);

public sealed record IndexTank(long Id, string Tag, string Name, string ShortName, string Nation, int Tier, string Type,
    bool IsPremium, bool IsGift, bool IsWheeled, long? PriceCredit, long? PriceGold,
    Dictionary<string, int> NextTanks, Dictionary<string, int> PricesXp, bool HasIcon, HeadStats Head);

/// <summary>Top-configuration headline numbers for lists. Alpha and Pen are the first shell's averages.</summary>
public sealed record HeadStats(int? Hp, double? Alpha, double? Pen, int? ViewRange);

public sealed record NationDoc(int SchemaVersion, string Nation, Dictionary<string, NationTank> Tanks);

public sealed record NationTank(Dictionary<string, BundleModule> ModulesTree, Profiles Profiles, List<AltGun> AltGuns, JsonObject? Extra);

public sealed record BundleModule(string Name, string Type, int? Tier, bool IsDefault, int? PriceXp, int? PriceCredit,
    List<long> NextModules, List<long> NextTanks);

public sealed record Profiles(JsonObject? Stock, JsonObject? Top);

public sealed record AltGun(long GunId, string Name, int Tier, JsonObject Profile);

public sealed record AccountDoc(int SchemaVersion, string Nickname, long AccountId, DateTime FetchedUtc, Dictionary<string, AccountEntry> Tanks);

public sealed record AccountEntry(int Battles, int Wins, int MarkOfMastery);

public sealed record IconsDoc(int SchemaVersion, Dictionary<string, string> Icons);

public sealed record BundleOptions(string? Nickname, string Language = "en", bool Icons = true, bool Sample = false,
    IProgress<string>? Progress = null);
