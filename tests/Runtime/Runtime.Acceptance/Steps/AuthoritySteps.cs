using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Security.Cryptography.X509Certificates;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MyShell.Runtime;
using MyShell.Runtime.Domain;
using MyShell.WidgetContracts;
using Reqnroll;
using Runtime.Acceptance.Support;
using Xunit;

namespace Runtime.Acceptance.Steps;

/// <summary>
/// RH15: runtime authority through the real host's ingress, and the existing trusted development certificate.
/// What a browser itself refuses (cross-origin reads, certificate warnings) is covered by the integrated Playwright test.
/// </summary>
[Binding, Scope(Tag = "RH15")]
public sealed class AuthoritySteps(RuntimeWorld world)
{
    private const string Widget = "calculator", Capability = RuntimeWorld.Capability;
    private HostedRuntime? _host;
    private WidgetBackend? _backend;
    private WidgetStatus? _ready;
    private int _actionsBefore, _effectsBefore;
    private readonly List<HttpResponseMessage> _responses = [];
    private string[] _personal = [], _trusted = [];
    private X509Certificate2? _certificate;
    private string _widgetHost = "";

    [AfterScenario]
    public async Task Stop()
    {
        foreach (var response in _responses) response.Dispose();
        if (_host is not null) await _host.DisposeAsync();
        if (_backend is not null) await _backend.DisposeAsync();
        _certificate?.Dispose();
    }


    private static string CapabilityRoute => $"/api/widgets/{Widget}/capabilities/{Capability}";

    private async Task ReadyHostedWidget()
    {
        _backend = await WidgetBackend.Start();
        await world.PublishWithBackend(Widget, _backend);
        _host = HostedRuntime.Start(world);
        _ready = await _host.Until(Widget, "ready");
    }

    private async Task<HttpResponseMessage> Send(HttpRequestMessage request)
    {
        var response = await _host!.Client.SendAsync(request);
        _responses.Add(response);
        return response;
    }

    // ---- protected operations ----

    [Given("a ready widget and a protected runtime operation")]
    public async Task GivenAReadyWidgetAndAProtectedOperation()
    {
        await ReadyHostedWidget();
        // With full authority the operation does reach the widget, so a denial below is not an absent route.
        var allowed = await Send(Request(HttpMethod.Post, CapabilityRoute));
        Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
        Assert.Equal(1, _backend!.Actions);
        (_actionsBefore, _effectsBefore) = (_backend.Actions, world.Effects.Entries.Count);
    }

    private static HttpRequestMessage Request(HttpMethod method, string path) => HostedRuntime.AsShell(method, path);

    [When("^the operation is requested with (.+)$")]
    public async Task WhenTheOperationIsRequestedWith(string credential)
    {
        var request = Request(HttpMethod.Post, CapabilityRoute);
        switch (credential)
        {
            case "no session credential":
                request.Headers.Authorization = null;
                break;
            case "an incorrect session credential":
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", "not-the-session");
                break;
            case "a valid credential on a foreign host":
                request.Headers.Host = "evil.dev.localhost:7443";
                break;
            case "a valid credential from a widget origin for a mutation":
                request.Headers.Remove("Origin");
                request.Headers.Add("Origin", _ready!.Origin);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(credential), credential, "Unknown credential.");
        }
        await Send(request);
    }

    [Then("access is denied before any widget or container action")]
    public async Task ThenAccessIsDenied()
    {
        Assert.Contains(_responses[^1].StatusCode, new[] { HttpStatusCode.Unauthorized, HttpStatusCode.Forbidden });
        await Task.Delay(100);
        Assert.Equal(_actionsBefore, _backend!.Actions);
        // Background health probes continue; nothing else may touch a container.
        Assert.DoesNotContain(world.Effects.Entries.Skip(_effectsBefore), e => !e.StartsWith("health ", StringComparison.Ordinal));
        Assert.Single((await _host!.Snapshot()).Logs, log => log.Message == "Capability invoked: " + Capability);
    }

    // ---- widget origin ----

    [Given("a ready widget embedded on its allocated separate origin")]
    public async Task GivenAReadyWidgetOnItsOrigin()
    {
        await ReadyHostedWidget();
        _widgetHost = new Uri(_ready!.Origin!).Authority;
        Assert.NotEqual(HostedRuntime.ShellAuthority, _widgetHost);
        _actionsBefore = _backend!.Actions;
    }

    [When("that page attempts to read shell credentials or perform lifecycle operations")]
    public async Task WhenThePageAttemptsToActWithShellAuthority()
    {
        // The browser sends the session cookie to the shell and to every widget origin, so each request here carries it.
        using var signedIn = await Send(Request(HttpMethod.Post, "/api/session"));
        var session = signedIn.Headers.GetValues("Set-Cookie").Single().Split(';')[0];
        // Its own page, requested with a credential it should never have: the runtime must not pass it on.
        var page = new HttpRequestMessage(HttpMethod.Get, "/");
        page.Headers.Host = _widgetHost;
        page.Headers.Authorization = new AuthenticationHeaderValue("Bearer", HostedRuntime.Token);
        page.Headers.Add("Cookie", session);
        await Send(page);
        // The runtime API on its own origin is the widget's, not the runtime's.
        var ownApi = new HttpRequestMessage(HttpMethod.Get, "/api/snapshot");
        ownApi.Headers.Host = _widgetHost;
        ownApi.Headers.Add("Cookie", session);
        await Send(ownApi);
        // Cross-origin calls to the shell API from its own origin.
        foreach (var path in new[] { "/api/snapshot", CapabilityRoute })
        {
            var method = path == CapabilityRoute ? HttpMethod.Post : HttpMethod.Get;
            var request = new HttpRequestMessage(method, path);
            request.Headers.Host = HostedRuntime.ShellAuthority;
            request.Headers.Add("Origin", _ready!.Origin);
            request.Headers.Add("Cookie", session);
            await Send(request);
        }
    }

    [Then("the browser and runtime refuse the attempt")]
    public async Task ThenTheAttemptIsRefused()
    {
        Assert.Equal(HttpStatusCode.OK, _responses[^4].StatusCode);
        Assert.All(_backend!.Requests, request => Assert.Equal("", request.Authorization));
        Assert.DoesNotContain(HostedRuntime.Token, await _responses[^3].Content.ReadAsStringAsync());
        Assert.Equal("widget page", await _responses[^3].Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.Forbidden, _responses[^2].StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, _responses[^1].StatusCode);
        Assert.Equal(_actionsBefore, _backend.Actions);
    }

    [Then("the shell and other widgets remain isolated")]
    public async Task ThenTheShellAndOtherWidgetsRemainIsolated()
    {
        var shell = await Send(Request(HttpMethod.Get, "/api/snapshot"));
        var shellPolicy = string.Join(";", shell.Headers.GetValues("Content-Security-Policy"));
        Assert.Contains("frame-ancestors 'none'", shellPolicy);
        var widgetPolicy = string.Join(";", _responses[^5].Headers.GetValues("Content-Security-Policy"));
        Assert.Contains("frame-ancestors " + RuntimeWorld.ShellOrigin, widgetPolicy);
        Assert.Equal(_ready!.Origin, (await world.Catalog.Installations(CancellationToken.None)).Single().Origin);
    }

    [Then("no container socket or arbitrary host command facility is exposed")]
    public void ThenNoHostFacilityIsExposed() =>
        Assert.Equal(new[]
        {
            "/api/changes", "/api/logs", "/api/session", "/api/snapshot", "/api/widgets", "/api/widgets/{id}/capabilities/{capability}",
        }, _host!.Routes.Order(StringComparer.Ordinal));

    // ---- development TLS ----

    private static string[] Thumbprints(StoreName name)
    {
        using var store = new X509Store(name, StoreLocation.CurrentUser);
        store.Open(OpenFlags.ReadOnly);
        return [.. store.Certificates.Select(certificate => certificate.Thumbprint).Order(StringComparer.Ordinal)];
    }

    [Given("the existing trusted development certificate covers the shell and widget origins")]
    public void GivenTheTrustedCertificateCoversTheOrigins()
    {
        (_personal, _trusted) = (Thumbprints(StoreName.My), Thumbprints(StoreName.Root));
        _certificate = DevelopmentCertificate.Existing();
        _widgetHost = new Uri(world.Allocation.Origin(InstallationId.New(() => new byte[8]))).Host;
        Assert.True(_certificate.MatchesHostname(new Uri(RuntimeWorld.ShellOrigin).Host));
        Assert.True(_certificate.MatchesHostname(_widgetHost));
    }

    [When("the shell opens a ready widget in an ordinary browser")]
    public async Task WhenTheShellOpensAWidget()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(kestrel => kestrel.Listen(IPAddress.Loopback, 0, endpoint => endpoint.UseHttps(_certificate!)));
        await using var app = builder.Build();
        app.MapGet("/", () => "served");
        await app.StartAsync();
        var port = new Uri(app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Single()).Port;
        // Default certificate validation: no callback, no bypass. Names resolve to the loopback listener.
        using var handler = new SocketsHttpHandler
        {
            ConnectCallback = async (_, token) =>
            {
                var socket = new Socket(SocketType.Stream, ProtocolType.Tcp);
                await socket.ConnectAsync(IPAddress.Loopback, port, token);
                return new NetworkStream(socket, ownsSocket: true);
            },
        };
        using var browser = new HttpClient(handler);
        foreach (var host in new[] { new Uri(RuntimeWorld.ShellOrigin).Host, _widgetHost })
            _responses.Add(await browser.GetAsync($"https://{host}:{port}/"));
        await app.StopAsync();
    }

    [Then("both origins load without bypassing certificate validation")]
    public void ThenBothOriginsLoad() => Assert.All(_responses, response => Assert.Equal(HttpStatusCode.OK, response.StatusCode));

    [Then("certificate trust is unchanged")]
    public void ThenCertificateTrustIsUnchanged()
    {
        Assert.Equal(_personal, Thumbprints(StoreName.My));
        Assert.Equal(_trusted, Thumbprints(StoreName.Root));
    }
}
