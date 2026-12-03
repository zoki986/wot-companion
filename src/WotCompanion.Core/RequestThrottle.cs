namespace WotCompanion.Core;

/// <summary>
/// Spaces requests to at most N per second. One instance can be shared by several clients so that
/// all traffic from one host stays inside the Wargaming per-IP limit.
/// </summary>
public sealed class RequestThrottle(int maxRequestsPerSecond) : IDisposable
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly TimeSpan _minInterval = TimeSpan.FromMilliseconds(1000.0 / Math.Max(1, maxRequestsPerSecond));
    private DateTime _lastUtc = DateTime.MinValue;

    public async Task WaitAsync(CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try
        {
            var wait = _lastUtc + _minInterval - DateTime.UtcNow;
            if (wait > TimeSpan.Zero) await Task.Delay(wait, ct);
            _lastUtc = DateTime.UtcNow;
        }
        finally
        {
            _gate.Release();
        }
    }

    public void Dispose() => _gate.Dispose();
}

/// <summary>An account found by nickname, with the nickname as Wargaming spells it.</summary>
public sealed record AccountMatch(long AccountId, string Nickname);
