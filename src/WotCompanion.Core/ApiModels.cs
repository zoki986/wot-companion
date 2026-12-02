using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace WotCompanion.Core;

public sealed class WgApiException(string message) : Exception(message);

public sealed class ApiResponse<T>
{
    public string? Status { get; set; }
    public ApiMeta? Meta { get; set; }
    public T? Data { get; set; }
    public ApiError? Error { get; set; }
}

public sealed class ApiMeta
{
    public int Count { get; set; }
    [JsonPropertyName("page_total")] public int? PageTotal { get; set; }
    public int? Total { get; set; }
    public int? Page { get; set; }
}

public sealed class ApiError
{
    public int Code { get; set; }
    public string? Message { get; set; }
    public string? Field { get; set; }
    public string? Value { get; set; }
}

/// <summary>A vehicle from /wot/encyclopedia/vehicles/.</summary>
public sealed class VehicleInfo
{
    [JsonPropertyName("tank_id")] public long TankId { get; set; }
    public string? Tag { get; set; }
    public string? Name { get; set; }
    [JsonPropertyName("short_name")] public string? ShortName { get; set; }
    public string? Nation { get; set; }
    public int Tier { get; set; }
    public string? Type { get; set; }
    [JsonPropertyName("is_premium")] public bool IsPremium { get; set; }
    [JsonPropertyName("is_gift")] public bool IsGift { get; set; }
    [JsonPropertyName("is_wheeled")] public bool IsWheeled { get; set; }
    [JsonPropertyName("price_credit")] public long? PriceCredit { get; set; }
    [JsonPropertyName("price_gold")] public long? PriceGold { get; set; }

    /// <summary>Tanks this one leads to → XP needed to research each.</summary>
    [JsonPropertyName("next_tanks")] public Dictionary<long, int>? NextTanks { get; set; }

    /// <summary>Parent tank → XP needed to research this tank from it.</summary>
    [JsonPropertyName("prices_xp")] public Dictionary<long, int>? PricesXp { get; set; }

    [JsonPropertyName("modules_tree")] public Dictionary<long, ModuleNode>? ModulesTree { get; set; }
    public VehicleImages? Images { get; set; }

    /// <summary>The stock configuration, untouched, as the API returned it.</summary>
    [JsonPropertyName("default_profile")] public JsonObject? DefaultProfileRaw { get; set; }
}

public sealed class ModuleNode
{
    [JsonPropertyName("module_id")] public long ModuleId { get; set; }
    public string? Name { get; set; }
    public string? Type { get; set; }
    [JsonPropertyName("is_default")] public bool IsDefault { get; set; }
    [JsonPropertyName("price_xp")] public int? PriceXp { get; set; }
    [JsonPropertyName("price_credit")] public int? PriceCredit { get; set; }
    [JsonPropertyName("next_modules")] public List<long>? NextModules { get; set; }
    [JsonPropertyName("next_tanks")] public List<long>? NextTanks { get; set; }
}

public sealed class VehicleImages
{
    [JsonPropertyName("small_icon")] public string? SmallIcon { get; set; }
    [JsonPropertyName("contour_icon")] public string? ContourIcon { get; set; }
    [JsonPropertyName("big_icon")] public string? BigIcon { get; set; }
}

/// <summary>One module of each type; null means "the API's default for this tank".</summary>
public sealed record ModuleSet(long? TurretId, long? GunId, long? EngineId, long? SuspensionId, long? RadioId);

public sealed record AccountTank(long TankId, int Battles, int Wins, int MarkOfMastery);

internal sealed class ModuleTierDto
{
    [JsonPropertyName("module_id")] public long ModuleId { get; set; }
    public int Tier { get; set; }
}

internal sealed class AccountListDto
{
    public string? Nickname { get; set; }
    [JsonPropertyName("account_id")] public long AccountId { get; set; }
}

internal sealed class AccountTankDto
{
    [JsonPropertyName("tank_id")] public long TankId { get; set; }
    public AccountTankStats? Statistics { get; set; }
    [JsonPropertyName("mark_of_mastery")] public int MarkOfMastery { get; set; }
}

internal sealed class AccountTankStats
{
    public int Battles { get; set; }
    public int Wins { get; set; }
}

// Kept for the CSV command until it moves onto the bundle builder.
public sealed class VehicleProfile
{
    public TurretInfo? Turret { get; set; }
    [JsonPropertyName("signal_range")] public int? SignalRange { get; set; }
}

public sealed class TurretInfo
{
    public string? Name { get; set; }
    [JsonPropertyName("view_range")] public int? ViewRange { get; set; }
}
