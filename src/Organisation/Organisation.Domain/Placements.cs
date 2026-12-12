using System.Collections.Immutable;

namespace MyShell.OrganisationDomain;

/// <summary>A person filling a position at a location during one version of the placement's history.</summary>
/// <param name="Covers">For an acting placement, the substantive placement it covers; null covers a vacancy.</param>
public sealed record PlacementDetails(PersonId Person, PositionId Position, LocationId Location, Fte Fte, PlacementType Type, PlacementId? Covers, bool IsPrimary);

/// <summary>A placement as it stands on one date, with the span of its whole history.</summary>
public sealed record PlacementView(PlacementId Id, Revision Revision, PlacementDetails Details, Period Span);

/// <summary>A person as Organisation knows them from People's published facts.</summary>
public sealed record PersonView(PersonId Id, Name Name, DateOnly? Start, DateOnly? End, PersonStanding Standing = PersonStanding.Known);

/// <summary>Placements (AC-4), and the People replica they reference (AC-8).</summary>
public sealed partial class Structure
{
    private ImmutableDictionary<PlacementId, Entity<PlacementId, PlacementDetails>> placements => state.Placements;

    private Structure With(Entity<PlacementId, PlacementDetails> placement) => new(state with { Placements = placements.SetItem(placement.Id, placement) });

    /// <summary>Starts a placement on <paramref name="start"/>, ending after <paramref name="end"/> when given.</summary>
    public Result<Structure> StartPlacement(PlacementId id, PlacementDetails details, DateOnly start, DateOnly? end)
    {
        if (end < start) return Rejected(Rejection.NotOpen);
        var period = new Period(start, end ?? DateOnly.MaxValue);
        var placement = new Entity<PlacementId, PlacementDetails>(id, Revision.Initial, [new Dated<PlacementDetails>(period, details)]);
        return CommitPlacement(placement, placement.Versions);
    }

    /// <summary>Gives the placement new details from <paramref name="from"/> onwards; changed fields carry forward (AC-3a).</summary>
    public Result<Structure> ChangePlacement(PlacementId id, Revision expected, PlacementDetails details, DateOnly from)
    {
        if (!placements.TryGetValue(id, out var placement)) return Rejected(Rejection.UnknownPlacement);
        if (placement.Revision != expected) return Rejected(Rejection.StaleRevision);
        return placement.ChangeFrom(from, details, CarryForward) is { } rewrite
            ? CommitPlacement(placement.With(rewrite.Versions), rewrite.Touched)
            : Rejected(Rejection.NotOpen);
    }

    /// <summary>Fixes the version that starts on <paramref name="versionFrom"/> in place, for its whole period.</summary>
    public Result<Structure> CorrectPlacement(PlacementId id, Revision expected, DateOnly versionFrom, PlacementDetails details)
    {
        if (!placements.TryGetValue(id, out var placement)) return Rejected(Rejection.UnknownPlacement);
        if (placement.Revision != expected) return Rejected(Rejection.StaleRevision);
        return placement.Correct(versionFrom, details) is { } rewrite
            ? CommitPlacement(placement.With(rewrite.Versions), rewrite.Touched)
            : Rejected(Rejection.NoVersionFrom);
    }

    /// <summary>Ends the placement after <paramref name="lastDay"/>. An acting placement covering it then covers a vacancy.</summary>
    public Result<Structure> EndPlacement(PlacementId id, Revision expected, DateOnly lastDay)
    {
        if (!placements.TryGetValue(id, out var placement)) return Rejected(Rejection.UnknownPlacement);
        if (placement.Revision != expected) return Rejected(Rejection.StaleRevision);
        if (placement.At(lastDay) is null) return Rejected(Rejection.NotOpen);
        return Accepted(With(placement.With(placement.CloseAfter(lastDay))));
    }

    public IReadOnlyList<PlacementView> PlacementsAsAt(DateOnly date) =>
        [.. placements.Values.Select(p => (Placement: p, Version: p.At(date)))
            .Where(x => x.Version is not null)
            .Select(x => new PlacementView(x.Placement.Id, x.Placement.Revision, x.Version!.Details,
                new Period(x.Placement.Versions.Min(v => v.Period.From), x.Placement.Versions.Max(v => v.Period.To))))];

    private Result<Structure> CommitPlacement(Entity<PlacementId, PlacementDetails> placement, IReadOnlyList<Dated<PlacementDetails>> touched)
    {
        foreach (var version in touched)
        {
            var details = version.Details;
            if (!state.People.TryGetValue(details.Person, out var person)) return Rejected(Rejection.UnknownPerson);
            // A person deleted in People, or missing from its snapshot, can no longer be placed; placements that already
            // name them stay correctable (People slice 2, S2-4 and S2-5).
            if (person.Standing != PersonStanding.Known && !(placements.GetValueOrDefault(placement.Id)?.Versions.Any(v => v.Details.Person == details.Person) ?? false))
                return Rejected(Rejection.UnknownPerson);
            if (!person.ActiveOn(version.Period.From)) return Rejected(Rejection.PersonNotActive);
            if (!(positions.GetValueOrDefault(details.Position)?.OpenThroughout(version.Period) ?? false)) return Rejected(Rejection.UnknownPosition);
            if (CoverProblem(placement.Id, details, version.Period) is { } problem) return Rejected(problem);
        }
        var changed = With(placement);
        var affected = new Period(touched.Min(v => v.Period.From), touched.Max(v => v.Period.To));
        return changed.PlacementProblemWithin(affected) is { } broken ? Rejected(broken) : Accepted(changed);
    }

    /// <summary>An acting placement covers one substantive placement in the same position, open throughout, and no one else covers it then.</summary>
    private Rejection? CoverProblem(PlacementId id, PlacementDetails details, Period period)
    {
        if (details.Covers is not { } covered) return null;
        if (details.Type != PlacementType.Acting || covered == id) return Rejection.InvalidCover;
        if (placements.GetValueOrDefault(covered) is not { } target || !target.OpenThroughout(period)) return Rejection.InvalidCover;
        if (target.Overlaps(period, d => d.Type != PlacementType.Substantive || d.Position != details.Position)) return Rejection.InvalidCover;
        var coveredByOther = placements.Values.Any(p => p.Id != id && p.Overlaps(period, d => d.Type == PlacementType.Acting && d.Covers == covered));
        return coveredByOther ? Rejection.AlreadyCovered : null;
    }

    /// <summary>
    /// Checks the rules that span placements on every date in the period where something changes:
    /// each placement's position is open and its location is linked to the position's unit,
    /// a person has at most one primary placement, and substantive shares fit the position's FTE.
    /// </summary>
    private Rejection? PlacementProblemWithin(Period period)
    {
        foreach (var date in ChangeDatesWithin(period))
        {
            var active = placements.Values.Select(p => p.At(date)?.Details).OfType<PlacementDetails>().ToList();
            foreach (var placement in active)
            {
                if (positions.GetValueOrDefault(placement.Position)?.At(date)?.Details is not { } position) return Rejection.UnknownPosition;
                if (!state.Links.Any(l => l.Unit == position.Unit && l.Location == placement.Location && l.Period.Includes(date))) return Rejection.LocationNotLinked;
            }
            if (active.Where(p => p.IsPrimary).GroupBy(p => p.Person).Any(g => g.Count() > 1)) return Rejection.SecondPrimary;
            var overFilled = active.Where(p => p.Type == PlacementType.Substantive).GroupBy(p => p.Position)
                .Any(g => g.Sum(p => p.Fte.Value) > positions[g.Key].At(date)!.Details.Fte.Value);
            if (overFilled) return Rejection.FteExceeded;
        }
        return null;
    }

    private static PlacementDetails CarryForward(PlacementDetails was, PlacementDetails now, PlacementDetails later) => new(
        now.Person == was.Person ? later.Person : now.Person,
        now.Position == was.Position ? later.Position : now.Position,
        now.Location == was.Location ? later.Location : now.Location,
        now.Fte == was.Fte ? later.Fte : now.Fte,
        now.Type == was.Type ? later.Type : now.Type,
        now.Covers == was.Covers ? later.Covers : now.Covers,
        now.IsPrimary == was.IsPrimary ? later.IsPrimary : now.IsPrimary);

    // ---- People replica ----------------------------------------------------------------------

    /// <summary>Applies a published person fact. Duplicate or older versions change nothing.</summary>
    public Structure KnowPerson(PersonId id, long version, Name name, DateOnly? start, DateOnly? end) =>
        state.People.TryGetValue(id, out var known) && known.Version >= version && known.Standing != PersonStanding.UnknownToPeople
            ? this
            : new(state with { People = state.People.SetItem(id, new PersonReplica(id, version, name, start, end, known?.Standing == PersonStanding.Deleted ? PersonStanding.Deleted : PersonStanding.Known)) });

    /// <summary>
    /// Applies <c>person.departed</c> (AC-8): open placements end on <paramref name="lastDay"/>, leaving their
    /// positions vacant, and placements starting later are withdrawn. Duplicate or older versions change nothing.
    /// </summary>
    public Structure PersonDeparted(PersonId id, long version, DateOnly lastDay)
    {
        if (state.People.TryGetValue(id, out var known) && known.Version >= version && known.Standing != PersonStanding.UnknownToPeople) return this;
        var person = (known ?? new PersonReplica(id, version, Name.Parse("Unknown person")!.Value, null, null)) with
        {
            Version = version,
            End = lastDay,
            Standing = known?.Standing == PersonStanding.Deleted ? PersonStanding.Deleted : PersonStanding.Known,
        };
        var updated = placements;
        foreach (var placement in placements.Values.Where(p => p.Overlaps(Period.After(lastDay), d => d.Person == id)))
        {
            var versions = placement.CloseAfter(lastDay);
            updated = versions.IsEmpty ? updated.Remove(placement.Id) : updated.SetItem(placement.Id, placement.With(versions));
        }
        return new(state with { People = state.People.SetItem(id, person), Placements = updated });
    }

    public PersonView? Person(PersonId id) =>
        state.People.TryGetValue(id, out var p) ? new PersonView(p.Id, p.Name, p.Start, p.End, p.Standing) : null;
}
