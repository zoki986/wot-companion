using System.Diagnostics;
using System.Text.RegularExpressions;
using WotCompanion.Core;
using WotCompanion.Core.Bundling;

namespace WotCompanion.Web;

public sealed record RefreshStatus(bool Running, DateTime? StartedUtc, DateTime? FinishedUtc, string? Message,
    string? Error, int? TankCount, IReadOnlyList<string> Problems);

/// <summary>
/// Builds the data bundle from the Wargaming API in the background, one run at a time, into a new
/// version folder of the <see cref="BundleStore"/>. Saved API answers only serve to resume an interrupted run.
/// </summary>
public sealed partial class RefreshService(WargamingSettings settings, BundleStore store, RunRecordStore runs, RequestThrottle throttle,
    TimeProvider time, Func<HttpMessageHandler?>? handlerFactory = null, ILogger<RefreshService>? logger = null)
{
    /// <summary>A run cache older than this is not resumed: its answers may predate a patch.</summary>
    public static readonly TimeSpan MaxResumeAge = TimeSpan.FromHours(24);

    private readonly object _lock = new();
    private RefreshStatus _status = new(false, null, null, null, null, null, []);

    public RefreshStatus Status { get { lock (_lock) return _status; } }
    public Task? Current { get; private set; }
    public bool Configured => !string.IsNullOrWhiteSpace(settings.ApplicationId);
    public bool HasBundle => store.HasBundle;
    private string RunCacheDir => Path.Combine(Path.GetFullPath(settings.CacheDir), "run");

    /// <summary>Starts a refresh. False when not configured or one is already running.</summary>
    public bool Start()
    {
        lock (_lock)
        {
            if (!Configured || _status.Running) return false;
            var now = time.GetUtcNow().UtcDateTime;
            var record = RefreshPolicy.Begin(runs.Load(), now);
            runs.Save(record);
            _status = new RefreshStatus(true, now, null, "Starting…", null, null, []);
            Current = Task.Run(() => RunAsync(record));
            return true;
        }
    }

    private async Task RunAsync(RunRecord record)
    {
        var sw = Stopwatch.StartNew();
        var cpuBefore = Process.GetCurrentProcess().TotalProcessorTime;
        int requests = 0;
        RunOutcome outcome = RunOutcome.Failed;
        try
        {
            DropOldRunCache();
            var baseUrl = string.IsNullOrWhiteSpace(settings.BaseUrl) ? WgApiClient.BaseUrlForRegion(settings.Region) : settings.BaseUrl;
            using var api = new WgApiClient(baseUrl, settings.ApplicationId, handler: handlerFactory?.Invoke(), cacheDir: RunCacheDir, throttle: throttle);
            var progress = new SyncProgress(m =>
            {
                logger?.LogInformation("refresh: {Message}", m);
                lock (_lock) _status = _status with { Message = m };
            });
            var builder = new BundleBuilder(api, new BundleOptions(Nickname: null, settings.Language, settings.Icons, Sample: false, progress));
            Bundle bundle;
            try { bundle = await builder.BuildAsync(CancellationToken.None); }
            finally { requests = api.NetworkRequests; }
            var (servable, problems) = BundleQuality.Check(bundle, builder.ApiTotal);
            var now = time.GetUtcNow().UtcDateTime;
            if (servable)
            {
                var dir = store.NewVersionDir(now);
                BundleWriter.Write(bundle, dir);
                store.Publish(dir);
                outcome = RunOutcome.Ok;
            }
            else
            {
                outcome = RunOutcome.Held;
            }
            // Held: the answers may come from a partial outage, so the next run starts fresh too.
            TryDeleteRunCache();
            lock (_lock)
                _status = _status with { Running = false, FinishedUtc = now, TankCount = bundle.Index.Tanks.Count, Problems = problems,
                    Error = servable ? null : $"held back: {bundle.Index.Tanks.Count} of {builder.ApiTotal} tanks; the previous data stays live",
                    Message = $"{bundle.Index.Tanks.Count} tanks, {requests} API requests" };
        }
        catch (Exception ex)
        {
            logger?.LogError(ex, "refresh failed");
            lock (_lock)
                _status = _status with { Running = false, FinishedUtc = time.GetUtcNow().UtcDateTime, Error = ex.Message };
        }
        finally
        {
            runs.Save(RefreshPolicy.End(record, time.GetUtcNow().UtcDateTime, outcome));
            var cpu = Process.GetCurrentProcess().TotalProcessorTime - cpuBefore;
            logger?.LogInformation("refresh {Outcome} in {Seconds:0} s, {Requests} API requests, {Cpu:0.0} CPU s",
                outcome, sw.Elapsed.TotalSeconds, requests, cpu.TotalSeconds);
        }
    }

    private void DropOldRunCache()
    {
        // Older hosts kept every answer forever directly in CacheDir, named by a 32-hex hash; those must never
        // be read again. Only those names go, in case CacheDir is shared with other files.
        var root = Path.GetFullPath(settings.CacheDir);
        if (Directory.Exists(root))
            foreach (var f in Directory.GetFiles(root).Where(f => OldCacheName().IsMatch(Path.GetFileName(f))))
                try { File.Delete(f); } catch (IOException) { } catch (UnauthorizedAccessException) { }

        var dir = RunCacheDir;
        if (!Directory.Exists(dir)) return;
        var files = Directory.GetFiles(dir);
        var oldest = files.Length == 0 ? (DateTime?)null : files.Min(File.GetLastWriteTimeUtc);
        if (oldest is DateTime o && time.GetUtcNow().UtcDateTime - o >= MaxResumeAge)
            Directory.Delete(dir, recursive: true);
    }

    [GeneratedRegex("^[0-9A-Fa-f]{32}\\.(json|bin)$")]
    private static partial Regex OldCacheName();

    private void TryDeleteRunCache()
    {
        try { if (Directory.Exists(RunCacheDir)) Directory.Delete(RunCacheDir, recursive: true); }
        catch (IOException ex) { logger?.LogWarning(ex, "could not remove the run cache"); }
    }

    /// <summary>IProgress that reports on the calling thread (Progress&lt;T&gt; posts to the thread pool).</summary>
    private sealed class SyncProgress(Action<string> report) : IProgress<string>
    {
        public void Report(string value) => report(value);
    }
}
