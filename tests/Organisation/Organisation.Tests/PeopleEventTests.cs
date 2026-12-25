using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using MyShell.EventDelivery;
using MyShell.Organisation;
using MyShell.OrganisationDomain;
using Xunit;

namespace Organisation.Tests;

/// <summary>People slice 2, Organisation follows People: names, departure, deletion and the authoritative snapshot (S2-4, S2-5, S2-6).</summary>
public class PeopleEventTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 9, 1, 0, 0, TimeSpan.Zero);
    private static readonly Guid Ann = Guid.CreateVersion7(), Bob = Guid.CreateVersion7();

    private static EventConsumer People(OrganisationHost host) => host.Services.GetRequiredService<OrganisationEvents>().People;

    /// <summary>People's published profile, as its <c>person.*</c> events and snapshot carry it.</summary>
    private static object Profile(Guid id, long version, string displayName, string start = "2026-01-01", string? end = null, bool deleted = false) => new
    {
        id, version, displayName, preferredName = (string?)null, workEmail = (string?)null, workPhone = (string?)null,
        employeeNumber = "E" + version, employmentType = "permanent", status = "active", start, end, deleted,
    };

    private static CloudEvent Event(string type, long sequence, object data) =>
        new(Guid.CreateVersion7(), "people", type, At, sequence, JsonSerializer.SerializeToElement(data));

    private static async Task<JsonObject> PersonOf(HttpClient client, Guid id) =>
        (await client.GetFromJsonAsync<JsonArray>("/api/people"))!.Single(p => p!["id"]!.GetValue<Guid>() == id)!.AsObject();

    private static (string Name, string Standing, string? End) Shown(JsonObject person) =>
        (person["name"]!.GetValue<string>(), person["standing"]!.GetValue<string>(), person["end"]?.GetValue<string>());

    private static async Task<JsonObject> Created(HttpClient client, string path, object body)
    {
        var response = await client.PostAsJsonAsync(path, body);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<JsonObject>())!;
    }

    private static string Id(JsonObject created) => created["id"]!.GetValue<string>();

    /// <summary>A unit with one position at one site, ready for placements.</summary>
    private static async Task<(string Position, string Site)> Structure(HttpClient client)
    {
        var unit = await Created(client, "/api/units", new { code = "OPS", name = "Operations", type = "department", effectiveFrom = "2026-01-01" });
        var position = await Created(client, "/api/positions", new { code = "OFF", title = "Officer", fte = 1.0, unit = Id(unit), isHead = false, effectiveFrom = "2026-01-01" });
        var site = await Created(client, "/api/locations", new { code = "BNE", name = "Brisbane", type = "site", timeZone = "Australia/Brisbane", effectiveFrom = "2026-01-01" });
        Assert.Equal(HttpStatusCode.Created, (await client.PostAsJsonAsync("/api/unit-locations", new { unit = Id(unit), location = Id(site), from = "2026-01-01" })).StatusCode);
        return (Id(position), Id(site));
    }

    private static Task<HttpResponseMessage> Place(HttpClient client, Guid person, (string Position, string Site) at, string start = "2026-02-01") =>
        client.PostAsJsonAsync("/api/placements", new { person, position = at.Position, location = at.Site, fte = 1.0, type = "substantive", isPrimary = true, start });

    [Fact]
    public async Task People_events_keep_the_copy_in_step_and_a_departure_ends_the_persons_placements()
    {
        using var host = new OrganisationHost();
        using var client = host.CreateClient();
        var consumer = People(host);
        var at = await Structure(client);

        var registered = Event("person.registered", 1, Profile(Ann, 1, "Ann Lee"));
        Assert.True(await consumer.ApplyAsync(registered, CancellationToken.None));
        Assert.False(await consumer.ApplyAsync(registered, CancellationToken.None));
        Assert.True(await consumer.ApplyAsync(Event("person.profileChanged", 2, Profile(Ann, 2, "Ann Leigh")), CancellationToken.None));
        Assert.Equal(("Ann Leigh", "known", null), Shown(await PersonOf(client, Ann)));
        Assert.Equal(HttpStatusCode.Created, (await Place(client, Ann, at)).StatusCode);

        var departed = JsonSerializer.SerializeToNode(Profile(Ann, 3, "Ann Leigh", end: "2026-06-30"))!.AsObject();
        departed["lastDay"] = "2026-06-30";
        Assert.True(await consumer.ApplyAsync(Event("person.departed", 3, departed), CancellationToken.None));

        Assert.Equal(("Ann Leigh", "known", "2026-06-30"), Shown(await PersonOf(client, Ann)));
        var placement = Assert.Single((await client.GetFromJsonAsync<JsonArray>("/api/placements?asAt=2026-03-01"))!)!;
        Assert.Equal("2026-06-30", placement["end"]!.GetValue<string>());
        Assert.Empty((await client.GetFromJsonAsync<JsonArray>("/api/placements?asAt=2026-07-01"))!);
    }

    [Fact]
    public async Task A_deleted_person_keeps_their_placements_marked_deleted_and_cannot_be_placed_again()
    {
        using var host = new OrganisationHost();
        using var client = host.CreateClient();
        var consumer = People(host);
        var at = await Structure(client);
        await consumer.ApplyAsync(Event("person.registered", 1, Profile(Ann, 1, "Ann Lee")), CancellationToken.None);
        Assert.Equal(HttpStatusCode.Created, (await Place(client, Ann, at)).StatusCode);

        Assert.True(await consumer.ApplyAsync(Event("person.deleted", 2, Profile(Ann, 2, "Ann Lee", deleted: true)), CancellationToken.None));

        Assert.Equal(("Ann Lee (deleted)", "deleted", null), Shown(await PersonOf(client, Ann)));
        Assert.Single((await client.GetFromJsonAsync<JsonArray>("/api/placements?asAt=2026-12-01"))!);
        Assert.Equal(HttpStatusCode.BadRequest, (await Place(client, Ann, at, start: "2026-03-01")).StatusCode);
    }

    [Fact]
    public async Task Peoples_paged_snapshot_is_authoritative_and_a_placed_person_it_lacks_is_kept_as_unknown_to_People()
    {
        using var host = new OrganisationHost();
        using var client = host.CreateClient();
        var gone = PersonId.New();
        await host.Replicate(s => s.KnowPerson(gone, 1, Name.Parse("Gone Person")!.Value, new DateOnly(2026, 1, 1), null)
            .KnowPerson(PersonId.New(), 1, Name.Parse("Unplaced Person")!.Value, new DateOnly(2026, 1, 1), null));
        var at = await Structure(client);
        Assert.Equal(HttpStatusCode.Created, (await Place(client, gone.Value, at)).StatusCode);
        var consumer = People(host);

        await consumer.ApplySnapshotAsync([
            JsonSerializer.SerializeToUtf8Bytes(new { position = 7, page = 1, size = 1, total = 2, profiles = new[] { Profile(Ann, 4, "Ann Lee") } }),
            JsonSerializer.SerializeToUtf8Bytes(new { position = 8, page = 2, size = 1, total = 2, profiles = new[] { Profile(Bob, 2, "Bob Roy") } }),
        ], CancellationToken.None);

        var people = (await client.GetFromJsonAsync<JsonArray>("/api/people"))!.Select(p => Shown(p!.AsObject())).ToArray();
        Assert.Equal([("Ann Lee", "known", null), ("Bob Roy", "known", null), ("Gone Person (unknown to People)", "unknownToPeople", null)], people);
        Assert.Equal(7, await consumer.PositionAsync(CancellationToken.None));
        Assert.False(await consumer.ApplyAsync(Event("person.profileChanged", 7, Profile(Ann, 3, "Stale")), CancellationToken.None));
    }

    [Fact]
    public async Task The_snapshot_carries_every_persons_work_calendar_shaped_as_the_published_fact()
    {
        using var host = new OrganisationHost();
        using var client = host.CreateClient();
        var calendar = CalendarId.New();
        await host.Replicate(s => s.KnowCalendar(calendar, 1, Name.Parse("Queensland")!.Value).KnowPerson(new PersonId(Ann), 1, Name.Parse("Ann Lee")!.Value, new DateOnly(2026, 1, 1), null));
        var at = await Structure(client);
        var office = Id(await Created(client, "/api/locations", new { code = "TSV", name = "Townsville", type = "site", timeZone = "Australia/Brisbane", calendar = calendar.Value, effectiveFrom = "2026-01-01" }));
        var unit = (await client.GetFromJsonAsync<JsonArray>("/api/units?asAt=2026-01-01"))!.Single()!.AsObject();
        Assert.Equal(HttpStatusCode.Created, (await client.PostAsJsonAsync("/api/unit-locations", new { unit = Id(unit), location = office, from = "2026-01-01" })).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await Place(client, Ann, (at.Position, office))).StatusCode);

        var snapshot = (await client.GetFromJsonAsync<JsonObject>("/api/snapshot"))!;

        var published = (await client.GetFromJsonAsync<JsonArray>("/api/facts?after=0&limit=500"))!.Single(f => f!["type"]!.GetValue<string>() == "workCalendar.changed")!["data"]!;
        var held = Assert.Single(snapshot["workCalendars"]!.AsArray())!;
        Assert.Equal(published.ToJsonString(), held.ToJsonString());
        Assert.Equal(calendar.Value, held["calendar"]!.GetValue<Guid>());
    }

    [Fact]
    public async Task An_event_type_People_adds_later_is_recorded_and_otherwise_ignored()
    {
        using var host = new OrganisationHost();
        var later = Event("person.photographed", 1, new { });

        Assert.True(await People(host).ApplyAsync(later, CancellationToken.None));
        Assert.False(await People(host).ApplyAsync(later, CancellationToken.None));
    }

    [Fact]
    public async Task Once_fed_by_People_the_sample_adds_no_people_and_reports_how_many_placements_it_skipped()
    {
        using var host = new OrganisationHost();
        using var client = host.CreateClient();
        await People(host).ApplySnapshotAsync(JsonSerializer.SerializeToUtf8Bytes(new { position = 1, profiles = new[] { Profile(Ann, 1, "Ann Lee") } }), CancellationToken.None);

        var loaded = (await (await client.PostAsync("/api/sample", null)).Content.ReadFromJsonAsync<JsonObject>())!;

        Assert.Equal(1, loaded["people"]!.GetValue<int>());
        Assert.True(loaded["skipped"]!.GetValue<int>() > 0);
        Assert.Equal(["Ann Lee"], (await client.GetFromJsonAsync<JsonArray>("/api/people"))!.Select(p => p!["name"]!.GetValue<string>()));
    }
}
