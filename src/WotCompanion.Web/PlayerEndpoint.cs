using System.Threading.RateLimiting;

namespace WotCompanion.Web;

/// <summary>
/// Admission for player lookups Wargaming has to answer: a per-visitor window, so one visitor can't hog
/// lookups, and a site-wide token bucket, so many addresses together can't starve the daily refresh of
/// the host's shared Wargaming budget.
/// </summary>
public sealed class LookupGate : IDisposable
{
    public const int PerVisitorPerMinute = 20;
    public const int SiteBurst = 10;
    public const double SitePerSecond = 2;

    private readonly PartitionedRateLimiter<string> _perVisitor;
    private readonly TokenBucketRateLimiter _site;

    public LookupGate(int perVisitorPerMinute = PerVisitorPerMinute, int siteBurst = SiteBurst, double sitePerSecond = SitePerSecond)
    {
        _perVisitor = PartitionedRateLimiter.Create<string, string>(ip => RateLimitPartition.GetFixedWindowLimiter(ip,
            _ => new FixedWindowRateLimiterOptions { PermitLimit = perVisitorPerMinute, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
        _site = new TokenBucketRateLimiter(new TokenBucketRateLimiterOptions
        {
            TokenLimit = siteBurst,
            TokensPerPeriod = 1,
            ReplenishmentPeriod = TimeSpan.FromSeconds(1 / sitePerSecond),
            QueueLimit = 0,
            AutoReplenishment = true,
        });
    }

    /// <summary>
    /// Takes one permit for this visitor and one from the site. The visitor is checked first, so a visitor
    /// over their own limit never spends the site's tokens.
    /// </summary>
    public bool TryEnter(string ip, out TimeSpan retryAfter)
    {
        using (var visitor = _perVisitor.AttemptAcquire(ip))
            if (!visitor.IsAcquired)
            {
                retryAfter = visitor.TryGetMetadata(MetadataName.RetryAfter, out var w) ? w : TimeSpan.FromMinutes(1);
                return false;
            }
        using var site = _site.AttemptAcquire();
        if (!site.IsAcquired)
        {
            retryAfter = site.TryGetMetadata(MetadataName.RetryAfter, out var w) && w > TimeSpan.Zero ? w : TimeSpan.FromSeconds(1);
            return false;
        }
        retryAfter = TimeSpan.Zero;
        return true;
    }

    public void Dispose()
    {
        _perVisitor.Dispose();
        _site.Dispose();
    }
}

/// <summary>GET /api/player?name= — public; answers from the cache are free, others pass the <see cref="LookupGate"/>.</summary>
public static class PlayerEndpoint
{
    public static async Task<IResult> HandleAsync(string? name, PlayerService players, LookupGate gate, HttpRequest request,
        bool onAppService, CancellationToken ct)
    {
        if (!players.IsCached(name) && !gate.TryEnter(ClientIp.Of(request, onAppService), out var wait))
        {
            request.HttpContext.Response.Headers.RetryAfter = Math.Max(1, (int)Math.Ceiling(wait.TotalSeconds)).ToString();
            return Results.Json(new { error = "Too many lookups. Try again shortly." }, statusCode: StatusCodes.Status429TooManyRequests);
        }
        var r = await players.LookupAsync(name, ct);
        return r.Status switch
        {
            PlayerStatus.Found => Results.Ok(r.Player),
            PlayerStatus.NotFound => Results.Json(new { error = r.Error }, statusCode: StatusCodes.Status404NotFound),
            PlayerStatus.Invalid => Results.Json(new { error = r.Error }, statusCode: StatusCodes.Status400BadRequest),
            PlayerStatus.NotConfigured => Results.Json(new { error = r.Error }, statusCode: StatusCodes.Status503ServiceUnavailable),
            _ => Results.Json(new { error = r.Error }, statusCode: StatusCodes.Status502BadGateway),
        };
    }
}
