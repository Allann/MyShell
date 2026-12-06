using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using MyShell.Runtime.Domain;
using MyShell.WidgetContracts;
using Xunit;

namespace Runtime.Acceptance.Support;

/// <summary>
/// The real runtime host (options, ingress, API, agent and loop) over the world's approved folder and cache, with only
/// the container runtime and probe replaced by the world's simulators. Requests go through the in-memory test server.
/// </summary>
public sealed class HostedRuntime : IAsyncDisposable
{
    public const string Token = "acceptance-session";
    private readonly WebApplicationFactory<MyShell.Runtime.Program> _factory;

    private HostedRuntime(WebApplicationFactory<MyShell.Runtime.Program> factory, HttpClient client) => (_factory, Client) = (factory, client);

    public HttpClient Client { get; }
    public static string ShellAuthority => new Uri(RuntimeWorld.ShellOrigin).Authority;

    /// <summary>A host for the world, with <paramref name="connection"/> as the configured container connection (none if null).</summary>
    public static WebApplicationFactory<MyShell.Runtime.Program> Factory(RuntimeWorld world, string? connection = "acceptance-simulated") =>
        new WebApplicationFactory<MyShell.Runtime.Program>().WithWebHostBuilder(builder => builder
            .UseSetting("Shell:Token", Token)
            .UseSetting("Shell:Connection", connection)
            .UseSetting("Shell:Origin", RuntimeWorld.ShellOrigin)
            .UseSetting("Shell:ResourcePrefix", RuntimeWorld.Prefix)
            .UseSetting("Shell:ApprovedFolder", world.Approved)
            .UseSetting("Shell:CacheFolder", Path.GetDirectoryName(world.CacheRoot)!)
            .ConfigureTestServices(services =>
            {
                services.AddSingleton<IContainerRuntime>(world.Containers);
                services.AddSingleton<IWidgetProbe>(world.Probe);
            }));

    public static HostedRuntime Start(RuntimeWorld world)
    {
        var factory = Factory(world);
        return new(factory, factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri(RuntimeWorld.ShellOrigin), AllowAutoRedirect = false }));
    }

    /// <summary>A request as the shell sends it: session credential, shell host and, for mutations, shell origin.</summary>
    public static HttpRequestMessage AsShell(HttpMethod method, string path)
    {
        var request = new HttpRequestMessage(method, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Token);
        request.Headers.Host = ShellAuthority;
        if (method != HttpMethod.Get) request.Headers.Add("Origin", RuntimeWorld.ShellOrigin);
        return request;
    }

    public async Task<RuntimeSnapshot> Snapshot()
    {
        using var response = await Client.SendAsync(AsShell(HttpMethod.Get, "/api/snapshot"));
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<RuntimeSnapshot>(WidgetContractJson.Options))!;
    }

    /// <summary>Waits in real time for the hosted loop to bring the widget to the state.</summary>
    public async Task<WidgetStatus> Until(string id, string state)
    {
        WidgetStatus? status = null;
        for (var i = 0; i < 500 && status?.State != state; i++)
        {
            status = (await Snapshot()).Widgets.SingleOrDefault(widget => widget.Id == id);
            if (status?.State != state) await Task.Delay(20);
        }
        Assert.Equal(state, status?.State);
        return status!;
    }

    /// <summary>Every route the host maps.</summary>
    public IReadOnlyList<string> Routes => [.. _factory.Services.GetServices<EndpointDataSource>().SelectMany(source => source.Endpoints)
        .OfType<RouteEndpoint>().Select(endpoint => endpoint.RoutePattern.RawText ?? "")];

    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        await _factory.DisposeAsync();
    }
}
