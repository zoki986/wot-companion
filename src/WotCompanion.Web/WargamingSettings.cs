namespace WotCompanion.Web;

/// <summary>"Wargaming" section of appsettings.json. WG_APP_ID overrides ApplicationId.</summary>
public sealed class WargamingSettings
{
    public string ApplicationId { get; set; } = "";
    public string Region { get; set; } = "eu";
    /// <summary>EU nickname for played-tank data; empty = none. WG_ACCOUNT overrides it.</summary>
    public string Account { get; set; } = "";
    public string Language { get; set; } = "en";
    public string? BaseUrl { get; set; }
    /// <summary>Where refreshed bundles are written and served from (/data).</summary>
    public string DataDir { get; set; } = "App_Data/bundle";
    /// <summary>Raw API response cache; lets an interrupted refresh resume.</summary>
    public string CacheDir { get; set; } = "App_Data/wgcache";
    /// <summary>Personal state (favourites, compare list, camo values).</summary>
    public string StateFile { get; set; } = "App_Data/state.json";
    public bool Icons { get; set; } = true;
}
