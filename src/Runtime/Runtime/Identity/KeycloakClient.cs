using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;

namespace MyShell.Runtime;

/// <summary>What Keycloak says about a signed-in account now. Its refresh token replaces the one used to ask.</summary>
public sealed record AccountCheck(string RefreshToken, bool PlatformAdministrator);

/// <summary>
/// Asks Keycloak about sessions it has already signed in. Refreshing is the check: Keycloak refuses it for a disabled
/// account or an ended session, and answers with the account's present roles.
/// </summary>
public sealed class KeycloakClient(IOptionsMonitor<OpenIdConnectOptions> signIn, IOptions<RuntimeOptions> options, ILogger<KeycloakClient> logger) : IDisposable
{
    /// <summary>The realm role that makes someone a platform administrator.</summary>
    public const string AdministratorRole = "platform-administrator";

    private readonly HttpClient _http = new(new SocketsHttpHandler { AllowAutoRedirect = false }) { Timeout = TimeSpan.FromSeconds(10) };

    /// <summary>Whether people can be sent to Keycloak to sign in now.</summary>
    public async Task<bool> IsReachableAsync(CancellationToken token) =>
        await AskAsync(async () => await ConfigurationAsync(token), token) is not null;

    /// <summary>Null when the account may no longer be signed in, or Keycloak cannot say.</summary>
    public Task<AccountCheck?> CheckAsync(string refreshToken, CancellationToken token) => AskAsync(async () =>
    {
        using var response = await PostAsync((await ConfigurationAsync(token)).TokenEndpoint, refreshToken, token, ("grant_type", "refresh_token"));
        if (!response.IsSuccessStatusCode) return null;
        using var body = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(token), cancellationToken: token);
        var renewed = body.RootElement.TryGetProperty("refresh_token", out var next) ? next.GetString() : null;
        return new AccountCheck(renewed ?? refreshToken, IsPlatformAdministrator(body.RootElement.GetProperty("access_token").GetString()));
    }, token);

    /// <summary>Ends the Keycloak session too. Best effort: MyShell's own session has already ended.</summary>
    public Task EndSessionAsync(string refreshToken, CancellationToken token) => AskAsync(async () =>
    {
        using var response = await PostAsync((await ConfigurationAsync(token)).EndSessionEndpoint, refreshToken, token);
        return response;
    }, token);

    /// <summary>Reads the realm roles Keycloak puts in an access token. Use only on a token received directly from Keycloak.</summary>
    public static bool IsPlatformAdministrator(string? accessToken)
    {
        if (accessToken?.Split('.') is not [_, var payload, _]) return false;
        try
        {
            using var claims = JsonDocument.Parse(Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(payload)));
            return claims.RootElement.TryGetProperty("realm_access", out var access) && access.TryGetProperty("roles", out var roles)
                && roles.EnumerateArray().Any(role => role.GetString() == AdministratorRole);
        }
        catch (Exception error) when (error is FormatException or JsonException or InvalidOperationException) { return false; }
    }

    private Task<OpenIdConnectConfiguration> ConfigurationAsync(CancellationToken token) =>
        signIn.Get(OpenIdConnectDefaults.AuthenticationScheme).ConfigurationManager!.GetConfigurationAsync(token);

    private Task<HttpResponseMessage> PostAsync(string address, string refreshToken, CancellationToken token, params (string Name, string Value)[] fields)
    {
        var client = options.Value.Keycloak;
        var form = fields.Append(("client_id", client.ClientId!)).Append(("client_secret", client.ClientSecret!)).Append(("refresh_token", refreshToken));
        return _http.PostAsync(address, new FormUrlEncodedContent(form.Select(field => KeyValuePair.Create(field.Item1, field.Item2))), token);
    }

    /// <summary>Null when Keycloak cannot be reached or answers with something unexpected.</summary>
    private async Task<T?> AskAsync<T>(Func<Task<T?>> ask, CancellationToken token) where T : class
    {
        try { return await ask(); }
        catch (Exception error) when (!token.IsCancellationRequested &&
            error is HttpRequestException or OperationCanceledException or JsonException or KeyNotFoundException or InvalidOperationException)
        {
            // The message only: the exception holds nothing sent, but keep it that way.
            logger.LogWarning("Keycloak did not answer: {Problem}", error.Message);
            return null;
        }
    }

    public void Dispose() => _http.Dispose();
}
