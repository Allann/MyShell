using System.Text.Json;
using MyShell.WidgetContracts;

namespace MyShell.Runtime;

/// <summary>
/// Server-sent events: the current snapshot on connect, then one snapshot per registry change notification.
/// The stream ends when the client disconnects, their session ends or changes, or the runtime starts stopping, so connected shells never hold
/// shutdown open; the shell reconnects or falls back to polling.
/// </summary>
public static class ChangeStream
{
    public static async Task Send(HttpContext context, Registry registry, IHostApplicationLifetime lifetime)
    {
        context.Response.ContentType = "text/event-stream";
        context.Response.Headers.CacheControl = "no-cache";
        using var ending = CancellationTokenSource.CreateLinkedTokenSource(context.RequestAborted, lifetime.ApplicationStopping,
            context.Features.Get<Session>()?.Changed ?? CancellationToken.None);
        var viewer = context.Viewer();
        var token = ending.Token;
        using var subscription = registry.Subscribe();
        try
        {
            await foreach (var _ in subscription.Changes.ReadAllAsync(token))
            {
                await context.Response.WriteAsync("data: " + JsonSerializer.Serialize(registry.Read().ToContract(viewer), WidgetContractJson.Options) + "\n\n", token);
                await context.Response.Body.FlushAsync(token);
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
    }
}
