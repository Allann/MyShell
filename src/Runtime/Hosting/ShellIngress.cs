using Microsoft.Extensions.Options;
using Yarp.ReverseProxy.Forwarder;

namespace MyShell.Runtime;

/// <summary>
/// Everything that reaches the runtime passes here first. Requests for a widget origin are proxied to its
/// container; API requests need the session credential, the shell host and, for mutations, the shell origin;
/// any other host is refused; shell responses carry the shell's content security policy. Forwarded identity
/// will attach here later.
/// </summary>
public sealed class ShellIngress(RequestDelegate next, IOptions<RuntimeOptions> options)
{
    private readonly RuntimeOptions _options = options.Value;

    public async Task InvokeAsync(HttpContext context, Registry registry, Containers containers, IHttpForwarder forwarder, HttpMessageInvoker client)
    {
        var origin = _options.Origin;
        if (await WidgetRouting.TryProxy(context, registry, containers, forwarder, client, origin)) return;
        var shellAuthority = _options.ShellOrigin.Authority;
        if (context.Request.Path.StartsWithSegments("/api"))
        {
            if (context.Request.Headers.Authorization != "Bearer " + _options.Token)
            { context.Response.StatusCode = StatusCodes.Status401Unauthorized; return; }
            if (context.Request.Host.Value != shellAuthority ||
                (!HttpMethods.IsGet(context.Request.Method) && context.Request.Headers.Origin != origin))
            { context.Response.StatusCode = StatusCodes.Status403Forbidden; return; }
        }
        if (!string.Equals(context.Request.Host.Value, shellAuthority, StringComparison.OrdinalIgnoreCase))
        { context.Response.StatusCode = StatusCodes.Status404NotFound; return; }
        var shell = _options.ShellOrigin;
        var frames = $"{shell.Scheme}://*.{WidgetDomain(shell)}:{shell.Port}";
        context.Response.Headers.ContentSecurityPolicy = "default-src 'self'; style-src 'self' 'unsafe-inline'; frame-src " + frames + "; frame-ancestors 'none'; object-src 'none'; base-uri 'self'";
        await next(context);
    }

    /// <summary>Widget origins are allocated under the shell host's parent domain.</summary>
    private static string WidgetDomain(Uri shell) => shell.Host.Contains('.') ? shell.Host[(shell.Host.IndexOf('.') + 1)..] : shell.Host;
}
