using WotCompanion.Web;
using static WotCompanion.Tests.TestKit;

namespace WotCompanion.Tests;

public static class AzureTests
{
    private static readonly Dictionary<string, string?> EasyAuthOn = new() { ["WEBSITE_AUTH_ENABLED"] = "True" };
    private static string? Env(Dictionary<string, string?> env, string key) => env.GetValueOrDefault(key);

    public static void Register()
    {
        Test("Viewer_Local_Without_Allowlist_Is_Owner", () =>
        {
            // Running on your own PC with no allowlist: you're the owner, there's no sign-in.
            var v = new AccessGate([], k => null).Identify(principalName: null);
            Equal(new Viewer(SignedIn: false, Name: null, IsOwner: true, SignInAvailable: false), v);
            return Task.CompletedTask;
        });

        Test("Viewer_Anonymous_Visitor_Is_Not_Owner", () =>
        {
            var v = new AccessGate(["allowed-user"], k => Env(EasyAuthOn, k)).Identify(null);
            Equal(new Viewer(false, null, false, true), v);
            return Task.CompletedTask;
        });

        Test("Viewer_Listed_User_Is_Owner_Case_Insensitive", () =>
        {
            var v = new AccessGate(["allowed-user"], k => Env(EasyAuthOn, k)).Identify("Allowed-User");
            Equal(new Viewer(true, "Allowed-User", true, true), v);
            return Task.CompletedTask;
        });

        Test("Viewer_Other_Signed_In_User_Is_Not_Owner", () =>
        {
            var v = new AccessGate(["allowed-user"], k => Env(EasyAuthOn, k)).Identify("someone-else");
            Equal(new Viewer(true, "someone-else", false, true), v);
            return Task.CompletedTask;
        });

        Test("Viewer_Ignores_Identity_Header_When_Platform_Sign_In_Is_Off", () =>
        {
            // Without App Service authentication the header could be sent by anyone: treat as anonymous.
            var v = new AccessGate(["allowed-user"], k => null).Identify("allowed-user");
            Equal(new Viewer(false, null, false, false), v);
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
