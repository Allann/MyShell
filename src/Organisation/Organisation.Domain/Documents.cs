using System.Collections.Immutable;

namespace MyShell.OrganisationDomain;

/// <summary>One version of a stored entity.</summary>
public sealed record VersionDocument<T>(DateOnly From, DateOnly To, T Details);

/// <summary>A stored entity: id, revision and its whole history.</summary>
public sealed record EntityDocument<TId, T>(TId Id, long Revision, IReadOnlyList<VersionDocument<T>> Versions);

public sealed record LinkDocument(UnitId Unit, LocationId Location, DateOnly From, DateOnly To);
public sealed record CalendarDocument(CalendarId Id, long Version, Name Name, bool IsRetired, bool IsActive = true);
public sealed record PersonDocument(PersonId Id, long Version, Name Name, DateOnly? Start, DateOnly? End, PersonStanding Standing = PersonStanding.Known);

/// <summary>Everything Organisation holds, in a plain form that storage adapters can persist and restore.</summary>
public sealed record StructureDocument(
    IReadOnlyList<EntityDocument<UnitId, UnitDetails>> Units,
    IReadOnlyList<EntityDocument<PositionId, PositionDetails>> Positions,
    IReadOnlyList<EntityDocument<LocationId, LocationDetails>> Locations,
    IReadOnlyList<LinkDocument> Links,
    IReadOnlyList<EntityDocument<PlacementId, PlacementDetails>> Placements,
    IReadOnlyList<CalendarDocument> Calendars,
    IReadOnlyList<PersonDocument> People,
    bool FedByPeople = false,
    IReadOnlyList<LoginLink>? Logins = null);

public sealed partial class Structure
{
    public StructureDocument ToDocument() => new(
        [.. units.Values.Select(ToDocument)],
        [.. positions.Values.Select(ToDocument)],
        [.. locations.Values.Select(ToDocument)],
        [.. state.Links.Select(l => new LinkDocument(l.Unit, l.Location, l.Period.From, l.Period.To))],
        [.. placements.Values.Select(ToDocument)],
        [.. state.Calendars.Values.Select(c => new CalendarDocument(c.Id, c.Version, c.Name, c.IsRetired, c.IsActive))],
        [.. state.People.Values.Select(p => new PersonDocument(p.Id, p.Version, p.Name, p.Start, p.End, p.Standing))],
        state.FedByPeople,
        [.. state.Logins.OrderBy(l => l.Key.Value, StringComparer.Ordinal).Select(l => new LoginLink(l.Key, l.Value))]);

    /// <summary>Restores a structure saved with <see cref="ToDocument"/>. Throws <see cref="InvalidDataException"/> when the document is malformed.</summary>
    public static Structure FromDocument(StructureDocument document) => new(new State(
        document.Units.ToImmutableDictionary(u => u.Id, FromDocument),
        document.Positions.ToImmutableDictionary(p => p.Id, FromDocument),
        document.Locations.ToImmutableDictionary(l => l.Id, FromDocument),
        [.. document.Links.Select(l => new UnitLocationLink(l.Unit, l.Location, Checked(l.From, l.To)))],
        document.Placements.ToImmutableDictionary(p => p.Id, FromDocument),
        document.Calendars.ToImmutableDictionary(c => c.Id, c => new CalendarReplica(c.Id, c.Version, c.Name, c.IsActive, c.IsRetired)),
        document.People.ToImmutableDictionary(p => p.Id, p => new PersonReplica(p.Id, p.Version, p.Name, p.Start, p.End, p.Standing)),
        (document.Logins ?? []).ToImmutableDictionary(l => l.Subject, l => l.Person),
        document.FedByPeople));

    private static EntityDocument<TId, T> ToDocument<TId, T>(Entity<TId, T> entity) =>
        new(entity.Id, entity.Revision.Value, [.. entity.Versions.OrderBy(v => v.Period.From).Select(v => new VersionDocument<T>(v.Period.From, v.Period.To, v.Details))]);

    private static Entity<TId, T> FromDocument<TId, T>(EntityDocument<TId, T> document)
    {
        var revision = Revision.Parse(document.Revision) ?? throw new InvalidDataException($"Entity {document.Id} has an invalid revision.");
        if (document.Versions.Count == 0) throw new InvalidDataException($"Entity {document.Id} has no versions.");
        return new(document.Id, revision, [.. document.Versions.Select(v => new Dated<T>(Checked(v.From, v.To), v.Details))]);
    }

    private static Period Checked(DateOnly from, DateOnly to) => from <= to ? new(from, to) : throw new InvalidDataException($"Period {from} to {to} ends before it starts.");
}

/// <summary>A fact as recorded in the outbox: its stream position, when it was recorded, and its JSON payload.</summary>
public sealed record PublishedFact(long Position, string Type, DateOnly Effective, DateTimeOffset Recorded, string Data);

/// <summary>
/// The snapshot consumers bootstrap from: the structure, every person's derived reporting-line, designation and work-calendar
/// timeline (shaped as the published facts; People slice 2, Leave slice 2a), and the outbox position they describe.
/// </summary>
public sealed record OrganisationSnapshot(StructureDocument Structure, IReadOnlyList<ReportingLineFact> ReportingLines, IReadOnlyList<DesignationFact> Designations, IReadOnlyList<WorkCalendarFact> WorkCalendars, long Position);

/// <summary>Durable storage for the structure, with every accepted change and its facts saved together.</summary>
public interface IOrganisationStore
{
    Task<Structure> ReadAsync(CancellationToken cancellationToken = default);

    /// <summary>Reads, applies <paramref name="change"/> and, when accepted, saves the result and its facts in one transaction.</summary>
    Task<Result<Structure>> ChangeAsync(Func<Structure, Result<Structure>> change, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<PublishedFact>> FactsAfterAsync(long position, int limit, CancellationToken cancellationToken = default);

    Task<OrganisationSnapshot> SnapshotAsync(CancellationToken cancellationToken = default);
}
