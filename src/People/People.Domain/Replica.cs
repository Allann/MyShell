using System.Collections.Immutable;

namespace MyShell.PeopleDomain;

/// <summary>From <paramref name="Effective"/> onwards, until a later entry, the value is <paramref name="Value"/>.</summary>
public sealed record Dated<T>(DateOnly Effective, T Value);

/// <summary>
/// People's copy of the Organisation facts it needs (see the People agreement's "Consumes"): each person's current
/// managers from <c>reportingLine.changed</c>, and who holds a designation such as HR from <c>designation.changed</c>.
/// Each fact applies from its effective date until a later fact for the same person replaces it. <paramref name="Fed"/> is
/// true once the replica was bootstrapped from Organisation's snapshot: from then on only Organisation writes to it.
/// </summary>
internal sealed record OrganisationReplica(
    ImmutableDictionary<PersonId, ImmutableList<Dated<ImmutableList<PersonId>>>> ReportingLines,
    ImmutableDictionary<(PersonId Person, Designation Designation), ImmutableList<Dated<bool>>> Designations,
    bool Fed = false)
{
    public static OrganisationReplica Empty { get; } = new(
        ImmutableDictionary<PersonId, ImmutableList<Dated<ImmutableList<PersonId>>>>.Empty,
        ImmutableDictionary<(PersonId, Designation), ImmutableList<Dated<bool>>>.Empty);

    /// <summary>The replica Organisation's snapshot describes, replacing whatever was held before (People slice 2, S2-2).</summary>
    public static OrganisationReplica From(IEnumerable<ReportingLineEntry> reportingLines, IEnumerable<DesignationEntry> designations)
    {
        var replica = Empty with { Fed = true };
        foreach (var line in reportingLines) replica = replica.KnowReportingLine(line.Person, line.Effective, line.Managers);
        foreach (var held in designations) replica = replica.KnowDesignation(held.Person, held.Designation, held.Effective, held.Held);
        return replica;
    }

    public OrganisationReplica KnowReportingLine(PersonId person, DateOnly effective, IEnumerable<PersonId> managers) =>
        this with { ReportingLines = ReportingLines.SetItem(person, Set(ReportingLines.GetValueOrDefault(person), effective, managers.Distinct().ToImmutableList())) };

    public OrganisationReplica KnowDesignation(PersonId person, Designation designation, DateOnly effective, bool held) =>
        this with { Designations = Designations.SetItem((person, designation), Set(Designations.GetValueOrDefault((person, designation)), effective, held)) };

    /// <summary>True when Organisation publishes <paramref name="manager"/> among <paramref name="person"/>'s managers on the date, including acting managers and job-sharers.</summary>
    public bool Manages(PersonId manager, PersonId person, DateOnly date) =>
        ReportingLines.TryGetValue(person, out var line) && (At(line, date) ?? []).Contains(manager);

    public bool Holds(PersonId person, Designation designation, DateOnly date) =>
        Designations.TryGetValue((person, designation), out var timeline) && At(timeline, date);

    public bool AnyoneHolds(Designation designation, DateOnly date) =>
        Designations.Any(d => d.Key.Designation == designation && At(d.Value, date));

    /// <summary>Records a value from a date, replacing any value recorded from the same date.</summary>
    private static ImmutableList<Dated<T>> Set<T>(ImmutableList<Dated<T>>? timeline, DateOnly effective, T value) =>
        (timeline ?? []).RemoveAll(d => d.Effective == effective).Add(new(effective, value)).Sort((a, b) => a.Effective.CompareTo(b.Effective));

    private static T? At<T>(ImmutableList<Dated<T>> timeline, DateOnly date) =>
        timeline.LastOrDefault(d => d.Effective <= date) is { } entry ? entry.Value : default;
}

public sealed partial class PeopleDirectory
{
    /// <summary>Applies Organisation's <c>reportingLine.changed</c>: from <paramref name="effective"/>, <paramref name="person"/> is managed by <paramref name="managers"/>.</summary>
    public PeopleDirectory KnowReportingLine(PersonId person, DateOnly effective, IEnumerable<PersonId> managers) =>
        new(state with { Organisation = state.Organisation.KnowReportingLine(person, effective, managers) });

    /// <summary>Applies Organisation's <c>designation.changed</c>: from <paramref name="effective"/>, whether <paramref name="person"/> holds <paramref name="designation"/>.</summary>
    public PeopleDirectory KnowDesignation(PersonId person, Designation designation, DateOnly effective, bool held) =>
        new(state with { Organisation = state.Organisation.KnowDesignation(person, designation, effective, held) });
}

/// <summary>One entry of Organisation's reporting-line timeline: from <paramref name="Effective"/>, <paramref name="Person"/> is managed by <paramref name="Managers"/>.</summary>
public sealed record ReportingLineEntry(PersonId Person, DateOnly Effective, IReadOnlyList<PersonId> Managers);

/// <summary>One entry of Organisation's designation timeline: from <paramref name="Effective"/>, whether <paramref name="Person"/> holds <paramref name="Designation"/>.</summary>
public sealed record DesignationEntry(PersonId Person, Designation Designation, DateOnly Effective, bool Held);

public sealed partial class PeopleDirectory
{
    /// <summary>True once Organisation's snapshot has been applied: the sample then leaves the replica to Organisation.</summary>
    public bool FedByOrganisation => state.Organisation.Fed;

    /// <summary>Applies Organisation's snapshot timelines, which are authoritative: the replica becomes exactly them.</summary>
    public PeopleDirectory BootstrapOrganisation(IEnumerable<ReportingLineEntry> reportingLines, IEnumerable<DesignationEntry> designations) =>
        new(state with { Organisation = OrganisationReplica.From(reportingLines, designations) });
}
