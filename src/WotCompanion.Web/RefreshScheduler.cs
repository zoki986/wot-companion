namespace WotCompanion.Web;

/// <summary>
/// Rebuilds tank data by itself: once the app has started, then every <see cref="RefreshPolicy.CheckInterval"/>.
/// On App Service Free the app sleeps when idle and no timer fires; the next request wakes it and the start-up
/// check catches up, so one rule (<see cref="RefreshPolicy.ShouldStart"/>) covers first deploy, daily rebuild and wake-up.
/// </summary>
public sealed class RefreshScheduler(RefreshService refresh, BundleStore store, RunRecordStore runs, TimeProvider time,
    IHostApplicationLifetime? lifetime = null, ILogger<RefreshScheduler>? logger = null) : BackgroundService
{
    public DateTime? NextCheckUtc { get; private set; }

    /// <summary>One decision: starts a refresh when the policy says so. True when one was started.</summary>
    public bool Tick()
    {
        var now = time.GetUtcNow().UtcDateTime;
        var start = RefreshPolicy.ShouldStart(now, refresh.Configured, refresh.Status.Running, store.GeneratedUtc, runs.Load()) && refresh.Start();
        if (start) logger?.LogInformation("scheduled refresh started (data from {Generated})", store.GeneratedUtc?.ToString("u") ?? "none");
        return start;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Start-up must stay fast on F1: decide only once the app is listening.
        if (lifetime is not null)
        {
            var started = new TaskCompletionSource();
            using var _ = lifetime.ApplicationStarted.Register(() => started.TrySetResult());
            await Task.WhenAny(started.Task, Task.Delay(Timeout.Infinite, stoppingToken));
        }
        using var timer = new PeriodicTimer(RefreshPolicy.CheckInterval, time);
        do
        {
            try { Tick(); }
            catch (Exception ex) { logger?.LogError(ex, "scheduled refresh check failed"); }
            NextCheckUtc = time.GetUtcNow().UtcDateTime + RefreshPolicy.CheckInterval;
        } while (!stoppingToken.IsCancellationRequested && await timer.WaitForNextTickAsync(stoppingToken).AsTask().ContinueWith(t => t.IsCompletedSuccessfully && t.Result));
    }
}
