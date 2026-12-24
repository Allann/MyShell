using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace Runtime.Tests;

/// <summary>
/// The parts of Keycloak the runtime talks to, over real HTTP with signed tokens: discovery, keys, the token endpoint and
/// logout. The sign-in page itself is a browser's business, so <see cref="Approve"/> stands in for a person using a passkey.
/// </summary>
internal sealed class FakeKeycloak : IAsyncDisposable
{
    public const string ClientId = "myshell";
    public const string ClientSecret = "the-client-secret";

    public sealed class Account(string id, string username, string email)
    {
        public string Id => id;
        public string Username => username;
        public string Email => email;
        public bool Enabled { get; set; } = true;
        public bool PlatformAdministrator { get; set; }
    }

    private sealed record Code(Account Account, string Nonce, string Challenge, string RedirectUri);

    private readonly RsaSecurityKey _key = new(RSA.Create(2048)) { KeyId = "test-key" };
    private readonly ConcurrentDictionary<string, Code> _codes = new();
    private readonly ConcurrentDictionary<string, Account> _refreshTokens = new();
    private readonly WebApplication _app;

    /// <summary>Every token and one-time code handed out, to look for where they must not appear.</summary>
    public ConcurrentQueue<string> Issued { get; } = new();
    /// <summary>The accounts whose Keycloak session was ended, in order.</summary>
    public ConcurrentQueue<Account> SignedOut { get; } = new();
    public bool Reachable { get; set; } = true;
    public int Checks { get; private set; }

    public string Authority { get; private set; } = "";
    public Account Sam { get; } = new("0b1f6e1c-5b0e-4f0e-9d55-9d0c6a5f1a01", "sam.lee", "sam@example.com");
    public Account Admin { get; } = new("0b1f6e1c-5b0e-4f0e-9d55-9d0c6a5f1a02", "ana.ruiz", "ana@example.com") { PlatformAdministrator = true };

    private FakeKeycloak(WebApplication app) => _app = app;

    public static async Task<FakeKeycloak> Start()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        var app = builder.Build();
        var keycloak = new FakeKeycloak(app);
        app.Use(async (context, next) =>
        {
            if (!keycloak.Reachable) { context.Abort(); return; }
            await next(context);
        });
        const string openId = "/realms/myshell/protocol/openid-connect";
        app.MapGet("/realms/myshell/.well-known/openid-configuration", () => Results.Json(new
        {
            issuer = keycloak.Authority, authorization_endpoint = keycloak.Host + openId + "/auth", token_endpoint = keycloak.Host + openId + "/token",
            jwks_uri = keycloak.Host + openId + "/certs", end_session_endpoint = keycloak.Host + openId + "/logout",
        }));
        app.MapGet(openId + "/certs", () =>
        {
            var key = JsonWebKeyConverter.ConvertFromRSASecurityKey(new RsaSecurityKey(keycloak._key.Rsa.ExportParameters(false)) { KeyId = keycloak._key.KeyId });
            return Results.Json(new { keys = new[] { new { kty = key.Kty, kid = key.Kid, use = "sig", alg = "RS256", n = key.N, e = key.E } } });
        });
        app.MapPost(openId + "/token", (HttpRequest request) => keycloak.Token(request));
        app.MapPost(openId + "/logout", async (HttpRequest request) =>
        {
            var form = await request.ReadFormAsync();
            if (!IsClient(form) || !keycloak._refreshTokens.TryRemove(form["refresh_token"].ToString(), out var account)) return Results.BadRequest();
            keycloak.SignedOut.Enqueue(account);
            return Results.NoContent();
        });
        await app.StartAsync();
        keycloak.Host = app.Urls.Single();
        keycloak.Authority = keycloak.Host + "/realms/myshell";
        return keycloak;
    }

    private string Host { get; set; } = "";

    /// <summary>What the browser is sent back to once <paramref name="account"/> has signed in at <paramref name="authorization"/>.</summary>
    public string Approve(Uri authorization, Account account)
    {
        var query = QueryHelpers.ParseQuery(authorization.Query);
        var code = Guid.NewGuid().ToString("N");
        Issued.Enqueue(code);
        _codes[code] = new(account, query["nonce"].ToString(), query["code_challenge"].ToString(), query["redirect_uri"].ToString());
        return QueryHelpers.AddQueryString(query["redirect_uri"].ToString(), new Dictionary<string, string?> { ["code"] = code, ["state"] = query["state"].ToString() });
    }

    private static bool IsClient(IFormCollection form) => form["client_id"] == ClientId && form["client_secret"] == ClientSecret;

    private async Task<IResult> Token(HttpRequest request)
    {
        var form = await request.ReadFormAsync();
        if (!IsClient(form)) return Results.Json(new { error = "invalid_client" }, statusCode: 401);
        if (form["grant_type"] == "refresh_token")
        {
            Checks++;
            return _refreshTokens.TryRemove(form["refresh_token"].ToString(), out var known) && known.Enabled ? Tokens(known, nonce: null) : Results.Json(new { error = "invalid_grant" }, statusCode: 400);
        }
        var verified = _codes.TryRemove(form["code"].ToString(), out var code) && form["redirect_uri"] == code.RedirectUri
            && WebEncoders.Base64UrlEncode(SHA256.HashData(Encoding.ASCII.GetBytes(form["code_verifier"].ToString()))) == code.Challenge;
        return verified ? Tokens(code!.Account, code.Nonce) : Results.Json(new { error = "invalid_grant" }, statusCode: 400);
    }

    private IResult Tokens(Account account, string? nonce)
    {
        // Keycloak's shape: the realm's roles are only in the access token.
        var access = Sign("account", new() { ["sub"] = account.Id, ["realm_access"] = new Dictionary<string, object> { ["roles"] = account.PlatformAdministrator ? ["offline_access", "platform-administrator"] : new[] { "offline_access" } } });
        var claims = new Dictionary<string, object> { ["sub"] = account.Id, ["preferred_username"] = account.Username, ["email"] = account.Email };
        if (nonce is not null) claims["nonce"] = nonce;
        var id = Sign(ClientId, claims);
        // Refresh tokens are used once, as Keycloak can be set to do.
        var refresh = "refresh-" + Guid.NewGuid().ToString("N");
        _refreshTokens[refresh] = account;
        foreach (var token in new[] { access, id, refresh }) Issued.Enqueue(token);
        return Results.Json(new { access_token = access, id_token = id, refresh_token = refresh, token_type = "Bearer", expires_in = 300 });
    }

    private string Sign(string audience, Dictionary<string, object> claims) => new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
    {
        Issuer = Authority, Audience = audience, Claims = claims, IssuedAt = DateTime.UtcNow, NotBefore = DateTime.UtcNow.AddMinutes(-1), Expires = DateTime.UtcNow.AddMinutes(5),
        SigningCredentials = new(_key, SecurityAlgorithms.RsaSha256),
    });

    public ValueTask DisposeAsync() => _app.DisposeAsync();
}
