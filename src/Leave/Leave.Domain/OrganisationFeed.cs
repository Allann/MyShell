using System.Collections.Immutable;

namespace MyShell.LeaveDomain;

/// <summary>What Leave keeps of one version of an Organisation placement.</summary>
public sealed record PlacementDetails(PersonId Person, PositionId Position, decimal Fte, bool IsSubstantive);

/// <summary>From <paramref name="Effective"/>, what <paramref name="Id"/> is; null once it has closed or ended.</summary>
public sealed record Following<TId, T>(TId Id, DateOnly Effective, T? Value) where T : class;

/// <summary>The unit a position belongs to.</summary>
public sealed record PositionUnit(UnitId Unit);

/// <summary>Organisation's snapshot as Leave needs it, each part a dated timeline.</summary>
public sealed record OrganisationCopy(
    IReadOnlyList<Following<UnitId, string>> Units,
    IReadOnlyList<Following<PositionId, PositionUnit>> Positions,
    IReadOnlyList<Following<PlacementId, PlacementDetails>> Placements,
    IReadOnlyList<ReportingLineDocument> ReportingLines,
    IReadOnlyList<DesignationDocument> Designations,
    IReadOnlyList<WorkCalendarDocument> WorkCalendars);

/// <summary>Organisation's units, positions and placements as Leave follows them, each a dated timeline.</summary>
internal sealed record OrganisationReplica(
    ImmutableDictionary<UnitId, ImmutableList<Dated<string?>>> Units,
    ImmutableDictionary<PositionId, ImmutableList<Dated<PositionUnit?>>> Positions,
    ImmutableDictionary<PlacementId, ImmutableList<Dated<PlacementDetails?>>> Placements)
{
    public static OrganisationReplica Empty { get; } = new([], [], []);

    /// <summary>Records a value from a date; a close or end also withdraws anything recorded after it.</summary>
    public static ImmutableDictionary<TId, ImmutableList<Dated<T?>>> Follow<TId, T>(ImmutableDictionary<TId, ImmutableList<Dated<T?>>> timelines, TId id, DateOnly effective, T? value)
        where TId : notnull where T : class
    {
        var timeline = timelines.GetValueOrDefault(id);
        return timelines.SetItem(id, Timeline.Set(value is null ? timeline?.RemoveAll(d => d.Effective > effective) : timeline, effective, value));
    }

    /// <summary>Every placement as periods with one FTE and one unit, following its position from unit to unit.</summary>
    public IEnumerable<Placement> Periods() =>
        from placement in Placements
        from version in Segments(placement.Value)
        from unit in UnitsOf(version.Value.Position, version.From, version.To)
        select new Placement(placement.Key, version.Value.Person, version.Value.Fte, version.Value.IsSubstantive, unit.From, unit.To, unit.Unit);

    private IEnumerable<(DateOnly From, DateOnly? To, UnitId? Unit)> UnitsOf(PositionId position, DateOnly from, DateOnly? to)
    {
        var timeline = Positions.GetValueOrDefault(position) ?? [];
        var starts = timeline.Select(d => d.Effective).Where(date => date > from && !(date > to)).Prepend(from).ToList();
        return starts.Select((start, i) => (start, i + 1 < starts.Count ? starts[i + 1].AddDays(-1) : to, Timeline.At(timeline, start)?.Unit));
    }

    private static IEnumerable<(DateOnly From, DateOnly? To, T Value)> Segments<T>(ImmutableList<Dated<T?>> timeline) where T : class
    {
        for (var i = 0; i < timeline.Count; i++)
            if (timeline[i].Value is { } value)
                yield return (timeline[i].Effective, i + 1 < timeline.Count ? timeline[i + 1].Effective.AddDays(-1) : null, value);
    }
}

/// <summary>Leave slice 2a: units, placements, managers, HR and work calendars fed by Organisation's snapshot and facts (S2-3).</summary>
public sealed partial class LeaveBook
{
    /// <summary>True once Organisation's snapshot has been applied.</summary>
    public bool FedByOrganisation => state.Organisation is not null;

    /// <summary>Applies an <c>orgUnit.*</c> fact: the unit's name from a date, or null once it has closed.</summary>
    public LeaveBook FollowUnit(UnitId unit, DateOnly effective, string? name) =>
        With(o => o with { Units = OrganisationReplica.Follow(o.Units, unit, effective, name) });

    /// <summary>Applies a <c>position.*</c> fact: the position's unit from a date, or null once it has closed.</summary>
    public LeaveBook FollowPosition(PositionId position, DateOnly effective, UnitId? unit) =>
        With(o => o with { Positions = OrganisationReplica.Follow(o.Positions, position, effective, unit is { } u ? new PositionUnit(u) : null) });

    /// <summary>Applies a <c>placement.*</c> fact: its details from a date, or null once it has ended.</summary>
    public LeaveBook FollowPlacement(PlacementId placement, DateOnly effective, PlacementDetails? details) =>
        With(o => o with { Placements = OrganisationReplica.Follow(o.Placements, placement, effective, details) });

    /// <summary>Applies Organisation's snapshot, which is authoritative: it replaces every copy it feeds, including the sample's.</summary>
    public LeaveBook BootstrapOrganisation(OrganisationCopy copy)
    {
        var book = new LeaveBook(state with { Organisation = Replica(copy), Units = [], Placements = [], ReportingLines = [], Designations = [], WorkCalendars = [] });
        book = copy.ReportingLines.Aggregate(book, (b, line) => b.KnowReportingLine(line.Person, line.Effective, line.Managers));
        book = copy.Designations.Aggregate(book, (b, held) => b.KnowDesignation(held.Person, held.Designation, held.Effective, held.Held));
        return copy.WorkCalendars.Aggregate(book, (b, calendar) => b.KnowWorkCalendar(calendar.Person, calendar.Effective, calendar.Calendar));
    }

    /// <summary>The units open on <paramref name="date"/>, under their names then, for the "Who's away" picker.</summary>
    public IReadOnlyList<UnitView> UnitsAsAt(DateOnly date) =>
        (state.Organisation is { } organisation
            ? organisation.Units.Select(u => (u.Key, Name: Timeline.At(u.Value, date))).Where(u => u.Name is not null).Select(u => new UnitView(u.Key, u.Name!))
            : state.Units.Select(u => new UnitView(u.Key, u.Value)))
        .OrderBy(u => u.Name, StringComparer.CurrentCultureIgnoreCase).ToList();

    private LeaveBook With(Func<OrganisationReplica, OrganisationReplica> change) => new(state with { Organisation = change(state.Organisation ?? OrganisationReplica.Empty) });

    private static IEnumerable<Placement> PlacementsIn(State current) => current.Organisation?.Periods() ?? current.Placements.Values;

    private static OrganisationReplica Replica(OrganisationCopy copy) => new(
        Timelines(copy.Units), Timelines(copy.Positions), Timelines(copy.Placements));

    private static ImmutableDictionary<TId, ImmutableList<Dated<T?>>> Timelines<TId, T>(IEnumerable<Following<TId, T>> entries) where TId : notnull where T : class =>
        entries.OrderBy(e => e.Effective).Aggregate(ImmutableDictionary<TId, ImmutableList<Dated<T?>>>.Empty, (all, e) => OrganisationReplica.Follow(all, e.Id, e.Effective, e.Value));

    /// <summary>The copy of Organisation's structure in a plain, ordered form for storage; the derived timelines are stored alongside it.</summary>
    private static OrganisationCopy? Copy(OrganisationReplica? replica) => replica is null ? null : new(
        Entries(replica.Units, id => id.Value), Entries(replica.Positions, id => id.Value), Entries(replica.Placements, id => id.Value), [], [], []);

    private static IReadOnlyList<Following<TId, T>> Entries<TId, T>(ImmutableDictionary<TId, ImmutableList<Dated<T?>>> timelines, Func<TId, Guid> order) where TId : notnull where T : class =>
        [.. timelines.OrderBy(t => order(t.Key)).SelectMany(t => t.Value.Select(d => new Following<TId, T>(t.Key, d.Effective, d.Value)))];
}
