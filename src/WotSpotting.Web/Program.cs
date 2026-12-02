using System.Text.Json;
using WotSpotting.Core;

var builder = WebApplication.CreateBuilder(args);

// WG_APP_ID env var is accepted as a shortcut for Wargaming:ApplicationId.
var settings = builder.Configuration.GetSection("Wargaming").Get<WargamingSettings>() ?? new WargamingSettings();
if (string.IsNullOrWhiteSpace(settings.ApplicationId))
    settings.ApplicationId = Environment.GetEnvironmentVariable("WG_APP_ID") ?? "";

builder.Services.AddSingleton(settings);
builder.Services.AddSingleton<VehicleStore>();

var app = builder.Build();

app.UseDefaultFiles();
app.UseStaticFiles();

app.MapGet("/api/status", (VehicleStore store, WargamingSettings s) => Results.Ok(new
{
    configured = !string.IsNullOrWhiteSpace(s.ApplicationId),
    region = s.Region,
    store.UpdatedUtc,
    store.TopTurret,
    count = store.Vehicles.Count,
    refreshing = store.IsRefreshing
}));

app.MapGet("/api/vehicles", (VehicleStore store) => Results.Ok(new
{
    store.UpdatedUtc,
    store.TopTurret,
    vehicles = store.Vehicles
}));

app.MapPost("/api/vehicles/refresh", async (bool? topTurret, VehicleStore store, WargamingSettings s, CancellationToken ct) =>
{
    if (string.IsNullOrWhiteSpace(s.ApplicationId))
        return Results.Problem("No application ID configured. Set Wargaming:ApplicationId in appsettings.json or the WG_APP_ID environment variable.",
            statusCode: 400);

    try
    {
        var count = await store.RefreshAsync(topTurret ?? false, ct);
        return Results.Ok(new { count, store.UpdatedUtc, store.TopTurret });
    }
    catch (InvalidOperationException ex)
    {
        return Results.Problem(ex.Message, statusCode: 409);
    }
    catch (Exception ex) when (ex is WgApiException or HttpRequestException)
    {
        return Results.Problem($"Wargaming API error: {ex.Message}", statusCode: 502);
    }
});

app.Logger.LogInformation("Spotting calculator: open {Urls}", string.Join(", ", app.Urls.DefaultIfEmpty(builder.Configuration["Urls"] ?? "")));
app.Run();

public sealed class WargamingSettings
{
    public string ApplicationId { get; set; } = "";
    public string Region { get; set; } = "eu";
    public string Language { get; set; } = "en";
    public string? BaseUrl { get; set; }
    public string CacheFile { get; set; } = "vehicles-cache.json";
}

/// <summary>Holds the vehicle list in memory and persists it to a JSON file so restarts need no API calls.</summary>
public sealed class VehicleStore
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web) { WriteIndented = false };

    private readonly WargamingSettings _settings;
    private readonly ILogger<VehicleStore> _logger;
    private readonly SemaphoreSlim _refreshLock = new(1, 1);
    private readonly string _cachePath;

    public IReadOnlyList<VehicleRecord> Vehicles { get; private set; } = [];
    public DateTime? UpdatedUtc { get; private set; }
    public bool TopTurret { get; private set; }
    public bool IsRefreshing => _refreshLock.CurrentCount == 0;

    public VehicleStore(WargamingSettings settings, IWebHostEnvironment env, ILogger<VehicleStore> logger)
    {
        _settings = settings;
        _logger = logger;
        _cachePath = Path.IsPathRooted(settings.CacheFile)
            ? settings.CacheFile
            : Path.Combine(env.ContentRootPath, settings.CacheFile);
        LoadCache();
    }

    public async Task<int> RefreshAsync(bool topTurret, CancellationToken ct)
    {
        if (!await _refreshLock.WaitAsync(0, ct))
            throw new InvalidOperationException("A refresh is already running.");

        try
        {
            var baseUrl = string.IsNullOrWhiteSpace(_settings.BaseUrl)
                ? WgApiClient.BaseUrlForRegion(_settings.Region)
                : _settings.BaseUrl;

            using var client = new WgApiClient(baseUrl, _settings.ApplicationId)
            {
                Log = m => _logger.LogInformation("{Message}", m)
            };

            var vehicles = await new VehicleCatalog(client).LoadAsync(topTurret, language: _settings.Language, ct: ct);

            Vehicles = vehicles;
            TopTurret = topTurret;
            UpdatedUtc = DateTime.UtcNow;
            SaveCache();
            return vehicles.Count;
        }
        finally
        {
            _refreshLock.Release();
        }
    }

    private void LoadCache()
    {
        if (!File.Exists(_cachePath)) return;
        try
        {
            var cache = JsonSerializer.Deserialize<CacheFile>(File.ReadAllText(_cachePath), JsonOptions);
            if (cache is null) return;
            Vehicles = cache.Vehicles;
            UpdatedUtc = cache.UpdatedUtc;
            TopTurret = cache.TopTurret;
            _logger.LogInformation("Loaded {Count} vehicles from cache ({Updated:u})", Vehicles.Count, UpdatedUtc);
        }
        catch (JsonException ex)
        {
            _logger.LogWarning("Ignoring unreadable cache file {Path}: {Message}", _cachePath, ex.Message);
        }
    }

    private void SaveCache()
    {
        var tmp = _cachePath + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(new CacheFile(UpdatedUtc, TopTurret, [.. Vehicles]), JsonOptions));
        File.Move(tmp, _cachePath, overwrite: true);
    }

    private sealed record CacheFile(DateTime? UpdatedUtc, bool TopTurret, List<VehicleRecord> Vehicles);
}
