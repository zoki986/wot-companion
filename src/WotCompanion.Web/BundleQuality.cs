using WotCompanion.Core.Bundling;

namespace WotCompanion.Web;

/// <summary>Decides whether a freshly built bundle may replace the one being served.</summary>
public static class BundleQuality
{
    /// <summary>Below this share of the API's tank count the bundle is held back.</summary>
    public const double MinTankShare = 0.98;
    /// <summary>Above this share of tanks without a stock profile the bundle is held back.</summary>
    public const double MaxMissingStockShare = 0.01;

    public static (bool Servable, IReadOnlyList<string> Problems) Check(Bundle b, int apiTotal)
    {
        var problems = BundleValidator.Validate(b, apiTotal);
        int tanks = b.Index.Tanks.Count;
        int missingStock = b.Nations.Sum(n => n.Tanks.Values.Count(t => t.Profiles.Stock is null));
        bool servable = tanks > 0 && tanks >= MinTankShare * apiTotal && missingStock <= MaxMissingStockShare * tanks;
        return (servable, problems);
    }
}
