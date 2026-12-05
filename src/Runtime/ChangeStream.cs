using System.Text.Json;
using MyShell.WidgetContracts;

namespace MyShell.Runtime;

/// <summary>Server-sent events: the current snapshot on connect, then one snapshot per registry change notification.</summary>
public static class ChangeStream
{
    public static async Task Send(HttpContext context, Registry registry)
    {
        context.Response.ContentType = "text/event-stream";
        context.Response.Headers.CacheControl = "no-cache";
        var token = context.RequestAborted;
        using var subscription = registry.Subscribe();
        try
        {
            await foreach (var _ in subscription.Changes.ReadAllAsync(token))
            {
                await context.Response.WriteAsync("data: " + JsonSerializer.Serialize(registry.Read().ToContract(), WidgetContractJson.Options) + "\n\n", token);
                await context.Response.Body.FlushAsync(token);
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
    }
}
