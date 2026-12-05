using System.Collections.Concurrent;
using MyShell.Runtime.Domain;
using MyShell.WidgetContracts;

namespace MyShell.Runtime;

/// <summary>Activates, probes and removes widget containers through the container-runtime and probe ports, and relays capability calls.</summary>
public sealed class Containers(IConfiguration configuration, Registry registry, IContainerRuntime runtime, IWidgetProbe probe) : IDisposable
{
    private sealed record Endpoint(string Address, WidgetHosting Hosting);
    private readonly ConcurrentDictionary<string, Endpoint> _endpoints = new();
    // Capability relay only; probes go through IWidgetProbe.
    private readonly HttpClient _http = new(new SocketsHttpHandler { UseProxy = false }) { Timeout = TimeSpan.FromSeconds(1) };
    private string Prefix => configuration["Shell:ResourcePrefix"] ?? "myshell-local";
    public string? Address(string id) => _endpoints.GetValueOrDefault(id)?.Address;
    private string ShellOrigin => configuration["Shell:Origin"] ?? "https://shell.dev.localhost:7443";

    public async Task Activate(InstalledWidget widget, WidgetRelease release, string archive, CancellationToken token)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(50));
        var ct = deadline.Token;
        var declared = release.Manifest;
        var hosting = release.Hosting;
        var container = Prefix + "-" + declared.Id;
        var ownedImage = "localhost/" + Prefix + "-" + declared.Id + ":installed";
        var deployment = new Deployment(container, ownedImage);
        widget = widget with { Lifecycle = new WidgetLifecycle.Importing(deployment) };
        registry.Put(widget);
        try
        {
            await runtime.LoadImage(archive, ct);
            registry.Log(widget.Id, "Image imported");
            await runtime.TagImage(release.Image, ownedImage, ct);
            // The widget accepts presentation commands only from this shell origin.
            await runtime.StartContainer(new ContainerSpec(container, ownedImage, hosting.ContainerPort,
                new Dictionary<string, string> { ["MYSHELL_SHELL_ORIGIN"] = ShellOrigin }, new Dictionary<string, string>()), ct);
            registry.Put(widget = widget with { Lifecycle = new WidgetLifecycle.Starting(deployment) });
            registry.Log(widget.Id, "Container started; waiting for readiness");
            var endpoint = new Endpoint(await runtime.PublishedAddress(container, hosting.ContainerPort, ct), hosting);
            await WaitReady(endpoint, ct);
            var served = await probe.ReadManifest(endpoint.Address, hosting.ManifestPath, ct);
            if (!WidgetContractJson.SameManifest(declared, served))
                throw new InvalidDataException("Served manifest does not match approved release.");
            ct.ThrowIfCancellationRequested();
            _endpoints[widget.Id] = endpoint;
            var shell = new Uri(ShellOrigin);
            var origin = new UriBuilder(shell.Scheme, widget.Id + ".dev.localhost", shell.Port).Uri.GetLeftPart(UriPartial.Authority);
            registry.Put(widget with { Lifecycle = new WidgetLifecycle.Ready(deployment, new Serving(origin, declared)) });
            registry.Log(widget.Id, "Widget ready");
        }
        catch
        {
            using var cleanup = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            await TryCleanup(() => runtime.RemoveContainer(container, cleanup.Token));
            await TryCleanup(() => runtime.RemoveImage(ownedImage, cleanup.Token));
            registry.Log(widget.Id, "Failed installation cleanup attempted");
            throw;
        }
    }

    private async Task WaitReady(Endpoint endpoint, CancellationToken token)
    {
        while (true)
        {
            token.ThrowIfCancellationRequested();
            if (await probe.IsHealthy(endpoint.Address, endpoint.Hosting.HealthPath, token)) return;
            await Task.Delay(200, token);
        }
    }

    public async Task Remove(InstalledWidget widget, CancellationToken token)
    {
        var deployment = WidgetLifecycle.DeploymentOf(widget.Lifecycle);
        if (deployment is not null) await runtime.RemoveContainer(deployment.Container, token);
        registry.Log(widget.Id, "Container cleanup complete");
        if (deployment is not null) await runtime.RemoveImage(deployment.Image, token);
        _endpoints.TryRemove(widget.Id, out _);
        registry.Put(widget with { Lifecycle = WidgetLifecycle.CompleteRemoval(widget.Lifecycle) });
        registry.Log(widget.Id, "Widget removed; image-tag cleanup complete");
    }

    /// <summary>Invokes a declared backend capability once. Never queues or retries.</summary>
    public async Task<IResult> InvokeCapability(string id, string capabilityId, HttpRequest request, CancellationToken token)
    {
        var widget = registry.Read().Widgets.SingleOrDefault(w => w.Id == id);
        if (widget is null) return Results.NotFound();
        if (widget.Lifecycle is not WidgetLifecycle.Ready ready || !_endpoints.TryGetValue(id, out var endpoint)) return Results.Conflict();
        var capability = ready.Serving.Manifest.Capabilities.SingleOrDefault(c => c.Id == capabilityId);
        if (capability is null) return Results.NotFound();
        if (!await Healthy(endpoint, token)) return Results.Conflict();
        using var body = new MemoryStream();
        await request.Body.CopyToAsync(body, token);
        registry.Log(id, "Capability invoked: " + capabilityId);
        try
        {
            using var message = new HttpRequestMessage(new HttpMethod(capability.Method), endpoint.Address + capability.Path)
                { Content = new ByteArrayContent(body.ToArray()) };
            if (request.ContentType is not null) message.Content.Headers.TryAddWithoutValidation("Content-Type", request.ContentType);
            using var response = await _http.SendAsync(message, token);
            var content = await response.Content.ReadAsByteArrayAsync(token);
            registry.Log(id, $"Capability completed: {capabilityId} ({(int)response.StatusCode})");
            return new RelayedResponse((int)response.StatusCode, response.Content.Headers.ContentType?.ToString(), content);
        }
        catch (Exception error) when (error is HttpRequestException || (error is OperationCanceledException && !token.IsCancellationRequested))
        {
            registry.Log(id, "Capability outcome unknown: " + capabilityId);
            return Results.Problem("Capability outcome unknown. Check widget state before retrying.", statusCode: 504);
        }
    }

    public async Task Refresh(InstalledWidget widget, CancellationToken token)
    {
        if (widget.Lifecycle is not (WidgetLifecycle.Ready or WidgetLifecycle.Unavailable) || !_endpoints.TryGetValue(widget.Id, out var endpoint)) return;
        var next = WidgetLifecycle.Refresh(widget.Lifecycle, await Healthy(endpoint, token));
        if (ReferenceEquals(next, widget.Lifecycle)) return;
        registry.Put(widget with { Lifecycle = next });
        registry.Log(widget.Id, "Widget " + WidgetLifecycle.StateName(next));
    }

    private Task<bool> Healthy(Endpoint endpoint, CancellationToken token) => probe.IsHealthy(endpoint.Address, endpoint.Hosting.HealthPath, token);

    private async Task TryCleanup(Func<Task> cleanup)
    {
        try { await cleanup(); }
        catch (InvalidOperationException error) { registry.Log("runtime", error.Message); }
    }

    public void Dispose() => _http.Dispose();

    /// <summary>Relays a widget capability response (status, content type, body) unchanged.</summary>
    private sealed record RelayedResponse(int StatusCode, string? ContentType, byte[] Body) : IResult
    {
        public async Task ExecuteAsync(HttpContext context)
        {
            context.Response.StatusCode = StatusCode;
            if (ContentType is not null) context.Response.ContentType = ContentType;
            await context.Response.Body.WriteAsync(Body, context.RequestAborted);
        }
    }
}
