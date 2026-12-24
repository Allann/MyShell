using System.Collections.Concurrent;
using System.Security.Cryptography;
using Microsoft.Extensions.Options;
using Microsoft.Net.Http.Headers;

namespace MyShell.Runtime;

/// <summary>
/// Signed-in sessions, in memory only: restarting the runtime signs everyone out. A session is carried by one cookie that
/// covers the shell and every widget origin, which embedded widget pages need because they cannot send a bearer token.
/// </summary>
public sealed class Sessions(IOptions<RuntimeOptions> options, KeycloakClient keycloak, TimeProvider time)
{
    private const string Cookie = "myshell-session";
    private readonly RuntimeOptions _options = options.Value;
    private readonly ConcurrentDictionary<string, Session> _sessions = new();

    /// <summary>The request's session, unless it is over. Reading it does not count as activity.</summary>
    public Session? Find(HttpRequest request) =>
        request.Cookies[Cookie] is { } id && _sessions.TryGetValue(id, out var session) && !session.IsOver(_options.Sessions, time.GetUtcNow()) ? session : null;

    /// <summary>Records that the person did something, as opposed to an open page updating itself.</summary>
    public void Used(Session session) => session.Used(time.GetUtcNow());

    /// <summary>Signs in the holder of the launch token. Reopening or reconnecting the shell keeps its session.</summary>
    public void StartLocal(HttpContext context, Viewer viewer)
    {
        if (Find(context.Request)?.Viewer != viewer) Start(context, viewer, refreshToken: null);
    }

    /// <summary>Signs in someone Keycloak has vouched for, ending whatever session their browser had.</summary>
    public async Task StartSharedAsync(HttpContext context, Viewer viewer, string refreshToken, CancellationToken token)
    {
        if (Find(context.Request) is { } earlier) await EndAsync(earlier, token);
        Start(context, viewer, refreshToken);
    }

    private void Start(HttpContext context, Viewer viewer, string? refreshToken)
    {
        var id = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));
        _sessions[id] = new(id, viewer, refreshToken, time.GetUtcNow());
        context.Response.Cookies.Append(Cookie, id, CookieSettings());
    }

    /// <summary>Signs out: here at once, and in Keycloak so that signing in again needs the passkey.</summary>
    public async Task SignOutAsync(HttpContext context, Session session)
    {
        context.Response.Cookies.Delete(Cookie, CookieSettings());
        // Not the request's token: leaving the page must not leave the Keycloak session open.
        await EndAsync(session, CancellationToken.None);
    }

    /// <summary>Ends sessions past a limit, and asks Keycloak about those not checked recently. A session it does not confirm ends.</summary>
    public Task CheckAsync(CancellationToken token) => Task.WhenAll(_sessions.Values.Select(session => CheckAsync(session, token)));

    private async Task CheckAsync(Session session, CancellationToken token)
    {
        var now = time.GetUtcNow();
        if (session.IsOver(_options.Sessions, now)) { await EndAsync(session, token); return; }
        // Checked early enough that the interval has not passed by the next look.
        if (session.RefreshToken is not { } refreshToken || now - session.CheckedAt <= _options.Sessions.CheckInterval - SessionWatch.Interval) return;
        if (await keycloak.CheckAsync(refreshToken, token) is not { } account) { await EndAsync(session, token); return; }
        session.Renew(account, now);
        // Signed out while Keycloak was answering: end the session it has just renewed.
        if (!_sessions.ContainsKey(session.Id)) await keycloak.EndSessionAsync(account.RefreshToken, token);
    }

    private async Task EndAsync(Session session, CancellationToken token)
    {
        if (!_sessions.TryRemove(session.Id, out _)) return;
        session.End();
        if (session.RefreshToken is { } refreshToken) await keycloak.EndSessionAsync(refreshToken, token);
    }

    private CookieOptions CookieSettings() => new()
    {
        Domain = _options.WidgetDomain, Path = "/", HttpOnly = true, SameSite = Microsoft.AspNetCore.Http.SameSiteMode.Strict,
        Secure = _options.ShellOrigin.Scheme == Uri.UriSchemeHttps,
    };

    /// <summary>Removes the session from a request about to be passed to a widget, leaving the widget's own cookies.</summary>
    public static void Hide(HttpRequest request)
    {
        if (!CookieHeaderValue.TryParseList(request.Headers.Cookie, out var cookies)) { request.Headers.Remove("Cookie"); return; }
        var kept = cookies.Where(cookie => cookie.Name != Cookie).Select(cookie => cookie.ToString()).ToArray();
        if (kept.Length == 0) request.Headers.Remove("Cookie");
        else request.Headers.Cookie = string.Join("; ", kept);
    }
}
