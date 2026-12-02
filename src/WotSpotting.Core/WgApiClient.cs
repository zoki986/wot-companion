using System.Text.Json;
using System.Text.Json.Serialization;

namespace WotSpotting.Core;

/// <summary>
/// Minimal client for the Wargaming.net Public API (World of Tanks encyclopedia).
/// Throttled to stay under the Standalone limit of 10 requests/second.
/// </summary>
public sealed class WgApiClient : IDisposable
{
    private readonly HttpClient _http;
    private readonly string _applicationId;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly TimeSpan _minInterval;
    private DateTime _lastRequestUtc = DateTime.MinValue;

    /// <summary>Optional progress/diagnostic logger.</summary>
    public Action<string>? Log { get; set; }

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        NumberHandling = JsonNumberHandling.AllowReadingFromString
    };

    public WgApiClient(string baseUrl, string applicationId, int maxRequestsPerSecond = 8)
    {
        _http = new HttpClient { BaseAddress = new Uri(baseUrl.TrimEnd('/') + "/"), Timeout = TimeSpan.FromSeconds(30) };
        _applicationId = applicationId;
        _minInterval = TimeSpan.FromMilliseconds(1000.0 / Math.Max(1, maxRequestsPerSecond));
    }

    public static string BaseUrlForRegion(string region) => region.ToLowerInvariant() switch
    {
        "eu" => "https://api.worldoftanks.eu",
        "na" or "com" => "https://api.worldoftanks.com",
        "asia" => "https://api.worldoftanks.asia",
        _ => throw new ArgumentException($"Unknown region '{region}'. Use eu, na or asia.")
    };

    /// <summary>All vehicles from the Tankopedia, with the default (stock) profile's view range.</summary>
    public async Task<List<VehicleInfo>> GetAllVehiclesAsync(string language, CancellationToken ct = default)
    {
        const string fields =
            "tank_id,name,short_name,nation,tier,type,is_premium,turrets," +
            "default_profile.turret.name,default_profile.turret.view_range,default_profile.signal_range";

        var result = new List<VehicleInfo>();
        int page = 1, pageTotal = 1;

        do
        {
            var url = $"wot/encyclopedia/vehicles/?application_id={Uri.EscapeDataString(_applicationId)}" +
                      $"&language={language}&limit=100&page_no={page}&fields={fields}";

            var response = await GetAsync<Dictionary<string, VehicleInfo?>>(url, ct);
            pageTotal = response.Meta?.PageTotal ?? 1;
            if (response.Data is not null)
                result.AddRange(response.Data.Values.Where(v => v is not null)!);

            Log?.Invoke($"vehicles page {page}/{pageTotal}");
            page++;
        } while (page <= pageTotal);

        return result;
    }

    /// <summary>
    /// Turret characteristics for a vehicle with a specific turret mounted.
    /// Returns null when the API rejects the module combination.
    /// </summary>
    public async Task<TurretInfo?> GetTurretAsync(long tankId, long turretId, CancellationToken ct = default)
    {
        var url = $"wot/encyclopedia/vehicleprofile/?application_id={Uri.EscapeDataString(_applicationId)}" +
                  $"&tank_id={tankId}&turret_id={turretId}&fields=turret.name,turret.view_range";
        try
        {
            var response = await GetAsync<Dictionary<string, VehicleProfile?>>(url, ct);
            return response.Data?.Values.FirstOrDefault()?.Turret;
        }
        catch (WgApiException ex)
        {
            Log?.Invoke($"skipped tank {tankId} turret {turretId}: {ex.Message}");
            return null;
        }
    }

    private async Task<ApiResponse<T>> GetAsync<T>(string relativeUrl, CancellationToken ct)
    {
        const int maxAttempts = 4;
        for (int attempt = 1; ; attempt++)
        {
            await ThrottleAsync(ct);
            using var httpResponse = await _http.GetAsync(relativeUrl, ct);
            httpResponse.EnsureSuccessStatusCode();
            await using var stream = await httpResponse.Content.ReadAsStreamAsync(ct);
            var response = await JsonSerializer.DeserializeAsync<ApiResponse<T>>(stream, JsonOptions, ct)
                           ?? throw new WgApiException("Empty response");

            if (response.Status == "ok")
                return response;

            var error = response.Error;
            // REQUEST_LIMIT_EXCEEDED: back off and retry
            if (error?.Code == 407 && error.Message == "REQUEST_LIMIT_EXCEEDED" && attempt < maxAttempts)
            {
                await Task.Delay(TimeSpan.FromSeconds(attempt), ct);
                continue;
            }

            throw new WgApiException($"{error?.Code} {error?.Message} (field: {error?.Field}, value: {error?.Value})");
        }
    }

    private async Task ThrottleAsync(CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try
        {
            var wait = _lastRequestUtc + _minInterval - DateTime.UtcNow;
            if (wait > TimeSpan.Zero)
                await Task.Delay(wait, ct);
            _lastRequestUtc = DateTime.UtcNow;
        }
        finally
        {
            _gate.Release();
        }
    }

    public void Dispose()
    {
        _http.Dispose();
        _gate.Dispose();
    }
}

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

public sealed class VehicleInfo
{
    [JsonPropertyName("tank_id")] public long TankId { get; set; }
    public string? Name { get; set; }
    [JsonPropertyName("short_name")] public string? ShortName { get; set; }
    public string? Nation { get; set; }
    public int Tier { get; set; }
    public string? Type { get; set; }
    [JsonPropertyName("is_premium")] public bool IsPremium { get; set; }
    public List<long>? Turrets { get; set; }
    [JsonPropertyName("default_profile")] public VehicleProfile? DefaultProfile { get; set; }
}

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
