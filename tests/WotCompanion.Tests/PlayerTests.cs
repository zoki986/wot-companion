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
