using MyShell.OrganisationDomain;
using Xunit;
using static Organisation.Domain.Tests.LocationTests;
using static Organisation.Domain.Tests.UnitTests;

namespace Organisation.Domain.Tests;

public class LocationCalendarTests
{
    private static readonly CalendarId Aussie = CalendarId.New(), France = CalendarId.New();

    private static Structure WithCalendars() => Structure.Empty
        .KnowCalendar(Aussie, version: 1, Code.Parse("AUS")!.Value, Name.Parse("Aussie")!.Value)
        .KnowCalendar(France, version: 1, Code.Parse("FRA")!.Value, Name.Parse("France")!.Value);

    [Fact]
    public void A_location_can_only_reference_a_calendar_in_the_replica()
    {
        Assert.Equal(Rejection.UnknownCalendar, Reject(WithCalendars().CreateLocation(LocationId.New(), Location("BNE", calendar: CalendarId.New()), Jan1)));
        Accept(WithCalendars().CreateLocation(LocationId.New(), Location("BNE", calendar: Aussie), Jan1));
    }

    [Fact]
    public void A_location_without_its_own_calendar_inherits_its_nearest_ancestors()
    {
        var (site, building, floor) = (LocationId.New(), LocationId.New(), LocationId.New());
        var s = Accept(WithCalendars().CreateLocation(site, Location("BNE", calendar: Aussie), Jan1));
        s = Accept(s.CreateLocation(building, Location("B1", site, LocationType.Building), Jan1));
        s = Accept(s.CreateLocation(floor, Location("F1", building, LocationType.Floor), Jan1));

        Assert.Equal(Aussie, s.EffectiveCalendar(floor, Mar1));

        s = Accept(s.ChangeLocation(building, Revision.Initial, Location("B1", site, LocationType.Building, calendar: France), Mar1));
        Assert.Equal(Aussie, s.EffectiveCalendar(floor, Jan1));
        Assert.Equal(France, s.EffectiveCalendar(floor, Mar1));
        Assert.Equal(Aussie, s.EffectiveCalendar(site, Mar1));
    }

    [Fact]
    public void A_location_with_no_calendar_anywhere_up_its_tree_has_none() =>
        Assert.Null(Accept(WithCalendars().CreateLocation(LocationId.New(), Location("BNE"), Jan1)).EffectiveCalendar(LocationId.New(), Jan1));

    [Fact]
    public void A_retired_calendar_flags_its_locations_and_keeps_its_name()
    {
        var site = LocationId.New();
        var s = Accept(WithCalendars().CreateLocation(site, Location("BNE", calendar: Aussie), Jan1));

        s = s.RetireCalendar(Aussie, version: 2);

        Assert.True(s.LocationsAsAt(Mar1).Single().NeedsAttention);
        Assert.Equal(("Aussie", true), (s.Calendar(Aussie)!.Name.Value, s.Calendar(Aussie)!.IsRetired));
    }

    [Fact]
    public void A_retired_calendar_cannot_be_newly_assigned_but_its_locations_can_still_be_edited()
    {
        var (site, other) = (LocationId.New(), LocationId.New());
        var s = Accept(WithCalendars().CreateLocation(site, Location("BNE", calendar: Aussie), Jan1));
        s = Accept(s.CreateLocation(other, Location("PAR", calendar: France), Jan1));
        s = s.RetireCalendar(Aussie, version: 2);

        Assert.Equal(Rejection.RetiredCalendar, Reject(s.ChangeLocation(other, Revision.Initial, Location("PAR", calendar: Aussie), Mar1)));
        Assert.Equal(Rejection.RetiredCalendar, Reject(s.CreateLocation(LocationId.New(), Location("SYD", calendar: Aussie), Mar1)));
        Accept(s.ChangeLocation(site, Revision.Initial, Location("BNE2", calendar: Aussie), Mar1));
    }

    [Fact]
    public void Duplicate_or_older_calendar_facts_change_nothing()
    {
        var s = WithCalendars().KnowCalendar(Aussie, version: 3, Code.Parse("AUS")!.Value, Name.Parse("Aussie renamed")!.Value);

        s = s.KnowCalendar(Aussie, version: 2, Code.Parse("AUS")!.Value, Name.Parse("Stale")!.Value).RetireCalendar(Aussie, version: 3);

        Assert.Equal(("Aussie renamed", false), (s.Calendar(Aussie)!.Name.Value, s.Calendar(Aussie)!.IsRetired));
    }
}
