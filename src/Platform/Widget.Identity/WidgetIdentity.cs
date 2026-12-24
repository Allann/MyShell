using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using MyShell.WidgetContracts;

namespace MyShell.Identity;

public static class WidgetIdentity
{
    /// <summary>Set to <c>true</c> to run a widget on its own for development, believing whoever a request claims to be from.</summary>
    public const string StandaloneVariable = "MYSHELL_STANDALONE";

    /// <summary>
    /// Refuses every request whose caller is not established, except for health and the manifest. Call it before anything
    /// that serves a response, static files included.
    /// </summary>
    public static IApplicationBuilder UseWidgetIdentity(this IApplicationBuilder app, WidgetHosting hosting) =>
        app.UseMiddleware<WidgetIdentityMiddleware>(hosting);

    /// <summary>Keeps signed-in people out: what the endpoint returns ignores what each of them may see.</summary>
    public static TBuilder ForTheRuntimeOnly<TBuilder>(this TBuilder endpoint) where TBuilder : IEndpointConventionBuilder =>
        endpoint.AddEndpointFilter(async (context, next) => context.HttpContext.GetCaller() is Caller.User
            ? Results.Problem(statusCode: StatusCodes.Status403Forbidden, title: "Only the runtime may read this.")
            : await next(context));

    public static Caller GetCaller(this HttpContext context) =>
        context.Features.Get<Caller>() ?? throw new InvalidOperationException("UseWidgetIdentity must run before the request is handled.");
}

/// <summary>
/// In the platform the runtime gives the widget a secret, and only requests carrying it are believed. Without one the widget
/// serves nobody, unless it is explicitly running standalone, so a missing setting can never open it up.
/// </summary>
internal sealed class WidgetIdentityMiddleware
{
    private readonly RequestDelegate _next;
    private readonly WidgetHosting _hosting;
    private readonly byte[]? _secret;
    private readonly bool _standalone;

    public WidgetIdentityMiddleware(RequestDelegate next, WidgetHosting hosting, IConfiguration configuration, ILogger<WidgetIdentityMiddleware> logger)
    {
        (_next, _hosting) = (next, hosting);
        _secret = configuration[IdentityHeaders.SecretVariable] is { Length: > 0 } secret ? Encoding.UTF8.GetBytes(secret) : null;
        // Being in the platform wins: a secret is never ignored.
        _standalone = _secret is null && bool.TryParse(configuration[WidgetIdentity.StandaloneVariable], out var standalone) && standalone;
        if (_standalone) logger.LogWarning("Running standalone: requests are believed whoever they claim to be from.");
        else if (_secret is null) logger.LogError("Every request will be refused: set {Secret} (the runtime does) or {Standalone}=true for development.", IdentityHeaders.SecretVariable, WidgetIdentity.StandaloneVariable);
    }

    public async Task InvokeAsync(HttpContext context)
    {
        if (Identify(context.Request) is { } caller) context.Features.Set(caller);
        else if (context.Request.Path != _hosting.HealthPath && context.Request.Path != _hosting.ManifestPath)
        {
            await Results.Problem(statusCode: StatusCodes.Status401Unauthorized, title: "This request did not come through MyShell.").ExecuteAsync(context);
            return;
        }
        await _next(context);
    }

    private Caller? Identify(HttpRequest request)
    {
        if (_standalone) return new Caller.Standalone(request.Headers.TryGetValue(IdentityHeaders.Subject, out var claimed) ? claimed.ToString() : null);
        return _secret is not null && CryptographicOperations.FixedTimeEquals(_secret, Encoding.UTF8.GetBytes(request.Headers[IdentityHeaders.Ingress].ToString()))
            ? Caller.From(request.Headers) : null;
    }
}
