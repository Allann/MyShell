using Microsoft.AspNetCore.Http.Features;
using MyShell.WidgetContracts;

namespace MyShell.Runtime;

/// <summary>A signed-in person: their permanent login subject, what to call them, and whether they administer the platform.</summary>
public sealed record Viewer(string Subject, string Username, string? Email, bool PlatformAdministrator)
{
    /// <summary>Whoever holds the launch token on a personal PC. The subject is the one People and Leave already store for them.</summary>
    public static readonly Viewer LocalOwner = new("administrator", "administrator", null, PlatformAdministrator: true) { IsLocalOwner = true };

    /// <summary>True only for <see cref="LocalOwner"/>: nobody who signs in to a shared installation can be marked as one.</summary>
    public bool IsLocalOwner { get; private init; }
}

public static class ViewerContext
{
    /// <summary>Who is asking, once <see cref="ShellIngress"/> has let an API request in.</summary>
    public static Viewer Viewer(this HttpContext context) => context.Features.GetRequiredFeature<Viewer>();
}

/// <summary>The only place identity headers for widgets are written.</summary>
public static class WidgetIdentity
{
    /// <summary>The headers for a request made for <paramref name="viewer"/>, or by the runtime itself when null.</summary>
    public static IEnumerable<KeyValuePair<string, string>> Headers(Viewer? viewer, string secret)
    {
        yield return new(IdentityHeaders.Ingress, secret);
        yield return new(IdentityHeaders.Caller, viewer is null ? IdentityHeaders.RuntimeCaller : IdentityHeaders.UserCaller);
        if (viewer is null) yield break;
        yield return new(IdentityHeaders.Subject, viewer.Subject);
        // Names may hold characters a header cannot.
        yield return new(IdentityHeaders.Username, Uri.EscapeDataString(viewer.Username));
        if (viewer.Email is { } email) yield return new(IdentityHeaders.Email, Uri.EscapeDataString(email));
        yield return new(IdentityHeaders.Role, viewer.PlatformAdministrator ? IdentityHeaders.AdministratorRole : IdentityHeaders.UserRole);
        if (viewer.IsLocalOwner) yield return new(IdentityHeaders.LocalOwner, "true");
    }

    /// <summary>Replaces whatever identity a client claimed with the verified one.</summary>
    public static void Stamp(IHeaderDictionary headers, Viewer viewer, string secret)
    {
        foreach (var claimed in headers.Keys.Where(name => name.StartsWith(IdentityHeaders.Prefix, StringComparison.OrdinalIgnoreCase)).ToArray())
            headers.Remove(claimed);
        foreach (var (name, value) in Headers(viewer, secret)) headers[name] = value;
    }
}
