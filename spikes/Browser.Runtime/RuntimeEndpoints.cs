namespace Browser.Runtime;

internal static class RuntimeEndpoints
{
    internal static void Map(WebApplication app)
    {
        app.MapGet("/api/widgets", (WidgetRuntime runtime) => runtime.GetViewsAsync());
        app.MapPost("/api/widgets/{id}/{operation}", Handle);
    }

    private static async Task<IResult> Handle(string id, string operation, HttpRequest request, WidgetRuntime runtime)
    {
        var widget = runtime.Find(id);
        if (widget is null || operation is not ("start" or "stop" or "command")) return Results.NotFound();
        try
        {
            using var reader = new StreamReader(request.Body);
            var applied = operation switch
            {
                "start" => await runtime.Start(widget),
                "stop" => await runtime.Stop(widget),
                _ => await runtime.Command(widget, await reader.ReadToEndAsync())
            };
            return applied ? Results.NoContent() : Results.Conflict();
        }
        catch (CommandOutcomeUnknownException error)
        {
            return Results.Problem(error.Message, statusCode: StatusCodes.Status504GatewayTimeout);
        }
        catch (InvalidOperationException)
        {
            return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
        }
    }
}
