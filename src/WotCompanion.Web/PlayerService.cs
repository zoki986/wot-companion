using System.Text.RegularExpressions;
using WotCompanion.Core;

namespace WotCompanion.Web;

public sealed record PlayerTank(int Battles, int Wins, int MarkOfMastery);

/// <summary>A player's played tanks; same entry shape as the bundle's account.json.</summary>
public sealed record PlayerDoc(string Nickname, long AccountId, DateTime FetchedUtc, bool Hidden, IReadOnlyDictionary<string, PlayerTank> Tanks);

public enum PlayerStatus { Found, NotFound, Invalid, NotConfigured, Unavailable }

public sealed record PlayerResult(PlayerStatus Status, PlayerDoc? Player, string? Error, bool FromCache);

/// <summary>Looks up any EU player's played tanks for the page, with a short in-memory cache.</summary>
public sealed partial class PlayerService(WargamingSettings settings, RequestThrottle throttle, TimeProvider time,
    Func<HttpMessageHandler?>? handlerFactory = null, ILogger<PlayerService>? logger = null)
{
    public static readonly TimeSpan FoundTtl = TimeSpan.FromMinutes(30);
    public static readonly TimeSpan NotFoundTtl = TimeSpan.FromMinutes(5);
    public const int MaxEntries = 2000;

    private readonly object _lock = new();
    private WgApiClient? _api;

    /// <summary>One client (and one connection pool) for every lookup.</summary>
    private WgApiClient Api
    {
        get
        {
            lock (_lock)
                return _api ??= new WgApiClient(
                    string.IsNullOrWhiteSpace(settings.BaseUrl) ? WgApiClient.BaseUrlForRegion(settings.Region) : settings.BaseUrl,
                    settings.ApplicationId!, handler: handlerFactory?.Invoke(), throttle: throttle);
        }
    }
    private readonly Dictionary<string, (DateTime Expires, PlayerResult Result)> _cache = new(StringComparer.Ordinal);

    /// <summary>Wargaming's nickname rule: 3–24 letters, digits or underscores.</summary>
    public static bool IsValidNickname(string? name) => name is not null && Nickname().IsMatch(name);

    /// <summary>True when a lookup for this name would be answered without asking Wargaming.</summary>
    public bool IsCached(string? name)
    {
        if (!IsValidNickname(name)) return true; // answered locally (400)
        lock (_lock) return _cache.TryGetValue(name!.ToLowerInvariant(), out var e) && e.Expires > Now;
    }

    public async Task<PlayerResult> LookupAsync(string? name, CancellationToken ct)
    {
        if (!IsValidNickname(name))
            return new(PlayerStatus.Invalid, null, "That isn't a valid nickname (3–24 letters, digits or _).", false);
        if (string.IsNullOrWhiteSpace(settings.ApplicationId))
            return new(PlayerStatus.NotConfigured, null, "Player lookup needs a Wargaming application ID on the server.", false);

        var key = name!.ToLowerInvariant();
        lock (_lock)
            if (_cache.TryGetValue(key, out var hit) && hit.Expires > Now)
                return hit.Result with { FromCache = true };

        PlayerResult result;
        try
        {
            var api = Api;
            var match = await api.FindAccountAsync(name, ct);
            if (match is null)
                result = new(PlayerStatus.NotFound, null, $"No EU player named {name}.", false);
            else
            {
                var tanks = await api.GetAccountTanksAsync(match.AccountId, ct);
                var doc = new PlayerDoc(match.Nickname, match.AccountId, Now, tanks is null,
                    (tanks ?? []).ToDictionary(t => t.TankId.ToString(), t => new PlayerTank(t.Battles, t.Wins, t.MarkOfMastery)));
                result = new(PlayerStatus.Found, doc, null, false);
            }
        }
        catch (Exception ex) when (ex is WgApiException or HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            logger?.LogWarning("player lookup for {Name} failed: {Message}", name, ex.Message);
            return new(PlayerStatus.Unavailable, null, "Player lookup isn't available right now.", false);
        }

        Remember(key, result, result.Status == PlayerStatus.Found ? FoundTtl : NotFoundTtl);
        return result;
    }

    private DateTime Now => time.GetUtcNow().UtcDateTime;

    private void Remember(string key, PlayerResult result, TimeSpan ttl)
    {
        lock (_lock)
        {
            _cache[key] = (Now + ttl, result);
            if (_cache.Count <= MaxEntries) return;
            foreach (var old in _cache.OrderBy(e => e.Value.Expires).Take(_cache.Count - MaxEntries).Select(e => e.Key).ToList())
                _cache.Remove(old);
        }
    }

    [GeneratedRegex("^[A-Za-z0-9_]{3,24}$")]
    private static partial Regex Nickname();
}

/// <summary>The visitor's address for per-visitor limits.</summary>
public static class ClientIp
{
    /// <summary>
    /// On App Service the front end appends the caller to X-Forwarded-For, so the last entry is the one it saw
    /// (earlier entries are whatever the caller sent). Elsewhere the connection's own address.
    /// </summary>
    /// <summary>
    /// Reads every X-Forwarded-For header joined: a caller can send its own header, and the front end may add
    /// a second one rather than append to it, so only the very last entry is trusted.
    /// </summary>
    public static string Of(HttpRequest request, bool onAppService) =>
        Of(request.Headers["X-Forwarded-For"].ToString(), request.HttpContext.Connection.RemoteIpAddress?.ToString(), onAppService);

    public static string Of(string? forwardedFor, string? remoteIp, bool onAppService)
    {
        if (onAppService && forwardedFor?.Split(',').LastOrDefault()?.Trim() is { Length: > 0 } last)
            return StripPort(last);
        return remoteIp is { Length: > 0 } ? remoteIp : "unknown";
    }

    private static string StripPort(string address)
    {
        if (address.StartsWith('['))
        {
            var end = address.IndexOf(']');
            return end > 0 ? address[..(end + 1)] : address;
        }
        // IPv4 with port has exactly one colon; a bare IPv6 address has several.
        return address.Count(c => c == ':') == 1 ? address[..address.IndexOf(':')] : address;
    }
}
