using WotSpotting.Web;
using static WotSpotting.Tests.TestKit;

namespace WotSpotting.Tests;

public static class AzureTests
{
    private static readonly Dictionary<string, string?> EasyAuthOn = new() { ["WEBSITE_AUTH_ENABLED"] = "True" };
    private static string? Env(Dictionary<string, string?> env, string key) => env.GetValueOrDefault(key);

    public static void Register()
    {
        Test("AccessGate_Open_When_No_Allowlist", () =>
        {
            var gate = new AccessGate([], k => null);
            Equal(AccessDecision.Allow, gate.Check(principalName: null).Decision);
            return Task.CompletedTask;
        });

        Test("AccessGate_Allows_Listed_User_Case_Insensitive", () =>
        {
            var gate = new AccessGate(["allowed-user"], k => Env(EasyAuthOn, k));
            Equal(AccessDecision.Allow, gate.Check("Allowed-User").Decision);
            return Task.CompletedTask;
        });

        Test("AccessGate_Denies_Other_Or_Anonymous_User", () =>
        {
            var gate = new AccessGate(["allowed-user"], k => Env(EasyAuthOn, k));
            var other = gate.Check("someone-else");
            Equal(AccessDecision.Deny, other.Decision);
            True(other.Message.Contains("someone-else"), "message names the signed-in account");
            Equal(AccessDecision.Deny, gate.Check(null).Decision);
            return Task.CompletedTask;
        });

        Test("AccessGate_Fails_Closed_When_Platform_Sign_In_Is_Off", () =>
        {
            // Without App Service authentication the identity header could be sent by anyone.
            var gate = new AccessGate(["allowed-user"], k => null);
            var r = gate.Check("allowed-user");
            Equal(AccessDecision.Deny, r.Decision);
            True(r.Message.Contains("sign-in"), r.Message);
            return Task.CompletedTask;
        });

        Test("Paths_Stay_Relative_To_Content_Root_Locally", () =>
        {
            var p = HostPaths.Resolve("App_Data/state.json", "/srv/app", k => null);
            Equal(Path.GetFullPath("/srv/app/App_Data/state.json"), p);
            return Task.CompletedTask;
        });

        Test("Paths_Go_To_Persistent_Home_On_App_Service", () =>
        {
            var env = new Dictionary<string, string?> { ["WEBSITE_SITE_NAME"] = "wotc", ["HOME"] = "/home" };
            var p = HostPaths.Resolve("App_Data/state.json", "/home/site/wwwroot", k => Env(env, k));
            Equal(Path.GetFullPath("/home/data/wot-companion/App_Data/state.json"), p);
            return Task.CompletedTask;
        });

        Test("Paths_Absolute_Setting_Wins", () =>
        {
            var env = new Dictionary<string, string?> { ["WEBSITE_SITE_NAME"] = "wotc", ["HOME"] = "/home" };
            Equal("/mnt/x/state.json", HostPaths.Resolve("/mnt/x/state.json", "/home/site/wwwroot", k => Env(env, k)));
            return Task.CompletedTask;
        });
    }
}
