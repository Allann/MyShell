using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Runtime.Acceptance.Support;

/// <summary>
/// A real HTTP widget backend on a loopback port, standing in for a container's published port. Its capability
/// counts every action it receives, and its reply can be held after the action was received.
/// </summary>
public sealed class WidgetBackend : IAsyncDisposable
{
    public const string CapabilityPath = "/api/evaluate";
    public const string SnapshotPath = "/events/snapshot";
    public const string Snapshot = """{"position":2,"calendars":[]}""";
    private readonly WebApplication _app;
    private int _actions;
    private TaskCompletionSource _reply = Released();

    private WidgetBackend(WebApplication app) => _app = app;

    /// <summary>Actions the capability has received.</summary>
    public int Actions => Volatile.Read(ref _actions);
    public int Port { get; private set; }
    /// <summary>Path and Authorization header of each other request the widget received, such as its page.</summary>
    public System.Collections.Concurrent.ConcurrentQueue<(string Path, string Authorization)> Requests { get; } = new();

    /// <summary>The capability still receives each action, but reports it failed.</summary>
    public bool FailActions { get; set; }

    /// <summary>The snapshot route answers 503 instead of <see cref="Snapshot"/>.</summary>
    public bool FailSnapshot { get; set; }

    /// <summary>The <c>page</c> query value of the last snapshot request, or null when none was given.</summary>
    public string? SnapshotPage { get; private set; }

    public void HoldReplies() => _reply = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    public void ReleaseReplies() => _reply.TrySetResult();

    public static async Task<WidgetBackend> Start()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        var app = builder.Build();
        var backend = new WidgetBackend(app);
        app.MapPost(CapabilityPath, async () =>
        {
            Interlocked.Increment(ref backend._actions);
            // The action has happened; only its reply waits. Not cancelled with the request, as a widget would not undo it.
            await backend._reply.Task;
            return backend.FailActions ? Results.Problem("Evaluation failed.", statusCode: 500) : Results.Ok(new { result = 3 });
        });
        app.MapGet(SnapshotPath, (HttpRequest request) =>
        {
            backend.SnapshotPage = request.Query["page"].FirstOrDefault();
            return backend.FailSnapshot ? Results.StatusCode(503) : Results.Text(Snapshot, "application/json");
        });
        app.MapFallback((HttpContext context) =>
        {
            backend.Requests.Enqueue((context.Request.Path.Value ?? "", context.Request.Headers.Authorization.ToString()));
            return Results.Text("widget page", "text/html");
        });
        await app.StartAsync();
        var address = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Single();
        backend.Port = new Uri(address).Port;
        return backend;
    }

    public async ValueTask DisposeAsync()
    {
        ReleaseReplies();
        await _app.StopAsync();
        await _app.DisposeAsync();
    }

    private static TaskCompletionSource Released()
    {
        var released = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        released.SetResult();
        return released;
    }
}
