using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using WotCompanion.Core;
using WotCompanion.Web;
using static WotCompanion.Tests.ApiFixtures;
using static WotCompanion.Tests.TestKit;

namespace WotCompanion.Tests;

public static class PlayerTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 3, 12, 0, 0, TimeSpan.Zero);

    private static (PlayerService, FakeHandler, FixedTime) Make(FakeHandler? h = null, string appId = "test")
    {
        h ??= Standard();
        var time = new FixedTime(T0);
        var settings = new WargamingSettings { ApplicationId = appId, BaseUrl = BaseUrl };
        return (new PlayerService(settings, new RequestThrottle(1000), time, () => h), h, time);
    }

    public static void Register()
    {
        Test("Player_Invalid_Names", async () =>
        {
            var (svc, h, _) = Make();
            foreach (var name in new[] { "", "ab", "a b", new string('x', 25), "<script>", null })
                Equal(PlayerStatus.Invalid, (await svc.LookupAsync(name, default)).Status, $"'{name}'");
            Equal(0, h.Requests.Count, "no requests for invalid names");
        });

        Test("Player_Found_With_Tanks", async () =>
        {
            var (svc, _, _) = Make();
            var r = await svc.LookupAsync("sample_player", default);
            Equal(PlayerStatus.Found, r.Status);
            Equal(85, r.Player!.Tanks["1"].Battles);
            True(!r.Player.Hidden, "not hidden");
            Equal(AccountId, r.Player.AccountId);
        });

        Test("Player_Case_Insensitive_Cached", async () =>
        {
            var (svc, h, _) = Make(Standard().Map("/wot/account/list/", "account_list.json", ("search", "SAMPLE_PLAYER")));
            var first = await svc.LookupAsync("SAMPLE_PLAYER", default);
            var count = h.Requests.Count;
            var second = await svc.LookupAsync("sample_player", default);
            True(!first.FromCache && second.FromCache, "second from cache");
            Equal("sample_player", second.Player!.Nickname);
            Equal(count, h.Requests.Count, "no new requests");
        });

        Test("Player_Cache_Expires", async () =>
        {
            var (svc, _, time) = Make();
            await svc.LookupAsync("sample_player", default);
            time.Advance(TimeSpan.FromMinutes(31));
            True(!(await svc.LookupAsync("sample_player", default)).FromCache, "expired after 30 min");
        });

        Test("Player_Hidden", async () =>
        {
            var (svc, _, _) = Make(Standard(accountHidden: true));
            var r = await svc.LookupAsync("sample_player", default);
            Equal(PlayerStatus.Found, r.Status);
            True(r.Player!.Hidden, "hidden");
            Equal(0, r.Player.Tanks.Count);
        });

        Test("Player_Not_Found_Cached_Five_Minutes", async () =>
        {
            var (svc, h, time) = Make();
            Equal(PlayerStatus.NotFound, (await svc.LookupAsync("nobody", default)).Status);
            var count = h.Requests.Count;
            time.Advance(TimeSpan.FromMinutes(4));
            True((await svc.LookupAsync("nobody", default)).FromCache, "cached at 4 min");
            Equal(count, h.Requests.Count);
            time.Advance(TimeSpan.FromMinutes(2));
            True(!(await svc.LookupAsync("nobody", default)).FromCache, "fetched again at 6 min");
        });

        Test("Player_Unavailable_Not_Cached", async () =>
        {
            var (svc, h, _) = Make(new FakeHandler());
            Equal(PlayerStatus.Unavailable, (await svc.LookupAsync("sample_player", default)).Status);
            var count = h.Requests.Count;
            Equal(PlayerStatus.Unavailable, (await svc.LookupAsync("sample_player", default)).Status);
            True(h.Requests.Count > count, "asked again");
        });

        Test("Player_Not_Configured", async () =>
        {
            var (svc, _, _) = Make(appId: "");
            Equal(PlayerStatus.NotConfigured, (await svc.LookupAsync("sample_player", default)).Status);
        });

        Test("ClientIp_Uses_Last_Of_Several_Forwarded_Headers", () =>
        {
            var ctx = new DefaultHttpContext();
            ctx.Request.Headers.Append("X-Forwarded-For", "9.9.9.9");      // sent by the caller
            ctx.Request.Headers.Append("X-Forwarded-For", "1.2.3.4:5000"); // added by the App Service front end
            Equal("1.2.3.4", ClientIp.Of(ctx.Request, onAppService: true));
            return Task.CompletedTask;
        });

        Test("LookupGate_Per_Visitor_And_Site_Wide", () =>
        {
            using var gate = new LookupGate();
            for (int i = 0; i < LookupGate.PerVisitorPerMinute; i++)
                True(gate.TryEnter("1.1.1.1", out _) || i >= LookupGate.SiteBurst, $"visitor permit {i}");
            using var fresh = new LookupGate();
            int allowed = 0;
            for (int i = 0; i < LookupGate.SiteBurst + 5; i++) if (fresh.TryEnter($"10.0.0.{i}", out _)) allowed++;
            Equal(LookupGate.SiteBurst, allowed, "site-wide burst caps different visitors");
            using var perVisitor = new LookupGate(siteBurst: 1000, sitePerSecond: 1000);
            for (int i = 0; i < LookupGate.PerVisitorPerMinute; i++) perVisitor.TryEnter("2.2.2.2", out _);
            True(!perVisitor.TryEnter("2.2.2.2", out var wait), "21st from one visitor denied");
            True(wait > TimeSpan.Zero, "retry-after given");
            True(perVisitor.TryEnter("3.3.3.3", out _), "another visitor still allowed");
            return Task.CompletedTask;
        });

        Test("Player_Endpoint_Status_Codes", async () =>
        {
            async Task<(int Status, string? RetryAfter)> Call(string? name, PlayerService svc, LookupGate gate)
            {
                var ctx = new DefaultHttpContext { RequestServices = new ServiceCollection().AddLogging().BuildServiceProvider() };
                ctx.Response.Body = new MemoryStream();
                var result = await PlayerEndpoint.HandleAsync(name, svc, gate, ctx.Request, onAppService: false, default);
                await result.ExecuteAsync(ctx);
                return (ctx.Response.StatusCode, ctx.Response.Headers.RetryAfter.FirstOrDefault());
            }
            var (svc, _, _) = Make();
            using var gate = new LookupGate();
            Equal(200, (await Call("sample_player", svc, gate)).Status);
            Equal(404, (await Call("nobody", svc, gate)).Status);
            Equal(400, (await Call("a b", svc, gate)).Status);
            Equal(503, (await Call("sample_player", Make(appId: "").Item1, gate)).Status);
            Equal(502, (await Call("sample_player", Make(new FakeHandler()).Item1, gate)).Status);

            using var tight = new LookupGate(perVisitorPerMinute: 1);
            var (fresh, _, _) = Make();
            Equal(200, (await Call("sample_player", fresh, tight)).Status);
            Equal(200, (await Call("SAMPLE_PLAYER", fresh, tight)).Status, "cached answer costs no permit");
            Equal(400, (await Call("<b>", fresh, tight)).Status, "invalid name costs no permit");
            var denied = await Call("nobody", fresh, tight);
            Equal(429, denied.Status);
            True(int.Parse(denied.RetryAfter!) > 0, "Retry-After seconds");
        });

        Test("Player_Service_Reuses_One_Client", async () =>
        {
            int created = 0;
            var h = Standard();
            var settings = new WargamingSettings { ApplicationId = "test", BaseUrl = BaseUrl };
            var svc = new PlayerService(settings, new RequestThrottle(1000), new FixedTime(T0), () => { created++; return h; });
            await svc.LookupAsync("sample_player", default);
            await svc.LookupAsync("nobody", default);
            await svc.LookupAsync("someone_else", default);
            Equal(1, created, "one handler for all lookups");
        });

        Test("ClientIp_Forwarded", () =>
        {
            Equal("1.2.3.4", ClientIp.Of("1.2.3.4:5678", "10.0.0.1", true));
            Equal("1.2.3.4", ClientIp.Of("5.6.7.8, 1.2.3.4", "10.0.0.1", true));
            Equal("[2001:db8::1]", ClientIp.Of("[2001:db8::1]:443", "10.0.0.1", true));
            Equal("10.0.0.1", ClientIp.Of("1.2.3.4", "10.0.0.1", false));
            Equal("unknown", ClientIp.Of(null, null, true));
            return Task.CompletedTask;
        });
    }

}
