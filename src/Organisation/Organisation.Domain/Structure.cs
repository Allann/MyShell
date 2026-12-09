using System.Collections.Immutable;

namespace MyShell.OrganisationDomain;

/// <summary>What a unit is during one version of its history.</summary>
/// <param name="Designation">A named role, such as HR, held by everyone filling a position in the unit (AC-9a).</param>
public sealed record UnitDetails(Code Code, Name Name, UnitType Type, UnitId? Parent, Designation? Designation = null);

/// <summary>A unit as it stands on one date.</summary>
public sealed record UnitView(UnitId Id, Revision Revision, UnitDetails Details);

/// <summary>An inclusive date range; <see cref="DateOnly.MaxValue"/> means open-ended.</summary>
public readonly record struct Period(DateOnly From, DateOnly To)
{
    public static Period OpenFrom(DateOnly from) => new(from, DateOnly.MaxValue);
    public static Period After(DateOnly lastDay) => new(lastDay.AddDays(1), DateOnly.MaxValue);
    public bool Includes(DateOnly date) => date >= From && date <= To;
    public bool Overlaps(Period other) => From <= other.To && other.From <= To;
}

/// <summary>One version of an entity's history: its details over an inclusive period.</summary>
internal sealed record Dated<T>(Period Period, T Details);

/// <summary>A proposed rewrite of an entity's history: the versions it touches and the full new history.</summary>
internal sealed record Rewrite<T>(IReadOnlyList<Dated<T>> Touched, ImmutableList<Dated<T>> Versions)
{
    public Period Affected => new(Touched.Min(v => v.Period.From), Touched.Max(v => v.Period.To));
}

/// <summary>An effective-dated entity: its id, concurrency revision and non-overlapping versions.</summary>
internal sealed record Entity<TId, T>(TId Id, Revision Revision, ImmutableList<Dated<T>> Versions)
{
    public static Entity<TId, T> Create(TId id, T details, DateOnly from) => new(id, Revision.Initial, [new Dated<T>(Period.OpenFrom(from), details)]);

    public Dated<T>? At(DateOnly date) => Versions.FirstOrDefault(v => v.Period.Includes(date));

    public bool Overlaps(Period period, Func<T, bool> predicate) => Versions.Any(v => predicate(v.Details) && v.Period.Overlaps(period));

    /// <summary>True when the entity exists on every day of the period.</summary>
    public bool OpenThroughout(Period period)
    {
        var covered = period.From;
        foreach (var version in Versions.OrderBy(v => v.Period.From))
        {
            if (version.Period.From > covered) return false;
            if (version.Period.To >= period.To) return true;
            if (version.Period.To >= covered) covered = version.Period.To.AddDays(1);
        }
        return false;
    }

    /// <summary>
    /// Splits the version in force on <paramref name="from"/> there. The fields that differ from it
    /// carry forward into every later recorded version, which keeps its other values (AC-3a).
    /// Null when the entity does not exist on <paramref name="from"/>.
    /// </summary>
    public Rewrite<T>? ChangeFrom(DateOnly from, T details, Func<T, T, T, T> carryForward)
    {
        if (At(from) is not { } current) return null;
        var touched = Versions.Where(v => v.Period.To >= from)
            .Select(v => v == current
                ? new Dated<T>(v.Period with { From = from }, details)
                : v with { Details = carryForward(current.Details, details, v.Details) })
            .ToList();
        var versions = Versions.RemoveAll(v => v.Period.To >= from).AddRange(touched);
        if (current.Period.From < from) versions = versions.Add(current with { Period = current.Period with { To = from.AddDays(-1) } });
        return new(touched, versions);
    }

    /// <summary>Replaces the version that starts on <paramref name="versionFrom"/>, keeping its period. Null when none starts there.</summary>
    public Rewrite<T>? Correct(DateOnly versionFrom, T details)
    {
        if (Versions.FirstOrDefault(v => v.Period.From == versionFrom) is not { } target) return null;
        var corrected = target with { Details = details };
        return new([corrected], Versions.Replace(target, corrected));
    }

    /// <summary>Ends the history after <paramref name="lastDay"/>, dropping versions that start later.</summary>
    public ImmutableList<Dated<T>> CloseAfter(DateOnly lastDay) =>
        Versions.Where(v => v.Period.From <= lastDay)
            .Select(v => v.Period.To > lastDay ? v with { Period = v.Period with { To = lastDay } } : v)
            .ToImmutableList();

    public Entity<TId, T> With(ImmutableList<Dated<T>> versions) => this with { Revision = Revision.Next(), Versions = versions };
}

/// <summary>
/// The organisation's structure: an immutable value. Every change returns a new
/// structure or a rejection; nothing here touches storage, clocks or HTTP.
/// </summary>
public sealed partial class Structure
{
    private readonly State state;

    private Structure(State state) => this.state = state;

    public static Structure Empty { get; } = new(State.Empty);

    private ImmutableDictionary<UnitId, Entity<UnitId, UnitDetails>> units => state.Units;
    private ImmutableDictionary<PositionId, Entity<PositionId, PositionDetails>> positions => state.Positions;

    private Structure With(Entity<UnitId, UnitDetails> unit) => new(state with { Units = units.SetItem(unit.Id, unit) });
    private Structure With(Entity<PositionId, PositionDetails> position) => new(state with { Positions = positions.SetItem(position.Id, position) });

    // ---- Units ---------------------------------------------------------------------------

    public Result<Structure> CreateUnit(UnitId id, UnitDetails details, DateOnly from)
    {
        var unit = Entity<UnitId, UnitDetails>.Create(id, details, from);
        return CheckUnit(unit, unit.Versions) ?? Accepted(With(unit));
    }

    /// <summary>Gives the unit new details from <paramref name="from"/> onwards; earlier versions are unchanged and changed fields carry forward (AC-3a).</summary>
    public Result<Structure> ChangeUnit(UnitId id, Revision expected, UnitDetails details, DateOnly from)
    {
        if (!units.TryGetValue(id, out var unit)) return Rejected(Rejection.UnknownUnit);
        if (unit.Revision != expected) return Rejected(Rejection.StaleRevision);
        return unit.ChangeFrom(from, details, CarryForward) is { } rewrite ? CommitUnit(unit, rewrite) : Rejected(Rejection.NotOpen);
    }

    /// <summary>Fixes the version that starts on <paramref name="versionFrom"/> in place, for its whole period; other versions are untouched.</summary>
    public Result<Structure> CorrectUnit(UnitId id, Revision expected, DateOnly versionFrom, UnitDetails details)
    {
        if (!units.TryGetValue(id, out var unit)) return Rejected(Rejection.UnknownUnit);
        if (unit.Revision != expected) return Rejected(Rejection.StaleRevision);
        return unit.Correct(versionFrom, details) is { } rewrite ? CommitUnit(unit, rewrite) : Rejected(Rejection.NoVersionFrom);
    }

    /// <summary>Ends the unit after <paramref name="lastDay"/>, dropping any versions that start later.</summary>
    public Result<Structure> CloseUnit(UnitId id, Revision expected, DateOnly lastDay)
    {
        if (!units.TryGetValue(id, out var unit)) return Rejected(Rejection.UnknownUnit);
        if (unit.Revision != expected) return Rejected(Rejection.StaleRevision);
        if (unit.At(lastDay) is null) return Rejected(Rejection.NotOpen);
        var after = Period.After(lastDay);
        if (units.Values.Any(u => u.Overlaps(after, d => d.Parent == id))) return Rejected(Rejection.OpenChildUnits);
        if (positions.Values.Any(p => p.Overlaps(after, d => d.Unit == id))) return Rejected(Rejection.OpenPositions);
        if (state.Links.Any(l => l.Unit == id && l.Period.Overlaps(after))) return Rejected(Rejection.OpenUnitLinks);
        return Accepted(With(unit.With(unit.CloseAfter(lastDay))));
    }

    public IReadOnlyList<UnitView> UnitsAsAt(DateOnly date) =>
        [.. units.Values.Select(u => (Unit: u, Version: u.At(date)))
            .Where(x => x.Version is not null)
            .Select(x => new UnitView(x.Unit.Id, x.Unit.Revision, x.Version!.Details))];

    private Result<Structure> CommitUnit(Entity<UnitId, UnitDetails> unit, Rewrite<UnitDetails> rewrite)
    {
        if (CheckUnit(unit, rewrite.Touched) is { } rejected) return rejected;
        var changed = With(unit.With(rewrite.Versions));
        return changed.HasCycleWithin(unit.Id, rewrite.Affected) || changed.HasReportingLoopWithin(rewrite.Affected)
            ? Rejected(Rejection.Cycle)
            : Accepted(changed);
    }

    private Result<Structure>? CheckUnit(Entity<UnitId, UnitDetails> unit, IEnumerable<Dated<UnitDetails>> touched)
    {
        foreach (var version in touched)
        {
            var details = version.Details;
            if (details.Parent == unit.Id) return Rejected(Rejection.Cycle);
            if (units.Values.Any(u => u.Id != unit.Id && u.Overlaps(version.Period, d => d.Code.Matches(details.Code)))) return Rejected(Rejection.DuplicateCode);
            if (details.Parent is { } parent && !UnitOpenThroughout(parent, version.Period)) return Rejected(Rejection.UnknownParent);
            if (details.Designation is { } designation && units.Values.Any(u => u.Id != unit.Id && u.Overlaps(version.Period, d => d.Designation == designation))) return Rejected(Rejection.DuplicateDesignation);
        }
        return null;
    }

    /// <summary>Applies to <paramref name="later"/> only the fields that differ between <paramref name="was"/> and <paramref name="now"/>.</summary>
    private static UnitDetails CarryForward(UnitDetails was, UnitDetails now, UnitDetails later) => new(
        now.Code == was.Code ? later.Code : now.Code,
        now.Name == was.Name ? later.Name : now.Name,
        now.Type == was.Type ? later.Type : now.Type,
        now.Parent == was.Parent ? later.Parent : now.Parent,
        now.Designation == was.Designation ? later.Designation : now.Designation);

    // ---- Positions -----------------------------------------------------------------------

    public Result<Structure> CreatePosition(PositionId id, PositionDetails details, DateOnly from)
    {
        var position = Entity<PositionId, PositionDetails>.Create(id, details, from);
        return CommitPosition(position, new Rewrite<PositionDetails>(position.Versions, position.Versions), isNew: true);
    }

    /// <summary>Gives the position new details from <paramref name="from"/> onwards; changed fields carry forward (AC-3a).</summary>
    public Result<Structure> ChangePosition(PositionId id, Revision expected, PositionDetails details, DateOnly from)
    {
        if (!positions.TryGetValue(id, out var position)) return Rejected(Rejection.UnknownPosition);
        if (position.Revision != expected) return Rejected(Rejection.StaleRevision);
        return position.ChangeFrom(from, details, CarryForward) is { } rewrite ? CommitPosition(position, rewrite) : Rejected(Rejection.NotOpen);
    }

    /// <summary>Fixes the version that starts on <paramref name="versionFrom"/> in place, for its whole period.</summary>
    public Result<Structure> CorrectPosition(PositionId id, Revision expected, DateOnly versionFrom, PositionDetails details)
    {
        if (!positions.TryGetValue(id, out var position)) return Rejected(Rejection.UnknownPosition);
        if (position.Revision != expected) return Rejected(Rejection.StaleRevision);
        return position.Correct(versionFrom, details) is { } rewrite ? CommitPosition(position, rewrite) : Rejected(Rejection.NoVersionFrom);
    }

    /// <summary>Ends the position after <paramref name="lastDay"/>; refused while another position names it as "reports to" later.</summary>
    public Result<Structure> ClosePosition(PositionId id, Revision expected, DateOnly lastDay)
    {
        if (!positions.TryGetValue(id, out var position)) return Rejected(Rejection.UnknownPosition);
        if (position.Revision != expected) return Rejected(Rejection.StaleRevision);
        if (position.At(lastDay) is null) return Rejected(Rejection.NotOpen);
        if (placements.Values.Any(p => p.Overlaps(Period.After(lastDay), d => d.Position == id))) return Rejected(Rejection.OpenPlacements);
        if (positions.Values.Any(p => p.Overlaps(Period.After(lastDay), d => d.ReportsTo == id))) return Rejected(Rejection.ReportedTo);
        var changed = With(position.With(position.CloseAfter(lastDay)));
        return changed.HasReportingLoopWithin(Period.After(lastDay)) ? Rejected(Rejection.Cycle) : Accepted(changed);
    }

    public IReadOnlyList<PositionView> PositionsAsAt(DateOnly date) =>
        [.. positions.Values.Select(p => (Position: p, Version: p.At(date)))
            .Where(x => x.Version is not null)
            .Select(x => new PositionView(x.Position.Id, x.Position.Revision, x.Version!.Details))];

    /// <summary>
    /// Step 2 of the reporting-line rule, on structure alone: the position's explicit "reports to",
    /// otherwise its unit's head, otherwise (for a head, or a unit without one) the next head up.
    /// Null at the top, or when the position does not exist on <paramref name="date"/>.
    /// </summary>
    public PositionId? ManagingPosition(PositionId id, DateOnly date) => ManagingStep(id, date)?.Position;

    private (PositionId Position, ReportingReason Reason)? ManagingStep(PositionId id, DateOnly date)
    {
        if (positions.GetValueOrDefault(id)?.At(date)?.Details is not { } position) return null;
        if (position.ReportsTo is { } explicitManager) return (explicitManager, ReportingReason.ExplicitReportsTo);
        if (!position.IsHead && HeadOf(position.Unit, date) is { } head) return (head, ReportingReason.UnitHead);
        for (var unit = ParentOf(position.Unit, date); unit is { } current; unit = ParentOf(current, date))
        {
            if (HeadOf(current, date) is { } next) return (next, ReportingReason.HeadAbove);
        }
        return null;
    }

    private Result<Structure> CommitPosition(Entity<PositionId, PositionDetails> position, Rewrite<PositionDetails> rewrite, bool isNew = false)
    {
        var others = positions.Values.Where(p => p.Id != position.Id).ToList();
        foreach (var version in rewrite.Touched)
        {
            var details = version.Details;
            if (!UnitOpenThroughout(details.Unit, version.Period)) return Rejected(Rejection.UnknownUnit);
            if (others.Any(p => p.Overlaps(version.Period, d => d.Code.Matches(details.Code)))) return Rejected(Rejection.DuplicateCode);
            if (details.IsHead && others.Any(p => p.Overlaps(version.Period, d => d.IsHead && d.Unit == details.Unit))) return Rejected(Rejection.SecondHead);
            if (details.ReportsTo == position.Id) return Rejected(Rejection.Cycle);
            if (details.ReportsTo is { } manager && !(positions.GetValueOrDefault(manager)?.OpenThroughout(version.Period) ?? false)) return Rejected(Rejection.UnknownReportsTo);
        }
        var changed = With(isNew ? position : position.With(rewrite.Versions));
        if (changed.HasReportingLoopWithin(rewrite.Affected)) return Rejected(Rejection.Cycle);
        return changed.PlacementProblemWithin(rewrite.Affected) is { } broken ? Rejected(broken) : Accepted(changed);
    }

    private static PositionDetails CarryForward(PositionDetails was, PositionDetails now, PositionDetails later) => new(
        now.Code == was.Code ? later.Code : now.Code,
        now.Title == was.Title ? later.Title : now.Title,
        now.Fte == was.Fte ? later.Fte : now.Fte,
        now.Unit == was.Unit ? later.Unit : now.Unit,
        now.IsHead == was.IsHead ? later.IsHead : now.IsHead,
        now.ReportsTo == was.ReportsTo ? later.ReportsTo : now.ReportsTo);

    // ---- Shared queries ------------------------------------------------------------------

    private static Result<Structure> Accepted(Structure structure) => new Result<Structure>.Accepted(structure);
    private static Result<Structure> Rejected(Rejection reason) => new Result<Structure>.Rejected(reason);

    private bool UnitOpenThroughout(UnitId id, Period period) => units.TryGetValue(id, out var unit) && unit.OpenThroughout(period);

    private UnitId? ParentOf(UnitId unit, DateOnly date) => units.GetValueOrDefault(unit)?.At(date)?.Details.Parent;

    private PositionId? HeadOf(UnitId unit, DateOnly date) =>
        positions.Values.FirstOrDefault(p => p.At(date)?.Details is { IsHead: true } d && d.Unit == unit)?.Id;

    /// <summary>Dates within the period on which some version starts: the only dates on which the structure can differ.</summary>
    private IEnumerable<DateOnly> ChangeDatesWithin(Period period) =>
        units.Values.SelectMany(u => u.Versions).Select(v => v.Period.From)
            .Concat(positions.Values.SelectMany(p => p.Versions).Select(v => v.Period.From))
            .Concat(locations.Values.SelectMany(l => l.Versions).Select(v => v.Period.From))
            .Concat(placements.Values.SelectMany(p => p.Versions).Select(v => v.Period.From))
            .Concat(state.Links.Select(l => l.Period.From))
            .Concat(state.Links.Where(l => l.Period.To < DateOnly.MaxValue).Select(l => l.Period.To.AddDays(1)))
            .Where(period.Includes).Append(period.From).Distinct();

    /// <summary>True when, on any date in the period, walking up from <paramref name="id"/> returns to it.</summary>
    private bool HasCycleWithin(UnitId id, Period period) => ChangeDatesWithin(period).Any(date => ReachesItself(id, date));

    private bool ReachesItself(UnitId id, DateOnly date)
    {
        var seen = new HashSet<UnitId>();
        for (var next = ParentOf(id, date); next is { } current; next = ParentOf(current, date))
        {
            if (current == id || !seen.Add(current)) return true;
        }
        return false;
    }

    /// <summary>True when, on any date in the period, following managing positions from some position returns to one already on its path (AC-6a).</summary>
    private bool HasReportingLoopWithin(Period period) => ChangeDatesWithin(period).Any(HasReportingLoopOn);

    private bool HasReportingLoopOn(DateOnly date)
    {
        var terminates = new HashSet<PositionId>();
        foreach (var start in positions.Keys)
        {
            var path = new HashSet<PositionId>();
            for (PositionId? next = start; next is { } current && !terminates.Contains(current); next = ManagingPosition(current, date))
            {
                if (!path.Add(current)) return true;
            }
            terminates.UnionWith(path);
        }
        return false;
    }
}
