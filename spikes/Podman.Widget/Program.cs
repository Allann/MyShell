var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();
var statePath = app.Configuration["WidgetStatePath"] ?? "widget-state.txt";
var widgetName = System.Net.WebUtility.HtmlEncode(app.Configuration["WidgetName"] ?? "Widget");
app.MapGet("/", () => Results.Content($$"""
    <!doctype html><html lang="en"><head><meta charset="utf-8"><title>{{widgetName}}</title>
    <script src="/widget.js" defer></script></head><body>
    <h1>{{widgetName}}</h1><p>This page is served by its own widget.</p>
    <button id="save" disabled>Save marker</button><p id="value" aria-live="polite">Loading</p>
    </body></html>
    """, "text/html"));
app.MapGet("/widget.js", () => Results.Text("""
    const value = document.getElementById('value');
    const save = document.getElementById('save');
    async function refresh() { value.textContent = (await (await fetch('/value')).text()) || 'No marker'; }
    save.addEventListener('click', async () => {
      await fetch('/value', { method: 'POST', body: 'saved inside widget' });
      await refresh();
    });
    refresh().then(() => { save.disabled = false; });
    """, "text/javascript"));
app.MapGet("/health", () => Results.Text("ready"));
app.MapGet("/value", async () => Results.Text(
    File.Exists(statePath) ? await File.ReadAllTextAsync(statePath) : string.Empty));
app.MapPost("/value", async (HttpRequest request) =>
{
    using var reader = new StreamReader(request.Body);
    var value = await reader.ReadToEndAsync();
    // Deliberately ignore caller cancellation to model an ambiguous remote write.
    await Task.Delay(app.Configuration.GetValue<int>("WidgetWriteDelayMs"));
    await File.WriteAllTextAsync(statePath, value);
    return Results.NoContent();
});
app.Run();

public partial class Program;
