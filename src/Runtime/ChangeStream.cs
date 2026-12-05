using System.Text.Json;

namespace MyShell.Runtime;

public static class ChangeStream
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    public static async Task Send(HttpContext context, Registry registry)
    {
        context.Response.ContentType = "text/event-stream";
        context.Response.Headers.CacheControl = "no-cache";
        var token = context.RequestAborted;
        long revision = -1;
        try
        {
            while (!token.IsCancellationRequested)
            {
                var snapshot = registry.Read();
                if (snapshot.Revision != revision)
                {
                    await context.Response.WriteAsync("data: " + JsonSerializer.Serialize(snapshot, Json) + "\n\n", token);
                    await context.Response.Body.FlushAsync(token);
                    revision = snapshot.Revision;
                }
                await Task.Delay(250, token);
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
    }
}
