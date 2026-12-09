using MyShell.OrganisationDomain;
using Xunit;
using static Organisation.Domain.Tests.UnitTests;

namespace Organisation.Domain.Tests;

public class LocationTests
{
    internal static LocationDetails Location(string code, LocationId? parent = null, LocationType type = LocationType.Site, CalendarId? calendar = null, string? zone = null) =>
        new(Code.Parse(code)!.Value, Name.Parse(code + " name")!.Value, type, parent, Address: null, zone is null ? null : Zone.Parse(zone), calendar);

    [Fact]
    public void A_created_location_exists_from_its_effective_date()
    {
        var id = LocationId.New();
        var s = Accept(Structure.Empty.CreateLocation(id, Location("BNE"), Mar1));

        Assert.Empty(s.LocationsAsAt(Mar1.AddDays(-1)));
        var location = Assert.Single(s.LocationsAsAt(Mar1));
        Assert.Equal((id, "BNE", Revision.Initial), (location.Id, location.Details.Code.Value, location.Revision));
    }

    [Fact]
    public void Location_codes_are_unique_and_parents_must_be_open()
    {
        var site = LocationId.New();
        var s = Accept(Structure.Empty.CreateLocation(site, Location("BNE"), Mar1));

        Assert.Equal(Rejection.DuplicateCode, Reject(s.CreateLocation(LocationId.New(), Location("bne"), Mar1)));
        Assert.Equal(Rejection.UnknownParent, Reject(s.CreateLocation(LocationId.New(), Location("B1", site, LocationType.Building), Jan1)));
        Accept(s.CreateLocation(LocationId.New(), Location("B1", site, LocationType.Building), Mar1));
    }

    [Fact]
    public void Moving_a_location_under_its_own_descendant_is_rejected_and_revisions_are_checked()
    {
        var (site, building) = (LocationId.New(), LocationId.New());
        var s = Accept(Structure.Empty.CreateLocation(site, Location("BNE"), Jan1));
        s = Accept(s.CreateLocation(building, Location("B1", site, LocationType.Building), Jan1));

        Assert.Equal(Rejection.Cycle, Reject(s.ChangeLocation(site, Revision.Initial, Location("BNE", building), Mar1)));
        s = Accept(s.ChangeLocation(building, Revision.Initial, Location("B1", null, LocationType.Building), Mar1));
        Assert.Equal(Rejection.StaleRevision, Reject(s.ChangeLocation(building, Revision.Initial, Location("B1"), Mar1)));
        Assert.Equal(site, s.LocationsAsAt(Jan1).Single(l => l.Id == building).Details.Parent);
        Assert.Null(s.LocationsAsAt(Mar1).Single(l => l.Id == building).Details.Parent);
    }

    [Fact]
    public void A_correction_fixes_one_location_version_in_place()
    {
        var site = LocationId.New();
        var s = Accept(Structure.Empty.CreateLocation(site, Location("BNE"), Jan1));

        s = Accept(s.CorrectLocation(site, Revision.Initial, Jan1, Location("BNE", zone: "Australia/Brisbane")));

        Assert.NotNull(s.LocationsAsAt(Mar1).Single().Details.Zone);
    }

    [Fact]
    public void A_location_cannot_close_while_a_child_location_is_open_after_its_last_day()
    {
        var (site, building) = (LocationId.New(), LocationId.New());
        var s = Accept(Structure.Empty.CreateLocation(site, Location("BNE"), Jan1));
        s = Accept(s.CreateLocation(building, Location("B1", site, LocationType.Building), Jan1));

        Assert.Equal(Rejection.OpenChildLocations, Reject(s.CloseLocation(site, Revision.Initial, Mar1)));
        s = Accept(s.CloseLocation(building, Revision.Initial, Mar1));
        s = Accept(s.CloseLocation(site, Revision.Initial, Mar1));
        Assert.Empty(s.LocationsAsAt(Mar1.AddDays(1)));
    }

    [Fact]
    public void A_time_zone_must_be_a_known_zone() => Assert.Null(Zone.Parse("Not/AZone"));
}
