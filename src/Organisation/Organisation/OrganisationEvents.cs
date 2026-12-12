using System.Globalization;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using MyShell.EventDelivery;
using MyShell.OrganisationDomain;
using MyShell.OrganisationInfrastructure;

namespace MyShell.Organisation;

/// <summary>
/// What Organisation consumes: Calendar's calendar events, which keep its calendar copy in step, and People's person events,
/// which keep its person copy in step (People slice 2); each copy is bootstrapped once from its source's snapshot. Each event
/// is applied in the consumer's transaction, with the facts it causes.
/// </summary>
public sealed class OrganisationEvents
{
    public const string CalendarSource = "calendars";
    public const string PeopleSource = "people";
    private readonly SqliteOrganisationStore store;

    public OrganisationEvents(string databasePath, TimeProvider clock)
    {
        store = new SqliteOrganisationStore(databasePath, clock);
        Calendars = new EventConsumer(CalendarSource, OrganisationDefinition.Manifest.Id, () => SqliteOrganisationStore.Connect(databasePath), ApplyCalendarAsync)
        {
            Bootstrap = BootstrapCalendarsAsync,
        };
        People = new EventConsumer(PeopleSource, OrganisationDefinition.Manifest.Id, () => SqliteOrganisationStore.Connect(databasePath), ApplyPersonAsync)
        {
            Bootstrap = BootstrapPeopleAsync,
        };
    }

    public EventConsumer Calendars { get; }

    public EventConsumer People { get; }

    private async Task ApplyCalendarAsync(SqliteConnection connection, SqliteTransaction transaction, CloudEvent received, CancellationToken ct)
    {
        bool? retired = received.Type switch { "calendar.created" or "calendar.changed" => false, "calendar.retired" => true, _ => null };
        // A type Calendar adds later is recorded as seen and otherwise ignored.
        if (retired is not { } isRetired) return;
        var copy = Copy(received.Data, isRetired);
        await store.ChangeWithinAsync(connection, transaction, s => s.ApplyCalendar(copy), ct).ConfigureAwait(false);
    }

    private async Task BootstrapCalendarsAsync(SqliteConnection connection, SqliteTransaction transaction, IReadOnlyList<JsonElement> pages, CancellationToken ct)
    {
        var copies = pages.SelectMany(page => page.GetProperty("calendars").EnumerateArray()).Select(c => Copy(c, c.GetProperty("isRetired").GetBoolean())).ToList();
        await store.ChangeWithinAsync(connection, transaction, s => s.BootstrapCalendars(copies), ct).ConfigureAwait(false);
    }

    /// <summary>
    /// A person's profile and employment dates update the copy; a departure ends their placements (AC-8); a deletion hides
    /// them from new placements and keeps the rest (S2-4).
    /// </summary>
    private async Task ApplyPersonAsync(SqliteConnection connection, SqliteTransaction transaction, CloudEvent received, CancellationToken ct)
    {
        Func<Structure, Structure>? change = received.Type switch
        {
            "person.registered" or "person.profileChanged" or "person.employmentChanged" => s => Know(s, Person(received.Data)),
            "person.departed" => s => s.PersonDeparted(Person(received.Data).Id, Person(received.Data).Version, Date(received.Data.GetProperty("lastDay"))!.Value),
            "person.deleted" => s => s.PersonDeleted(Person(received.Data).Id, Person(received.Data).Version),
            // A type People adds later is recorded as seen and otherwise ignored.
            _ => null,
        };
        if (change is null) return;
        await store.ChangeWithinAsync(connection, transaction, change, ct).ConfigureAwait(false);
    }

    /// <summary>People's snapshot is authoritative for the person copy (S2-5).</summary>
    private async Task BootstrapPeopleAsync(SqliteConnection connection, SqliteTransaction transaction, IReadOnlyList<JsonElement> pages, CancellationToken ct)
    {
        var copies = pages.SelectMany(page => page.GetProperty("profiles").EnumerateArray()).Select(Person).ToList();
        await store.ChangeWithinAsync(connection, transaction, s => s.BootstrapPeople(copies), ct).ConfigureAwait(false);
    }

    private static Structure Know(Structure s, PersonCopy person) => s.KnowPerson(person.Id, person.Version, person.Name, person.Start, person.End);

    /// <summary>People's published profile: the parts Organisation keeps.</summary>
    private static PersonCopy Person(JsonElement data) => new(
        new PersonId(data.GetProperty("id").GetGuid()),
        data.GetProperty("version").GetInt64(),
        Name.Parse(data.GetProperty("displayName").GetString()) ?? throw new FormatException("A person's display name is not a valid name."),
        data.TryGetProperty("start", out var start) ? Date(start) : null,
        data.TryGetProperty("end", out var end) ? Date(end) : null,
        data.TryGetProperty("deleted", out var deleted) && deleted.GetBoolean());

    private static DateOnly? Date(JsonElement value) =>
        value.ValueKind == JsonValueKind.Null ? null : DateOnly.ParseExact(value.GetString()!, "yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>Calendar's published state of one calendar: id, name, active state and version.</summary>
    private static CalendarCopy Copy(JsonElement data, bool isRetired) => new(
        new CalendarId(data.GetProperty("id").GetGuid()),
        data.GetProperty("version").GetInt64(),
        Name.Parse(data.GetProperty("name").GetString()) ?? throw new FormatException("A calendar's name is not a valid name."),
        data.GetProperty("isActive").GetBoolean(),
        isRetired);
}
