using Microsoft.AspNetCore.Http;
using MyShell.WidgetContracts;

namespace MyShell.Identity;

/// <summary>Who a request is from, once <see cref="WidgetIdentityMiddleware"/> has let it in.</summary>
public abstract record Caller
{
    private Caller() { }

    /// <summary>A signed-in person. <see cref="Username"/> and <see cref="Email"/> are for display; only <see cref="Subject"/> identifies them.
    /// <see cref="IsLocalOwner"/> is true only on a personal PC, where nobody else can sign in.</summary>
    public sealed record User(string Subject, string? Username, string? Email, bool IsPlatformAdministrator, bool IsLocalOwner) : Caller;

    /// <summary>The runtime acting for itself, such as reading a snapshot for another widget.</summary>
    public sealed record Runtime : Caller;

    /// <summary>A widget running on its own for development: anyone, claiming to be <see cref="ClaimedSubject"/> or nobody in particular.</summary>
    public sealed record Standalone(string? ClaimedSubject) : Caller;

    /// <summary>The caller the headers describe, or null when they do not say.</summary>
    internal static Caller? From(IHeaderDictionary headers) => headers[IdentityHeaders.Caller].ToString() switch
    {
        IdentityHeaders.RuntimeCaller => new Runtime(),
        IdentityHeaders.UserCaller when headers[IdentityHeaders.Subject].ToString() is var subject && !string.IsNullOrWhiteSpace(subject) =>
            new User(subject, Text(headers, IdentityHeaders.Username), Text(headers, IdentityHeaders.Email), headers[IdentityHeaders.Role] == IdentityHeaders.AdministratorRole,
                headers[IdentityHeaders.LocalOwner] == "true"),
        _ => null,
    };

    private static string? Text(IHeaderDictionary headers, string name) => headers.TryGetValue(name, out var value) ? Uri.UnescapeDataString(value.ToString()) : null;
}
