using WotCompanion.Core;
using static WotCompanion.Tests.ApiFixtures;
using static WotCompanion.Tests.TestKit;

namespace WotCompanion.Tests;

public static class ApiClientTests
{
    private static WgApiClient Client(FakeHandler h, string? cacheDir = null) =>
        new(BaseUrl, "test-app", maxRequestsPerSecond: 1000, handler: h, cacheDir: cacheDir);

    public static void Register()
    {
        Test("Account_Tanks_Hidden_Is_Null", async () =>
        {
            True(await Client(Standard(accountHidden: true)).GetAccountTanksAsync(AccountId, default) is null, "hidden → null");
            var tanks = await Client(Standard()).GetAccountTanksAsync(AccountId, default);
            True(tanks is { Count: 3 }, $"public → list, count {tanks?.Count}");
        });

        Test("Find_Account_Returns_Wargaming_Spelling", async () =>
        {
            var h = Standard().Map("/wot/account/list/", "account_list.json", ("search", "SAMPLE_PLAYER"));
            var m = await Client(h).FindAccountAsync("SAMPLE_PLAYER", default);
            True(m is not null, "found");
            Equal(AccountId, m!.AccountId);
            Equal("sample_player", m.Nickname);
            True(await Client(Standard()).FindAccountAsync("nobody", default) is null, "unknown → null");
        });

        Test("Shared_Throttle_Spaces_Two_Clients", async () =>
        {
            using var throttle = new RequestThrottle(5);
            var a = new WgApiClient(BaseUrl, "x", handler: Standard(), throttle: throttle);
            var b = new WgApiClient(BaseUrl, "x", handler: Standard(), throttle: throttle);
            var sw = System.Diagnostics.Stopwatch.StartNew();
            for (int i = 0; i < 4; i++) await (i % 2 == 0 ? a : b).FindAccountAsync("sample_player", default);
            True(sw.ElapsedMilliseconds >= 550, $"4 requests at 5/s took {sw.ElapsedMilliseconds} ms");
        });

        Test("GetAllVehicles_Reads_All_Pages_And_TechTree_Fields", async () =>
        {
            var vehicles = await Client(Standard()).GetAllVehiclesAsync("en", default);
            Equal(8, vehicles.Count, "vehicle count");
            var t34 = vehicles.Single(v => v.TankId == T34);
            Equal(30200, t34.NextTanks![T3485], "next tank xp");
            Equal(41000, t34.PricesXp![Ms1], "price xp from parent");
            Equal("t-34", t34.Tag);
            True(t34.ModulesTree!.Count == 11, $"modules tree size {t34.ModulesTree.Count}");
            Equal("vehicleGun", t34.ModulesTree[114].Type);
            Equal(9400, t34.ModulesTree[114].PriceXp);
            Equal(330, t34.DefaultProfileRaw!["turret"]!["view_range"]!.GetValue<int>(), "stock view range");
            True(t34.Images?.SmallIcon?.EndsWith("/icons/1.png") == true, "small icon url");
        });

        Test("GetModuleTiers_Maps_Ids_To_Tiers", async () =>
        {
            var tiers = await Client(Standard()).GetModuleTiersAsync(default);
            Equal(6, tiers[114], "ZiS-4 tier");
            Equal(7, tiers[135], "D-2-5T tier");
        });

        Test("GetVehicleProfile_Returns_Profile_For_Valid_Combination", async () =>
        {
            var p = await Client(Standard()).GetVehicleProfileAsync(T34, new ModuleSet(113, 114, 116, 118, 120), default);
            Equal("57 mm ZiS-4", p!["gun"]!["name"]!.GetValue<string>());
        });

        Test("GetVehicleProfile_Returns_Null_On_Invalid_Combination", async () =>
        {
            var p = await Client(Standard()).GetVehicleProfileAsync(T34, new ModuleSet(110, 114, 116, 118, 120), default);
            True(p is null, "expected null for rejected combination");
        });

        Test("FindAccountId_Exact_Match", async () =>
        {
            Equal<long?>(AccountId, await Client(Standard()).FindAccountIdAsync("sample_player", default));
            Equal<long?>(null, await Client(Standard(accountFound: false)).FindAccountIdAsync("sample_player", default));
        });

        Test("GetAccountTanks_Maps_Stats", async () =>
        {
            var tanks = await Client(Standard()).GetAccountTanksAsync(AccountId, default);
            Equal(3, tanks.Count);
            var t34 = tanks.Single(t => t.TankId == T34);
            Equal(85, t34.Battles);
            Equal(46, t34.Wins);
            Equal(2, t34.MarkOfMastery);
        });

        Test("GetBytes_Returns_Icon_And_Null_On_404", async () =>
        {
            var c = Client(Standard());
            True((await c.GetBytesAsync(BaseUrl + "/icons/1.png", default))?.Length > 0, "icon bytes");
            True(await c.GetBytesAsync(BaseUrl + "/icons/999.png", default) is null, "missing icon -> null");
        });

        Test("Cache_Second_Run_Makes_No_Requests", async () =>
        {
            var dir = Directory.CreateTempSubdirectory("wgcache").FullName;
            var first = Standard();
            await Client(first, dir).GetAllVehiclesAsync("en", default);
            True(first.Requests.Count == 2, $"first run requests {first.Requests.Count}");

            var second = Standard();
            var again = await new WgApiClient(BaseUrl, "other-app-id", 1000, second, dir).GetAllVehiclesAsync("en", default);
            Equal(0, second.Requests.Count, "second run requests");
            Equal(8, again.Count);
        });

        Test("Cache_Rejected_Profile_Not_Requested_Again", async () =>
        {
            var dir = Directory.CreateTempSubdirectory("wgcache").FullName;
            var rejected = new ModuleSet(110, 114, 116, 118, 120);
            await Client(Standard(), dir).GetVehicleProfileAsync(T34, rejected, default);
            var second = Standard();
            var p = await Client(second, dir).GetVehicleProfileAsync(T34, rejected, default);
            True(p is null, "still rejected from cache");
            Equal(0, second.Requests.Count, "second run requests");
        });

        Test("Cache_Does_Not_Store_Rate_Limit_Errors", async () =>
        {
            var dir = Directory.CreateTempSubdirectory("wgcache").FullName;
            var flaky = new FlakyHandler(new FakeHandler().Map("/wot/encyclopedia/modules/", "rate_limit.json"), Standard());
            await new WgApiClient(BaseUrl, "x", 1000, flaky, dir).GetModuleTiersAsync(default);
            var second = Standard();
            Equal(6, (await Client(second, dir).GetModuleTiersAsync(default))[114]);
            Equal(0, second.Requests.Count, "served from cache after the retry succeeded");
        });

        Test("RateLimit_407_Retries", async () =>
        {
            var h = new FakeHandler()
                .Map("/wot/encyclopedia/modules/", "rate_limit.json");
            var flaky = new FlakyHandler(h, Standard());
            var tiers = await new WgApiClient(BaseUrl, "x", 1000, flaky).GetModuleTiersAsync(default);
            Equal(6, tiers[114]);
            Equal(2, flaky.Calls);
        });
    }

    /// <summary>First call goes to <paramref name="first"/>, all later calls to <paramref name="rest"/>.</summary>
    private sealed class FlakyHandler(FakeHandler first, FakeHandler rest) : DelegatingHandler
    {
        public int Calls { get; private set; }
        private readonly HttpMessageInvoker _first = new(first), _rest = new(rest);

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            (Calls++ == 0 ? _first : _rest).SendAsync(request, ct);
    }
}
