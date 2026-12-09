using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Xunit;
namespace Calendars.Tests;

public class DeclarationTests
{
    [Fact]
    public async Task Declared_view_paths_serve_presentation_and_unknown_views_are_not_html()
    {
        using var host = new CalendarHost(); using var client = host.CreateClient();
        foreach (var view in new[] { "calendars", "jurisdictions", "holiday-definitions", "calendar-holidays" })
        {
            var response = await client.GetAsync("/views/" + view); Assert.Equal(System.Net.HttpStatusCode.OK, response.StatusCode); Assert.Equal("text/html", response.Content.Headers.ContentType!.MediaType); Assert.Contains("<html", await response.Content.ReadAsStringAsync());
        }
        Assert.Equal(System.Net.HttpStatusCode.NotFound, (await client.GetAsync("/views/unknown")).StatusCode); Assert.Equal(System.Net.HttpStatusCode.NotFound, (await client.GetAsync("/api/unknown")).StatusCode);
    }
    [Fact]
    public async Task Manifest_declares_four_views_unique_commands_and_readonly_bootstrap()
    {
        using var host = new CalendarHost(); using var client = host.CreateClient();
        var response = await client.GetAsync("/widget.json"); response.EnsureSuccessStatusCode(); var manifest = (await response.Content.ReadFromJsonAsync<JsonObject>())!;
        Assert.Equal("calendars", manifest["id"]!.GetValue<string>()); Assert.Null(manifest["hosting"]);
        Assert.Equal(new[] { "calendars", "jurisdictions", "holiday-definitions", "calendar-holidays" }, manifest["views"]!.AsArray().Select(v => v!["id"]!.GetValue<string>()));
        var commands = manifest["views"]!.AsArray().SelectMany(v => v!["commands"]!.AsArray()).Select(c => c!["id"]!.GetValue<string>()).ToArray(); Assert.Equal(commands.Length, commands.Distinct().Count());
        var bootstrap = await client.GetAsync("/presentation/bootstrap"); bootstrap.EnsureSuccessStatusCode(); Assert.Equal(System.Net.HttpStatusCode.MethodNotAllowed, (await client.PostAsJsonAsync("/presentation/bootstrap", new { })).StatusCode);
    }
}
