using Yarp.ReverseProxy.Forwarder;

namespace MyShell.Runtime;

public static class WidgetRouting
{
    public static async Task<bool> TryProxy(HttpContext context, Registry registry, Containers containers, IHttpForwarder forwarder, HttpMessageInvoker client, string shellOrigin)
    {
        var widget = registry.Read().Widgets.FirstOrDefault(w => w.Origin is not null &&
            string.Equals(new Uri(w.Origin).Authority, context.Request.Host.Value, StringComparison.OrdinalIgnoreCase));
        if (widget is null) return false;
        if (widget.State != "ready" || containers.Address(widget.Id) is not { } address)
        { context.Response.StatusCode = 503; return true; }
        context.Request.Headers.Remove("Authorization");
        context.Response.Headers.ContentSecurityPolicy = "default-src 'self'; style-src 'self' 'unsafe-inline'; frame-ancestors " + shellOrigin + "; object-src 'none'; base-uri 'self'";
        await forwarder.SendAsync(context, address + "/", client,
            new ForwarderRequestConfig { ActivityTimeout = TimeSpan.FromSeconds(10) }, HttpTransformer.Default);
        return true;
    }
}
