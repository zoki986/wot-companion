namespace WotCompanion.Web;

/// <param name="SignedIn">Signed in through App Service authentication.</param>
/// <param name="IsOwner">May update data, keep lists on the server and see the played-tanks data.</param>
/// <param name="SignInAvailable">App Service sign-in is on, so the page can offer a sign-in link.</param>
public sealed record Viewer(bool SignedIn, string? Name, bool IsOwner, bool SignInAvailable);

/// <summary>
/// Who is viewing. The site is public; owner features need a signed-in account listed in
/// Access:AllowedUsers. The identity comes from X-MS-CLIENT-PRINCIPAL-NAME, set by App Service
/// authentication, and is only trusted while that is on (WEBSITE_AUTH_ENABLED). With no allowlist
/// (running locally) the viewer is the owner.
/// </summary>
public sealed class AccessGate(IReadOnlyCollection<string> allowedUsers, Func<string, string?> env)
{
    public Viewer Identify(string? principalName)
    {
        if (allowedUsers.Count == 0) return new Viewer(false, null, IsOwner: true, SignInAvailable: false);

        bool platformSignIn = string.Equals(env("WEBSITE_AUTH_ENABLED"), "true", StringComparison.OrdinalIgnoreCase);
        if (!platformSignIn || string.IsNullOrWhiteSpace(principalName))
            return new Viewer(false, null, false, platformSignIn);

        bool owner = allowedUsers.Any(u => string.Equals(u, principalName, StringComparison.OrdinalIgnoreCase));
        return new Viewer(true, principalName, owner, true);
    }
}

public static class HostPaths
{
    /// <summary>
    /// Absolute paths are used as given. Relative ones resolve against the content root locally,
    /// and against %HOME%/data/wot-companion on Azure App Service, which survives restarts and redeploys
    /// (the content root, site/wwwroot, is replaced on every deploy).
    /// </summary>
    public static string Resolve(string path, string contentRoot, Func<string, string?> env)
    {
        if (Path.IsPathRooted(path)) return path;
        var onAppService = !string.IsNullOrEmpty(env("WEBSITE_SITE_NAME")) && !string.IsNullOrEmpty(env("HOME"));
        var baseDir = onAppService ? Path.Combine(env("HOME")!, "data", "wot-companion") : contentRoot;
        return Path.GetFullPath(Path.Combine(baseDir, path));
    }
}
