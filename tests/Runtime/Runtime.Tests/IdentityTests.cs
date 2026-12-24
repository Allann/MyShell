using System.Net;
using Xunit;

namespace Runtime.Tests;

/// <summary>Authentication slice 1: who the runtime says is asking, on every way into a widget.</summary>
public class IdentityTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("myshell-session=made-up")]
    public async Task AWidgetIsNotReachedWithoutASession(string? cookie)
    {
        await using var world = await IngressWorld.Start();

        using var response = await world.Send("GET", IngressWorld.WidgetOrigin, "/", cookie);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Empty(world.WidgetReceived);
    }

    [Theory]
    [InlineData(null, IngressWorld.ShellOrigin, HttpStatusCode.Unauthorized)]
    [InlineData("wrong", IngressWorld.ShellOrigin, HttpStatusCode.Unauthorized)]
    [InlineData(IngressWorld.Token, IngressWorld.WidgetOrigin, HttpStatusCode.Forbidden)]
    [InlineData(IngressWorld.Token, null, HttpStatusCode.Forbidden)]
    public async Task ASessionStartsOnlyFromTheShellWithTheLaunchToken(string? token, string? from, HttpStatusCode expected)
    {
        await using var world = await IngressWorld.Start();

        using var response = await world.Send("POST", IngressWorld.ShellOrigin, "/api/session", bearer: token, from: from);

        Assert.Equal(expected, response.StatusCode);
        Assert.False(response.Headers.Contains("Set-Cookie"));
    }

    [Fact]
    public async Task TheSessionCookieCoversTheWidgetOriginsAndIsHiddenFromPageScripts()
    {
        await using var world = await IngressWorld.Start();

        using var response = await world.Send("POST", IngressWorld.ShellOrigin, "/api/session", bearer: IngressWorld.Token, from: IngressWorld.ShellOrigin);

        var attributes = IngressWorld.SetCookie(response).ToLowerInvariant().Split("; ").Skip(1).ToArray();
        Assert.Contains("domain=dev.localhost", attributes);
        Assert.Contains("httponly", attributes);
        Assert.Contains("samesite=strict", attributes);
        Assert.DoesNotContain(IngressWorld.Token, IngressWorld.SetCookie(response));
    }

    [Fact]
    public async Task StartingASessionTellsTheShellWhoIsSignedIn()
    {
        await using var world = await IngressWorld.Start();

        using var response = await world.Send("POST", IngressWorld.ShellOrigin, "/api/session", bearer: IngressWorld.Token, from: IngressWorld.ShellOrigin);

        Assert.Equal("""{"username":"administrator","platformAdministrator":true,"canSignOut":false}""", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public void SomeoneWhoIsNotTheLocalOwnerIsNeverMarkedAsOne()
    {
        var administrator = new MyShell.Runtime.Viewer("an-account-id", "sam", null, PlatformAdministrator: true);

        var headers = MyShell.Runtime.WidgetIdentity.Headers(administrator, "secret");

        Assert.DoesNotContain(headers, header => header.Key == "X-MyShell-Local-Owner");
    }

    [Fact]
    public async Task TheLocalOwnerReachesAWidgetAsTheAdministrator()
    {
        await using var world = await IngressWorld.Start();
        var session = await world.SignIn();

        using var response = await world.Send("GET", IngressWorld.WidgetOrigin, "/page", session);

        Assert.Equal("from the widget", await response.Content.ReadAsStringAsync());
        var received = Assert.Single(world.WidgetReceived);
        Assert.Equal("/page", received.Path);
        Assert.Equal("administrator", received.Header("X-MyShell-Subject"));
        Assert.Equal("platform-administrator", received.Header("X-MyShell-Role"));
        Assert.Equal("true", received.Header("X-MyShell-Local-Owner"));
        Assert.Equal("user", received.Header("X-MyShell-Caller"));
    }

    [Fact]
    public async Task IdentityHeadersSentByAClientAreReplaced()
    {
        await using var world = await IngressWorld.Start();
        var session = await world.SignIn();

        using var response = await world.Send("GET", IngressWorld.WidgetOrigin, "/", session, headers:
            [("X-MyShell-Subject", "grace.okafor"), ("x-myshell-caller", "runtime"), ("X-MyShell-Ingress", "guess"), ("X-MyShell-Anything", "else")]);

        var received = Assert.Single(world.WidgetReceived);
        Assert.Equal("administrator", received.Header("X-MyShell-Subject"));
        Assert.Equal("user", received.Header("X-MyShell-Caller"));
        Assert.NotEqual("guess", received.Header("X-MyShell-Ingress"));
        Assert.Null(received.Header("X-MyShell-Anything"));
    }

    [Fact]
    public async Task AWidgetNeverReceivesTheSessionOrLaunchCredentialButKeepsItsOwnCookies()
    {
        await using var world = await IngressWorld.Start();
        var session = await world.SignIn();

        using var response = await world.Send("GET", IngressWorld.WidgetOrigin, "/", session + "; theme=dark", bearer: IngressWorld.Token);

        var received = Assert.Single(world.WidgetReceived);
        Assert.Equal("theme=dark", received.Header("Cookie"));
        Assert.Null(received.Header("Authorization"));
    }

    [Fact]
    public async Task ACommandFromTheShellCarriesTheSignedInPersonsIdentity()
    {
        await using var world = await IngressWorld.Start();
        var session = await world.SignIn();

        using var response = await world.Send("POST", IngressWorld.ShellOrigin, "/api/widgets/recorder/capabilities/save", session, from: IngressWorld.ShellOrigin);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var received = Assert.Single(world.WidgetReceived);
        Assert.Equal(("POST", "/api/save"), (received.Method, received.Path));
        Assert.Equal("administrator", received.Header("X-MyShell-Subject"));
        Assert.Equal("user", received.Header("X-MyShell-Caller"));
    }

    [Theory]
    [InlineData(IngressWorld.OtherWidgetOrigin)]
    [InlineData(IngressWorld.ShellOrigin)]
    [InlineData(null)]
    public async Task AChangeFromAnyOriginButTheWidgetsOwnIsRefused(string? from)
    {
        await using var world = await IngressWorld.Start();
        var session = await world.SignIn();

        using var response = await world.Send("POST", IngressWorld.WidgetOrigin, "/api/save", session, from: from);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Empty(world.WidgetReceived);
    }

    [Fact]
    public async Task AWidgetsOwnPageMayMakeChanges()
    {
        await using var world = await IngressWorld.Start();
        var session = await world.SignIn();

        using var response = await world.Send("POST", IngressWorld.WidgetOrigin, "/api/save", session, from: IngressWorld.WidgetOrigin);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Single(world.WidgetReceived);
    }

    [Fact]
    public async Task AWidgetIsGivenTheSecretThatProvesARequestCameThroughTheRuntime()
    {
        await using var world = await IngressWorld.Start();
        var session = await world.SignIn();

        using var response = await world.Send("GET", IngressWorld.WidgetOrigin, "/", session);

        var secret = world.WidgetEnvironment["MYSHELL_INGRESS_SECRET"];
        Assert.True(secret.Length >= 32, "The secret must be long enough not to be guessed.");
        Assert.Equal(secret, Assert.Single(world.WidgetReceived).Header("X-MyShell-Ingress"));
    }

    [Fact]
    public async Task ASnapshotReadForAnotherWidgetIsMarkedAsTheRuntimesOwn()
    {
        await using var world = await IngressWorld.Start();

        await world.ReadSnapshotForAnotherWidget();

        var received = Assert.Single(world.WidgetReceived);
        Assert.Equal("runtime", received.Header("X-MyShell-Caller"));
        Assert.Equal(world.WidgetEnvironment["MYSHELL_INGRESS_SECRET"], received.Header("X-MyShell-Ingress"));
        Assert.Null(received.Header("X-MyShell-Subject"));
    }

    [Theory]
    [InlineData("GET", "/api/snapshot")]
    [InlineData("GET", "/api/logs")]
    [InlineData("POST", "/api/widgets/recorder/capabilities/save")]
    public async Task AWidgetsPageCannotUseTheShellsApiWithTheSharedSession(string method, string path)
    {
        await using var world = await IngressWorld.Start();
        var session = await world.SignIn();

        using var response = await world.Send(method, IngressWorld.ShellOrigin, path, session, from: IngressWorld.WidgetOrigin);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Empty(world.WidgetReceived);
    }

    [Theory]
    [InlineData("/", "no-cache, private")]
    [InlineData(IngressWorld.ChoosesItsOwnCaching, "max-age=60")]
    public async Task ABrowserAsksBeforeShowingAStoredWidgetPageUnlessTheWidgetSaysOtherwise(string path, string expected)
    {
        await using var world = await IngressWorld.Start();
        var session = await world.SignIn();

        using var response = await world.Send("GET", IngressWorld.WidgetOrigin, path, cookie: session);

        Assert.Equal(expected, response.Headers.CacheControl?.ToString());
    }
}
