using WotCompanion.Core;
using WotCompanion.Core.Bundling;

namespace WotCompanion.Web;

public sealed record RefreshStatus(bool Running, DateTime? StartedUtc, DateTime? FinishedUtc, string? Message,
    string? Error, int? TankCount, IReadOnlyList<string> Problems);

/// <summary>Builds the data bundle from the Wargaming API in the background, one run at a time.</summary>
public sealed class RefreshService(WargamingSettings settings, Func<HttpMessageHandler?>? handlerFactory = null, ILogger<RefreshService>? logger = null)
{
    private readonly object _lock = new();
    private RefreshStatus _status = new(false, null, null, null, null, null, []);

    public RefreshStatus Status { get { lock (_lock) return _status; } }
    public Task? Current { get; private set; }
    public bool Configured => !string.IsNullOrWhiteSpace(settings.ApplicationId);
    public string DataDir => Path.GetFullPath(settings.DataDir);
    public bool HasBundle => File.Exists(Path.Combine(DataDir, "manifest.json"));

    /// <summary>Starts a refresh. False when not configured or one is already running.</summary>
    public bool Start()
    {
        lock (_lock)
        {
            if (!Configured || _status.Running) return false;
            _status = new RefreshStatus(true, DateTime.UtcNow, null, "Starting…", null, null, []);
            Current = Task.Run(RunAsync);
            return true;
        }
    }

    private async Task RunAsync()
    {
        try
        {
            var baseUrl = string.IsNullOrWhiteSpace(settings.BaseUrl) ? WgApiClient.BaseUrlForRegion(settings.Region) : settings.BaseUrl;
            using var api = new WgApiClient(baseUrl, settings.ApplicationId, handler: handlerFactory?.Invoke(), cacheDir: settings.CacheDir);
            var progress = new SyncProgress(m =>
            {
                logger?.LogInformation("refresh: {Message}", m);
                lock (_lock) _status = _status with { Message = m };
            });
            var builder = new BundleBuilder(api, new BundleOptions(
                string.IsNullOrWhiteSpace(settings.Account) ? null : settings.Account, settings.Language, settings.Icons, Sample: false, progress));
            var bundle = await builder.BuildAsync(CancellationToken.None);
            BundleWriter.Write(bundle, DataDir);
            var problems = BundleValidator.Validate(bundle, builder.ApiTotal);
            lock (_lock)
                _status = _status with { Running = false, FinishedUtc = DateTime.UtcNow, TankCount = bundle.Index.Tanks.Count, Problems = problems,
                    Message = $"{bundle.Index.Tanks.Count} tanks, {api.NetworkRequests} API requests" };
        }
        catch (Exception ex)
        {
            logger?.LogError(ex, "refresh failed");
            lock (_lock)
                _status = _status with { Running = false, FinishedUtc = DateTime.UtcNow, Error = ex.Message };
        }
    }

    /// <summary>IProgress that reports on the calling thread (Progress&lt;T&gt; posts to the thread pool).</summary>
    private sealed class SyncProgress(Action<string> report) : IProgress<string>
    {
        public void Report(string value) => report(value);
    }
}
