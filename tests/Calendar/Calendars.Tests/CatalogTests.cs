using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using MyShell.Calendars;
using Xunit;
namespace Calendars.Tests;

public sealed class CalendarHost : WebApplicationFactory<Program>
{
    public string DatabasePath { get; } = Path.Combine(Path.GetTempPath(), "myshell-calendar-tests", Guid.NewGuid().ToString("N"), "catalog.db");
    private readonly string? overridePath;
    private readonly IReadOnlyDictionary<string, string?> settings;
    public CalendarHost(string? databasePath = null, IReadOnlyDictionary<string, string?>? settings = null) { overridePath = databasePath; this.settings = settings ?? new Dictionary<string, string?>(); }
    protected override void ConfigureWebHost(IWebHostBuilder builder) => builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>(settings) { ["MYSHELL_STANDALONE"] = "true", ["CALENDARS_DATA_PATH"] = overridePath ?? DatabasePath }));
    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing && overridePath is null && Directory.Exists(Path.GetDirectoryName(DatabasePath))) Directory.Delete(Path.GetDirectoryName(DatabasePath)!, true);
    }
}
public class CatalogTests
{
    internal static Task<JsonObject> CreateJurisdiction(HttpClient client) => Create(client, "jurisdictions", Jurisdiction());
    internal static async Task<(JsonObject Root, JsonObject Calendar)> CreateCalendar(HttpClient client)
    {
        var root = await CreateJurisdiction(client);
        return (root, await Create(client, "calendars", Calendar(Id(root))));
    }

    internal static JsonObject Jurisdiction(string code = "TEST", string? parent = null) => new() { ["code"] = code, ["name"] = code, ["type"] = "federal", ["parentJurisdictionId"] = parent, ["defaultTimeZone"] = "Australia/Brisbane", ["isActive"] = true };
    internal static JsonObject Calendar(string jurisdiction) => new() { ["name"] = "Workshop", ["primaryJurisdictionId"] = jurisdiction, ["timeZone"] = "Australia/Brisbane", ["workingDays"] = 31, ["workingDayStart"] = 8, ["workingDayEnd"] = 17, ["isActive"] = true };
    internal static JsonObject Definition(string jurisdiction) => new() { ["name"] = "Fixture", ["rule"] = JsonNode.Parse("""{"kind":"fixed","month":12,"day":25}"""), ["jurisdictionRules"] = new JsonArray(new JsonObject { ["jurisdictionId"] = jurisdiction, ["isObserved"] = true, ["substituteRule"] = "moveToMonday", ["localName"] = "Local Fixture", ["notes"] = "Reference note" }), ["isActive"] = true };
    internal static JsonObject Holiday(string calendar) => new() { ["calendarId"] = calendar, ["name"] = "Shutdown", ["holidayType"] = "custom", ["date"] = "2026-12-24", ["isRecurring"] = true, ["notes"] = "Fixture closure", ["isActive"] = true };
    internal static async Task<JsonObject> Create(HttpClient client, string path, JsonObject input)
    {
        var response = await client.PostAsJsonAsync("/api/" + path, input); Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<JsonObject>())!;
    }
    internal static string Id(JsonObject record) => record["id"]!.GetValue<string>();
    [Fact]
    public async Task Full_lifecycle_is_durable_and_concurrency_safe()
    {
        using var host = new CalendarHost(); using var client = host.CreateClient();
        var jurisdiction = await Create(client, "jurisdictions", Jurisdiction());
        var definition = await Create(client, "holiday-definitions", Definition(Id(jurisdiction)));
        var calendar = await Create(client, "calendars", Calendar(Id(jurisdiction)));
        var holiday = await Create(client, "calendar-holidays", Holiday(Id(calendar)));
        foreach (var (path, item) in new[] { ("jurisdictions", jurisdiction), ("holiday-definitions", definition), ("calendars", calendar), ("calendar-holidays", holiday) })
        {
            var id = Id(item); var original = item.DeepClone(); item["name"] = "Updated";
            var update = await client.PutAsJsonAsync($"/api/{path}/{id}", item); Assert.Equal(HttpStatusCode.OK, update.StatusCode);
            Assert.Equal(HttpStatusCode.Conflict, (await client.PutAsJsonAsync($"/api/{path}/{id}", original)).StatusCode);
            var stale = path == "calendars" ? await client.PostAsJsonAsync($"/api/calendars/{id}/retire", new { version = 1 }) : await client.DeleteAsync($"/api/{path}/{id}?version=1");
            Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
            var read = await client.GetFromJsonAsync<JsonObject>($"/api/{path}/{id}"); Assert.Equal("Updated", read!["name"]!.GetValue<string>()); Assert.Equal(2, read["version"]!.GetValue<int>());
        }
        using (var restarted = new CalendarHost(host.DatabasePath)) using (var second = restarted.CreateClient()) Assert.Equal("Updated", (await second.GetFromJsonAsync<JsonObject>($"/api/calendars/{Id(calendar)}"))!["name"]!.GetValue<string>());
        Assert.Equal(HttpStatusCode.Conflict, (await client.DeleteAsync($"/api/jurisdictions/{Id(jurisdiction)}?version=2")).StatusCode);
        Assert.Equal(HttpStatusCode.MethodNotAllowed, (await client.DeleteAsync($"/api/calendars/{Id(calendar)}?version=2")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync($"/api/holiday-definitions/{Id(definition)}?version=2")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync($"/api/calendar-holidays/{Id(holiday)}?version=2")).StatusCode);
        // Calendars are retired, not deleted (event-delivery amendment), so the jurisdiction stays referenced.
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync($"/api/calendars/{Id(calendar)}/retire", new { version = 2 })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await client.DeleteAsync($"/api/jurisdictions/{Id(jurisdiction)}?version=2")).StatusCode);
    }
    [Fact]
    public async Task Jurisdiction_validation_preserves_hierarchy()
    {
        using var host = new CalendarHost(); using var client = host.CreateClient(); var root = await Create(client, "jurisdictions", Jurisdiction()); var child = await Create(client, "jurisdictions", Jurisdiction("CHILD", Id(root)));
        root["parentJurisdictionId"] = Id(child); Assert.Equal(HttpStatusCode.BadRequest, (await client.PutAsJsonAsync($"/api/jurisdictions/{Id(root)}", root)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/jurisdictions", Jurisdiction("CHILD", Id(root)))).StatusCode);
        var invalid = Jurisdiction("INVALID"); invalid["defaultTimeZone"] = "Invalid"; Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/jurisdictions", invalid)).StatusCode);
        invalid = Jurisdiction("INVALID", Guid.NewGuid().ToString()); Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/jurisdictions", invalid)).StatusCode);
    }
    [Theory]
    [InlineData("name", "")]
    [InlineData("timeZone", "Invalid")]
    [InlineData("primaryJurisdictionId", "00000000-0000-0000-0000-000000000001")]
    [InlineData("workingDays", 0)]
    [InlineData("workingDayStart", 17)]
    [InlineData("workingDayStart", -1)]
    [InlineData("workingDayEnd", 25)]
    public async Task Calendar_validation_preserves_last_valid(string field, object value)
    {
        using var host = new CalendarHost(); using var client = host.CreateClient(); var jurisdiction = await Create(client, "jurisdictions", Jurisdiction()); var calendar = await Create(client, "calendars", Calendar(Id(jurisdiction))); var id = Id(calendar); calendar[field] = System.Text.Json.JsonSerializer.SerializeToNode(value);
        var response = await client.PutAsJsonAsync($"/api/calendars/{id}", calendar); Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode); Assert.NotNull((await response.Content.ReadFromJsonAsync<JsonObject>())!["code"]);
        Assert.Equal("Workshop", (await client.GetFromJsonAsync<JsonObject>($"/api/calendars/{id}"))!["name"]!.GetValue<string>());
    }
    [Fact]
    public async Task Lists_support_bounded_filtering_and_paging()
    {
        using var host = new CalendarHost(); using var client = host.CreateClient();
        foreach (var code in new[] { "B match", "A match", "Other", "C match" }) await Create(client, "jurisdictions", Jurisdiction(code));
        var first = await client.GetFromJsonAsync<JsonObject>("/api/jurisdictions?search=match&isActive=true&page=1&pageSize=2&sortBy=name");
        var second = await client.GetFromJsonAsync<JsonObject>("/api/jurisdictions?search=match&isActive=true&page=2&pageSize=2&sortBy=name");
        Assert.Equal(3, first!["total"]!.GetValue<int>()); Assert.Equal("A match", first["items"]![0]!["name"]!.GetValue<string>()); Assert.Single(second!["items"]!.AsArray());
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("/api/jurisdictions?pageSize=201")).StatusCode);
    }
}
