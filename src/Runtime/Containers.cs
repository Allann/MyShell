using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net.Http.Json;
using MyShell.Runtime.Domain;
using MyShell.WidgetContracts;

namespace MyShell.Runtime;

public sealed class Containers(IConfiguration configuration, Registry registry) : IDisposable
{
    private sealed record Endpoint(string Address, WidgetHosting Hosting);
    private readonly ConcurrentDictionary<string, Endpoint> _endpoints = new();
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
        var port = hosting.ContainerPort + "/tcp";
        var container = Prefix + "-" + declared.Id;
        var ownedImage = "localhost/" + Prefix + "-" + declared.Id + ":installed";
        var deployment = new Deployment(container, ownedImage);
        widget = widget with { Lifecycle = new WidgetLifecycle.Importing(deployment) };
        registry.Put(widget);
        try
        {
            await Run(ct, "load", "--input", archive);
            registry.Log(widget.Id, "Image imported");
            await Run(ct, "tag", release.Image, ownedImage);
            // The widget accepts presentation commands only from this shell origin.
            await Run(ct, "run", "--detach", "--name", container, "--publish", "127.0.0.1::" + hosting.ContainerPort,
                "--env", "MYSHELL_SHELL_ORIGIN=" + ShellOrigin, ownedImage);
            registry.Put(widget = widget with { Lifecycle = new WidgetLifecycle.Starting(deployment) });
            registry.Log(widget.Id, "Container started; waiting for readiness");
            var endpoint = new Endpoint("http://" + (await Run(ct, "port", container, port)).Trim(), hosting);
            await WaitReady(endpoint, ct);
            var served = await _http.GetFromJsonAsync<WidgetManifest>(endpoint.Address + hosting.ManifestPath, WidgetContractJson.Options, ct);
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
            await TryRun(cleanup.Token, "rm", "--force", "--ignore", container);
            await TryRun(cleanup.Token, "rmi", "--ignore", ownedImage);
            registry.Log(widget.Id, "Failed installation cleanup attempted");
            throw;
        }
    }

    private async Task WaitReady(Endpoint endpoint, CancellationToken token)
    {
        while (true)
        {
            token.ThrowIfCancellationRequested();
            try
            {
                using var response = await _http.GetAsync(endpoint.Address + endpoint.Hosting.HealthPath, token);
                if (response.IsSuccessStatusCode) return;
            }
            catch (HttpRequestException) { }
            catch (OperationCanceledException) when (!token.IsCancellationRequested) { }
            await Task.Delay(200, token);
        }
    }

    public async Task Remove(InstalledWidget widget, CancellationToken token)
    {
        var deployment = WidgetLifecycle.DeploymentOf(widget.Lifecycle);
        if (deployment is not null) await Run(token, "rm", "--force", "--ignore", deployment.Container);
        registry.Log(widget.Id, "Container cleanup complete");
        if (deployment is not null) await Run(token, "rmi", "--ignore", deployment.Image);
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

    private async Task<bool> Healthy(Endpoint endpoint, CancellationToken token)
    {
        try
        {
            using var response = await _http.GetAsync(endpoint.Address + endpoint.Hosting.HealthPath, token);
            return response.IsSuccessStatusCode;
        }
        catch (HttpRequestException) { return false; }
        catch (OperationCanceledException) when (!token.IsCancellationRequested) { return false; }
    }

    private async Task TryRun(CancellationToken token, params string[] args)
    {
        try { await Run(token, args); }
        catch (InvalidOperationException error) { registry.Log("runtime", error.Message); }
    }

    public async Task<string> Run(CancellationToken token, params string[] args)
    {
        var executable = configuration["Shell:Podman"] ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs/Podman/podman.exe");
        var info = new ProcessStartInfo(executable) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
        foreach (var arg in new[] { "--connection", configuration["Shell:Connection"] ?? "myshell-spike" }.Concat(args)) info.ArgumentList.Add(arg);
        using var process = Process.Start(info) ?? throw new InvalidOperationException("Cannot start Podman.");
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        try { await process.WaitForExitAsync(token); }
        catch (OperationCanceledException)
        {
            if (!process.HasExited) process.Kill(true);
            await process.WaitForExitAsync();
            await Task.WhenAll(output, error);
            throw;
        }
        var result = await output;
        var failure = await error;
        if (process.ExitCode != 0) throw new InvalidOperationException("Podman " + args[0] + ": " + failure);
        return result;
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
