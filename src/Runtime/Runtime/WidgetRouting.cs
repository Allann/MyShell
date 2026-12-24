using MyShell.Runtime.Domain;
using Yarp.ReverseProxy.Forwarder;

namespace MyShell.Runtime;

public static class WidgetRouting
{
    /// <summary>
    /// Answers a request for a widget's origin; false when the host is not a widget's. Only a signed-in person gets through,
    /// carrying the runtime's identity headers and none of their own credentials. Every widget shares the session cookie, so
    /// a change is accepted only from the widget's own pages.
    /// </summary>
    public static async Task<bool> TryProxy(HttpContext context, Registry registry, Containers containers, Sessions sessions, IHttpForwarder forwarder, HttpMessageInvoker client, string shellOrigin)
    {
        var request = context.Request;
        var widget = registry.Read().Widgets.FirstOrDefault(w => WidgetLifecycle.OriginOf(w.Lifecycle) is { } origin &&
            string.Equals(new Uri(origin).Authority, request.Host.Value, StringComparison.OrdinalIgnoreCase));
        if (widget is null) return false;
        if (sessions.Find(request) is not { } session)
        { context.Response.StatusCode = StatusCodes.Status401Unauthorized; return true; }
        if (!HttpMethods.IsGet(request.Method) && !HttpMethods.IsHead(request.Method) && request.Headers.Origin != WidgetLifecycle.OriginOf(widget.Lifecycle))
        { context.Response.StatusCode = StatusCodes.Status403Forbidden; return true; }
        if (widget.Lifecycle is not WidgetLifecycle.Ready || containers.Target(widget.Id) is not { } target)
        { context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable; return true; }
        sessions.Used(session);
        request.Headers.Remove("Authorization");
        Sessions.Hide(request);
        WidgetIdentity.Stamp(request.Headers, session.Viewer, target.Secret);
        context.Response.Headers.ContentSecurityPolicy = "default-src 'self'; style-src 'self' 'unsafe-inline'; frame-ancestors " + shellOrigin + "; object-src 'none'; base-uri 'self'";
        // Otherwise a browser may show a stored page after sign-out without asking.
        context.Response.OnStarting(() => { if (context.Response.Headers.CacheControl.Count == 0) context.Response.Headers.CacheControl = "private, no-cache"; return Task.CompletedTask; });
        await forwarder.SendAsync(context, target.Address + "/", client,
            new ForwarderRequestConfig { ActivityTimeout = TimeSpan.FromSeconds(10) }, HttpTransformer.Default);
        return true;
    }
}
