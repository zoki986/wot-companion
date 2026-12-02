using System.Text.Json;
using System.Text.Json.Nodes;
using WotCompanion.Core;
using WotCompanion.Core.Bundling;
using static WotCompanion.Tests.ApiFixtures;
using static WotCompanion.Tests.TestKit;

namespace WotCompanion.Tests;

public static class BundleTests
{
    private static async Task<(Bundle Bundle, FakeHandler Handler)> Build(string? nickname = "sample_player", FakeHandler? handler = null)
    {
        handler ??= Standard();
        var api = new WgApiClient(BaseUrl, "test", 1000, handler);
        var bundle = await new BundleBuilder(api, new BundleOptions(nickname)).BuildAsync(default);
        return (bundle, handler);
    }

    private static NationTank NationTankOf(Bundle b, long id) =>
        b.Nations.SelectMany(n => n.Tanks).Single(t => t.Key == id.ToString()).Value;

    private static string GunName(JsonObject? profile) => profile?["gun"]?["name"]?.GetValue<string>() ?? "";

    public static void Register()
    {
        Test("Build_From_Fixtures_Produces_All_Documents", async () =>
        {
            var (b, _) = await Build();
            Equal(1, b.Manifest.SchemaVersion);
            Equal("eu", b.Manifest.Region);
            Equal(8, b.Manifest.TankCount);
            Equal("czech,ussr", string.Join(",", b.Manifest.Nations));
            True(b.Manifest.HasAccount, "hasAccount");
            Equal(8, b.Index.Tanks.Count);
            Equal(2, b.Nations.Count);
            Equal(85, b.Account!.Tanks[T34.ToString()].Battles);
            Equal("sample_player", b.Account.Nickname);
            Equal(8, b.Icons.Icons.Count);
            True(b.Icons.Icons[T34.ToString()].StartsWith("data:image/png;base64,"), "icon data uri");
            var t34 = b.Index.Tanks.Single(t => t.Id == T34);
            Equal(30200, t34.NextTanks[T3485.ToString()]);
            Equal(41000, t34.PricesXp[Ms1.ToString()]);
            True(t34.HasIcon, "hasIcon");
        });

        Test("Build_Head_Stats_Come_From_Top_Profile", async () =>
        {
            var (b, _) = await Build();
            var head = b.Index.Tanks.Single(t => t.Id == T34).Head;
            Equal<int?>(470, head.Hp);
            Equal<double?>(85, head.Alpha);
            Equal<double?>(112, head.Pen);
            Equal<int?>(350, head.ViewRange);
        });

        Test("Build_Top_Uses_Best_Gun_And_AltGuns_Listed", async () =>
        {
            var (b, _) = await Build();
            var t3485 = NationTankOf(b, T3485);
            Equal("122 mm D-2-5T", GunName(t3485.Profiles.Top));
            Equal("76 mm S-54", GunName(t3485.Profiles.Stock));
            Equal("85 mm D-5T-85BM", string.Join(",", t3485.AltGuns.Select(a => a.Name)));
            var t34 = NationTankOf(b, T34);
            Equal("57 mm ZiS-4", GunName(t34.Profiles.Top));
            Equal("76 mm F-34", string.Join(",", t34.AltGuns.Select(a => a.Name)));
            Equal(6, t34.ModulesTree["114"].Tier);
        });

        Test("Build_Single_Config_Tank_Has_Top_Equal_Stock_And_No_Profile_Requests", async () =>
        {
            var (b, h) = await Build();
            var ms1 = NationTankOf(b, Ms1);
            Equal(ms1.Profiles.Stock!.ToJsonString(), ms1.Profiles.Top!.ToJsonString());
            Equal(0, ms1.AltGuns.Count);
            True(!h.Requests.Any(r => r.Query.Contains($"tank_id={Ms1}")), "no profile request for MS-1");
        });

        Test("Build_Without_Account_When_Nickname_Not_Found", async () =>
        {
            var (b, _) = await Build(handler: Standard(accountFound: false));
            True(b.Account is null, "account null");
            True(!b.Manifest.HasAccount, "hasAccount false");
        });

        Test("Build_Without_Account_When_Profile_Hidden", async () =>
        {
            var (b, _) = await Build(handler: Standard(accountHidden: true));
            True(b.Account is null, "account null for hidden profile");
        });

        Test("Validate_Accepts_Fixture_Bundle", async () =>
        {
            var (b, _) = await Build();
            Equal("", string.Join("; ", BundleValidator.Validate(b, apiTotal: 8)));
        });

        Test("Validate_Reports_Dangling_NextTank_And_Count_Mismatch", async () =>
        {
            var (b, _) = await Build();
            b.Index.Tanks.Single(t => t.Id == T34).NextTanks["999"] = 1000;
            var problems = BundleValidator.Validate(b, apiTotal: 9);
            True(problems.Any(p => p.Contains("999")), "dangling id reported");
            True(problems.Any(p => p.Contains("9")), "count mismatch reported");
            Equal(2, problems.Count);
        });

        Test("Writer_Output_Roundtrips_And_Removes_Stale_Nation_File", async () =>
        {
            var (b, _) = await Build();
            var dir = Directory.CreateTempSubdirectory("bundle").FullName;
            Directory.CreateDirectory(Path.Combine(dir, "nations"));
            File.WriteAllText(Path.Combine(dir, "nations", "france.json"), "{}");

            BundleWriter.Write(b, dir);

            True(!File.Exists(Path.Combine(dir, "nations", "france.json")), "stale nation removed");
            foreach (var f in new[] { "manifest.json", "index.json", "account.json", "icons.json", "nations/ussr.json", "nations/czech.json" })
                True(File.Exists(Path.Combine(dir, f)), $"{f} written");

            using var index = JsonDocument.Parse(File.ReadAllText(Path.Combine(dir, "index.json")));
            Equal(1, index.RootElement.GetProperty("schemaVersion").GetInt32());
            var first = index.RootElement.GetProperty("tanks")[0];
            True(first.TryGetProperty("shortName", out _), "index uses camelCase");

            using var ussr = JsonDocument.Parse(File.ReadAllText(Path.Combine(dir, "nations", "ussr.json")));
            var top = ussr.RootElement.GetProperty("tanks").GetProperty(T34.ToString()).GetProperty("profiles").GetProperty("top");
            Equal(350, top.GetProperty("turret").GetProperty("view_range").GetInt32());
            True(File.ReadAllText(Path.Combine(dir, "nations", "czech.json")).Contains("Škoda"), "UTF-8 names unescaped");
        });

        Test("Writer_Skips_Account_File_When_No_Account", async () =>
        {
            var (b, _) = await Build(nickname: null);
            var dir = Directory.CreateTempSubdirectory("bundle").FullName;
            File.WriteAllText(Path.Combine(dir, "account.json"), "{}");
            BundleWriter.Write(b, dir);
            True(!File.Exists(Path.Combine(dir, "account.json")), "stale account.json removed");
        });
    }
}
