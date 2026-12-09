using System.Text.Json;
using Microsoft.Data.Sqlite;
using MyShell.EventDelivery;
using MyShell.OrganisationDomain;
using MyShell.OrganisationInfrastructure;

namespace MyShell.Organisation;

/// <summary>
/// What Organisation consumes: Calendar's calendar events, which keep its calendar copy in step, after bootstrapping the
/// copy once from Calendar's snapshot. Each is applied in the consumer's transaction, with the facts it causes.
/// </summary>
public sealed class OrganisationEvents
{
    public const string CalendarSource = "calendars";
    private readonly SqliteOrganisationStore store;

    public OrganisationEvents(string databasePath, TimeProvider clock)
    {
        store = new SqliteOrganisationStore(databasePath, clock);
        Calendars = new EventConsumer(CalendarSource, OrganisationDefinition.Manifest.Id, () => SqliteOrganisationStore.Connect(databasePath), ApplyCalendarAsync)
        {
            Bootstrap = BootstrapCalendarsAsync,
        };
    }

    public EventConsumer Calendars { get; }

    private async Task ApplyCalendarAsync(SqliteConnection connection, SqliteTransaction transaction, CloudEvent received, CancellationToken ct)
    {
        bool? retired = received.Type switch { "calendar.created" or "calendar.changed" => false, "calendar.retired" => true, _ => null };
        // A type Calendar adds later is recorded as seen and otherwise ignored.
        if (retired is not { } isRetired) return;
        var copy = Copy(received.Data, isRetired);
        await store.ChangeWithinAsync(connection, transaction, s => s.ApplyCalendar(copy), ct).ConfigureAwait(false);
    }

    private async Task BootstrapCalendarsAsync(SqliteConnection connection, SqliteTransaction transaction, JsonElement snapshot, CancellationToken ct)
    {
        var copies = snapshot.GetProperty("calendars").EnumerateArray().Select(c => Copy(c, c.GetProperty("isRetired").GetBoolean())).ToList();
        await store.ChangeWithinAsync(connection, transaction, s => s.BootstrapCalendars(copies), ct).ConfigureAwait(false);
    }

    /// <summary>Calendar's published state of one calendar: id, name, active state and version.</summary>
    private static CalendarCopy Copy(JsonElement data, bool isRetired) => new(
        new CalendarId(data.GetProperty("id").GetGuid()),
        data.GetProperty("version").GetInt64(),
        Name.Parse(data.GetProperty("name").GetString()) ?? throw new FormatException("A calendar's name is not a valid name."),
        data.GetProperty("isActive").GetBoolean(),
        isRetired);
}
