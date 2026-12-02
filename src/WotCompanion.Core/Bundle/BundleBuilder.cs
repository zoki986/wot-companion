using System.Text.Json.Nodes;

namespace WotCompanion.Core.Bundling;

/// <summary>Builds the data bundle from the Wargaming API.</summary>
public sealed class BundleBuilder(WgApiClient api, BundleOptions options)
{
    public const int SchemaVersion = 1;

    /// <summary>The API's own vehicle count, for validation. Set by <see cref="BuildAsync"/>.</summary>
    public int ApiTotal { get; private set; }

    public async Task<Bundle> BuildAsync(CancellationToken ct)
    {
        var fetched = DateTime.UtcNow;
        var vehicles = await api.GetAllVehiclesAsync(options.Language, ct);
        ApiTotal = api.LastVehicleTotal ?? vehicles.Count;
        Report($"{vehicles.Count} vehicles listed");

        bool needTiers = vehicles.Any(v => v.ModulesTree is { } t && !TopConfigSelector.IsSingleConfig(t));
        var tiers = needTiers ? await api.GetModuleTiersAsync(ct) : [];

        var indexTanks = new List<IndexTank>();
        var nations = new SortedDictionary<string, Dictionary<string, NationTank>>(StringComparer.Ordinal);
        int done = 0;

        foreach (var v in vehicles.OrderBy(v => v.Nation).ThenBy(v => v.Tier).ThenBy(v => v.Name))
        {
            var (top, alts) = await ResolveTopAsync(v, tiers, ct);
            var nation = v.Nation ?? "unknown";
            if (!nations.TryGetValue(nation, out var tanks))
                nations[nation] = tanks = [];

            tanks[v.TankId.ToString()] = new NationTank(
                ModulesTree(v, tiers),
                new Profiles(Clone(v.DefaultProfileRaw), Clone(top)),
                alts,
                Extra: null);

            indexTanks.Add(new IndexTank(v.TankId, v.Tag ?? "", v.Name ?? "", v.ShortName ?? v.Name ?? "", nation, v.Tier, v.Type ?? "",
                v.IsPremium, v.IsGift, v.IsWheeled, v.PriceCredit, v.PriceGold,
                Keys(v.NextTanks), Keys(v.PricesXp), HasIcon: false, Head(top)));

            if (++done % 25 == 0) Report($"{done}/{vehicles.Count} tanks resolved");
        }

        var icons = options.Icons ? await IconsAsync(vehicles, ct) : [];
        indexTanks = indexTanks.Select(t => icons.ContainsKey(t.Id.ToString()) ? t with { HasIcon = true } : t).ToList();

        var account = options.Nickname is { Length: > 0 } nick ? await AccountAsync(nick, ct) : null;

        var manifest = new Manifest(SchemaVersion, "eu", options.Sample, DateTime.UtcNow,
            new ManifestSources(new ApiSource(fetched), GameFiles: null),
            indexTanks.Count, nations.Keys.ToList(), account is not null);

        return new Bundle(manifest,
            new IndexDoc(SchemaVersion, indexTanks),
            nations.Select(n => new NationDoc(SchemaVersion, n.Key, n.Value)).ToList(),
            account,
            new IconsDoc(SchemaVersion, icons));
    }

    /// <summary>Top profile and alternative guns. Falls back to the stock profile when nothing else is accepted.</summary>
    private async Task<(JsonObject? Top, List<AltGun> Alts)> ResolveTopAsync(VehicleInfo v, Dictionary<long, int> tiers, CancellationToken ct)
    {
        if (v.ModulesTree is not { Count: > 0 } tree || TopConfigSelector.IsSingleConfig(tree))
            return (v.DefaultProfileRaw, []);

        var topSet = TopConfigSelector.TopModules(tree, tiers);
        var accepted = new List<(ModuleSet Set, JsonObject Profile)>();
        foreach (var candidate in TopConfigSelector.GunCandidates(topSet, tree, tiers))
            if (await api.GetVehicleProfileAsync(v.TankId, candidate, ct) is { } profile)
                accepted.Add((candidate, profile));

        if (accepted.Count == 0)
        {
            Report($"no top profile accepted for {v.Name}; using stock");
            return (v.DefaultProfileRaw, []);
        }

        var best = TopConfigSelector.PickBest(accepted);
        var alts = accepted.Where(a => a.Set != best.Set)
            .Select(a => new AltGun(a.Set.GunId ?? 0, a.Profile["gun"]?["name"]?.GetValue<string>() ?? "",
                TopConfigSelector.GunTier(a.Profile), a.Profile))
            .ToList();
        return (best.Profile, alts);
    }

    private async Task<Dictionary<string, string>> IconsAsync(List<VehicleInfo> vehicles, CancellationToken ct)
    {
        var icons = new Dictionary<string, string>();
        foreach (var v in vehicles)
        {
            if (v.Images?.SmallIcon is not { Length: > 0 } url) continue;
            try
            {
                if (await api.GetBytesAsync(url, ct) is { Length: > 0 } bytes)
                    icons[v.TankId.ToString()] = "data:image/png;base64," + Convert.ToBase64String(bytes);
            }
            catch (HttpRequestException ex)
            {
                Report($"icon skipped for {v.Name}: {ex.Message}");
            }
        }
        Report($"{icons.Count} icons");
        return icons;
    }

    private async Task<AccountDoc?> AccountAsync(string nickname, CancellationToken ct)
    {
        var id = await api.FindAccountIdAsync(nickname, ct);
        if (id is not long accountId)
        {
            Report($"account '{nickname}' not found; building without account data");
            return null;
        }
        var tanks = await api.GetAccountTanksAsync(accountId, ct);
        if (tanks.Count == 0)
        {
            Report($"account '{nickname}' has no public tank data (hidden profile?); building without account data");
            return null;
        }
        Report($"account '{nickname}': {tanks.Count} played tanks");
        return new AccountDoc(SchemaVersion, nickname, accountId, DateTime.UtcNow,
            tanks.ToDictionary(t => t.TankId.ToString(), t => new AccountEntry(t.Battles, t.Wins, t.MarkOfMastery)));
    }

    private static Dictionary<string, BundleModule> ModulesTree(VehicleInfo v, Dictionary<long, int> tiers) =>
        (v.ModulesTree ?? []).ToDictionary(m => m.Key.ToString(), m => new BundleModule(
            m.Value.Name ?? "", m.Value.Type ?? "", tiers.TryGetValue(m.Key, out var t) ? t : null, m.Value.IsDefault,
            m.Value.PriceXp, m.Value.PriceCredit, m.Value.NextModules ?? [], m.Value.NextTanks ?? []));

    private static HeadStats Head(JsonObject? p)
    {
        var shell = p?["ammo"] is JsonArray a && a.Count > 0 ? a[0] : null;
        double? Avg(string key) => shell?[key] is JsonArray arr && arr.Count > 1 ? TopConfigSelector.Num(arr[1]) : null;
        int? Int(JsonNode? n) => n is JsonValue ? (int)TopConfigSelector.Num(n) : null;
        return new HeadStats(Int(p?["hp"]), Avg("damage"), Avg("penetration"), Int(p?["turret"]?["view_range"]));
    }

    private static Dictionary<string, int> Keys(Dictionary<long, int>? d) =>
        (d ?? []).ToDictionary(k => k.Key.ToString(), k => k.Value);

    private static JsonObject? Clone(JsonObject? o) => o?.DeepClone().AsObject();

    private void Report(string message) => options.Progress?.Report(message);
}
