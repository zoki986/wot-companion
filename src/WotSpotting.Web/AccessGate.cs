namespace WotSpotting.Web;

public enum AccessDecision { Allow, Deny }

public sealed record AccessResult(AccessDecision Decision, string Message);

/// <summary>
/// Lets only the listed accounts in, using the identity Azure App Service authentication puts in
/// X-MS-CLIENT-PRINCIPAL-NAME. That header can only be trusted while App Service sign-in is on
/// (WEBSITE_AUTH_ENABLED), so with an allowlist but no platform sign-in, everyone is refused.
/// </summary>
public sealed class AccessGate(IReadOnlyCollection<string> allowedUsers, Func<string, string?> env)
{
    public bool Enabled => allowedUsers.Count > 0;

    public AccessResult Check(string? principalName)
    {
        if (!Enabled) return new(AccessDecision.Allow, "");
        if (!string.Equals(env("WEBSITE_AUTH_ENABLED"), "true", StringComparison.OrdinalIgnoreCase))
            return new(AccessDecision.Deny, "Access is limited to listed accounts, but App Service sign-in isn't switched on. Turn on Authentication for this web app.");
        if (string.IsNullOrWhiteSpace(principalName))
            return new(AccessDecision.Deny, "Not signed in.");
        return allowedUsers.Any(u => string.Equals(u, principalName, StringComparison.OrdinalIgnoreCase))
            ? new(AccessDecision.Allow, "")
            : new(AccessDecision.Deny, $"Signed in as {principalName}, which isn't on this app's allowed list (Access:AllowedUsers).");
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
