using System.Collections.Immutable;

namespace MyShell.OrganisationDomain;

/// <summary>What a location is during one version of its history, including its own calendar link.</summary>
public sealed record LocationDetails(Code Code, Name Name, LocationType Type, LocationId? Parent, string? Address, Zone? Zone, CalendarId? Calendar);

/// <summary>A location as it stands on one date. <paramref name="NeedsAttention"/>: its own calendar has been retired (AC-4d).</summary>
public sealed record LocationView(LocationId Id, Revision Revision, LocationDetails Details, bool NeedsAttention);

/// <summary>A calendar as Organisation knows it from Calendar's published facts.</summary>
public sealed record CalendarView(CalendarId Id, Name Name, bool IsActive, bool IsRetired);

/// <summary>Calendar's published state of one calendar, as carried by its events and snapshot.</summary>
public sealed record CalendarCopy(CalendarId Id, long Version, Name Name, bool IsActive, bool IsRetired);

/// <summary>Locations (the physical view), their calendar links, the unit–location links and the Calendar replica.</summary>
public sealed partial class Structure
{
    private ImmutableDictionary<LocationId, Entity<LocationId, LocationDetails>> locations => state.Locations;

    private Structure With(Entity<LocationId, LocationDetails> location) => new(state with { Locations = locations.SetItem(location.Id, location) });

    // ---- Locations (AC-4a) ---------------------------------------------------------------

    public Result<Structure> CreateLocation(LocationId id, LocationDetails details, DateOnly from)
    {
        var location = Entity<LocationId, LocationDetails>.Create(id, details, from);
        return CommitLocation(previous: null, location, location.Versions);
    }

    /// <summary>Gives the location new details from <paramref name="from"/> onwards; changed fields carry forward (AC-3a).</summary>
    public Result<Structure> ChangeLocation(LocationId id, Revision expected, LocationDetails details, DateOnly from)
    {
        if (!locations.TryGetValue(id, out var location)) return Rejected(Rejection.UnknownLocation);
        if (location.Revision != expected) return Rejected(Rejection.StaleRevision);
        return location.ChangeFrom(from, details, CarryForward) is { } rewrite
            ? CommitLocation(location, location.With(rewrite.Versions), rewrite.Touched)
            : Rejected(Rejection.NotOpen);
    }

    /// <summary>Fixes the version that starts on <paramref name="versionFrom"/> in place, for its whole period.</summary>
    public Result<Structure> CorrectLocation(LocationId id, Revision expected, DateOnly versionFrom, LocationDetails details)
    {
        if (!locations.TryGetValue(id, out var location)) return Rejected(Rejection.UnknownLocation);
        if (location.Revision != expected) return Rejected(Rejection.StaleRevision);
        return location.Correct(versionFrom, details) is { } rewrite
            ? CommitLocation(location, location.With(rewrite.Versions), rewrite.Touched)
            : Rejected(Rejection.NoVersionFrom);
    }

    /// <summary>Ends the location after <paramref name="lastDay"/>; refused while child locations or unit links remain open later.</summary>
    public Result<Structure> CloseLocation(LocationId id, Revision expected, DateOnly lastDay)
    {
        if (!locations.TryGetValue(id, out var location)) return Rejected(Rejection.UnknownLocation);
        if (location.Revision != expected) return Rejected(Rejection.StaleRevision);
        if (location.At(lastDay) is null) return Rejected(Rejection.NotOpen);
        var after = Period.After(lastDay);
        if (locations.Values.Any(l => l.Overlaps(after, d => d.Parent == id))) return Rejected(Rejection.OpenChildLocations);
        if (placements.Values.Any(p => p.Overlaps(after, d => d.Location == id))) return Rejected(Rejection.OpenPlacements);
        if (state.Links.Any(l => l.Location == id && l.Period.Overlaps(after))) return Rejected(Rejection.OpenUnitLinks);
        return Accepted(With(location.With(location.CloseAfter(lastDay))));
    }

    public IReadOnlyList<LocationView> LocationsAsAt(DateOnly date) =>
        [.. locations.Values.Select(l => (Location: l, Version: l.At(date)))
            .Where(x => x.Version is not null)
            .Select(x => new LocationView(x.Location.Id, x.Location.Revision, x.Version!.Details, IsRetired(x.Version.Details.Calendar)))];

    private Result<Structure> CommitLocation(Entity<LocationId, LocationDetails>? previous, Entity<LocationId, LocationDetails> location, IEnumerable<Dated<LocationDetails>> touched)
    {
        foreach (var version in touched)
        {
            var details = version.Details;
            if (details.Parent == location.Id) return Rejected(Rejection.Cycle);
            if (locations.Values.Any(l => l.Id != location.Id && l.Overlaps(version.Period, d => d.Code.Matches(details.Code)))) return Rejected(Rejection.DuplicateCode);
            if (details.Parent is { } parent && !(locations.GetValueOrDefault(parent)?.OpenThroughout(version.Period) ?? false)) return Rejected(Rejection.UnknownParent);
            if (details.Calendar is { } calendar)
            {
                if (!state.Calendars.ContainsKey(calendar)) return Rejected(Rejection.UnknownCalendar);
                var alreadyAssigned = previous?.Overlaps(version.Period, d => d.Calendar == calendar) ?? false;
                if (IsRetired(calendar) && !alreadyAssigned) return Rejected(Rejection.RetiredCalendar);
            }
        }
        var changed = With(location);
        var affected = new Period(touched.Min(v => v.Period.From), touched.Max(v => v.Period.To));
        return changed.LocationCycleWithin(location.Id, affected) ? Rejected(Rejection.Cycle) : Accepted(changed);
    }

    private static LocationDetails CarryForward(LocationDetails was, LocationDetails now, LocationDetails later) => new(
        now.Code == was.Code ? later.Code : now.Code,
        now.Name == was.Name ? later.Name : now.Name,
        now.Type == was.Type ? later.Type : now.Type,
        now.Parent == was.Parent ? later.Parent : now.Parent,
        now.Address == was.Address ? later.Address : now.Address,
        now.Zone == was.Zone ? later.Zone : now.Zone,
        now.Calendar == was.Calendar ? later.Calendar : now.Calendar);

    private LocationId? ParentOf(LocationId location, DateOnly date) => locations.GetValueOrDefault(location)?.At(date)?.Details.Parent;

    private bool LocationCycleWithin(LocationId id, Period period) => ChangeDatesWithin(period).Any(date =>
    {
        var seen = new HashSet<LocationId>();
        for (var next = ParentOf(id, date); next is { } current; next = ParentOf(current, date))
        {
            if (current == id || !seen.Add(current)) return true;
        }
        return false;
    });

    // ---- Calendars (AC-4c, AC-4d) ----------------------------------------------------------

    /// <summary>The location's own calendar on <paramref name="date"/>, or else its nearest ancestor's.</summary>
    public CalendarId? EffectiveCalendar(LocationId id, DateOnly date)
    {
        var seen = new HashSet<LocationId>();
        for (LocationId? next = id; next is { } current && seen.Add(current); next = ParentOf(current, date))
        {
            if (locations.GetValueOrDefault(current)?.At(date)?.Details.Calendar is { } calendar) return calendar;
        }
        return null;
    }

    /// <summary>Applies Calendar's published state of one calendar. Duplicate or older versions change nothing; retirement is final.</summary>
    public Structure ApplyCalendar(CalendarCopy copy)
    {
        if (state.Calendars.TryGetValue(copy.Id, out var known) && known.Version >= copy.Version) return this;
        var retired = copy.IsRetired || (known?.IsRetired ?? false);
        return new(state with { Calendars = state.Calendars.SetItem(copy.Id, new CalendarReplica(copy.Id, copy.Version, copy.Name, copy.IsActive, retired)) });
    }

    /// <summary>
    /// Makes the copy exactly Calendar's snapshot, whatever versions were known: after Calendar was reset they start over. A calendar
    /// a location uses that the snapshot no longer holds is kept, marked retired, so its locations are flagged; other calendars
    /// missing from it are dropped.
    /// </summary>
    public Structure BootstrapCalendars(IEnumerable<CalendarCopy> snapshot)
    {
        var copies = snapshot.ToDictionary(c => c.Id);
        var used = locations.Values.SelectMany(l => l.Versions).Select(v => v.Details.Calendar).OfType<CalendarId>().ToHashSet();
        var calendars = state.Calendars.Where(c => !copies.ContainsKey(c.Key) && used.Contains(c.Key))
            .ToImmutableDictionary(c => c.Key, c => c.Value with { IsRetired = true });
        return copies.Values.Aggregate(new Structure(state with { Calendars = calendars }), (s, copy) => s.ApplyCalendar(copy));
    }

    /// <summary>Applies an active, unretired calendar at <paramref name="version"/>.</summary>
    public Structure KnowCalendar(CalendarId id, long version, Name name, bool isActive = true) =>
        ApplyCalendar(new(id, version, name, isActive, IsRetired: false));

    /// <summary>Applies <c>calendar.retired</c> to a known calendar: it keeps its name, its locations are flagged and it cannot be newly assigned.</summary>
    public Structure RetireCalendar(CalendarId id, long version) =>
        state.Calendars.TryGetValue(id, out var known) ? ApplyCalendar(new(id, version, known.Name, known.IsActive, IsRetired: true)) : this;

    public CalendarView? Calendar(CalendarId id) =>
        state.Calendars.TryGetValue(id, out var c) ? new CalendarView(c.Id, c.Name, c.IsActive, c.IsRetired) : null;

    private bool IsRetired(CalendarId? calendar) => calendar is { } id && state.Calendars.TryGetValue(id, out var c) && c.IsRetired;

    // ---- Unit–location links (AC-4b) -------------------------------------------------------

    /// <summary>Declares that the unit operates at the location from <paramref name="from"/>; both must be open throughout.</summary>
    public Result<Structure> LinkUnitLocation(UnitId unit, LocationId location, DateOnly from)
    {
        var period = Period.OpenFrom(from);
        if (!UnitOpenThroughout(unit, period)) return Rejected(Rejection.UnknownUnit);
        if (!(locations.GetValueOrDefault(location)?.OpenThroughout(period) ?? false)) return Rejected(Rejection.UnknownLocation);
        if (state.Links.Any(l => l.Unit == unit && l.Location == location && l.Period.Overlaps(period))) return Rejected(Rejection.AlreadyLinked);
        return Accepted(new(state with { Links = state.Links.Add(new UnitLocationLink(unit, location, period)) }));
    }

    /// <summary>Ends the link in force on <paramref name="lastDay"/> after that day.</summary>
    public Result<Structure> UnlinkUnitLocation(UnitId unit, LocationId location, DateOnly lastDay)
    {
        if (state.Links.FirstOrDefault(l => l.Unit == unit && l.Location == location && l.Period.Includes(lastDay)) is not { } link) return Rejected(Rejection.NotLinked);
        var changed = new Structure(state with { Links = state.Links.Replace(link, link with { Period = link.Period with { To = lastDay } }) });
        return changed.PlacementProblemWithin(Period.After(lastDay)) is null ? Accepted(changed) : Rejected(Rejection.LinkInUse);
    }

    public IReadOnlyList<LocationId> LocationsOf(UnitId unit, DateOnly date) =>
        [.. state.Links.Where(l => l.Unit == unit && l.Period.Includes(date)).Select(l => l.Location).Distinct()];

    public IReadOnlyList<UnitId> UnitsAt(LocationId location, DateOnly date) =>
        [.. state.Links.Where(l => l.Location == location && l.Period.Includes(date)).Select(l => l.Unit).Distinct()];
}
