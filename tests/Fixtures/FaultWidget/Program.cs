// Test-only widget: deliberately ignores capability cancellation to reproduce late effects.
using MyShell.WidgetContracts;

var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();
var effects = 0;
var cancellations = 0;
app.MapGet("/health", () => builder.Configuration.GetValue<bool>("Fixture:Unhealthy") ? Results.StatusCode(503) : Results.Ok());
app.MapGet("/widget.json", () => Results.Json(FaultWidgetDefinition.Manifest, WidgetContractJson.Options));
app.MapPost("/effect", async (HttpContext context) =>
{
    using var observe = context.RequestAborted.Register(() => Interlocked.Increment(ref cancellations));
    await Task.Delay(2500);
    Interlocked.Increment(ref effects);
    return Results.NoContent();
});
app.MapGet("/effects", () => new { effects, cancellations });
app.Run();

public static class FaultWidgetDefinition
{
    public static WidgetHosting Hosting { get; } = new(8080, "/health", "/widget.json");
    public static WidgetManifest Manifest { get; } = new(1, "calculator", "Calculator", "1.0.0",
        [new WidgetView("main", "Calculator", "/", [])],
        [new WidgetCapability("effect", "Slow effect", "POST", "/effect")]);
}
