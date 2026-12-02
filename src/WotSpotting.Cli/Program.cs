using System.Globalization;
using System.Text;
using WotSpotting.Core;

// Usage:
//   wot-export --app-id <ID> [--region eu|na|asia] [--out vehicles.csv] [--top-turret]
//              [--tier 8] [--delimiter ";"] [--language en] [--base-url <url>]
// The application ID can also come from the WG_APP_ID environment variable.

Options? options;
try
{
    options = ParseArgs(args);
}
catch (Exception ex) when (ex is ArgumentException or FormatException)
{
    Console.Error.WriteLine(ex.Message);
    options = null;
}

if (options is null)
{
    PrintUsage();
    return 1;
}

try
{
    var baseUrl = options.BaseUrl ?? WgApiClient.BaseUrlForRegion(options.Region);
    using var client = new WgApiClient(baseUrl, options.AppId) { Log = m => Console.Error.WriteLine("  " + m) };

    Console.Error.WriteLine($"Fetching vehicles from {baseUrl} ...");
    var rows = await new VehicleCatalog(client).LoadAsync(options.TopTurret, options.Tier, options.Language);

    VehicleCsv.Write(options.OutPath, options.Delimiter, rows);
    Console.Error.WriteLine($"Wrote {rows.Count} vehicles to {Path.GetFullPath(options.OutPath)}");
    return 0;
}
catch (Exception ex) when (ex is WgApiException or HttpRequestException or ArgumentException)
{
    Console.Error.WriteLine($"Error: {ex.Message}");
    return 2;
}

static Options? ParseArgs(string[] args)
{
    string? appId = Environment.GetEnvironmentVariable("WG_APP_ID");
    string region = "eu", outPath = "vehicles.csv", delimiter = ",", language = "en";
    string? baseUrl = null;
    int? tier = null;
    bool topTurret = false;

    for (int i = 0; i < args.Length; i++)
    {
        string Next() => i + 1 < args.Length ? args[++i] : throw new ArgumentException($"Missing value for {args[i]}");
        switch (args[i])
        {
            case "--app-id": appId = Next(); break;
            case "--region": region = Next(); break;
            case "--out": outPath = Next(); break;
            case "--delimiter": delimiter = Next(); break;
            case "--language": language = Next(); break;
            case "--base-url": baseUrl = Next(); break;
            case "--tier": tier = int.Parse(Next(), CultureInfo.InvariantCulture); break;
            case "--top-turret": topTurret = true; break;
            case "-h" or "--help": return null;
            default: Console.Error.WriteLine($"Unknown option: {args[i]}"); return null;
        }
    }

    if (string.IsNullOrWhiteSpace(appId))
    {
        Console.Error.WriteLine("Missing application ID. Pass --app-id or set WG_APP_ID.");
        return null;
    }

    return new Options(appId, region, outPath, delimiter, language, baseUrl, tier, topTurret);
}

static void PrintUsage() => Console.Error.WriteLine("""
    wot-export --app-id <ID> [options]

      --region eu|na|asia   API region (default: eu)
      --out <file>          Output CSV path (default: vehicles.csv)
      --top-turret          Use the best view range across all turrets, not just the stock one
                            (one extra request per turret, roughly 2-4 minutes for all tanks)
      --tier <n>            Only export vehicles of this tier
      --delimiter <c>       CSV delimiter (default ","; use ";" for Excel with a comma decimal locale)
      --language <code>     Vehicle name language (default: en)
      --base-url <url>      Override API host (for testing)

    The application ID can also be set with the WG_APP_ID environment variable.
    """);

record Options(string AppId, string Region, string OutPath, string Delimiter, string Language,
    string? BaseUrl, int? Tier, bool TopTurret);

static class VehicleCsv
{
    public static void Write(string path, string delimiter, IEnumerable<VehicleRecord> rows)
    {
        var sb = new StringBuilder();
        sb.AppendLine(string.Join(delimiter,
            "tank_id", "name", "short_name", "nation", "tier", "type", "premium", "turret", "view_range_m", "signal_range_m"));

        foreach (var r in rows)
        {
            sb.AppendLine(string.Join(delimiter,
                r.TankId.ToString(CultureInfo.InvariantCulture),
                Escape(r.Name, delimiter),
                Escape(r.ShortName, delimiter),
                r.Nation,
                r.Tier.ToString(CultureInfo.InvariantCulture),
                r.Type,
                r.IsPremium ? "1" : "0",
                Escape(r.Turret, delimiter),
                r.ViewRange?.ToString(CultureInfo.InvariantCulture) ?? "",
                r.SignalRange?.ToString(CultureInfo.InvariantCulture) ?? ""));
        }

        // UTF-8 with BOM so Excel shows names with diacritics correctly.
        File.WriteAllText(path, sb.ToString(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
    }

    private static string Escape(string value, string delimiter) =>
        value.Contains(delimiter) || value.Contains('"') || value.Contains('\n')
            ? "\"" + value.Replace("\"", "\"\"") + "\""
            : value;
}
