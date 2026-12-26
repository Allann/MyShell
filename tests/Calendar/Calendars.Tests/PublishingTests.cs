using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.Data.Sqlite;
using MyShell.EventDelivery;
using Xunit;
using static Calendars.Tests.CatalogTests;
namespace Calendars.Tests;

/// <summary>Event delivery amendment over HTTP: retire instead of delete, the snapshot, the outbox and the version 2 manifest.</summary>
public class PublishingTests
{
    private static async Task<IReadOnlyList<OutboxEvent>> Outbox(CalendarHost host)
    {
        await using var connection = new SqliteConnection($"Data Source={host.DatabasePath};Pooling=False");
        await connection.OpenAsync();
        return await SqliteOutbox.PendingAsync(connection, 1000);
    }

    private static JsonObject Data(OutboxEvent fact) => JsonNode.Parse(fact.Data)!.AsObject();

    private static async Task<HttpResponseMessage> Retire(HttpClient client, string id, long version) =>
        await client.PostAsJsonAsync($"/api/calendars/{id}/retire", new { version });

    [Fact]
    public async Task Without_a_broker_Calendar_runs_standalone_and_reports_events_disconnected()
    {
        using var host = new CalendarHost(); using var client = host.CreateClient();
        var health = await client.GetFromJsonAsync<JsonObject>("/health");
        Assert.Equal("disconnected", health!["events"]!.GetValue<string>());
        await CreateCalendar(client);
        Assert.Single(await Outbox(host), f => f.Type == "calendar.created");
    }

    [Fact]
    public async Task With_the_broker_unreachable_Calendar_stays_healthy_and_keeps_its_events_pending()
    {
        using var host = new CalendarHost(settings: new Dictionary<string, string?> { ["Events:Url"] = "nats://127.0.0.1:9", ["Events:User"] = "calendars", ["Events:Password"] = "secret" });
        using var client = host.CreateClient();
        await CreateCalendar(client);
        var health = await client.GetAsync("/health");
        Assert.Equal(HttpStatusCode.OK, health.StatusCode);
        Assert.Equal("disconnected", (await health.Content.ReadFromJsonAsync<JsonObject>())!["events"]!.GetValue<string>());
        Assert.Single(await Outbox(host), f => f.Type == "calendar.created");
    }

    [Fact]
    public async Task A_calendar_is_retired_not_deleted_and_keeps_answering_date_queries()
    {
        using var host = new CalendarHost(); using var client = host.CreateClient();
        var (_, calendar) = await CreateCalendar(client);
        var id = Id(calendar);

        var delete = await client.DeleteAsync($"/api/calendars/{id}?version=1");
        Assert.Equal(HttpStatusCode.MethodNotAllowed, delete.StatusCode);
        Assert.Equal("retire_instead", (await delete.Content.ReadFromJsonAsync<JsonObject>())!["code"]!.GetValue<string>());

        Assert.Equal(HttpStatusCode.Conflict, (await Retire(client, id, 2)).StatusCode);
        var retired = await Retire(client, id, 1);
        Assert.Equal(HttpStatusCode.OK, retired.StatusCode);
        var document = (await retired.Content.ReadFromJsonAsync<JsonObject>())!;
        Assert.True(document["isRetired"]!.GetValue<bool>());
        Assert.Equal(2, document["version"]!.GetValue<long>());

        Assert.Equal(HttpStatusCode.Conflict, (await Retire(client, id, 2)).StatusCode);
        calendar["version"] = 2; calendar["name"] = "Renamed";
        Assert.Equal(HttpStatusCode.Conflict, (await client.PutAsJsonAsync($"/api/calendars/{id}", calendar)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Retire(client, Guid.NewGuid().ToString(), 1)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/api/calendars/{id}/dates?from=2026-01-01&to=2026-01-31")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/api/calendars/{id}")).StatusCode);
    }

    [Fact]
    public async Task Retired_calendars_are_hidden_from_lists_unless_asked_for()
    {
        using var host = new CalendarHost(); using var client = host.CreateClient();
        var (root, kept) = await CreateCalendar(client);
        var retired = await Create(client, "calendars", Calendar(Id(root)));
        await Retire(client, Id(retired), 1);

        var visible = (await client.GetFromJsonAsync<JsonObject>("/api/calendars"))!;
        var all = (await client.GetFromJsonAsync<JsonObject>("/api/calendars?includeRetired=true"))!;

        Assert.Equal([Id(kept)], visible["items"]!.AsArray().Select(i => Id(i!.AsObject())));
        Assert.Equal(1, visible["total"]!.GetValue<int>());
        Assert.Equal(2, all["items"]!.AsArray().Count);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("/api/calendars?includeRetired=maybe")).StatusCode);
    }

    [Fact]
    public async Task Visible_calendar_changes_are_recorded_in_the_outbox_in_order()
    {
        using var host = new CalendarHost(); using var client = host.CreateClient();
        var (_, calendar) = await CreateCalendar(client);
        var id = Id(calendar);
        calendar["name"] = "Renamed";
        calendar = (await (await client.PutAsJsonAsync($"/api/calendars/{id}", calendar)).Content.ReadFromJsonAsync<JsonObject>())!;
        calendar["timeZone"] = "Australia/Sydney";
        calendar = (await (await client.PutAsJsonAsync($"/api/calendars/{id}", calendar)).Content.ReadFromJsonAsync<JsonObject>())!;
        calendar["isActive"] = false;
        calendar = (await (await client.PutAsJsonAsync($"/api/calendars/{id}", calendar)).Content.ReadFromJsonAsync<JsonObject>())!;
        await Retire(client, id, calendar["version"]!.GetValue<long>());
        await client.DeleteAsync($"/api/calendars/{id}?version=5");

        var facts = await Outbox(host);

        // Working years are published with them; WorkingYearPublishingTests covers those.
        facts = [.. facts.Where(f => f.Type != "calendar.workingYearChanged")];
        Assert.Equal(["calendar.created", "calendar.changed", "calendar.changed", "calendar.retired"], facts.Select(f => f.Type));
        Assert.Equal([1L, 2, 4, 5], facts.Select(f => Data(f)["version"]!.GetValue<long>()));
        Assert.Equal("Renamed", Data(facts[1])["name"]!.GetValue<string>());
        Assert.False(Data(facts[2])["isActive"]!.GetValue<bool>());
        Assert.All(facts, f => Assert.Equal(id, Data(f)["id"]!.GetValue<string>()));
    }

    [Fact]
    public async Task The_snapshot_serves_every_calendar_with_the_outbox_position()
    {
        using var host = new CalendarHost(); using var client = host.CreateClient();
        var empty = (await client.GetFromJsonAsync<JsonObject>("/api/snapshot"))!;
        var (root, kept) = await CreateCalendar(client);
        var retired = await Create(client, "calendars", Calendar(Id(root)));
        await Retire(client, Id(retired), 1);

        var snapshot = (await client.GetFromJsonAsync<JsonObject>("/api/snapshot"))!;

        Assert.Equal(0, empty["position"]!.GetValue<long>());
        Assert.Equal((await Outbox(host)).Max(f => f.Position), snapshot["position"]!.GetValue<long>());
        var calendars = snapshot["calendars"]!.AsArray().Select(c => c!.AsObject()).ToDictionary(c => Id(c));
        Assert.Equal([Id(kept), Id(retired)], calendars.Keys.Order(StringComparer.Ordinal).ToArray().Order(StringComparer.Ordinal));
        Assert.False(calendars[Id(kept)]["isRetired"]!.GetValue<bool>());
        Assert.True(calendars[Id(retired)]["isRetired"]!.GetValue<bool>());
        Assert.Equal(["id", "isActive", "isRetired", "name", "version"], calendars[Id(kept)].Select(p => p.Key).Order());
    }

    [Fact]
    public async Task The_Australian_sample_publishes_its_calendar_once()
    {
        using var host = new CalendarHost(); using var client = host.CreateClient();

        (await client.PostAsync("/api/samples/australian-holidays", null)).EnsureSuccessStatusCode();
        (await client.PostAsync("/api/samples/australian-holidays", null)).EnsureSuccessStatusCode();

        var facts = await Outbox(host);
        Assert.Equal(3, facts.Count(f => f.Type == "calendar.workingYearChanged"));
        var fact = Assert.Single(facts, f => f.Type != "calendar.workingYearChanged");
        Assert.Equal(("calendar.created", "Aussie"), (fact.Type, Data(fact)["name"]!.GetValue<string>()));
    }

    [Fact]
    public async Task The_manifest_declares_what_Calendar_publishes_and_its_snapshot()
    {
        using var host = new CalendarHost(); using var client = host.CreateClient();

        var manifest = (await client.GetFromJsonAsync<JsonObject>("/widget.json"))!;

        Assert.Equal(2, manifest["contractVersion"]!.GetValue<int>());
        Assert.Equal(["calendar.created", "calendar.changed", "calendar.retired", "calendar.workingYearChanged"], manifest["events"]!["publishes"]!.AsArray().Select(t => t!.GetValue<string>()));
        Assert.Empty(manifest["events"]!["consumes"]!.AsArray());
        Assert.Equal("/api/snapshot", manifest["events"]!["snapshot"]!.GetValue<string>());
        Assert.Empty(MyShell.WidgetContracts.WidgetContractValidation.ValidateManifest(MyShell.Calendars.CalendarDefinition.Manifest));
    }
}
