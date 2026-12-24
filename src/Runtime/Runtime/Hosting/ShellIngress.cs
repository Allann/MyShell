using System.Net;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using Yarp.ReverseProxy.Forwarder;

namespace MyShell.Runtime;

/// <summary>
/// Everything that reaches the runtime passes here first, and here a request gets its <see cref="Viewer"/>. Requests for a
/// widget origin need a session and are proxied to its container; API requests need a session or the launch token, the shell
/// host and the shell origin, and a shared installation never accepts the token; any other host is refused; shell responses carry the shell's content security policy.
/// </summary>
public sealed class ShellIngress(RequestDelegate next, IOptions<RuntimeOptions> options)
{
    private readonly RuntimeOptions _options = options.Value;

    public async Task InvokeAsync(HttpContext context, Registry registry, Containers containers, Sessions sessions, IHttpForwarder forwarder, HttpMessageInvoker client)
    {
        // Whatever the runtime was told to listen on, a personal PC serves nobody else.
        if (!_options.IsShared && context.Connection.RemoteIpAddress is { } address && !IPAddress.IsLoopback(address))
        { context.Response.StatusCode = StatusCodes.Status403Forbidden; return; }
        var origin = _options.Origin;
        if (await WidgetRouting.TryProxy(context, registry, containers, sessions, forwarder, client, origin)) return;
        var shell = _options.ShellOrigin;
        if (context.Request.Path.StartsWithSegments("/api") && !await AdmitAsync(context, sessions, shell)) return;
        if (!string.Equals(context.Request.Host.Value, shell.Authority, StringComparison.OrdinalIgnoreCase))
        { context.Response.StatusCode = StatusCodes.Status404NotFound; return; }
        var frames = $"{shell.Scheme}://*.{_options.WidgetDomain}:{shell.Port}";
        context.Response.Headers.ContentSecurityPolicy = "default-src 'self'; style-src 'self' 'unsafe-inline'; frame-src " + frames + "; frame-ancestors 'none'; object-src 'none'; base-uri 'self'";
        await next(context);
    }

    /// <summary>Lets an API request through with its viewer, or answers it with a refusal.</summary>
    private async Task<bool> AdmitAsync(HttpContext context, Sessions sessions, Uri shell)
    {
        var request = context.Request;
        var session = sessions.Find(request);
        if ((session?.Viewer ?? LaunchTokenHolder(request)) is not { } viewer) { await RefuseAsync(context); return false; }
        // Widget pages share the session cookie, so a request that says it is from anywhere but the shell is refused, reads
        // included. Browsers may leave the origin out of a read, never out of a change.
        var from = request.Headers.Origin;
        if (request.Host.Value != shell.Authority || (from != _options.Origin && (from.Count > 0 || !HttpMethods.IsGet(request.Method))))
        { context.Response.StatusCode = StatusCodes.Status403Forbidden; return false; }
        context.Features.Set(viewer);
        context.Features.Set(session);
        // Commands are activity; the shell's own reads are not, or an open page would never time out.
        if (session is not null && request.Path.StartsWithSegments("/api/widgets") && !HttpMethods.IsGet(request.Method)) sessions.Used(session);
        return true;
    }

    /// <summary>Nobody is signed in. A shared installation says where to do that.</summary>
    private Task RefuseAsync(HttpContext context) => Results.Problem(statusCode: StatusCodes.Status401Unauthorized, title: "Nobody is signed in.",
        extensions: _options.IsShared ? new Dictionary<string, object?> { ["signIn"] = SignIn.Path } : null).ExecuteAsync(context);

    /// <summary>On a personal PC, whoever holds the launch token is the local owner.</summary>
    private Viewer? LaunchTokenHolder(HttpRequest request) =>
        !_options.IsShared && CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(request.Headers.Authorization.ToString()), Encoding.UTF8.GetBytes("Bearer " + _options.Token))
            ? Viewer.LocalOwner : null;
}
