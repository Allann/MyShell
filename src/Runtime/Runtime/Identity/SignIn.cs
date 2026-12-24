using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;

namespace MyShell.Runtime;

/// <summary>Signing in to a shared installation: OpenID Connect with Keycloak, ending in one of the runtime's own <see cref="Sessions"/>.</summary>
public static class SignIn
{
    public const string Path = "/sign-in";
    private const string CallbackPath = "/sign-in/callback";

    public static IServiceCollection AddSessionsAndSignIn(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddSingleton<Sessions>();
        services.AddSingleton<KeycloakClient>();
        services.AddHostedService<SessionWatch>();
        // ASP.NET runs a registered sign-in handler on every request, so a personal PC registers none.
        if (configuration.GetValue<RuntimeMode>(RuntimeOptions.Section + ":" + nameof(RuntimeOptions.Mode)) != RuntimeMode.Shared) return services;
        // ASP.NET logs the address of every request, and Keycloak's answer carries a one-time code in it. The sign-in handler's trace repeats it.
        services.AddLogging(logging => logging.AddFilter("Microsoft.AspNetCore.Hosting.Diagnostics", LogLevel.Warning)
            .AddFilter("Microsoft.AspNetCore.Authentication", LogLevel.Information));
        services.AddAuthentication(NoStoredTicket.Scheme)
            .AddScheme<AuthenticationSchemeOptions, NoStoredTicket>(NoStoredTicket.Scheme, null)
            .AddOpenIdConnect();
        services.AddOptions<OpenIdConnectOptions>(OpenIdConnectDefaults.AuthenticationScheme).Configure<IOptions<RuntimeOptions>>((oidc, runtime) => Configure(oidc, runtime.Value.Keycloak));
        return services;
    }

    private static void Configure(OpenIdConnectOptions oidc, KeycloakOptions keycloak)
    {
        (oidc.Authority, oidc.ClientId, oidc.ClientSecret) = (keycloak.Authority, keycloak.ClientId, keycloak.ClientSecret);
        // Validation allows http only for a Keycloak on this computer.
        oidc.RequireHttpsMetadata = !Uri.TryCreate(keycloak.Authority, UriKind.Absolute, out var authority) || !authority.IsLoopback;
        oidc.ResponseType = OpenIdConnectResponseType.Code;
        oidc.ResponseMode = OpenIdConnectResponseMode.Query;
        oidc.UsePkce = true;
        oidc.CallbackPath = CallbackPath;
        oidc.MapInboundClaims = false;
        oidc.Scope.Clear();
        foreach (var scope in new[] { "openid", "profile", "email" }) oidc.Scope.Add(scope);
        // Always the passkey, even while Keycloak still remembers the person: a MyShell session that ended must stay ended.
        oidc.Prompt = OpenIdConnectPrompt.Login;
        // The answer comes back as an ordinary navigation, so the cookies need not be open to other sites.
        oidc.CorrelationCookie.SameSite = oidc.NonceCookie.SameSite = SameSiteMode.Lax;
        // Kept only until OnTicketReceived reads them; no ticket is ever stored.
        oidc.SaveTokens = true;
        oidc.Events.OnTicketReceived = StartSessionAsync;
        oidc.Events.OnRemoteFailure = async context =>
        {
            context.HandleResponse();
            await Page("Signing in did not finish.", StatusCodes.Status403Forbidden).ExecuteAsync(context.HttpContext);
        };
    }

    private static async Task StartSessionAsync(TicketReceivedContext context)
    {
        context.HandleResponse();
        var (person, tokens) = (context.Principal!, context.Properties!);
        if (person.FindFirst("sub")?.Value is not { Length: > 0 } subject || tokens.GetTokenValue("refresh_token") is not { } refreshToken)
        {
            await Page("Keycloak did not say who signed in.", StatusCodes.Status502BadGateway).ExecuteAsync(context.HttpContext);
            return;
        }
        var viewer = new Viewer(subject, person.FindFirst("preferred_username")?.Value ?? subject, person.FindFirst("email")?.Value,
            KeycloakClient.IsPlatformAdministrator(tokens.GetTokenValue("access_token")));
        await context.HttpContext.RequestServices.GetRequiredService<Sessions>().StartSharedAsync(context.HttpContext, viewer, refreshToken, context.HttpContext.RequestAborted);
        context.Response.Redirect("/");
    }

    /// <summary>The sign-in address the shell sends people to, and signing out.</summary>
    public static void MapSharedSignIn(this WebApplication app)
    {
        app.UseAuthentication();
        app.MapGet(Path, async (KeycloakClient keycloak, CancellationToken token) => await keycloak.IsReachableAsync(token)
            ? Results.Challenge(new AuthenticationProperties { RedirectUri = "/" }, [OpenIdConnectDefaults.AuthenticationScheme])
            : Page("Signing in is not available at the moment.", StatusCodes.Status503ServiceUnavailable));
        app.MapDelete("/api/session", async (HttpContext context, Sessions sessions) =>
        {
            await sessions.SignOutAsync(context, context.Features.GetRequiredFeature<Session>());
            return Results.NoContent();
        });
    }

    /// <summary>
    /// ASP.NET's own idea of who is signed in, which is always nobody: the runtime keeps <see cref="Sessions"/> instead.
    /// Without another scheme the Keycloak one would become the default and authenticate through itself.
    /// </summary>
    private sealed class NoStoredTicket(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
        : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        public new const string Scheme = "none";

        protected override Task<AuthenticateResult> HandleAuthenticateAsync() => Task.FromResult(AuthenticateResult.NoResult());
    }

    private static IResult Page(string message, int status) => Results.Content(
        $"<!DOCTYPE html><html lang=\"en\"><title>MyShell</title><body style=\"font-family:sans-serif;margin:4rem\"><h1>MyShell</h1><p>{message}</p><p><a href=\"{Path}\">Try again</a></p></body></html>",
        "text/html", statusCode: status);
}
