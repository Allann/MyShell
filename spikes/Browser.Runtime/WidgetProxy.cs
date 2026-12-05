using Yarp.ReverseProxy.Forwarder;

namespace Browser.Runtime;

internal sealed class WidgetProxy(RequestDelegate next, IConfiguration configuration)
{
    private readonly string _shellOrigin = configuration["Poc:ShellOrigin"] ?? "https://shell.localhost:7443";
    private readonly string _runtimeOrigin = configuration["Poc:RuntimeOrigin"] ?? configuration["Poc:ShellOrigin"] ?? "https://shell.localhost:7443";

    public async Task InvokeAsync(HttpContext context, WidgetRuntime runtime, IHttpForwarder forwarder, HttpMessageInvoker client)
    {
        if (string.Equals(context.Request.Host.Value, new Uri(_runtimeOrigin).Authority, StringComparison.OrdinalIgnoreCase))
        {
            context.Response.Headers.ContentSecurityPolicy =
                "default-src 'self'; frame-src " + runtime.FrameSources + "; " +
                "frame-ancestors 'none'; object-src 'none'; base-uri 'self'";
            await next(context);
            return;
        }

        var widget = runtime.FindOrigin(context.Request.Host.Value ?? string.Empty);
        if (widget is null)
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }
        if (!(await runtime.View(widget)).Available)
        {
            context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
            return;
        }

        context.Response.Headers.ContentSecurityPolicy =
            "default-src 'self'; frame-ancestors " + _shellOrigin + "; object-src 'none'; base-uri 'self'";
        await forwarder.SendAsync(context, await runtime.Destination(widget), client,
            new ForwarderRequestConfig { ActivityTimeout = TimeSpan.FromSeconds(3) }, HttpTransformer.Default);
    }
}
