using MyShell.OrganisationDomain;
using Xunit;
using static Organisation.Domain.Tests.LocationTests;
using static Organisation.Domain.Tests.UnitTests;

namespace Organisation.Domain.Tests;

public class UnitLocationTests
{
    private sealed record Setup(Structure Structure, UnitId Sales, UnitId Support, LocationId Brisbane, LocationId Paris);

    private static Setup Build()
    {
        var (sales, support, brisbane, paris) = (UnitId.New(), UnitId.New(), LocationId.New(), LocationId.New());
        var s = Accept(Structure.Empty.CreateUnit(sales, Unit("SALES"), Jan1));
        s = Accept(s.CreateUnit(support, Unit("SUPPORT"), Jan1));
        s = Accept(s.CreateLocation(brisbane, Location("BNE"), Jan1));
        s = Accept(s.CreateLocation(paris, Location("PAR"), Jan1));
        return new(s, sales, support, brisbane, paris);
    }

    [Fact]
    public void Units_and_locations_link_many_to_many_from_a_date_even_without_placements()
    {
        var x = Build();
        var s = Accept(x.Structure.LinkUnitLocation(x.Sales, x.Brisbane, Mar1));
        s = Accept(s.LinkUnitLocation(x.Sales, x.Paris, Jan1));
        s = Accept(s.LinkUnitLocation(x.Support, x.Brisbane, Jan1));

        Assert.Equal([x.Paris], s.LocationsOf(x.Sales, Jan1));
        Assert.Equal(new HashSet<LocationId> { x.Brisbane, x.Paris }, s.LocationsOf(x.Sales, Mar1).ToHashSet());
        Assert.Equal(new HashSet<UnitId> { x.Sales, x.Support }, s.UnitsAt(x.Brisbane, Mar1).ToHashSet());
    }

    [Fact]
    public void A_link_needs_both_sides_open_and_must_not_overlap_an_existing_link()
    {
        var x = Build();
        var s = Accept(x.Structure.LinkUnitLocation(x.Sales, x.Brisbane, Mar1));

        Assert.Equal(Rejection.AlreadyLinked, Reject(s.LinkUnitLocation(x.Sales, x.Brisbane, Mar1.AddDays(3))));
        Assert.Equal(Rejection.UnknownUnit, Reject(s.LinkUnitLocation(UnitId.New(), x.Brisbane, Mar1)));
        Assert.Equal(Rejection.UnknownLocation, Reject(s.LinkUnitLocation(x.Sales, LocationId.New(), Mar1)));
    }

    [Fact]
    public void Removing_a_link_ends_it_after_its_last_day()
    {
        var x = Build();
        var s = Accept(x.Structure.LinkUnitLocation(x.Sales, x.Brisbane, Jan1));

        s = Accept(s.UnlinkUnitLocation(x.Sales, x.Brisbane, lastDay: Mar1));

        Assert.Equal([x.Brisbane], s.LocationsOf(x.Sales, Mar1));
        Assert.Empty(s.LocationsOf(x.Sales, Mar1.AddDays(1)));
        Assert.Equal(Rejection.NotLinked, Reject(s.UnlinkUnitLocation(x.Sales, x.Paris, Mar1)));
    }

    [Fact]
    public void Neither_side_can_close_while_their_link_is_open_after_the_last_day()
    {
        var x = Build();
        var s = Accept(x.Structure.LinkUnitLocation(x.Sales, x.Brisbane, Jan1));

        Assert.Equal(Rejection.OpenUnitLinks, Reject(s.CloseLocation(x.Brisbane, Revision.Initial, Mar1)));
        Assert.Equal(Rejection.OpenUnitLinks, Reject(s.CloseUnit(x.Sales, Revision.Initial, Mar1)));
        s = Accept(s.UnlinkUnitLocation(x.Sales, x.Brisbane, Mar1));
        Accept(s.CloseLocation(x.Brisbane, Revision.Initial, Mar1));
    }
}
