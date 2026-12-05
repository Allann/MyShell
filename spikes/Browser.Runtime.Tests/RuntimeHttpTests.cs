using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace Browser.Runtime.Tests;

public sealed class RuntimeHttpTests
{
    internal const string Token = "test-session-credential-not-a-production-secret";

    [Fact]
    public async Task ConfiguredRemoteShellCanPreflightAndReadLocalRuntime()
    {
        using var factory = CreateFactory().WithWebHostBuilder(builder => builder
            .UseSetting("Poc:ShellOrigin", "https://example.com")
            .UseSetting("Poc:RuntimeOrigin", "https://shell.localhost:7443"));
        using var http = Client(factory);
        using var preflight = new HttpRequestMessage(HttpMethod.Options, "/api/widgets");
        preflight.Headers.Add("Origin", "https://example.com");
        preflight.Headers.Add("Access-Control-Request-Method", "GET");
        preflight.Headers.Add("Access-Control-Request-Headers", "authorization");
        using var response = await http.SendAsync(preflight);
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal("https://example.com", response.Headers.GetValues("Access-Control-Allow-Origin").Single());
        http.DefaultRequestHeaders.Authorization = new("Bearer", Token);
        http.DefaultRequestHeaders.Add("Origin", "https://example.com");
        Assert.Equal(HttpStatusCode.OK, (await http.GetAsync("/api/widgets")).StatusCode);
    }

    [Fact]
    public async Task RuntimeDoesNotExposeAvailabilityWithoutSessionCredential()
    {
        using var factory = CreateFactory();
        using var http = Client(factory);

        Assert.Equal(HttpStatusCode.Unauthorized, (await http.GetAsync("/api/widgets")).StatusCode);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("https://calendar.localhost:7443")]
    public async Task LifecycleCannotBeInvokedByAMissingOrWidgetOrigin(string? origin)
    {
        using var factory = CreateFactory();
        using var http = Client(factory);
        http.DefaultRequestHeaders.Authorization = new("Bearer", Token);
        if (origin is not null)
            http.DefaultRequestHeaders.Add("Origin", origin);

        Assert.Equal(HttpStatusCode.Forbidden, (await http.PostAsync("/api/widgets/calendar/start", null)).StatusCode);
    }

    [Fact]
    public async Task InstalledButAbsentWidgetIsReportedUnavailable()
    {
        using var factory = CreateFactory().WithWebHostBuilder(builder => builder
            .UseSetting("Poc:Widgets:0:Id", "calendar")
            .UseSetting("Poc:Widgets:0:Title", "Calendar")
            .UseSetting("Poc:Widgets:0:Origin", "https://calendar.localhost:7443")
            .UseSetting("Poc:Widgets:0:Container", "myshell-browser-intentionally-absent"));
        using var http = Client(factory);
        http.DefaultRequestHeaders.Authorization = new("Bearer", Token);

        var widgets = await http.GetFromJsonAsync<WidgetView[]>("/api/widgets");

        var widget = Assert.Single(widgets!);
        Assert.Equal("calendar", widget.Id);
        Assert.False(widget.Available);
    }

    private sealed record WidgetView(string Id, bool Available);

    [Fact]
    public async Task WidgetHostCannotReachShellRuntimeEvenWithACredential()
    {
        using var factory = CreateFactory();
        using var http = Client(factory);
        http.DefaultRequestHeaders.Authorization = new("Bearer", Token);
        http.DefaultRequestHeaders.Host = "calendar.localhost:7443";

        Assert.Equal(HttpStatusCode.Forbidden, (await http.GetAsync("/api/widgets")).StatusCode);
    }

    [Fact]
    public async Task IncorrectSessionCredentialIsRejected()
    {
        using var factory = CreateFactory();
        using var http = Client(factory);
        http.DefaultRequestHeaders.Authorization = new("Bearer", Token + "wrong");
        Assert.Equal(HttpStatusCode.Unauthorized, (await http.GetAsync("/api/widgets")).StatusCode);
    }

    [Theory]
    [InlineData("/api/widgets/unknown/start")]
    [InlineData("/api/widgets/calendar/arbitrary-command")]
    public async Task UnknownContributionsCannotChooseArbitraryRuntimeActions(string path)
    {
        using var factory = CreateFactory();
        using var http = Client(factory);
        http.DefaultRequestHeaders.Authorization = new("Bearer", Token);
        http.DefaultRequestHeaders.Add("Origin", "https://shell.localhost:7443");
        Assert.Equal(HttpStatusCode.NotFound, (await http.PostAsync(path, null)).StatusCode);
    }

    internal static HttpClient Client(WebApplicationFactory<Program> factory) =>
        factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://shell.localhost:7443") });

    internal static WebApplicationFactory<Program> CreateFactory() =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            builder.UseSetting("Poc:Token", Token).UseSetting("Poc:ShellOrigin", "https://shell.localhost:7443"));
}
