using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using WotCompanion.Core;
using WotCompanion.Core.Bundling;

// wot-export bundle --app-id <id> [--account <nickname>] [--out ./bundle] [--cache ./.wgcache] [--no-icons] [--base-url <url>] [--sample]
// wot-export csv    --app-id <id> [--region eu|na|asia] [--out vehicles.csv] [--top-turret] [--tier n] [--delimiter ";"] [--language en] [--base-url <url>]
// The application ID can also come from the WG_APP_ID environment variable.

var command = args.Length > 0 && !args[0].StartsWith('-') ? args[0] : "csv";
var rest = args.Length > 0 && !args[0].StartsWith('-') ? args[1..] : args;

Options? options;
try
{
    options = Options.Parse(rest);
}
catch (Exception ex) when (ex is ArgumentException or FormatException)
{
    Console.Error.WriteLine(ex.Message);
    options = null;
}

if (options is null || command is not ("bundle" or "csv"))
{
    PrintUsage();
    return 1;
}

try
{
    var baseUrl = options.BaseUrl ?? WgApiClient.BaseUrlForRegion(options.Region);
    using var client = new WgApiClient(baseUrl, options.AppId, cacheDir: command == "bundle" ? options.CacheDir : null)
    {
        Log = m => Console.Error.WriteLine("  " + m)
    };
    var progress = new Progress<string>(m => Console.Error.WriteLine("  " + m));
    Console.Error.WriteLine($"Fetching from {baseUrl} ...");

    if (command == "bundle")
    {
        var builder = new BundleBuilder(client, new BundleOptions(options.Account, options.Language, options.Icons, options.Sample, progress));
        var bundle = await builder.BuildAsync(default);
        BundleWriter.Write(bundle, options.OutDir);
        Console.Error.WriteLine($"{bundle.Index.Tanks.Count} tanks, {bundle.Nations.Count} nations, account: {bundle.Account?.Nickname ?? "none"}");
        Console.Error.WriteLine($"{client.NetworkRequests} API requests ({(client.NetworkRequests == 0 ? "cache" : "network")})");
        Console.Error.WriteLine($"Wrote bundle to {Path.GetFullPath(options.OutDir)}");

        var problems = BundleValidator.Validate(bundle, builder.ApiTotal);
        foreach (var p in problems) Console.Error.WriteLine("  problem: " + p);
        return problems.Count == 0 ? 0 : 3;
    }

    var csvBundle = await new BundleBuilder(client, new BundleOptions(Nickname: null, options.Language, Icons: false)).BuildAsync(default);
    var rows = VehicleCsv.Rows(csvBundle, options.TopTurret, options.Tier);
    VehicleCsv.Write(options.OutPath, options.Delimiter, rows);
    Console.Error.WriteLine($"Wrote {rows.Count} vehicles to {Path.GetFullPath(options.OutPath)}");
    return 0;
}
catch (Exception ex) when (ex is WgApiException or HttpRequestException or ArgumentException)
{
    Console.Error.WriteLine($"Error: {ex.Message}");
    return 2;
}

static void PrintUsage() => Console.Error.WriteLine("""
    wot-export bundle --app-id <ID> [options]     Build the data bundle for the WoT Companion app
      --account <nick>      EU nickname for played tanks (or WG_ACCOUNT; none by default)
      --out <dir>           Output folder (default: ./bundle)
      --cache <dir>         Raw response cache; a rerun resumes from it (default: ./.wgcache)
      --no-icons            Skip tank icons
      --sample              Mark the bundle as sample data
      --base-url <url>      Override the API host (testing)

    wot-export csv --app-id <ID> [options]        Export view ranges to CSV (the spreadsheet workflow)
      --region eu|na|asia   API region (default: eu)
      --out <file>          Output CSV path (default: vehicles.csv)
      --top-turret          Use the top configuration instead of the stock one
      --tier <n>            Only export vehicles of this tier
      --delimiter <c>       CSV delimiter (default ","; use ";" for Excel with a comma decimal locale)
      --language <code>     Vehicle name language (default: en)

    The application ID can also be set with the WG_APP_ID environment variable.
    """);

sealed record Options(string AppId, string Region, string OutPath, string OutDir, string CacheDir, string Delimiter,
    string Language, string? BaseUrl, int? Tier, bool TopTurret, string? Account, bool Icons, bool Sample)
{
    public static Options? Parse(string[] args)
    {
        string? appId = Environment.GetEnvironmentVariable("WG_APP_ID");
        string region = "eu", outPath = "vehicles.csv", outDir = "bundle", cacheDir = ".wgcache", delimiter = ",", language = "en";
        string? baseUrl = null, account = Environment.GetEnvironmentVariable("WG_ACCOUNT");
        int? tier = null;
        bool topTurret = false, icons = true, sample = false;

        for (int i = 0; i < args.Length; i++)
        {
            string Next() => i + 1 < args.Length ? args[++i] : throw new ArgumentException($"Missing value for {args[i]}");
            switch (args[i])
            {
                case "--app-id": appId = Next(); break;
                case "--region": region = Next(); break;
                case "--out": outPath = outDir = Next(); break;
                case "--cache": cacheDir = Next(); break;
                case "--delimiter": delimiter = Next(); break;
                case "--language": language = Next(); break;
                case "--base-url": baseUrl = Next(); break;
                case "--account": account = Next(); break;
                case "--tier": tier = int.Parse(Next(), CultureInfo.InvariantCulture); break;
                case "--top-turret": topTurret = true; break;
                case "--no-icons": icons = false; break;
                case "--sample": sample = true; break;
                case "-h" or "--help": return null;
                default: throw new ArgumentException($"Unknown option: {args[i]}");
            }
        }

        if (string.IsNullOrWhiteSpace(appId))
            throw new ArgumentException("Missing application ID. Pass --app-id or set WG_APP_ID.");

        return new Options(appId, region, outPath, outDir, cacheDir, delimiter, language, baseUrl, tier, topTurret,
            string.IsNullOrWhiteSpace(account) ? null : account, icons, sample);
    }
}

record VehicleRecord(long TankId, string Name, string ShortName, string Nation, int Tier, string Type,
    bool IsPremium, string Turret, int? ViewRange, int? SignalRange);

static class VehicleCsv
{
    /// <summary>One row per tank; turret values from the top configuration when <paramref name="top"/> is set, else stock.</summary>
    public static List<VehicleRecord> Rows(Bundle bundle, bool top, int? tier)
    {
        var profiles = bundle.Nations.SelectMany(n => n.Tanks).ToDictionary(t => t.Key, t => top ? t.Value.Profiles.Top : t.Value.Profiles.Stock);
        int? Int(JsonNode? n) => n is JsonValue ? (int)TopConfigSelector.Num(n) : null;
        return bundle.Index.Tanks
            .Where(t => tier is null || t.Tier == tier)
            .OrderBy(t => t.Tier).ThenBy(t => t.Nation).ThenBy(t => t.Name)
            .Select(t =>
            {
                var p = profiles.GetValueOrDefault(t.Id.ToString());
                return new VehicleRecord(t.Id, t.Name, t.ShortName, t.Nation, t.Tier, t.Type, t.IsPremium,
                    p?["turret"]?["name"]?.GetValue<string>() ?? "", Int(p?["turret"]?["view_range"]), Int(p?["signal_range"]));
            })
            .ToList();
    }

    public static void Write(string path, string delimiter, IEnumerable<VehicleRecord> rows)
    {
        var sb = new StringBuilder();
        sb.AppendLine(string.Join(delimiter,
            "tank_id", "name", "short_name", "nation", "tier", "type", "premium", "turret", "view_range_m", "signal_range_m"));
        foreach (var r in rows)
        {
            sb.AppendLine(string.Join(delimiter,
                r.TankId.ToString(CultureInfo.InvariantCulture), Escape(r.Name, delimiter), Escape(r.ShortName, delimiter),
                r.Nation, r.Tier.ToString(CultureInfo.InvariantCulture), r.Type, r.IsPremium ? "1" : "0",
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
