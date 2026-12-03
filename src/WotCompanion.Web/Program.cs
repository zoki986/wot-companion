using System.Text.Json.Nodes;
using System.Threading.RateLimiting;
using Microsoft.Extensions.FileProviders;
using WotCompanion.Core;
using WotCompanion.Web;

var builder = WebApplication.CreateBuilder(args);

var settings = builder.Configuration.GetSection("Wargaming").Get<WargamingSettings>() ?? new WargamingSettings();
if (Environment.GetEnvironmentVariable("WG_APP_ID") is { Length: > 0 } envId)
    settings.ApplicationId = envId;
var root = builder.Environment.ContentRootPath;
string Abs(string p) => Path.IsPathRooted(p) ? p : Path.GetFullPath(Path.Combine(root, p));
// Writable files: next to the app locally, in the persistent %HOME% on Azure App Service.
string Data(string p) => HostPaths.Resolve(p, root, Environment.GetEnvironmentVariable);
settings.DataDir = Data(settings.DataDir);
settings.CacheDir = Data(settings.CacheDir);
settings.StateFile = Data(settings.StateFile);
var gate = new AccessGate(builder.Configuration.GetSection("Access:AllowedUsers").Get<string[]>() ?? [], Environment.GetEnvironmentVariable);

// The page: ../../app while developing from the repo, wwwroot after `dotnet publish`.
var appRoot = builder.Configuration["AppRoot"] is { Length: > 0 } configured ? Abs(configured)
    : Directory.Exists(Path.Combine(root, "../../app/js")) ? Path.GetFullPath(Path.Combine(root, "../../app"))
    : Path.Combine(root, "wwwroot");

builder.Services.AddAppCompression();
builder.Services.AddSingleton(settings);
builder.Services.AddSingleton(new StateStore(settings.StateFile));
var bundles = new BundleStore(settings.DataDir);
builder.Services.AddSingleton(bundles);
builder.Services.AddSingleton(TimeProvider.System);
// One throttle for every request the host sends to Wargaming (refresh and player lookups): 8/s of the 10/s per IP.
builder.Services.AddSingleton(new RequestThrottle(8));
builder.Services.AddSingleton(new RunRecordStore(Path.Combine(Path.GetDirectoryName(settings.StateFile)!, "refresh-run.json")));
builder.Services.AddSingleton(sp => new RefreshService(settings, bundles, sp.GetRequiredService<RunRecordStore>(),
    sp.GetRequiredService<RequestThrottle>(), sp.GetRequiredService<TimeProvider>(), null, sp.GetRequiredService<ILogger<RefreshService>>()));
builder.Services.AddSingleton(sp => new RefreshScheduler(sp.GetRequiredService<RefreshService>(), bundles, sp.GetRequiredService<RunRecordStore>(),
    sp.GetRequiredService<TimeProvider>(), sp.GetRequiredService<IHostApplicationLifetime>(), sp.GetRequiredService<ILogger<RefreshScheduler>>()));
builder.Services.AddHostedService(sp => sp.GetRequiredService<RefreshScheduler>());
builder.Services.AddSingleton(sp => new PlayerService(settings, sp.GetRequiredService<RequestThrottle>(),
    sp.GetRequiredService<TimeProvider>(), null, sp.GetRequiredService<ILogger<PlayerService>>()));

var app = builder.Build();
app.UseResponseCompression();

var pageFiles = new PhysicalFileProvider(appRoot);

// The site is public; owner-only endpoints check the viewer.
Viewer ViewerOf(HttpContext ctx) => gate.Identify(ctx.Request.Headers["X-MS-CLIENT-PRINCIPAL-NAME"].FirstOrDefault());
IResult OwnerOnly() => Results.Problem("Sign in with the owner's account to do this.", statusCode: StatusCodes.Status403Forbidden);

app.MapGet("/api/me", (HttpContext ctx) => Results.Ok(ViewerOf(ctx)));

// /data comes wholly from the refreshed bundle being served once one exists, otherwise from the sample shipped
// with the page. Never a mix: the refreshed bundle has no account.json and must not pick up the sample's.
app.MapGet("/data/{**path}", (string path) =>
{
    var baseDir = bundles.CurrentDir ?? Path.Combine(appRoot, "data");
    var full = Path.GetFullPath(Path.Combine(baseDir, path ?? ""));
    if (!full.StartsWith(Path.GetFullPath(baseDir) + Path.DirectorySeparatorChar) || !full.EndsWith(".json") || !File.Exists(full))
        return Results.NotFound();
    return Results.File(full, "application/json; charset=utf-8");
});

// Player lookup is public. Lookups Wargaming has to answer are limited per visitor so nobody can use the
// host to exhaust its share of the Wargaming rate limit; cached answers are free.
bool onAppService = !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("WEBSITE_SITE_NAME"));
var lookupLimiter = PartitionedRateLimiter.Create<string, string>(ip => RateLimitPartition.GetFixedWindowLimiter(ip,
    _ => new FixedWindowRateLimiterOptions { PermitLimit = PlayerLookupsPerMinute, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
app.MapGet("/api/player", async (string? name, PlayerService players, HttpContext ctx) =>
{
    if (!players.IsCached(name))
    {
        var ip = ClientIp.Of(ctx.Request.Headers["X-Forwarded-For"].FirstOrDefault(), ctx.Connection.RemoteIpAddress?.ToString(), onAppService);
        using var lease = lookupLimiter.AttemptAcquire(ip);
        if (!lease.IsAcquired)
        {
            var wait = lease.TryGetMetadata(MetadataName.RetryAfter, out var retry) ? retry : TimeSpan.FromMinutes(1);
            ctx.Response.Headers.RetryAfter = ((int)Math.Ceiling(wait.TotalSeconds)).ToString();
            return Results.Json(new { error = "Too many lookups. Try again shortly." }, statusCode: StatusCodes.Status429TooManyRequests);
        }
    }
    var r = await players.LookupAsync(name, ctx.RequestAborted);
    return r.Status switch
    {
        PlayerStatus.Found => Results.Ok(r.Player),
        PlayerStatus.NotFound => Results.Json(new { error = r.Error }, statusCode: StatusCodes.Status404NotFound),
        PlayerStatus.Invalid => Results.Json(new { error = r.Error }, statusCode: StatusCodes.Status400BadRequest),
        PlayerStatus.NotConfigured => Results.Json(new { error = r.Error }, statusCode: StatusCodes.Status503ServiceUnavailable),
        _ => Results.Json(new { error = r.Error }, statusCode: StatusCodes.Status502BadGateway),
    };
});

app.MapGet("/api/status", (RefreshService refresh, RefreshScheduler scheduler, TimeProvider time) => Results.Ok(new
{
    configured = refresh.Configured,
    dataSource = refresh.HasBundle ? "bundle" : "sample",
    dataAgeHours = bundles.GeneratedUtc is DateTime g ? Math.Round((time.GetUtcNow().UtcDateTime - g).TotalHours, 1) : (double?)null,
    nextCheckUtc = scheduler.NextCheckUtc,
    refresh = refresh.Status,
}));

app.MapPost("/api/data/refresh", (RefreshService refresh, HttpContext ctx) =>
    !ViewerOf(ctx).IsOwner ? OwnerOnly()
    : !refresh.Configured ? Results.Problem("No application ID. Set Wargaming:ApplicationId in appsettings.json or the WG_APP_ID environment variable.", statusCode: 400)
    : refresh.Start() ? Results.Accepted("/api/status", refresh.Status)
    : Results.Problem("A data update is already running.", statusCode: 409));

app.MapGet("/api/state", (StateStore store, HttpContext ctx) => ViewerOf(ctx).IsOwner ? Results.Ok(store.GetAll()) : OwnerOnly());

app.MapPut("/api/state/{key}", (string key, JsonObject body, StateStore store, HttpContext ctx) =>
{
    if (!ViewerOf(ctx).IsOwner) return OwnerOnly();
    try
    {
        store.Set(key, body["value"]?.DeepClone());
        return Results.NoContent();
    }
    catch (ArgumentException ex)
    {
        return Results.Problem(ex.Message, statusCode: 400);
    }
});

// Page files last, so /data and /api win. Test files aren't served.
app.Use(async (ctx, next) =>
{
    if (ctx.Request.Path.StartsWithSegments("/test")) { ctx.Response.StatusCode = 404; return; }
    await next();
});
app.UseDefaultFiles(new DefaultFilesOptions { FileProvider = pageFiles });
app.UseStaticFiles(new StaticFileOptions
{
    FileProvider = pageFiles,
    OnPrepareResponse = c => c.Context.Response.Headers.CacheControl = "no-cache",
});

app.Logger.LogInformation("Access: {Mode}", (builder.Configuration.GetSection("Access:AllowedUsers").Get<string[]>() ?? []).Length > 0
    ? "public site, owner features for listed accounts" : "local: every visitor is the owner");
app.Logger.LogInformation("WoT Companion serving {AppRoot}; data from {Source}", appRoot,
    bundles.CurrentDir ?? "sample data");
app.Run();

partial class Program
{
    /// <summary>Player lookups per visitor per minute that Wargaming has to answer.</summary>
    const int PlayerLookupsPerMinute = 20;
}
