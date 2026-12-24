using Microsoft.AspNetCore.Http.Features;
using System.Collections.Concurrent;
using MyShell.Runtime.Domain;
using MyShell.WidgetContracts;

namespace MyShell.Runtime;

/// <summary>Activates, probes and removes widget containers through the container-runtime and probe ports, and relays capability calls.</summary>
public sealed class Containers(IConfiguration configuration, Registry registry, IContainerRuntime runtime, IWidgetProbe probe, IIngressSecrets secrets, TimeProvider? time = null) : IDisposable
{
    /// <summary>How long an activation may take, from import to serving the approved manifest.</summary>
    public static readonly TimeSpan ActivationDeadline = TimeSpan.FromSeconds(50);
    private static readonly TimeSpan ReadinessPollInterval = TimeSpan.FromMilliseconds(200);
    private readonly TimeProvider _time = time ?? TimeProvider.System;
    /// <summary>
    /// How to reach a widget's container. <see cref="Address"/> is null until resolved (a stopped container has no
    /// published port, and a restarted one may get a new one); <see cref="Verified"/> records that the container
    /// served the approved manifest.
    /// </summary>
    private sealed record Endpoint(string Container, string? Address, WidgetHosting Hosting, WidgetManifest Declared, bool Verified, string Secret);
    private readonly ConcurrentDictionary<string, Endpoint> _endpoints = new();
    // Capability relay only; probes go through IWidgetProbe.
    private readonly HttpClient _http = new(new SocketsHttpHandler { UseProxy = false }) { Timeout = TimeSpan.FromSeconds(1) };
    // Snapshot relay: a whole source's state, answered within a consumer's broker request timeout.
    private readonly HttpClient _snapshots = new(new SocketsHttpHandler { UseProxy = false }) { Timeout = TimeSpan.FromSeconds(4) };
    /// <summary>Where to send a request for a widget and the secret that proves it came from here; null while it cannot be reached.</summary>
    public (string Address, string Secret)? Target(string id) =>
        _endpoints.TryGetValue(id, out var endpoint) && endpoint.Address is { } address ? (address, endpoint.Secret) : null;
    public string? Address(string id) => _endpoints.GetValueOrDefault(id)?.Address;
    private string ShellOrigin => configuration["Shell:Origin"] ?? "https://shell.dev.localhost:7443";

    /// <summary>Imports the archive under the installation's owned tag, starts its labelled container and waits until it serves the approved manifest.</summary>
    public async Task Activate(InstalledWidget widget, InstallationRecord installation, RuntimeIdentity owner, string archive, CancellationToken token, WidgetEventAccess? events = null)
    {
        using var expiry = new CancellationTokenSource(ActivationDeadline, _time);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token, expiry.Token);
        var ct = deadline.Token;
        var release = installation.Release;
        var declared = release.Manifest;
        var hosting = release.Hosting;
        var container = installation.Container;
        var ownedImage = installation.OwnedImage;
        var deployment = new Deployment(container, ownedImage);
        widget = widget with { Lifecycle = new WidgetLifecycle.Importing(deployment) };
        registry.Put(widget);
        try
        {
            await runtime.LoadImage(archive, ct);
            registry.Log(widget.Id, "Image imported");
            await runtime.TagImage(release.Image, ownedImage, ct);
            // The widget accepts presentation commands only from this shell origin, and believes identity headers only
            // with its ingress secret; a widget declaring events also
            // receives its broker address and credentials and joins the broker's network.
            var environment = new Dictionary<string, string> { ["MYSHELL_SHELL_ORIGIN"] = ShellOrigin, [IdentityHeaders.SecretVariable] = secrets.For(installation.Id) };
            // On a personal PC the widgets' own default already names the local owner.
            if (configuration["Shell:Administrator"] is { Length: > 0 } administrator) environment[IdentityHeaders.AdministratorVariable] = administrator;
            foreach (var variable in events?.Environment ?? new Dictionary<string, string>()) environment[variable.Key] = variable.Value;
            await runtime.StartContainer(new ContainerSpec(container, ownedImage, hosting.ContainerPort,
                environment, OwnershipLabels.For(owner, installation.Id), events?.Network), ct);
            // A start that completed after its release was withdrawn is cleaned up, never reported as progress.
            ct.ThrowIfCancellationRequested();
            registry.Put(widget = widget with { Lifecycle = new WidgetLifecycle.Starting(deployment) });
            registry.Log(widget.Id, "Container started; waiting for readiness");
            var address = await runtime.PublishedAddress(container, hosting.ContainerPort, ct);
            await WaitReady(address, hosting.HealthPath, ct);
            var served = await probe.ReadManifest(address, hosting.ManifestPath, ct);
            if (!WidgetContractJson.SameManifest(declared, served))
                throw new InvalidDataException("Served manifest does not match approved release.");
            ct.ThrowIfCancellationRequested();
            _endpoints[widget.Id] = new(container, address, hosting, declared, Verified: true, secrets.For(installation.Id));
            registry.Put(widget with { Lifecycle = new WidgetLifecycle.Ready(deployment, new Serving(installation.Origin, declared)) });
            registry.Log(widget.Id, "Widget ready");
        }
        catch (Exception error)
        {
            using var cleanup = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            // Never remove a container this runtime does not own, even one with the allocated name.
            await TryCleanup(async () =>
            {
                var existing = await runtime.Inspect(container, cleanup.Token);
                if (existing is not null && OwnershipLabels.OwnedBy(existing, owner)) await runtime.RemoveContainer(container, cleanup.Token);
            });
            await TryCleanup(() => runtime.RemoveImage(ownedImage, cleanup.Token));
            registry.Log(widget.Id, "Failed installation cleanup attempted");
            if (error is OperationCanceledException && expiry.IsCancellationRequested && !token.IsCancellationRequested)
                throw new TimeoutException($"Widget did not become ready within {ActivationDeadline.TotalSeconds:0} s of activation.", error);
            throw;
        }
    }

    private async Task WaitReady(string address, string healthPath, CancellationToken token)
    {
        while (true)
        {
            token.ThrowIfCancellationRequested();
            if (await probe.IsHealthy(address, healthPath, token)) return;
            await Task.Delay(ReadinessPollInterval, _time, token);
        }
    }

    /// <summary>
    /// Takes over an existing owned container after a restart without restarting or replacing it. The widget is
    /// unavailable until a probe finds it healthy and serving the approved manifest.
    /// </summary>
    public async Task Adopt(InstalledWidget widget, InstallationRecord installation, CancellationToken token)
    {
        var deployment = new Deployment(installation.Container, installation.OwnedImage);
        var adopted = widget with { Lifecycle = new WidgetLifecycle.Unavailable(deployment, new Serving(installation.Origin, installation.Release.Manifest)) };
        _endpoints[widget.Id] = new(installation.Container, null, installation.Release.Hosting, installation.Release.Manifest, Verified: false, secrets.For(installation.Id));
        registry.Put(adopted);
        registry.Log(widget.Id, "Existing owned container adopted; probing");
        await Refresh(adopted, token);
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

    /// <summary>Invokes a declared backend capability once, as the signed-in person. Never queues or retries.</summary>
    public async Task<IResult> InvokeCapability(string id, string capabilityId, HttpRequest request, CancellationToken token)
    {
        var widget = registry.Read().Widgets.SingleOrDefault(w => w.Id == id);
        if (widget is null) return Results.NotFound();
        if (widget.Lifecycle is not WidgetLifecycle.Ready ready || !_endpoints.TryGetValue(id, out var endpoint)) return Results.Conflict();
        var capability = ready.Serving.Manifest.Capabilities.SingleOrDefault(c => c.Id == capabilityId);
        if (capability is null) return Results.NotFound();
        if (endpoint.Address is null || !await probe.IsHealthy(endpoint.Address, endpoint.Hosting.HealthPath, token)) return Results.Conflict();
        using var body = new MemoryStream();
        await request.Body.CopyToAsync(body, token);
        registry.Log(id, "Capability invoked: " + capabilityId);
        try
        {
            using var message = new HttpRequestMessage(new HttpMethod(capability.Method), endpoint.Address + capability.Path)
                { Content = new ByteArrayContent(body.ToArray()) };
            if (request.ContentType is not null) message.Content.Headers.TryAddWithoutValidation("Content-Type", request.ContentType);
            foreach (var (name, value) in WidgetIdentity.Headers(request.HttpContext.Features.GetRequiredFeature<Viewer>(), endpoint.Secret)) message.Headers.Add(name, value);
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
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            // The caller left after dispatch: the action may still complete, so its outcome is unknown, not cancelled.
            registry.Log(id, "Capability outcome unknown: " + capabilityId + " (caller cancelled after dispatch)");
            throw;
        }
    }

    /// <summary>
    /// Reads a source's snapshot from the route its manifest declares, for a consumer bootstrapping its copy. Null means
    /// "wait": the source is not installed, not ready, declares no snapshot or cannot serve it now. Reading has no effect,
    /// so the consumer simply asks again.
    /// </summary>
    public async Task<byte[]?> ReadSnapshot(string source, int page, CancellationToken token)
    {
        var widget = registry.Read().Widgets.SingleOrDefault(w => w.Id == source);
        if (widget?.Lifecycle is not WidgetLifecycle.Ready ready || ready.Serving.Manifest.Events?.Snapshot is not { } route
            || !_endpoints.TryGetValue(source, out var endpoint) || endpoint.Address is null) return null;
        try
        {
            // Every source is asked with the page wanted; one that does not page ignores it and answers with everything.
            using var request = new HttpRequestMessage(HttpMethod.Get, endpoint.Address + route + (route.Contains('?') ? "&" : "?") + "page=" + page.ToString(System.Globalization.CultureInfo.InvariantCulture));
            foreach (var (name, value) in WidgetIdentity.Headers(viewer: null, endpoint.Secret)) request.Headers.Add(name, value);
            using var response = await _snapshots.SendAsync(request, token);
            if (!response.IsSuccessStatusCode)
            {
                registry.Log(source, $"Snapshot unavailable ({(int)response.StatusCode}); the consumer will ask again");
                return null;
            }
            var body = await response.Content.ReadAsByteArrayAsync(token);
            registry.Log(source, "Snapshot relayed to a consumer");
            return body;
        }
        catch (Exception error) when (error is HttpRequestException || (error is OperationCanceledException && !token.IsCancellationRequested))
        {
            registry.Log(source, "Snapshot unavailable; the consumer will ask again");
            return null;
        }
    }

    public async Task Refresh(InstalledWidget widget, CancellationToken token)
    {
        if (widget.Lifecycle is not (WidgetLifecycle.Ready or WidgetLifecycle.Unavailable) || !_endpoints.TryGetValue(widget.Id, out var endpoint)) return;
        var next = WidgetLifecycle.Refresh(widget.Lifecycle, await Healthy(widget.Id, endpoint, token));
        if (ReferenceEquals(next, widget.Lifecycle)) return;
        // Health is probed concurrently with removal: never overwrite a widget that changed meanwhile.
        if (!registry.TryReplace(widget, widget with { Lifecycle = next })) return;
        registry.Log(widget.Id, "Widget " + WidgetLifecycle.StateName(next));
    }

    /// <summary>
    /// Healthy when the container's published port answers its health path and, once per adoption, serves the
    /// approved manifest. An unreachable container's address is forgotten so a restarted container is found again.
    /// </summary>
    private async Task<bool> Healthy(string id, Endpoint endpoint, CancellationToken token)
    {
        var address = endpoint.Address;
        try { address ??= await runtime.PublishedAddress(endpoint.Container, endpoint.Hosting.ContainerPort, token); }
        catch (InvalidOperationException) { return false; }
        var healthy = await probe.IsHealthy(address, endpoint.Hosting.HealthPath, token);
        if (healthy && !endpoint.Verified)
        {
            healthy = WidgetContractJson.SameManifest(endpoint.Declared, await probe.ReadManifest(address, endpoint.Hosting.ManifestPath, token));
            if (!healthy) registry.Log(id, "Served manifest does not match approved release.");
        }
        // TryUpdate: a removal that ran meanwhile must not be undone.
        _endpoints.TryUpdate(id, endpoint with { Address = healthy ? address : null, Verified = endpoint.Verified || healthy }, endpoint);
        return healthy;
    }

    private async Task TryCleanup(Func<Task> cleanup)
    {
        try { await cleanup(); }
        catch (InvalidOperationException error) { registry.Log("runtime", error.Message); }
    }

    public void Dispose()
    {
        _http.Dispose();
        _snapshots.Dispose();
    }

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
