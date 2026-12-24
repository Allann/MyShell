using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using MyShell.EventDelivery;
using MyShell.Organisation;
using MyShell.OrganisationDomain;
using MyShell.WidgetContracts;
using Xunit;

namespace Organisation.Tests;

/// <summary>Event delivery, Organisation changes: the calendar copy fed by Calendar's events and snapshot (AC-1, AC-2, AC-9, AC-12, AC-13).</summary>
public class EventTests
{
    private static readonly Guid Aussie = Guid.CreateVersion7(), France = Guid.CreateVersion7();
    private static readonly DateTimeOffset At = new(2026, 12, 9, 1, 0, 0, TimeSpan.Zero);

    private static EventConsumer Calendars(OrganisationHost host) => host.Services.GetRequiredService<OrganisationEvents>().Calendars;

    private static CloudEvent Event(string type, long sequence, Guid id, string name, long version, bool isActive = true) =>
        new(Guid.CreateVersion7(), "calendars", type, At, sequence, JsonSerializer.SerializeToElement(new { id, name, isActive, version }));

    private static async Task<JsonObject> CalendarOf(HttpClient client, Guid id) =>
        (await client.GetFromJsonAsync<JsonArray>("/api/calendars"))!.Single(c => c!["id"]!.GetValue<Guid>() == id)!.AsObject();

    private static (string Name, bool IsActive, bool IsRetired) Shown(JsonObject calendar) =>
        (calendar["name"]!.GetValue<string>(), calendar["isActive"]!.GetValue<bool>(), calendar["isRetired"]!.GetValue<bool>());

    [Fact]
    public async Task Calendar_events_keep_the_copy_in_step_once_each_however_often_they_arrive()
    {
        using var host = new OrganisationHost();
        using var client = host.CreateClient();
        var consumer = Calendars(host);

        Assert.True(await consumer.ApplyAsync(Event("calendar.created", 1, Aussie, "Aussie", 1), CancellationToken.None));
        Assert.Equal(("Aussie", true, false), Shown(await CalendarOf(client, Aussie)));

        var deactivated = Event("calendar.changed", 2, Aussie, "Aussie holidays", 2, isActive: false);
        Assert.True(await consumer.ApplyAsync(deactivated, CancellationToken.None));
        Assert.False(await consumer.ApplyAsync(deactivated, CancellationToken.None));
        Assert.Equal(("Aussie holidays", false, false), Shown(await CalendarOf(client, Aussie)));

        Assert.True(await consumer.ApplyAsync(Event("calendar.retired", 3, Aussie, "Aussie holidays", 3, isActive: false), CancellationToken.None));
        Assert.Equal(("Aussie holidays", false, true), Shown(await CalendarOf(client, Aussie)));
    }

    [Fact]
    public async Task Bootstrapping_makes_the_copy_Calendars_snapshot_and_skips_the_events_it_already_covers()
    {
        using var host = new OrganisationHost();
        using var client = host.CreateClient();
        var gone = CalendarId.New();
        await host.Replicate(s => s.KnowCalendar(gone, 1, Name.Parse("Gone")!.Value));
        var site = (await (await client.PostAsJsonAsync("/api/locations", new { code = "BNE", name = "Brisbane", type = "site", calendar = gone.Value, effectiveFrom = "2026-01-01" }))
            .Content.ReadFromJsonAsync<JsonObject>())!;
        var consumer = Calendars(host);

        await consumer.ApplySnapshotAsync(JsonSerializer.SerializeToUtf8Bytes(new
        {
            position = 5,
            calendars = new object[]
            {
                new { id = Aussie, name = "Aussie", isActive = true, isRetired = false, version = 5 },
                new { id = France, name = "France", isActive = false, isRetired = false, version = 2 },
            },
        }), CancellationToken.None);

        Assert.Equal(("Aussie", true, false), Shown(await CalendarOf(client, Aussie)));
        Assert.Equal(("France", false, false), Shown(await CalendarOf(client, France)));
        Assert.Equal(("Gone", true, true), Shown(await CalendarOf(client, gone.Value)));
        var location = (await client.GetFromJsonAsync<JsonArray>("/api/locations?asAt=2026-01-01"))!.Single(l => l!["id"]!.GetValue<string>() == site["id"]!.GetValue<string>())!;
        Assert.True(location["needsAttention"]!.GetValue<bool>());

        Assert.False(await consumer.ApplyAsync(Event("calendar.changed", 5, Aussie, "Stale", 4), CancellationToken.None));
        Assert.True(await consumer.ApplyAsync(Event("calendar.changed", 6, Aussie, "Aussie renamed", 6), CancellationToken.None));
        Assert.Equal("Aussie renamed", Shown(await CalendarOf(client, Aussie)).Name);
    }

    [Fact]
    public async Task Without_a_broker_Organisation_runs_standalone_and_reports_events_disconnected()
    {
        using var host = new OrganisationHost();
        using var client = host.CreateClient();
        var health = (await client.GetFromJsonAsync<JsonObject>("/health"))!;
        Assert.Equal("disconnected", health["events"]!.GetValue<string>());
    }

    [Fact]
    public async Task The_version_2_manifest_declares_what_Organisation_publishes_and_consumes()
    {
        using var host = new OrganisationHost();
        using var client = host.CreateClient();
        var manifest = (await client.GetFromJsonAsync<JsonObject>("/widget.json"))!;

        Assert.Equal(2, manifest["contractVersion"]!.GetValue<int>());
        var publishes = manifest["events"]!["publishes"]!.AsArray().Select(t => t!.GetValue<string>()).ToArray();
        Assert.Equal([
            "orgUnit.created", "orgUnit.changed", "orgUnit.moved", "orgUnit.closed",
            "position.created", "position.changed", "position.closed",
            "location.created", "location.changed", "location.moved", "location.closed",
            "placement.started", "placement.changed", "placement.ended",
            "unitLocation.added", "unitLocation.removed",
            "reportingLine.changed", "workCalendar.changed", "designation.changed",
        ], publishes);
        var consumes = manifest["events"]!["consumes"]!.AsArray()
            .Select(c => (c!["from"]!.GetValue<string>(), string.Join(",", c["types"]!.AsArray().Select(t => t!.GetValue<string>())))).ToArray();
        Assert.Equal([("calendars", "calendar.*"), ("people", "person.*,login.*")], consumes);
        Assert.Equal("/api/snapshot", manifest["events"]!["snapshot"]!.GetValue<string>());
        Assert.Empty(WidgetContractValidation.ValidateManifest(OrganisationDefinition.Manifest));
    }
}
