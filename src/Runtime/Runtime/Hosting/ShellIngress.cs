using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using Yarp.ReverseProxy.Forwarder;

namespace MyShell.Runtime;

/// <summary>
/// Everything that reaches the runtime passes here first, and here a request gets its <see cref="Viewer"/>. Requests for a
/// widget origin need a session and are proxied to its container; API requests need a session or the launch token, the shell
/// host and the shell origin; any other host is refused; shell responses carry the shell's content security policy.
/// </summary>
public sealed class ShellIngress(RequestDelegate next, IOptions<RuntimeOptions> options)
{
    private readonly RuntimeOptions _options = options.Value;

    public async Task InvokeAsync(HttpContext context, Registry registry, Containers containers, Sessions sessions, IHttpForwarder forwarder, HttpMessageInvoker client)
    {
        var origin = _options.Origin;
        if (await WidgetRouting.TryProxy(context, registry, containers, sessions, forwarder, client, origin)) return;
        var shell = _options.ShellOrigin;
        if (context.Request.Path.StartsWithSegments("/api"))
        {
            if ((sessions.Find(context.Request) ?? LaunchTokenHolder(context.Request)) is not { } viewer)
            { context.Response.StatusCode = StatusCodes.Status401Unauthorized; return; }
            // Widget pages share the session cookie, so a request that says it is from anywhere but the shell is refused, reads
            // included. Browsers may leave the origin out of a read, never out of a change.
            var from = context.Request.Headers.Origin;
            if (context.Request.Host.Value != shell.Authority || (from != origin && (from.Count > 0 || !HttpMethods.IsGet(context.Request.Method))))
            { context.Response.StatusCode = StatusCodes.Status403Forbidden; return; }
            context.Features.Set(viewer);
        }
        if (!string.Equals(context.Request.Host.Value, shell.Authority, StringComparison.OrdinalIgnoreCase))
        { context.Response.StatusCode = StatusCodes.Status404NotFound; return; }
        var frames = $"{shell.Scheme}://*.{_options.WidgetDomain}:{shell.Port}";
        context.Response.Headers.ContentSecurityPolicy = "default-src 'self'; style-src 'self' 'unsafe-inline'; frame-src " + frames + "; frame-ancestors 'none'; object-src 'none'; base-uri 'self'";
        await next(context);
    }

    /// <summary>On a personal PC, whoever holds the launch token is the local owner.</summary>
    private Viewer? LaunchTokenHolder(HttpRequest request) =>
        CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(request.Headers.Authorization.ToString()), Encoding.UTF8.GetBytes("Bearer " + _options.Token))
            ? Viewer.LocalOwner : null;
}
