using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace WotCompanion.Core;

/// <summary>
/// Client for the Wargaming.net Public API (World of Tanks).
/// Throttles requests, retries on REQUEST_LIMIT_EXCEEDED, and can cache successful
/// responses on disk so an interrupted run resumes without repeating requests.
/// </summary>
public sealed class WgApiClient : IDisposable
{
    private readonly HttpClient _http;
    private readonly string _applicationId;
    private readonly string? _cacheDir;
    private readonly RequestThrottle _throttle;
    private readonly bool _ownsThrottle;

    /// <summary>Optional progress/diagnostic logger.</summary>
    public Action<string>? Log { get; set; }

    /// <summary>meta.total from the last vehicles listing (the API's own tank count).</summary>
    public int? LastVehicleTotal { get; private set; }

    /// <summary>Requests that went to the network (cache hits are not counted).</summary>
    public int NetworkRequests { get; private set; }

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        NumberHandling = JsonNumberHandling.AllowReadingFromString
    };

    public WgApiClient(string baseUrl, string applicationId, int maxRequestsPerSecond = 8,
        HttpMessageHandler? handler = null, string? cacheDir = null, RequestThrottle? throttle = null)
    {
        _http = handler is null ? new HttpClient() : new HttpClient(handler, disposeHandler: false);
        _http.BaseAddress = new Uri(baseUrl.TrimEnd('/') + "/");
        _http.Timeout = TimeSpan.FromSeconds(60);
        _applicationId = applicationId;
        _cacheDir = cacheDir;
        if (cacheDir is not null) Directory.CreateDirectory(cacheDir);
        _ownsThrottle = throttle is null;
        _throttle = throttle ?? new RequestThrottle(maxRequestsPerSecond);
    }

    public static string BaseUrlForRegion(string region) => region.ToLowerInvariant() switch
    {
        "eu" => "https://api.worldoftanks.eu",
        "na" or "com" => "https://api.worldoftanks.com",
        "asia" => "https://api.worldoftanks.asia",
        _ => throw new ArgumentException($"Unknown region '{region}'. Use eu, na or asia.")
    };

    /// <summary>All vehicles with tech-tree fields, modules tree, images and the raw stock profile.</summary>
    public async Task<List<VehicleInfo>> GetAllVehiclesAsync(string language, CancellationToken ct)
    {
        var result = new List<VehicleInfo>();
        int page = 1, pageTotal;
        do
        {
            var response = await GetAsync<Dictionary<string, VehicleInfo?>>(
                $"wot/encyclopedia/vehicles/?language={language}&limit=100&page_no={page}&fields=-description,-crew,-provisions", ct);
            pageTotal = response.Meta?.PageTotal ?? 1;
            LastVehicleTotal = response.Meta?.Total ?? LastVehicleTotal;
            if (response.Data is not null)
                result.AddRange(response.Data.Values.OfType<VehicleInfo>());
            Log?.Invoke($"vehicles page {page}/{pageTotal}");
            page++;
        } while (page <= pageTotal);
        return result;
    }

    /// <summary>Module id → tier for every module in the encyclopedia.</summary>
    public async Task<Dictionary<long, int>> GetModuleTiersAsync(CancellationToken ct)
    {
        var tiers = new Dictionary<long, int>();
        int page = 1, pageTotal;
        do
        {
            var response = await GetAsync<Dictionary<string, ModuleTierDto?>>(
                $"wot/encyclopedia/modules/?limit=100&page_no={page}&fields=module_id,tier", ct);
            pageTotal = response.Meta?.PageTotal ?? 1;
            foreach (var m in response.Data?.Values.OfType<ModuleTierDto>() ?? [])
                tiers[m.ModuleId] = m.Tier;
            page++;
        } while (page <= pageTotal);
        return tiers;
    }

    /// <summary>The raw profile for a tank with the given modules, or null when the API rejects the combination.</summary>
    public async Task<JsonObject?> GetVehicleProfileAsync(long tankId, ModuleSet modules, CancellationToken ct)
    {
        var url = new StringBuilder($"wot/encyclopedia/vehicleprofile/?tank_id={tankId}");
        void Add(string name, long? id) { if (id is long v) url.Append('&').Append(name).Append('=').Append(v); }
        Add("turret_id", modules.TurretId);
        Add("gun_id", modules.GunId);
        Add("engine_id", modules.EngineId);
        Add("suspension_id", modules.SuspensionId);
        Add("radio_id", modules.RadioId);
        try
        {
            var response = await GetAsync<Dictionary<string, JsonObject?>>(url.ToString(), ct);
            return response.Data?.Values.FirstOrDefault();
        }
        catch (WgApiException ex)
        {
            Log?.Invoke($"profile rejected for tank {tankId} ({modules}): {ex.Message}");
            return null;
        }
    }

    public async Task<long?> FindAccountIdAsync(string nickname, CancellationToken ct) =>
        (await FindAccountAsync(nickname, ct))?.AccountId;

    /// <summary>Exact, case-insensitive nickname match; null when there is no such EU player.</summary>
    public async Task<AccountMatch?> FindAccountAsync(string nickname, CancellationToken ct)
    {
        var response = await GetAsync<List<AccountListDto>>(
            $"wot/account/list/?search={Uri.EscapeDataString(nickname)}&type=exact", ct);
        var hit = response.Data?.FirstOrDefault(a => string.Equals(a.Nickname, nickname, StringComparison.OrdinalIgnoreCase));
        return hit is null ? null : new AccountMatch(hit.AccountId, hit.Nickname ?? nickname);
    }

    /// <summary>Tanks the account has played; null when its tank data isn't public (hidden profile).</summary>
    public async Task<List<AccountTank>?> GetAccountTanksAsync(long accountId, CancellationToken ct)
    {
        var response = await GetAsync<Dictionary<string, List<AccountTankDto>?>>(
            $"wot/account/tanks/?account_id={accountId}", ct);
        var list = response.Data?.Values.FirstOrDefault();
        if (list is null) return null;
        return list.Select(t => new AccountTank(t.TankId, t.Statistics?.Battles ?? 0, t.Statistics?.Wins ?? 0, t.MarkOfMastery)).ToList();
    }

    /// <summary>Downloads a file (e.g. a tank icon). Null when it doesn't exist.</summary>
    public async Task<byte[]?> GetBytesAsync(string url, CancellationToken ct)
    {
        var cacheFile = CacheFile(url, ".bin");
        if (cacheFile is not null && File.Exists(cacheFile))
            return await File.ReadAllBytesAsync(cacheFile, ct);

        await ThrottleAsync(ct);
        NetworkRequests++;
        using var response = await _http.GetAsync(url, ct);
        if (response.StatusCode == HttpStatusCode.NotFound) return null;
        response.EnsureSuccessStatusCode();
        var bytes = await response.Content.ReadAsByteArrayAsync(ct);
        if (cacheFile is not null) await File.WriteAllBytesAsync(cacheFile, bytes, ct);
        return bytes;
    }

    // Kept for the CSV command until it moves onto the bundle builder.
    public async Task<TurretInfo?> GetTurretAsync(long tankId, long turretId, CancellationToken ct = default)
    {
        var profile = await GetVehicleProfileAsync(tankId, new ModuleSet(turretId, null, null, null, null), ct);
        return profile?["turret"]?.Deserialize<TurretInfo>(JsonOptions);
    }

    private async Task<ApiResponse<T>> GetAsync<T>(string relativeUrl, CancellationToken ct)
    {
        var cacheFile = CacheFile(relativeUrl, ".json");
        if (cacheFile is not null && File.Exists(cacheFile))
            return Checked(JsonSerializer.Deserialize<ApiResponse<T>>(await File.ReadAllTextAsync(cacheFile, ct), JsonOptions)!);

        var url = relativeUrl + (relativeUrl.Contains('?') ? "&" : "?") + "application_id=" + Uri.EscapeDataString(_applicationId);
        const int maxAttempts = 4;
        for (int attempt = 1; ; attempt++)
        {
            await ThrottleAsync(ct);
            NetworkRequests++;
            using var httpResponse = await _http.GetAsync(url, ct);
            httpResponse.EnsureSuccessStatusCode();
            var body = await httpResponse.Content.ReadAsStringAsync(ct);
            var response = JsonSerializer.Deserialize<ApiResponse<T>>(body, JsonOptions)
                           ?? throw new WgApiException("Empty response");

            var error = response.Error;
            bool transient = error?.Code == 407 || error?.Code >= 500;
            if (transient && error!.Message == "REQUEST_LIMIT_EXCEEDED" && attempt < maxAttempts)
            {
                await Task.Delay(TimeSpan.FromSeconds(attempt), ct);
                continue;
            }

            // Successful answers and deterministic rejections (e.g. an invalid module combination) are cached;
            // rate limits and server errors are not.
            if (cacheFile is not null && !transient)
                await File.WriteAllTextAsync(cacheFile, body, ct);
            return Checked(response);
        }
    }

    private static ApiResponse<T> Checked<T>(ApiResponse<T> response)
    {
        if (response.Status == "ok") return response;
        var e = response.Error;
        throw new WgApiException($"{e?.Code} {e?.Message} (field: {e?.Field}, value: {e?.Value})");
    }

    /// <summary>Cache key ignores application_id, so a new app id still reuses the cache.</summary>
    private string? CacheFile(string url, string extension)
    {
        if (_cacheDir is null) return null;
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(url)))[..32];
        return Path.Combine(_cacheDir, hash + extension);
    }

    private Task ThrottleAsync(CancellationToken ct) => _throttle.WaitAsync(ct);

    public void Dispose()
    {
        _http.Dispose();
        if (_ownsThrottle) _throttle.Dispose();
    }
}
