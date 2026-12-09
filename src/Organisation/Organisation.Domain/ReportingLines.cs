namespace MyShell.OrganisationDomain;

/// <summary>Why a position was reached while resolving a reporting line.</summary>
public enum ReportingReason { ExplicitReportsTo, UnitHead, HeadAbove }

/// <summary>One step of the reporting-line rule: the position reached, why, and whether it was vacant.</summary>
public sealed record ReportingStep(PositionId Position, ReportingReason Reason, bool Vacant);

/// <summary>
/// A person's reporting line on one date: the managing position, everyone filling it (any of whom may act
/// as manager) and the steps taken. No managing position means the top was reached without finding anyone.
/// </summary>
public sealed record ReportingLine(PersonId Person, PositionId Position, PositionId? ManagingPosition, IReadOnlyList<PersonId> Managers, IReadOnlyList<ReportingStep> Steps);

/// <summary>The reporting-line rule (see the Organisation feature agreement).</summary>
public sealed partial class Structure
{
    /// <summary>
    /// 1. Start from the position of the person's primary placement on <paramref name="date"/>.
    /// 2. Find its managing position. 3. The managers are everyone filling it, an acting placement
    /// replacing the one it covers. 4. If it is vacant, repeat from it. 5. At the top, there is no manager.
    /// Null when the person has no primary placement on the date.
    /// </summary>
    public ReportingLine? ManagerOf(PersonId person, DateOnly date)
    {
        var primary = placements.Values.Select(p => p.At(date)?.Details).FirstOrDefault(d => d is { IsPrimary: true } && d.Person == person);
        if (primary is null) return null;
        var steps = new List<ReportingStep>();
        var visited = new HashSet<PositionId> { primary.Position };
        for (var from = primary.Position; ManagingStep(from, date) is { } step && visited.Add(step.Position); from = step.Position)
        {
            var occupants = OccupantsOf(step.Position, date);
            steps.Add(new ReportingStep(step.Position, step.Reason, Vacant: occupants.Count == 0));
            if (occupants.Count > 0) return new ReportingLine(person, primary.Position, step.Position, occupants, steps);
        }
        return new ReportingLine(person, primary.Position, null, [], steps);
    }

    /// <summary>Everyone filling the position on the date: acting occupants, and substantive ones not covered by an acting placement then.</summary>
    public IReadOnlyList<PersonId> OccupantsOf(PositionId position, DateOnly date)
    {
        var active = placements.Values
            .Select(p => (p.Id, Details: p.At(date)?.Details))
            .Where(p => p.Details is { } d && d.Position == position)
            .Select(p => (p.Id, Details: p.Details!))
            .ToList();
        var covered = active.Where(p => p.Details.Type == PlacementType.Acting && p.Details.Covers is not null).Select(p => p.Details.Covers!.Value).ToHashSet();
        return [.. active.Where(p => !covered.Contains(p.Id)).Select(p => p.Details.Person).Distinct()];
    }
}

public sealed partial class Structure
{
    /// <summary>Everyone filling a position in the unit carrying the designation on the date, including acting occupants, job-sharers and anyone they cover (AC-9a).</summary>
    public IReadOnlyList<PersonId> HoldersOf(Designation designation, DateOnly date) =>
        [.. ActivePlacements(date).Where(p => DesignationOf(p.Position, date) == designation).Select(p => p.Person).Distinct()];

    public IReadOnlyList<Designation> DesignationsOf(PersonId person, DateOnly date) =>
        [.. ActivePlacements(date).Where(p => p.Person == person).Select(p => DesignationOf(p.Position, date)).OfType<Designation>().Distinct()];

    /// <summary>The effective calendar of the person's primary placement's location on the date (AC-4c).</summary>
    public CalendarId? WorkCalendarOf(PersonId person, DateOnly date) =>
        ActivePlacements(date).FirstOrDefault(p => p.IsPrimary && p.Person == person) is { } primary ? EffectiveCalendar(primary.Location, date) : null;

    private IEnumerable<PlacementDetails> ActivePlacements(DateOnly date) => placements.Values.Select(p => p.At(date)?.Details).OfType<PlacementDetails>();

    private Designation? DesignationOf(PositionId position, DateOnly date) =>
        positions.GetValueOrDefault(position)?.At(date)?.Details.Unit is { } unit ? units.GetValueOrDefault(unit)?.At(date)?.Details.Designation : null;
}
