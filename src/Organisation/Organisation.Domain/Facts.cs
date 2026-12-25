using System.Collections.Immutable;

namespace MyShell.OrganisationDomain;

/// <summary>A published fact. <see cref="Effective"/> is the first day it applies (for a close or end, the first day without it).</summary>
public abstract record Fact(string Type, DateOnly Effective);

public sealed record UnitFact(string Type, DateOnly Effective, UnitId Unit, UnitDetails? Details) : Fact(Type, Effective);
public sealed record PositionFact(string Type, DateOnly Effective, PositionId Position, PositionDetails? Details) : Fact(Type, Effective);
public sealed record LocationFact(string Type, DateOnly Effective, LocationId Location, LocationDetails? Details) : Fact(Type, Effective);
public sealed record PlacementFact(string Type, DateOnly Effective, PlacementId Placement, PlacementDetails? Details) : Fact(Type, Effective);
public sealed record UnitLocationFact(string Type, DateOnly Effective, UnitId Unit, LocationId Location) : Fact(Type, Effective);
public sealed record ReportingLineFact(DateOnly Effective, PersonId Person, PositionId? ManagingPosition, IReadOnlyList<PersonId> Managers) : Fact("reportingLine.changed", Effective);
public sealed record WorkCalendarFact(DateOnly Effective, PersonId Person, CalendarId? Calendar) : Fact("workCalendar.changed", Effective);
public sealed record DesignationFact(DateOnly Effective, PersonId Person, Designation Designation, bool Held) : Fact("designation.changed", Effective);

/// <summary>
/// Publishing: the facts a change produces are found by comparing the structure before and after it,
/// so every command publishes consistently, including future-dated changes and corrections (AC-7a).
/// </summary>
public sealed partial class Structure
{
    /// <summary>Everything a consumer needs to turn its copy of <paramref name="before"/> into this structure.</summary>
    public IReadOnlyList<Fact> FactsSince(Structure before)
    {
        var facts = new List<Fact>();
        facts.AddRange(EntityFacts(before.units, units, "orgUnit", (was, now) => was.Parent != now.Parent)
            .Select(c => new UnitFact(c.Type, c.Effective, c.Id, c.Details)));
        facts.AddRange(EntityFacts(before.positions, positions, "position", moved: null)
            .Select(c => new PositionFact(c.Type, c.Effective, c.Id, c.Details)));
        facts.AddRange(EntityFacts(before.locations, locations, "location", (was, now) => was.Parent != now.Parent)
            .Select(c => new LocationFact(c.Type, c.Effective, c.Id, c.Details)));
        facts.AddRange(EntityFacts(before.placements, placements, "placement", moved: null, created: "started", closed: "ended")
            .Select(c => new PlacementFact(c.Type, c.Effective, c.Id, c.Details)));
        facts.AddRange(LinkFacts(before));
        facts.AddRange(DerivedFacts(before));
        return facts;
    }

    private sealed record EntityChange<TId, T>(string Type, DateOnly Effective, TId Id, T? Details) where T : class;

    private static IEnumerable<EntityChange<TId, T>> EntityFacts<TId, T>(
        ImmutableDictionary<TId, Entity<TId, T>> before, ImmutableDictionary<TId, Entity<TId, T>> after, string prefix,
        Func<T, T, bool>? moved, string created = "created", string closed = "closed")
        where TId : notnull where T : class
    {
        foreach (var entity in after.Values)
        {
            var old = before.GetValueOrDefault(entity.Id);
            if (old == entity) continue;
            var ordered = entity.Versions.OrderBy(v => v.Period.From).ToList();
            foreach (var (version, index) in ordered.Select((v, i) => (v, i)))
            {
                if (old?.Versions.Any(v => v.Period.From == version.Period.From && Equals(v.Details, version.Details)) ?? false) continue;
                var previous = old?.At(version.Period.From)?.Details ?? (index > 0 ? ordered[index - 1].Details : null);
                var type = old is null && index == 0 ? created : moved is not null && previous is not null && moved(previous, version.Details) ? "moved" : "changed";
                yield return new(prefix + "." + type, version.Period.From, entity.Id, version.Details);
            }
            var end = ordered[^1].Period.To;
            var oldEnd = old?.Versions.Max(v => v.Period.To) ?? DateOnly.MaxValue;
            if (end < oldEnd) yield return new(prefix + "." + closed, end.AddDays(1), entity.Id, null);
        }
        // Withdrawn entirely, such as a placement that a departure stopped before it began.
        foreach (var gone in before.Values.Where(e => !after.ContainsKey(e.Id)))
            yield return new(prefix + "." + closed, gone.Versions.Min(v => v.Period.From), gone.Id, null);
    }

    private IEnumerable<Fact> LinkFacts(Structure before)
    {
        foreach (var link in state.Links)
        {
            var old = before.state.Links.FirstOrDefault(l => l.Unit == link.Unit && l.Location == link.Location && l.Period.From == link.Period.From);
            if (old is null) yield return new UnitLocationFact("unitLocation.added", link.Period.From, link.Unit, link.Location);
            if (link.Period.To < (old?.Period.To ?? DateOnly.MaxValue)) yield return new UnitLocationFact("unitLocation.removed", link.Period.To.AddDays(1), link.Unit, link.Location);
        }
    }

    // ---- Derived facts (AC-4c, AC-6c, AC-7, AC-9a) ------------------------------------------

    private IEnumerable<Fact> DerivedFacts(Structure before)
    {
        var dates = Boundaries().Union(before.Boundaries()).Order().ToList();
        var people = KnownPeople().Union(before.KnownPeople()).ToList();
        var designations = AllDesignations().Union(before.AllDesignations()).ToList();
        var facts = new List<Fact>();
        foreach (var person in people)
        {
            facts.AddRange(Changes(dates, d => before.LineKey(person, d), d => LineKey(person, d))
                .Select(d => ManagerOf(person, d) is { } line
                    ? new ReportingLineFact(d, person, line.ManagingPosition, line.Managers)
                    : new ReportingLineFact(d, person, null, [])));
            facts.AddRange(Changes(dates, d => before.WorkCalendarOf(person, d), d => WorkCalendarOf(person, d))
                .Select(d => new WorkCalendarFact(d, person, WorkCalendarOf(person, d))));
            foreach (var designation in designations)
                facts.AddRange(Changes(dates, d => before.Holds(person, designation, d), d => Holds(person, designation, d))
                    .Select(d => new DesignationFact(d, person, designation, Holds(person, designation, d))));
        }
        return facts;
    }

    /// <summary>
    /// The dates on which a consumer holding the old timeline needs a fact: wherever the new value
    /// differs from the old, and where the two agree again after differing. Values only change on boundary dates.
    /// </summary>
    private static IEnumerable<DateOnly> Changes<TValue>(IReadOnlyList<DateOnly> dates, Func<DateOnly, TValue> was, Func<DateOnly, TValue> now)
    {
        var comparer = EqualityComparer<TValue>.Default;
        (TValue Was, TValue Now)? previous = null;
        foreach (var date in dates)
        {
            var current = (Was: was(date), Now: now(date));
            var differs = !comparer.Equals(current.Was, current.Now);
            var differed = previous is { } p && !comparer.Equals(p.Was, p.Now);
            var unchangedSince = previous is { } q && comparer.Equals(q.Was, current.Was) && comparer.Equals(q.Now, current.Now);
            if ((differs || differed) && !(differs && differed && unchangedSince)) yield return date;
            previous = current;
        }
    }

    /// <summary>
    /// A comparable form of a person's effective manager: the managing position and the managers in a stable order.
    /// Having no primary placement and having no manager compare equal, so only a change of manager is published (AC-7).
    /// </summary>
    private string LineKey(PersonId person, DateOnly date) =>
        ManagerOf(person, date) is { } line
            ? $"{line.ManagingPosition}:{string.Join(",", line.Managers.Select(m => m.Value).Order())}"
            : ":";

    private bool Holds(PersonId person, Designation designation, DateOnly date) => DesignationsOf(person, date).Contains(designation);

    private IEnumerable<PersonId> KnownPeople() => state.People.Keys.Concat(placements.Values.SelectMany(p => p.Versions).Select(v => v.Details.Person)).Distinct();

    private IEnumerable<Designation> AllDesignations() => units.Values.SelectMany(u => u.Versions).Select(v => v.Details.Designation).OfType<Designation>().Distinct();

    /// <summary>Every date on which some version or link starts, or the day after one ends.</summary>
    private IEnumerable<DateOnly> Boundaries()
    {
        var periods = units.Values.SelectMany(u => u.Versions).Select(v => v.Period)
            .Concat(positions.Values.SelectMany(p => p.Versions).Select(v => v.Period))
            .Concat(locations.Values.SelectMany(l => l.Versions).Select(v => v.Period))
            .Concat(placements.Values.SelectMany(p => p.Versions).Select(v => v.Period))
            .Concat(state.Links.Select(l => l.Period));
        return periods.SelectMany(p => p.To < DateOnly.MaxValue ? [p.From, p.To.AddDays(1)] : new[] { p.From }).Distinct();
    }
}

/// <summary>
/// Every person's dated reporting line, designations and work calendar, as the facts a consumer that knows nothing needs: the
/// snapshot's derived sections (People slice 2, Leave slice 2a), computed exactly as the published facts are.
/// </summary>
public sealed record Timelines(IReadOnlyList<ReportingLineFact> ReportingLines, IReadOnlyList<DesignationFact> Designations, IReadOnlyList<WorkCalendarFact> WorkCalendars);

public sealed partial class Structure
{
    public Timelines Timelines()
    {
        var facts = DerivedFacts(Empty);
        return new([.. facts.OfType<ReportingLineFact>()], [.. facts.OfType<DesignationFact>()], [.. facts.OfType<WorkCalendarFact>()]);
    }
}
