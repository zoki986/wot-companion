using System.Text.Json.Nodes;
using Microsoft.AspNetCore.ResponseCompression;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using WotCompanion.Core;
using WotCompanion.Web;
using static WotCompanion.Tests.ApiFixtures;
using static WotCompanion.Tests.TestKit;

namespace WotCompanion.Tests;

public static class ServerTests
{
    private static string TempDir(string name) => Directory.CreateTempSubdirectory(name).FullName;

    private static WargamingSettings Settings(string dir, string appId = "test") => new()
    {
        ApplicationId = appId, Account = "sample_player", BaseUrl = BaseUrl,
        DataDir = Path.Combine(dir, "data"), CacheDir = Path.Combine(dir, "cache"),
    };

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

        Test("Refresh_Builds_Bundle_Into_DataDir", async () =>
        {
            var dir = TempDir("refresh");
            var svc = new RefreshService(Settings(dir), () => Standard());
            True(svc.Start(), "started");
            await svc.Current!;
            var st = svc.Status;
            True(!st.Running && st.Error is null, $"finished without error: {st.Error}");
            Equal(8, st.TankCount);
            Equal(0, st.Problems.Count);
            True(File.Exists(Path.Combine(dir, "data", "manifest.json")), "manifest written");
            True(File.Exists(Path.Combine(dir, "data", "nations", "ussr.json")), "nation written");
            True(svc.HasBundle, "HasBundle");
        });

        Test("Refresh_Refuses_Second_Start_While_Running", async () =>
        {
            var dir = TempDir("refresh");
            var gate = new TaskCompletionSource();
            var svc = new RefreshService(Settings(dir), () => new GatedHandler(Standard(), gate.Task));
            True(svc.Start(), "first start");
            True(!svc.Start(), "second start refused while running");
            True(svc.Status.Running, "running");
            gate.SetResult();
            await svc.Current!;
            True(!svc.Status.Running, "done");
        });

        Test("Refresh_Without_App_Id_Reports_Not_Configured", () =>
        {
            var svc = new RefreshService(Settings(TempDir("refresh"), appId: ""), () => Standard());
            True(!svc.Configured, "not configured");
            True(!svc.Start(), "start refused");
            return Task.CompletedTask;
        });

        Test("Refresh_Api_Failure_Is_Reported_Not_Thrown", async () =>
        {
            var svc = new RefreshService(Settings(TempDir("refresh")), () => new FakeHandler()); // every request 404s
            True(svc.Start(), "started");
            await svc.Current!;
            True(svc.Status.Error is { Length: > 0 }, "error reported");
            True(!svc.HasBundle, "no bundle written");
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
