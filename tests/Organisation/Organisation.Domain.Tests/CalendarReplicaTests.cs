using MyShell.OrganisationDomain;
using Xunit;
using static Organisation.Domain.Tests.LocationTests;
using static Organisation.Domain.Tests.UnitTests;

namespace Organisation.Domain.Tests;

/// <summary>Event delivery, Organisation changes: the calendar copy is fed by Calendar's snapshot and events (AC-9, AC-12).</summary>
public class CalendarReplicaTests
{
    private static readonly CalendarId Aussie = CalendarId.New(), France = CalendarId.New(), Gone = CalendarId.New();
    private static Name N(string value) => Name.Parse(value)!.Value;
    private static CalendarCopy Copy(CalendarId id, long version, string name, bool active = true, bool retired = false) => new(id, version, N(name), active, retired);

    [Fact]
    public void An_inactive_calendar_shows_as_inactive_but_neither_flags_locations_nor_blocks_assignment()
    {
        var s = Structure.Empty.ApplyCalendar(Copy(Aussie, 1, "Aussie", active: false));
        var site = LocationId.New();
        s = Accept(s.CreateLocation(site, Location("BNE", calendar: Aussie), Jan1));
        Assert.Equal((false, false), (s.Calendar(Aussie)!.IsActive, s.Calendar(Aussie)!.IsRetired));
        Assert.False(s.LocationsAsAt(Jan1).Single().NeedsAttention);
    }

    [Fact]
    public void A_change_renames_and_reactivates_and_an_older_version_changes_nothing()
    {
        var s = Structure.Empty.ApplyCalendar(Copy(Aussie, 1, "Aussie", active: false)).ApplyCalendar(Copy(Aussie, 3, "Aussie renamed"));
        s = s.ApplyCalendar(Copy(Aussie, 2, "Stale", active: false));
        Assert.Equal(("Aussie renamed", true, 3L), (s.Calendar(Aussie)!.Name.Value, s.Calendar(Aussie)!.IsActive, s.ToDocument().Calendars.Single().Version));
    }

    [Fact]
    public void A_retirement_of_a_calendar_not_yet_known_records_it_retired_by_name()
    {
        var s = Structure.Empty.ApplyCalendar(Copy(Aussie, 4, "Aussie", retired: true));
        Assert.Equal(("Aussie", true), (s.Calendar(Aussie)!.Name.Value, s.Calendar(Aussie)!.IsRetired));
    }

    [Fact]
    public void Retirement_is_final_in_the_copy()
    {
        var s = Structure.Empty.ApplyCalendar(Copy(Aussie, 2, "Aussie", retired: true)).ApplyCalendar(Copy(Aussie, 3, "Aussie again"));
        Assert.True(s.Calendar(Aussie)!.IsRetired);
    }

    [Fact]
    public void Bootstrapping_makes_the_copy_exactly_the_snapshot_keeping_used_calendars_missing_from_it_as_retired()
    {
        var site = LocationId.New();
        var s = Structure.Empty.ApplyCalendar(Copy(Gone, 1, "Gone")).ApplyCalendar(Copy(France, 1, "Unused"));
        s = Accept(s.CreateLocation(site, Location("BNE", calendar: Gone), Jan1));

        s = s.BootstrapCalendars([Copy(Aussie, 5, "Aussie"), Copy(France, 2, "France", active: false)]);

        Assert.Equal(["Aussie", "France", "Gone"], s.ToDocument().Calendars.Select(c => c.Name.Value).Order());
        Assert.Equal((false, false), (s.Calendar(France)!.IsActive, s.Calendar(France)!.IsRetired));
        Assert.True(s.Calendar(Gone)!.IsRetired);
        Assert.True(s.LocationsAsAt(Jan1).Single().NeedsAttention);
    }

    [Fact]
    public void Bootstrapping_replaces_what_is_known_even_by_an_older_version_that_is_not_retired()
    {
        // Calendar was reset, which retired the calendar in the copy, and then its earlier data was put back.
        var s = Structure.Empty.ApplyCalendar(Copy(Aussie, 7, "Aussie later", retired: true));

        s = s.BootstrapCalendars([Copy(Aussie, 2, "Aussie")]);

        Assert.Equal(("Aussie", false), (s.Calendar(Aussie)!.Name.Value, s.Calendar(Aussie)!.IsRetired));
    }

    [Fact]
    public void Bootstrapping_drops_calendars_no_location_uses_that_the_snapshot_does_not_hold()
    {
        var s = Structure.Empty.ApplyCalendar(Copy(Gone, 1, "Gone")).BootstrapCalendars([Copy(Aussie, 1, "Aussie")]);
        Assert.Null(s.Calendar(Gone));
        Assert.NotNull(s.Calendar(Aussie));
    }
}
