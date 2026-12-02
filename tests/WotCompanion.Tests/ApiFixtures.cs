namespace WotCompanion.Tests;

/// <summary>Ids from tools/make_fixtures.py and a handler wired to all canned responses.</summary>
public static class ApiFixtures
{
    public const string BaseUrl = "https://api.worldoftanks.eu";
    public const long AccountId = 500123456;
    public const long Ms1 = 3329, T34 = 1, T3485 = 2049, Su85 = 2817, Su5 = 3089, T127 = 33, SkodaT50 = 61953, Tvp = 62209;
    public static readonly long[] AllTanks = [Ms1, T34, T3485, Su85, Su5, T127, SkodaT50, Tvp];

    public static FakeHandler Standard(bool accountFound = true, bool accountHidden = false)
    {
        var h = new FakeHandler()
            .Map("/wot/encyclopedia/vehicles/", "vehicles_p1.json", ("page_no", "1"))
            .Map("/wot/encyclopedia/vehicles/", "vehicles_p2.json", ("page_no", "2"))
            .Map("/wot/encyclopedia/modules/", "modules.json")
            .Map("/wot/encyclopedia/vehicleprofile/", "profile_invalid.json")
            .Map("/wot/encyclopedia/vehicleprofile/", "profile_t34_zis4.json", ("tank_id", "1"), ("gun_id", "114"), ("turret_id", "113"))
            .Map("/wot/encyclopedia/vehicleprofile/", "profile_t34_f34.json", ("tank_id", "1"), ("gun_id", "112"), ("turret_id", "113"))
            .Map("/wot/encyclopedia/vehicleprofile/", "profile_t3485_d25t.json", ("tank_id", "2049"), ("gun_id", "135"), ("turret_id", "133"))
            .Map("/wot/encyclopedia/vehicleprofile/", "profile_t3485_d5t.json", ("tank_id", "2049"), ("gun_id", "134"), ("turret_id", "133"))
            .Map("/wot/account/list/", "account_list_empty.json")
            .Map("/wot/account/tanks/", accountHidden ? "account_tanks_hidden.json" : "account_tanks.json");
        if (accountFound)
            h.Map("/wot/account/list/", "account_list.json", ("search", "sample_player"));
        foreach (var id in AllTanks)
            h.Map($"/icons/{id}.png", "icon.png");
        return h;
    }
}
