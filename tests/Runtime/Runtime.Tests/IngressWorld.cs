using System.Collections.Concurrent;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using MyShell.Runtime;
using MyShell.Runtime.Domain;
using MyShell.WidgetContracts;

namespace Runtime.Tests;

/// <summary>
/// The real runtime host in front of a widget that records every request reaching it. Only Podman is faked: the widget
/// listens on its own loopback port, as a container's published port does.
/// </summary>
internal sealed class IngressWorld : IAsyncDisposable
{
    public const string Token = "test-secret";
    public const string ShellOrigin = "http://shell.dev.localhost";
    public const string WidgetOrigin = "http://i0000000000000001.dev.localhost";
    public const string OtherWidgetOrigin = "http://i0000000000000002.dev.localhost";

    /// <summary>The one path where the widget says how its response may be stored.</summary>
    public const string ChoosesItsOwnCaching = "/chooses-its-own-caching";

    /// <summary>A request as the widget received it.</summary>
    public sealed record Received(string Method, string Path, IReadOnlyDictionary<string, string> Headers)
    {
        public string? Header(string name) => Headers.GetValueOrDefault(name);
    }

    private static readonly WidgetManifest Manifest = new(2, "recorder", "Recorder", "1.0.0", [new WidgetView("main", "Recorder", "/", [])],
        [new WidgetCapability("save", "Save", "POST", "/api/save")], new WidgetEvents(["thing.changed"], [], "/api/snapshot"));

    private readonly string _root;
    private readonly WebApplication _widget;
    private readonly WebApplicationFactory<MyShell.Runtime.Program> _app;
    private readonly PublishedContainer _container;
    private readonly ConcurrentQueue<Received> _received;

    private IngressWorld(string root, WebApplication widget, WebApplicationFactory<MyShell.Runtime.Program> app, PublishedContainer container, ConcurrentQueue<Received> received) =>
        (_root, _widget, _app, _container, _received) = (root, widget, app, container, received);

    public IReadOnlyList<Received> WidgetReceived => [.. _received];
    public IReadOnlyDictionary<string, string> WidgetEnvironment => _container.Environment;

    /// <summary>Starts a runtime in local mode, or as <paramref name="settings"/> say, with the time from <paramref name="clock"/> when given.</summary>
    public static async Task<IngressWorld> Start(IReadOnlyDictionary<string, string>? settings = null, TimeProvider? clock = null, ILoggerProvider? logs = null)
    {
        var received = new ConcurrentQueue<Received>();
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        var widget = builder.Build();
        widget.Run(async context =>
        {
            received.Enqueue(new(context.Request.Method, context.Request.Path, context.Request.Headers.ToDictionary(h => h.Key, h => h.Value.ToString(), StringComparer.OrdinalIgnoreCase)));
            if (context.Request.Path == ChoosesItsOwnCaching) context.Response.Headers.CacheControl = "max-age=60";
            await context.Response.WriteAsync("from the widget");
        });
        await widget.StartAsync();

        var root = Path.Combine(Path.GetTempPath(), "myshell-ingress-" + Guid.NewGuid().ToString("N"));
        var container = new PublishedContainer(widget.Urls.Single());
        settings ??= new Dictionary<string, string> { ["Shell:Token"] = Token, ["Shell:Origin"] = ShellOrigin };
        var app = new WebApplicationFactory<MyShell.Runtime.Program>().WithWebHostBuilder(host =>
        {
            host.UseSetting("Shell:Connection", "unused")
                .UseSetting("Shell:ApprovedFolder", Path.Combine(root, "approved")).UseSetting("Shell:CacheFolder", Path.Combine(root, "cache"));
            foreach (var (name, value) in settings) host.UseSetting(name, value);
            if (logs is not null) host.ConfigureLogging(logging => logging.SetMinimumLevel(LogLevel.Trace).AddProvider(logs));
            host.ConfigureTestServices(services =>
            {
                if (clock is not null) services.AddSingleton(clock);
                // No agent loop, broker or Podman: the test installs the one widget itself.
                foreach (var service in services.Where(s => s.ServiceType == typeof(IHostedService) && s.ImplementationType?.Assembly == typeof(Containers).Assembly).ToArray())
                    services.Remove(service);
                services.AddSingleton<IContainerRuntime>(container);
                services.AddSingleton<IWidgetProbe>(new ReadyProbe());
            });
        });
        var release = new WidgetRelease(1, Manifest, new WidgetHosting(8080, "/health", "/widget.json"), "localhost/recorder:1.0.0", new string('A', 64));
        var installation = new InstallationRecord(new("i0000000000000001"), "approved/recorder", release, "image.tar", settings["Shell:Origin"].Replace("//shell.", "//i0000000000000001.", StringComparison.Ordinal),
            "test-i0000000000000001", "localhost/test-i0000000000000001:installed", InstallationPhase.Installing);
        var installed = new InstalledWidget("recorder", "Recorder", "1.0.0", "approved/recorder", release.Image, new WidgetLifecycle.Starting(null));
        await app.Services.GetRequiredService<Containers>().Activate(installed, installation, new("r00000000000000aa"), "image.tar", CancellationToken.None);
        return new(root, widget, app, container, received);
    }

    /// <summary>Sends to <paramref name="origin"/> exactly the credentials and headers given: no automatic cookies or redirects.</summary>
    public async Task<HttpResponseMessage> Send(string method, string origin, string path, string? cookie = null, string? bearer = null, string? from = null, params (string Name, string Value)[] headers)
    {
        var http = _app.CreateDefaultClient();
        var request = new HttpRequestMessage(new(method), origin + path);
        if (cookie is not null) request.Headers.Add("Cookie", cookie);
        if (bearer is not null) request.Headers.Authorization = new("Bearer", bearer);
        if (from is not null) request.Headers.Add("Origin", from);
        foreach (var (name, value) in headers) request.Headers.TryAddWithoutValidation(name, value);
        return await http.SendAsync(request);
    }

    /// <summary>Reads a response that may stay open, returning as soon as it starts.</summary>
    public Task<HttpResponseMessage> Stream(string origin, string path, string cookie)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, origin + path) { Headers = { { "Cookie", cookie } } };
        return _app.CreateDefaultClient().SendAsync(request, HttpCompletionOption.ResponseHeadersRead);
    }

    /// <summary>The answer to a read with the launch token from a computer at <paramref name="address"/>.</summary>
    public async Task<System.Net.HttpStatusCode> StatusFrom(System.Net.IPAddress address, string origin, string path, string bearer)
    {
        var target = new Uri(origin);
        var context = await _app.Server.SendAsync(context =>
        {
            context.Connection.RemoteIpAddress = address;
            (context.Request.Scheme, context.Request.Host, context.Request.Path) = (target.Scheme, new HostString(target.Authority), path);
            context.Request.Headers.Authorization = "Bearer " + bearer;
        });
        return (System.Net.HttpStatusCode)context.Response.StatusCode;
    }

    /// <summary>Exchanges the launch token for a session, as the shell does when it opens; returns the Cookie header to send.</summary>
    public async Task<string> SignIn()
    {
        using var response = await Send("POST", ShellOrigin, "/api/session", bearer: Token, from: ShellOrigin);
        response.EnsureSuccessStatusCode();
        return SetCookie(response).Split(';')[0];
    }

    /// <summary>What another widget's bootstrap makes the runtime do.</summary>
    public Task<byte[]?> ReadSnapshotForAnotherWidget() => _app.Services.GetRequiredService<Containers>().ReadSnapshot("recorder", 1, CancellationToken.None);

    public T Service<T>() where T : notnull => _app.Services.GetRequiredService<T>();

    public static string SetCookie(HttpResponseMessage response) => Xunit.Assert.Single(response.Headers.GetValues("Set-Cookie"));

    public async ValueTask DisposeAsync()
    {
        await _app.DisposeAsync();
        await _widget.DisposeAsync();
        // SQLite keeps pooled handles to the catalog open briefly; the folder is in the temporary directory.
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }

    private sealed class PublishedContainer(string address) : IContainerRuntime
    {
        public IReadOnlyDictionary<string, string> Environment { get; private set; } = new Dictionary<string, string>();
        public Task LoadImage(string archive, CancellationToken token) => Task.CompletedTask;
        public Task TagImage(string source, string target, CancellationToken token) => Task.CompletedTask;
        public Task StartContainer(ContainerSpec spec, CancellationToken token) { Environment = spec.Environment; return Task.CompletedTask; }
        public Task<string> PublishedAddress(string container, int containerPort, CancellationToken token) => Task.FromResult(address);
        public Task<ContainerObservation?> Inspect(string container, CancellationToken token) => Task.FromResult<ContainerObservation?>(null);
        public Task<IReadOnlyList<ContainerObservation>> ListLabelled(string label, string value, CancellationToken token) => Task.FromResult<IReadOnlyList<ContainerObservation>>([]);
        public Task RemoveContainer(string container, CancellationToken token) => Task.CompletedTask;
        public Task RemoveImage(string image, CancellationToken token) => Task.CompletedTask;
    }

    private sealed class ReadyProbe : IWidgetProbe
    {
        public Task<bool> IsHealthy(string address, string healthPath, CancellationToken token) => Task.FromResult(true);
        public Task<WidgetManifest?> ReadManifest(string address, string manifestPath, CancellationToken token) => Task.FromResult<WidgetManifest?>(Manifest);
    }
}
