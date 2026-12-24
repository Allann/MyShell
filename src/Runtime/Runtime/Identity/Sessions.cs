using System.Collections.Concurrent;
using System.Security.Cryptography;
using Microsoft.Extensions.Options;
using Microsoft.Net.Http.Headers;

namespace MyShell.Runtime;

/// <summary>
/// Signed-in sessions, in memory only: restarting the runtime signs everyone out. A session is carried by one cookie that
/// covers the shell and every widget origin, which embedded widget pages need because they cannot send a bearer token.
/// </summary>
public sealed class Sessions(IOptions<RuntimeOptions> options)
{
    private const string Cookie = "myshell-session";
    private readonly RuntimeOptions _options = options.Value;
    private readonly ConcurrentDictionary<string, Viewer> _sessions = new();

    public Viewer? Find(HttpRequest request) =>
        request.Cookies[Cookie] is { } id && _sessions.TryGetValue(id, out var viewer) ? viewer : null;

    public void Start(HttpContext context, Viewer viewer)
    {
        // Reopening or reconnecting the shell keeps its session instead of adding another.
        if (Find(context.Request) == viewer) return;
        var id = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));
        _sessions[id] = viewer;
        context.Response.Cookies.Append(Cookie, id, new CookieOptions
        {
            Domain = _options.WidgetDomain, Path = "/", HttpOnly = true, SameSite = Microsoft.AspNetCore.Http.SameSiteMode.Strict,
            Secure = _options.ShellOrigin.Scheme == Uri.UriSchemeHttps,
        });
    }

    /// <summary>Removes the session from a request about to be passed to a widget, leaving the widget's own cookies.</summary>
    public static void Hide(HttpRequest request)
    {
        if (!CookieHeaderValue.TryParseList(request.Headers.Cookie, out var cookies)) { request.Headers.Remove("Cookie"); return; }
        var kept = cookies.Where(cookie => cookie.Name != Cookie).Select(cookie => cookie.ToString()).ToArray();
        if (kept.Length == 0) request.Headers.Remove("Cookie");
        else request.Headers.Cookie = string.Join("; ", kept);
    }
}
