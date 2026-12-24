using System.Collections.Immutable;

namespace MyShell.PeopleDomain;

public sealed record PersonDocument(PersonId Id, long Revision, EmployeeNumber EmployeeNumber, PersonDetails Details,
    IReadOnlyList<EmploymentPeriod> Periods, LoginSubject? Login, bool Deleted);
public sealed record NumberDocument(string Number, PersonId Person);
public sealed record ReportingLineDocument(PersonId Person, DateOnly Effective, IReadOnlyList<PersonId> Managers);
public sealed record DesignationDocument(PersonId Person, Designation Designation, DateOnly Effective, bool Held);

/// <summary>Everything People holds, in a plain form that storage adapters can persist and restore.</summary>
public sealed record DirectoryDocument(
    IReadOnlyList<PersonDocument> People,
    IReadOnlyList<RequestView> Requests,
    long LastSequence,
    IReadOnlyList<NumberDocument> Numbers,
    EmployeeNumbering Numbering,
    IReadOnlyList<ReportingLineDocument> ReportingLines,
    IReadOnlyList<DesignationDocument> Designations,
    bool FedByOrganisation = false,
    IReadOnlyList<SeenLogin>? Logins = null);

public sealed partial class PeopleDirectory
{
    public DirectoryDocument ToDocument() => new(
        [.. people.Values.OrderBy(p => p.Id.Value).Select(p => new PersonDocument(p.Id, p.Revision.Value, p.EmployeeNumber, p.Details, p.Periods, p.Login, p.Deleted))],
        [.. state.Requests.Values.OrderBy(r => r.Id.Value)],
        state.LastSequence,
        [.. state.Numbers.OrderBy(n => n.Key, StringComparer.Ordinal).Select(n => new NumberDocument(n.Key, n.Value))],
        state.Numbering,
        [.. state.Organisation.ReportingLines.SelectMany(l => l.Value.Select(d => new ReportingLineDocument(l.Key, d.Effective, d.Value)))],
        [.. state.Organisation.Designations.SelectMany(h => h.Value.Select(d => new DesignationDocument(h.Key.Person, h.Key.Designation, d.Effective, d.Value)))],
        state.Organisation.Fed,
        [.. state.Logins.Values.OrderBy(l => l.Subject.Value, StringComparer.Ordinal)]);

    /// <summary>Restores a directory saved with <see cref="ToDocument"/>. Throws <see cref="InvalidDataException"/> when the document is malformed.</summary>
    public static PeopleDirectory FromDocument(DirectoryDocument document)
    {
        var restored = new PeopleDirectory(new State(
            document.People.ToImmutableDictionary(p => p.Id, p => new Person(p.Id,
                Revision.Parse(p.Revision) ?? throw new InvalidDataException($"Person {p.Id} has an invalid revision."),
                p.EmployeeNumber, p.Details,
                p.Periods.Count > 0 ? [.. p.Periods] : throw new InvalidDataException($"Person {p.Id} has no employment period."),
                p.Login, p.Deleted)),
            document.Requests.ToImmutableDictionary(r => r.Id),
            document.LastSequence,
            document.Numbers.ToImmutableDictionary(n => n.Number, n => n.Person),
            document.Numbering,
            OrganisationReplica.Empty with { Fed = document.FedByOrganisation },
            (document.Logins ?? []).ToImmutableDictionary(l => l.Subject)));
        foreach (var line in document.ReportingLines) restored = restored.KnowReportingLine(line.Person, line.Effective, line.Managers);
        foreach (var held in document.Designations) restored = restored.KnowDesignation(held.Person, held.Designation, held.Effective, held.Held);
        return restored;
    }

    /// <summary>Every person's published profile, deleted people included as tombstones, ordered by id: what the snapshot exports (AC-6).</summary>
    public IReadOnlyList<PublishedProfile> PublishedProfiles(DateOnly today) =>
        [.. people.Values.OrderBy(p => p.Id.Value).Select(p => Published(p, today))];
}

/// <summary>A published fact as recorded in the outbox: its stream position, when it was recorded, and its JSON payload.</summary>
public sealed record OutboxFact(long Position, string Type, DateTimeOffset Recorded, string Data);

/// <summary>One page of published profiles with the login links of the people on it, and the stream position to follow facts from (AC-6).</summary>
/// <remarks>
/// Each page reflects the moment it was read. A consumer follows facts after the <em>first</em> page's position; facts it then
/// sees for profiles a later page already carried have versions it already holds, and are ignored. Login facts have no version:
/// applying them all again, in order, ends at the same links.
/// </remarks>
public sealed record PeopleSnapshot(IReadOnlyList<PublishedProfile> Profiles, IReadOnlyList<LoginLink> Logins, long Position, int Page, int Size, int Total);

/// <summary>Durable storage for the directory, with every accepted change and its facts saved together.</summary>
public interface IPeopleStore
{
    Task<PeopleDirectory> ReadAsync(CancellationToken cancellationToken = default);

    /// <summary>Reads, applies <paramref name="change"/> and, when accepted, saves the result and its facts in one transaction.</summary>
    Task<Result<PeopleDirectory>> ChangeAsync(Func<PeopleDirectory, Result<PeopleDirectory>> change, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<OutboxFact>> FactsAfterAsync(long position, int limit, CancellationToken cancellationToken = default);

    Task<PeopleSnapshot> SnapshotAsync(int page, int size, CancellationToken cancellationToken = default);
}
