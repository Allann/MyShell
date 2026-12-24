using System.Collections.Concurrent;
using System.Net;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
using MyShell.Runtime;
using Xunit;

namespace Runtime.Tests;

/// <summary>Authentication slice 2: signing in through Keycloak, how long a session lasts, and what each role may read.</summary>
public class SharedModeTests
{
    // ---- Signing in (AC-10) ------------------------------------------------------------------

    [Fact]
    public async Task SomeoneNotSignedInIsToldWhereToSignInAndNothingReachesAWidget()
    {
        await using var world = await SharedWorld.Start();

        using var session = await world.Runtime.Send("POST", SharedWorld.ShellOrigin, "/api/session", from: SharedWorld.ShellOrigin);
        using var widget = await world.Runtime.Send("GET", SharedWorld.WidgetOrigin, "/");

        Assert.Equal((HttpStatusCode.Unauthorized, HttpStatusCode.Unauthorized), (session.StatusCode, widget.StatusCode));
        Assert.Equal("/sign-in", JsonNode.Parse(await session.Content.ReadAsStringAsync())!["signIn"]!.GetValue<string>());
        Assert.Empty(world.Runtime.WidgetReceived);
    }

    [Fact]
    public async Task SigningInAsksKeycloakForAFreshSignInWithAProofKey()
    {
        await using var world = await SharedWorld.Start();

        var (keycloak, _) = await world.StartSigningIn();

        Assert.StartsWith(world.Keycloak.Authority, keycloak.OriginalString);
        Assert.Contains("response_type=code", keycloak.Query);
        Assert.Contains("code_challenge_method=S256", keycloak.Query);
        Assert.Contains("prompt=login", keycloak.Query);
        Assert.Contains(Uri.EscapeDataString(SharedWorld.ShellOrigin + "/sign-in/callback"), keycloak.Query);
    }

    [Fact]
    public async Task ASignedInPersonReachesWidgetsUnderTheirPermanentAccountId()
    {
        await using var world = await SharedWorld.Start();

        var session = await world.SignIn(world.Keycloak.Sam);

        Assert.Equal(HttpStatusCode.OK, await world.UseWidget(session));
        var received = Assert.Single(world.Runtime.WidgetReceived);
        Assert.Equal(world.Keycloak.Sam.Id, received.Header("X-MyShell-Subject"));
        Assert.Equal("sam.lee", received.Header("X-MyShell-Username"));
        Assert.Equal("sam%40example.com", received.Header("X-MyShell-Email"));
        Assert.Equal("user", received.Header("X-MyShell-Role"));
        Assert.Null(received.Header("X-MyShell-Local-Owner"));
    }

    [Fact]
    public async Task APlatformAdministratorIsMarkedAsOneButNeverAsALocalOwner()
    {
        await using var world = await SharedWorld.Start();

        await world.UseWidget(await world.SignIn(world.Keycloak.Admin));

        var received = Assert.Single(world.Runtime.WidgetReceived);
        Assert.Equal("platform-administrator", received.Header("X-MyShell-Role"));
        Assert.Null(received.Header("X-MyShell-Local-Owner"));
    }

    [Fact]
    public async Task TheShellLearnsWhoIsSignedInAndWhatTheyMayDo()
    {
        await using var world = await SharedWorld.Start();

        Assert.Equal("""{"username":"sam.lee","platformAdministrator":false,"canSignOut":true}""", await Identity(world, world.Keycloak.Sam));
        Assert.Equal("""{"username":"ana.ruiz","platformAdministrator":true,"canSignOut":true}""", await Identity(world, world.Keycloak.Admin));

        static async Task<string> Identity(SharedWorld world, FakeKeycloak.Account account)
        {
            using var response = await world.Runtime.Send("POST", SharedWorld.ShellOrigin, "/api/session", await world.SignIn(account), from: SharedWorld.ShellOrigin);
            return await response.Content.ReadAsStringAsync();
        }
    }

    [Fact]
    public async Task TheLaunchTokenIsRefusedEvenWhenOneIsConfigured()
    {
        await using var world = await SharedWorld.Start();

        using var none = await world.Runtime.Send("POST", SharedWorld.ShellOrigin, "/api/session", bearer: "", from: SharedWorld.ShellOrigin);
        using var token = await world.Runtime.Send("POST", SharedWorld.ShellOrigin, "/api/session", bearer: IngressWorld.Token, from: SharedWorld.ShellOrigin);

        Assert.Equal((HttpStatusCode.Unauthorized, HttpStatusCode.Unauthorized), (none.StatusCode, token.StatusCode));
    }

    [Fact]
    public async Task ASignInStartedInAnotherBrowserIsRefused()
    {
        await using var world = await SharedWorld.Start();
        var (keycloak, _) = await world.StartSigningIn();

        using var response = await world.Return(world.Keycloak.Approve(keycloak, world.Keycloak.Sam), cookies: null);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.False(response.Headers.TryGetValues("Set-Cookie", out var cookies) && cookies.Any(cookie => cookie.StartsWith("myshell-session=", StringComparison.Ordinal)));
        Assert.Contains("href=\"/sign-in\"", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task WithKeycloakUnreachableSigningInSaysSo()
    {
        await using var world = await SharedWorld.Start();
        world.Keycloak.Reachable = false;

        using var response = await world.Runtime.Send("GET", SharedWorld.ShellOrigin, "/sign-in");

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Contains("href=\"/sign-in\"", await response.Content.ReadAsStringAsync());
    }

    // ---- How long a session lasts (AC-12, AC-13) ----------------------------------------------

    [Fact]
    public async Task ASessionEndsAfterThirtyMinutesWithoutActivityDespiteBackgroundUpdates()
    {
        await using var world = await SharedWorld.Start();
        var session = await world.SignIn(world.Keycloak.Sam);

        for (var minute = 0; minute < 29; minute++)
        {
            await world.Pass(TimeSpan.FromMinutes(1));
            Assert.Equal(HttpStatusCode.OK, await world.BackgroundUpdate(session));
        }
        await world.Pass(TimeSpan.FromMinutes(1));

        Assert.Equal((HttpStatusCode.Unauthorized, HttpStatusCode.Unauthorized), (await world.BackgroundUpdate(session), await world.UseWidget(session)));
        Assert.Equal([world.Keycloak.Sam], world.Keycloak.SignedOut);
    }

    [Fact]
    public async Task ActivityKeepsASessionButNeverBeyondTenHours()
    {
        await using var world = await SharedWorld.Start();
        var session = await world.SignIn(world.Keycloak.Sam);

        for (var used = TimeSpan.Zero; used < TimeSpan.FromHours(10) - TimeSpan.FromMinutes(20); used += TimeSpan.FromMinutes(20))
        {
            await world.Pass(TimeSpan.FromMinutes(20));
            Assert.Equal(HttpStatusCode.OK, await world.UseWidget(session));
        }
        await world.Pass(TimeSpan.FromMinutes(20));

        Assert.Equal(HttpStatusCode.Unauthorized, await world.UseWidget(session));
    }

    [Fact]
    public async Task DisablingAnAccountEndsItsSessionWithinFiveMinutes()
    {
        await using var world = await SharedWorld.Start();
        var (sam, admin) = (await world.SignIn(world.Keycloak.Sam), await world.SignIn(world.Keycloak.Admin));
        world.Keycloak.Sam.Enabled = false;

        await world.Pass(TimeSpan.FromMinutes(5));

        Assert.Equal((HttpStatusCode.Unauthorized, HttpStatusCode.OK), (await world.UseWidget(sam), await world.UseWidget(admin)));
    }

    [Fact]
    public async Task RemovingTheAdministratorRoleTakesEffectWithinFiveMinutesWithoutSigningOut()
    {
        await using var world = await SharedWorld.Start();
        var session = await world.SignIn(world.Keycloak.Admin);
        world.Keycloak.Admin.PlatformAdministrator = false;

        await world.Pass(TimeSpan.FromMinutes(5));

        Assert.Equal(HttpStatusCode.OK, await world.UseWidget(session));
        Assert.Equal("user", world.Runtime.WidgetReceived[^1].Header("X-MyShell-Role"));
    }

    [Fact]
    public async Task WithKeycloakUnreachableASessionEndsAtTheNextCheck()
    {
        await using var world = await SharedWorld.Start();
        var session = await world.SignIn(world.Keycloak.Sam);
        world.Keycloak.Reachable = false;

        await world.Pass(TimeSpan.FromMinutes(5));

        Assert.Equal(HttpStatusCode.Unauthorized, await world.UseWidget(session));
    }

    [Fact]
    public async Task AnAccountIsCheckedAboutEveryFiveMinutesNotOnEveryRequest()
    {
        await using var world = await SharedWorld.Start();
        var session = await world.SignIn(world.Keycloak.Sam);

        for (var minute = 0; minute < 20; minute++) { await world.Pass(TimeSpan.FromMinutes(1)); await world.UseWidget(session); }

        Assert.InRange(world.Keycloak.Checks, 4, 5);
    }

    [Fact]
    public async Task AnOpenChangeStreamEndsWithItsSession()
    {
        await using var world = await SharedWorld.Start();
        var session = await world.SignIn(world.Keycloak.Sam);
        using var response = await world.Runtime.Stream(SharedWorld.ShellOrigin, "/api/changes", session);
        await using var changes = await response.Content.ReadAsStreamAsync();
        Assert.True(await changes.ReadAsync(new byte[1]) > 0);
        world.Keycloak.Sam.Enabled = false;

        await world.Pass(TimeSpan.FromMinutes(5));

        using var patience = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        await changes.CopyToAsync(Stream.Null, patience.Token);
    }

    // ---- Signing out (AC-14) -------------------------------------------------------------------

    [Fact]
    public async Task SigningOutEndsTheSessionEverywhereIncludingKeycloak()
    {
        await using var world = await SharedWorld.Start();
        var session = await world.SignIn(world.Keycloak.Sam);

        using var response = await world.Runtime.Send("DELETE", SharedWorld.ShellOrigin, "/api/session", session, from: SharedWorld.ShellOrigin);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Contains("expires=Thu, 01 Jan 1970", SharedWorld.SessionCookie(response));
        Assert.Contains("domain=myshell.test", SharedWorld.SessionCookie(response));
        Assert.Equal((HttpStatusCode.Unauthorized, HttpStatusCode.Unauthorized), (await world.BackgroundUpdate(session), await world.UseWidget(session)));
        Assert.Equal([world.Keycloak.Sam], world.Keycloak.SignedOut);
    }

    [Fact]
    public async Task SigningOutWorksHereEvenWithKeycloakUnreachable()
    {
        await using var world = await SharedWorld.Start();
        var session = await world.SignIn(world.Keycloak.Sam);
        world.Keycloak.Reachable = false;

        using var response = await world.Runtime.Send("DELETE", SharedWorld.ShellOrigin, "/api/session", session, from: SharedWorld.ShellOrigin);

        Assert.Equal((HttpStatusCode.NoContent, HttpStatusCode.Unauthorized), (response.StatusCode, await world.UseWidget(session)));
    }

    [Fact]
    public async Task SigningInAgainEndsTheEarlierSessionOfThatBrowser()
    {
        await using var world = await SharedWorld.Start();
        var first = await world.SignIn(world.Keycloak.Sam);
        var (keycloak, cookies) = await world.StartSigningIn();

        using var response = await world.Return(world.Keycloak.Approve(keycloak, world.Keycloak.Admin), cookies + "; " + first);

        Assert.NotEqual(first, SharedWorld.SessionCookie(response).Split(';')[0]);
        Assert.Equal(HttpStatusCode.Unauthorized, await world.UseWidget(first));
    }

    // ---- Roles (AC-15) -------------------------------------------------------------------------

    [Fact]
    public async Task OnlyAPlatformAdministratorReadsTheRuntimeLogAndDeveloperToolsData()
    {
        await using var world = await SharedWorld.Start();
        var (sam, admin) = (await world.SignIn(world.Keycloak.Sam), await world.SignIn(world.Keycloak.Admin));

        using var refused = await world.Runtime.Send("GET", SharedWorld.ShellOrigin, "/api/logs", sam);
        using var allowed = await world.Runtime.Send("GET", SharedWorld.ShellOrigin, "/api/logs", admin);
        var (seenBySam, seenByAdmin) = (await Snapshot(sam), await Snapshot(admin));

        Assert.Equal((HttpStatusCode.Forbidden, HttpStatusCode.OK), (refused.StatusCode, allowed.StatusCode));
        Assert.Empty(seenBySam["logs"]!.AsArray());
        Assert.NotEmpty(seenByAdmin["logs"]!.AsArray());
        var (forSam, forAdmin) = (seenBySam["widgets"]![0]!, seenByAdmin["widgets"]![0]!);
        Assert.Equal(("ready", "Recorder", ""), (forSam["state"]!.GetValue<string>(), forSam["title"]!.GetValue<string>(), forSam["container"]!.GetValue<string>()));
        Assert.NotEqual("", forAdmin["container"]!.GetValue<string>());
        Assert.DoesNotContain("approved/recorder", seenBySam.ToJsonString());

        async Task<JsonNode> Snapshot(string session)
        {
            using var response = await world.Runtime.Send("GET", SharedWorld.ShellOrigin, "/api/snapshot", session);
            return JsonNode.Parse(await response.Content.ReadAsStringAsync())!;
        }
    }

    [Theory]
    [InlineData("/api/changes")]
    [InlineData("/api/widgets")]
    public async Task NoOtherRouteGivesAUserTheDeveloperToolsData(string path)
    {
        await using var world = await SharedWorld.Start();

        using var response = await world.Runtime.Stream(SharedWorld.ShellOrigin, path, await world.SignIn(world.Keycloak.Sam));
        await using var body = await response.Content.ReadAsStreamAsync();
        var buffer = new byte[64 * 1024];
        var text = System.Text.Encoding.UTF8.GetString(buffer, 0, await body.ReadAsync(buffer));

        Assert.Contains("Recorder", text);
        Assert.DoesNotContain("approved/recorder", text);
        Assert.DoesNotContain("Widget ready", text);
    }

    // ---- What stays inside the runtime (AC-16) ---------------------------------------------------

    [Fact]
    public async Task KeycloakTokensAndSessionCredentialsReachNoWidgetResponseOrLog()
    {
        var logs = new RecordedLogs();
        await using var world = await SharedWorld.Start(logs);
        var (keycloak, cookies) = await world.StartSigningIn();
        using var signedIn = await world.Return(world.Keycloak.Approve(keycloak, world.Keycloak.Sam), cookies);
        var session = SharedWorld.SessionCookie(signedIn).Split(';')[0];
        await world.UseWidget(session);
        await world.Pass(TimeSpan.FromMinutes(6));
        using var snapshot = await world.Runtime.Send("POST", SharedWorld.ShellOrigin, "/api/session", session, from: SharedWorld.ShellOrigin);

        var secrets = world.Keycloak.Issued.Append(session.Split('=')[1]).Append(FakeKeycloak.ClientSecret).ToArray();

        Assert.Contains("httponly", SharedWorld.SessionCookie(signedIn));
        Assert.Contains("secure", SharedWorld.SessionCookie(signedIn));
        var seen = string.Join('\n', [.. logs.Lines, .. world.Runtime.WidgetReceived.SelectMany(r => r.Headers.Values), await signedIn.Content.ReadAsStringAsync(),
            signedIn.Headers.Location!.OriginalString, await snapshot.Content.ReadAsStringAsync()]);
        Assert.NotEmpty(logs.Lines);
        Assert.All(secrets, secret => Assert.DoesNotContain(secret, seen));
    }

    [Fact]
    public async Task AWidgetIsToldWhichLoginInstalledTheSystem()
    {
        await using var world = await SharedWorld.Start();

        Assert.Equal(world.Keycloak.Admin.Id, world.Runtime.WidgetEnvironment["MYSHELL_ADMINISTRATOR_SUBJECT"]);
    }

    private sealed class RecordedLogs : ILoggerProvider, ILogger
    {
        public ConcurrentQueue<string> Lines { get; } = new();
        public ILogger CreateLogger(string categoryName) => this;
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) => Lines.Enqueue(formatter(state, exception) + exception);
        public void Dispose() { }
    }
}
