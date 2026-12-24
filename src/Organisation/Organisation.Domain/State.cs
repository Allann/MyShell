using System.Collections.Immutable;

namespace MyShell.OrganisationDomain;

/// <summary>Everything Organisation holds, as one immutable value behind <see cref="Structure"/>.</summary>
internal sealed record State(
    ImmutableDictionary<UnitId, Entity<UnitId, UnitDetails>> Units,
    ImmutableDictionary<PositionId, Entity<PositionId, PositionDetails>> Positions,
    ImmutableDictionary<LocationId, Entity<LocationId, LocationDetails>> Locations,
    ImmutableList<UnitLocationLink> Links,
    ImmutableDictionary<PlacementId, Entity<PlacementId, PlacementDetails>> Placements,
    ImmutableDictionary<CalendarId, CalendarReplica> Calendars,
    ImmutableDictionary<PersonId, PersonReplica> People,
    ImmutableDictionary<LoginSubject, PersonId> Logins,
    bool FedByPeople = false)
{
    public static State Empty { get; } = new([], [], [], [], [], [], [], []);
}

/// <summary>A declared, effective-dated link: the unit operates at the location during the period.</summary>
internal sealed record UnitLocationLink(UnitId Unit, LocationId Location, Period Period);

/// <summary>Organisation's copy of the calendar facts it needs: enough to pick and show a calendar.</summary>
internal sealed record CalendarReplica(CalendarId Id, long Version, Name Name, bool IsActive, bool IsRetired);

/// <summary>Organisation's copy of a person's published profile: name, current employment dates and how People knows them.</summary>
internal sealed record PersonReplica(PersonId Id, long Version, Name Name, DateOnly? Start, DateOnly? End, PersonStanding Standing = PersonStanding.Known)
{
    public bool ActiveOn(DateOnly date) => Start is { } start && start <= date && (End is not { } end || date <= end);
}
