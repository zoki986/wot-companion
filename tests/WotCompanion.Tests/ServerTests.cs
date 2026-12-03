using System.Text.Json.Nodes;
using Microsoft.AspNetCore.ResponseCompression;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using WotCompanion.Core;
using WotCompanion.Core.Bundling;
using WotCompanion.Web;
using static WotCompanion.Tests.ApiFixtures;
using static WotCompanion.Tests.TestKit;

namespace WotCompanion.Tests;

public static class ServerTests
{
    private static string TempDir(string name) => Directory.CreateTempSubdirectory(name).FullName;

    private static WargamingSettings Settings(string dir, string appId = "test") => new()
    {
        ApplicationId = appId, BaseUrl = BaseUrl,
        DataDir = Path.Combine(dir, "data"), CacheDir = Path.Combine(dir, "cache"),
    };

    private static readonly DateTimeOffset T0 = new(2026, 12, 3, 12, 0, 0, TimeSpan.Zero);

    private static RefreshService Svc(string dir, Func<HttpMessageHandler?> handler, TimeProvider? time = null, string appId = "test")
    {
        var settings = Settings(dir, appId);
        return new RefreshService(settings, new BundleStore(settings.DataDir), new RunRecordStore(Path.Combine(dir, "refresh-run.json")),
            new RequestThrottle(1000), time ?? new FixedTime(T0), handler);
    }

    /// <summary>
    /// A scheduler over a fresh setup. The clock is real "now" so manifests written by the run (which use
    /// DateTime.UtcNow) line up with it.
    /// </summary>
    private static (RefreshService, RefreshScheduler, BundleStore, FixedTime) Scheduled(string dir, Func<HttpMessageHandler?> handler)
    {
        var time = new FixedTime(DateTimeOffset.UtcNow);
        var settings = Settings(dir);
        var store = new BundleStore(settings.DataDir);
        var runs = new RunRecordStore(Path.Combine(dir, "refresh-run.json"));
        var svc = new RefreshService(settings, store, runs, new RequestThrottle(1000), time, handler);
        return (svc, new RefreshScheduler(svc, store, runs, time), store, time);
    }

    private static async Task<Bundle> BuildBundle()
    {
        var api = new WgApiClient(BaseUrl, "test", 1000, Standard());
        return await new BundleBuilder(api, new BundleOptions(null, Icons: false)).BuildAsync(default);
    }

    public static void Register()
    {
        Test("Compression_Covers_Json_And_Https", () =>
        {
            var opts = new ServiceCollection().AddAppCompression().BuildServiceProvider()
                .GetRequiredService<IOptions<ResponseCompressionOptions>>().Value;
            True(opts.EnableForHttps, "enabled for HTTPS");
            foreach (var mime in new[] { "application/json", "text/javascript", "text/css" })
                True(opts.MimeTypes.Contains(mime), $"compresses {mime}");
            return Task.CompletedTask;
        });

        Test("StateStore_Set_Get_And_Survives_Restart", () =>
        {
            var file = Path.Combine(TempDir("state"), "state.json");
            var a = new StateStore(file);
            a.Set("compare", JsonNode.Parse("""[{"tankId":1,"config":"top"}]"""));
            a.Set("camo:2049", JsonNode.Parse("""{"stationary":9.18}"""));
            var b = new StateStore(file);
            Equal("""[{"tankId":1,"config":"top"}]""", b.GetAll()["compare"]!.ToJsonString());
            Equal(9.18, b.GetAll()["camo:2049"]!["stationary"]!.GetValue<double>());
            return Task.CompletedTask;
        });

        Test("StateStore_Null_Value_Removes_Key", () =>
        {
            var s = new StateStore(Path.Combine(TempDir("state"), "state.json"));
            s.Set("recent", JsonNode.Parse("[1]"));
            s.Set("recent", null);
            True(!s.GetAll().ContainsKey("recent"), "key removed");
            return Task.CompletedTask;
        });

        Test("StateStore_Rejects_Bad_Keys_And_Huge_Values", async () =>
        {
            var s = new StateStore(Path.Combine(TempDir("state"), "state.json"));
            await Throws<ArgumentException>(() => { s.Set("../etc", JsonNode.Parse("1")); return Task.CompletedTask; });
            await Throws<ArgumentException>(() => { s.Set("", JsonNode.Parse("1")); return Task.CompletedTask; });
            var huge = new JsonArray(Enumerable.Range(0, 70_000).Select(i => (JsonNode?)JsonValue.Create(i)).ToArray());
            await Throws<ArgumentException>(() => { s.Set("big", huge); return Task.CompletedTask; });
        });

        Test("StateStore_Ignores_Corrupt_File", () =>
        {
            var file = Path.Combine(TempDir("state"), "state.json");
            File.WriteAllText(file, "{not json");
            Equal(0, new StateStore(file).GetAll().Count);
            return Task.CompletedTask;
        });

        Test("Refresh_Publishes_Version_Folder", async () =>
        {
            var dir = TempDir("refresh");
            var svc = Svc(dir, () => Standard());
            True(svc.Start(), "started");
            await svc.Current!;
            var st = svc.Status;
            True(!st.Running && st.Error is null, $"finished without error: {st.Error}");
            Equal(8, st.TankCount);
            var store = new BundleStore(Path.Combine(dir, "data"));
            True(store.HasBundle, "HasBundle");
            var current = store.CurrentDir!;
            Equal(current, Path.Combine(dir, "data", File.ReadAllText(Path.Combine(dir, "data", "current.txt")).Trim()));
            True(File.Exists(Path.Combine(current, "manifest.json")), "manifest written");
            True(File.Exists(Path.Combine(current, "nations", "ussr.json")), "nation written");
            True(!File.Exists(Path.Combine(current, "account.json")), "no account.json from the host");
            True(store.GeneratedUtc is not null, "generated time");
            var run = new RunRecordStore(Path.Combine(dir, "refresh-run.json")).Load()!;
            Equal(RunOutcome.Ok, run.Outcome);
            Equal(0, run.Attempts);
            True(!Directory.Exists(Path.Combine(dir, "cache", "run")), "run cache removed after success");
        });

        Test("Refresh_Second_Run_Refetches", async () =>
        {
            var dir = TempDir("refresh");
            var h = Standard();
            var time = new FixedTime(T0);
            var svc = Svc(dir, () => h, time);
            svc.Start(); await svc.Current!;
            var first = h.Requests.Count;
            time.Advance(TimeSpan.FromHours(25));
            svc.Start(); await svc.Current!;
            True(h.Requests.Count >= 2 * first, $"second run fetched again: {first} then {h.Requests.Count}");
        });

        Test("Refresh_Drops_Old_Run_Cache", async () =>
        {
            foreach (var (name, hours, kept) in new[] { ("stale.json", 25.0, false), ("young.json", 1.0, true) })
            {
                var dir = TempDir("refresh");
                var runCache = Directory.CreateDirectory(Path.Combine(dir, "cache", "run")).FullName;
                var file = Path.Combine(runCache, name);
                File.WriteAllText(file, "{}");
                File.SetLastWriteTimeUtc(file, T0.UtcDateTime.AddHours(-hours));
                var gate = new TaskCompletionSource();
                var svc = Svc(dir, () => new GatedHandler(Standard(), gate.Task));
                svc.Start();
                await Task.Delay(200);
                Equal(kept, File.Exists(file), $"{name} kept while the run waits");
                gate.SetResult();
                await svc.Current!;
            }
        });

        Test("Quality_Gate", async () =>
        {
            var b = await BuildBundle();
            True(BundleQuality.Check(b, 8).Servable, "full bundle servable");
            var cut = b with { Index = b.Index with { Tanks = b.Index.Tanks.Take(7).ToList() } };
            True(!BundleQuality.Check(cut, 8).Servable, "7 of 8 tanks held back");
            var first = b.Nations[0];
            var key = first.Tanks.Keys.First();
            var tanks = new Dictionary<string, NationTank>(first.Tanks) { [key] = first.Tanks[key] with { Profiles = first.Tanks[key].Profiles with { Stock = null } } };
            var noStock = b with { Nations = [first with { Tanks = tanks }, .. b.Nations.Skip(1)] };
            True(!BundleQuality.Check(noStock, 8).Servable, "a tank without stock profile (1 of 8) held back");
        });

        Test("Store_Ignores_Flat_Legacy_Bundle", () =>
        {
            var data = Directory.CreateDirectory(Path.Combine(TempDir("store"), "data")).FullName;
            File.WriteAllText(Path.Combine(data, "manifest.json"), "{}");
            var store = new BundleStore(data);
            True(!store.HasBundle, "flat bundle ignored");
            True(store.CurrentDir is null, "no current dir");
            return Task.CompletedTask;
        });

        Test("Store_Publish_Removes_Legacy_Flat_Bundle", () =>
        {
            var data = Directory.CreateDirectory(Path.Combine(TempDir("store"), "data")).FullName;
            foreach (var f in new[] { "manifest.json", "index.json", "icons.json", "account.json" }) File.WriteAllText(Path.Combine(data, f), "{}");
            Directory.CreateDirectory(Path.Combine(data, "nations"));
            File.WriteAllText(Path.Combine(data, "nations", "ussr.json"), "{}");
            var store = new BundleStore(data);
            var v = store.NewVersionDir(T0.UtcDateTime);
            File.WriteAllText(Path.Combine(v, "manifest.json"), "{}");
            store.Publish(v);
            True(!File.Exists(Path.Combine(data, "account.json")) && !File.Exists(Path.Combine(data, "manifest.json")), "flat files gone");
            True(!Directory.Exists(Path.Combine(data, "nations")), "flat nations folder gone");
            Equal(v, store.CurrentDir);
            return Task.CompletedTask;
        });

        Test("Refresh_Removes_Old_Forever_Cache", async () =>
        {
            var dir = TempDir("refresh");
            var cache = Directory.CreateDirectory(Path.Combine(dir, "cache")).FullName;
            File.WriteAllText(Path.Combine(cache, "0123456789abcdef0123456789abcdef.json"), "{}");  // written by the old client
            File.WriteAllText(Path.Combine(cache, "0123456789ABCDEF0123456789ABCDEF.bin"), "x");
            File.WriteAllText(Path.Combine(cache, "state.json"), "{}");  // CacheDir pointed somewhere shared
            var svc = Svc(dir, () => Standard());
            svc.Start(); await svc.Current!;
            Equal("state.json", string.Join(",", Directory.GetFiles(cache).Select(Path.GetFileName)), "only the old client's cache files removed");
        });

        Test("Store_Keeps_Previous_Version_Only", () =>
        {
            var data = Path.Combine(TempDir("store"), "data");
            var store = new BundleStore(data);
            var dirs = new List<string>();
            for (int i = 0; i < 3; i++)
            {
                var v = store.NewVersionDir(T0.UtcDateTime.AddMinutes(i));
                File.WriteAllText(Path.Combine(v, "manifest.json"), """{"generatedUtc":"2026-12-03T12:00:00Z"}""");
                store.Publish(v);
                dirs.Add(v);
            }
            Equal(dirs[2], store.CurrentDir);
            True(!Directory.Exists(dirs[0]) && Directory.Exists(dirs[1]), "oldest removed, previous kept");
            return Task.CompletedTask;
        });

        Test("Scheduler_Starts_Without_Bundle", async () =>
        {
            var (svc, sched, store, _) = Scheduled(TempDir("sched"), () => Standard());
            True(sched.Tick(), "starts without a bundle");
            await svc.Current!;
            True(store.HasBundle, "bundle published");
        });

        Test("Scheduler_Skips_Fresh_Data_Then_Runs_After_A_Day", async () =>
        {
            var (svc, sched, _, time) = Scheduled(TempDir("sched"), () => Standard());
            sched.Tick(); await svc.Current!;
            True(!sched.Tick(), "fresh data → no run");
            time.Advance(TimeSpan.FromHours(23));
            True(!sched.Tick(), "23 h → no run");
            time.Advance(TimeSpan.FromMinutes(61)); // the manifest was written a moment after the clock was set
            True(sched.Tick(), "24 h → run");
            await svc.Current!;
        });

        Test("Scheduler_Backs_Off_After_Failure", async () =>
        {
            var (svc, sched, _, time) = Scheduled(TempDir("sched"), () => new FakeHandler());
            True(sched.Tick(), "first attempt");
            await svc.Current!;
            time.Advance(TimeSpan.FromHours(1));
            True(!sched.Tick(), "1 h after a failure → wait");
            time.Advance(TimeSpan.FromHours(6));
            True(sched.Tick(), "7 h after a failure → retry");
            await svc.Current!;
        });

        Test("Refresh_Refuses_Second_Start_While_Running", async () =>
        {
            var dir = TempDir("refresh");
            var gate = new TaskCompletionSource();
            var svc = Svc(dir, () => new GatedHandler(Standard(), gate.Task));
            True(svc.Start(), "first start");
            True(!svc.Start(), "second start refused while running");
            True(svc.Status.Running, "running");
            gate.SetResult();
            await svc.Current!;
            True(!svc.Status.Running, "done");
        });

        Test("Refresh_Without_App_Id_Reports_Not_Configured", () =>
        {
            var svc = Svc(TempDir("refresh"), () => Standard(), appId: "");
            True(!svc.Configured, "not configured");
            True(!svc.Start(), "start refused");
            return Task.CompletedTask;
        });

        Test("Refresh_Api_Failure_Is_Reported_Not_Thrown", async () =>
        {
            var dir = TempDir("refresh");
            var svc = Svc(dir, () => new FakeHandler()); // every request 404s
            True(svc.Start(), "started");
            await svc.Current!;
            True(svc.Status.Error is { Length: > 0 }, "error reported");
            True(!svc.HasBundle, "no bundle written");
            Equal(RunOutcome.Failed, new RunRecordStore(Path.Combine(dir, "refresh-run.json")).Load()!.Outcome);
        });
    }

    /// <summary>Holds every request until the gate opens.</summary>
    private sealed class GatedHandler(FakeHandler inner, Task gate) : DelegatingHandler(inner)
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            await gate;
            return await base.SendAsync(request, ct);
        }
    }
}
