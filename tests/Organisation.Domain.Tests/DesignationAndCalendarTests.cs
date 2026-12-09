using MyShell.OrganisationDomain;
using Xunit;
using static Organisation.Domain.Tests.LocationTests;
using static Organisation.Domain.Tests.PlacementTests;
using static Organisation.Domain.Tests.PositionTests;
using static Organisation.Domain.Tests.UnitTests;

namespace Organisation.Domain.Tests;

public class DesignationAndCalendarTests
{
    private static readonly Designation Hr = Designation.Parse("hr")!.Value;

    private static UnitDetails Designated(string code, Designation? designation) => Unit(code) with { Designation = designation };

    [Fact]
    public void A_designation_is_held_by_at_most_one_unit_at_a_time()
    {
        var (people, other) = (UnitId.New(), UnitId.New());
        var s = Accept(Structure.Empty.CreateUnit(people, Designated("PC", Hr), Jan1));

        Assert.Equal(Rejection.DuplicateDesignation, Reject(s.CreateUnit(other, Designated("OTHER", Designation.Parse("HR")), Mar1)));
        s = Accept(s.CreateUnit(other, Designated("OTHER", null), Jan1));
        Assert.Equal(Rejection.DuplicateDesignation, Reject(s.ChangeUnit(other, Revision.Initial, Designated("OTHER", Hr), Mar1)));
    }

    [Fact]
    public void Everyone_filling_a_position_in_the_designated_unit_holds_it_including_acting_occupants()
    {
        var x = Build();
        var actor = PersonId.New();
        var s = Accept(x.Structure.ChangeUnit(x.Ops, Revision.Initial, Designated("OPS", Hr), Mar1));
        s = s.KnowPerson(actor, 1, Name.Parse("Actor")!.Value, Jan1, null);
        var ann = PlacementId.New();
        s = Accept(s.StartPlacement(ann, Placement(x.Ann, x.Staff, x.Brisbane), Jan1, null));
        s = Accept(s.StartPlacement(PlacementId.New(), Placement(actor, x.Staff, x.Brisbane, primary: false, type: PlacementType.Acting, covers: ann), Mar1.AddDays(10), Mar1.AddDays(20)));

        Assert.Empty(s.HoldersOf(Hr, Jan1));
        Assert.Equal([x.Ann], s.HoldersOf(Hr, Mar1));
        Assert.Equal(new HashSet<PersonId> { x.Ann, actor }, s.HoldersOf(Hr, Mar1.AddDays(10)).ToHashSet());
        Assert.Equal([Hr], s.DesignationsOf(x.Ann, Mar1));
        Assert.Empty(s.DesignationsOf(x.Bob, Mar1));
    }

    [Fact]
    public void Designation_names_must_be_present_and_compare_without_case()
    {
        Assert.Null(Designation.Parse(" "));
        Assert.Equal(Hr, Designation.Parse("HR"));
    }

    [Fact]
    public void A_persons_work_calendar_is_the_effective_calendar_of_their_primary_placements_location()
    {
        var x = Build();
        var (aussie, floor) = (CalendarId.New(), LocationId.New());
        var s = x.Structure.KnowCalendar(aussie, 1, Code.Parse("AUS")!.Value, Name.Parse("Aussie")!.Value);
        s = Accept(s.ChangeLocation(x.Brisbane, Revision.Initial, Location("BNE", calendar: aussie), Jan1));
        s = Accept(s.CreateLocation(floor, Location("F1", x.Brisbane, LocationType.Floor), Jan1));
        s = Accept(s.LinkUnitLocation(x.Ops, floor, Jan1));
        s = Accept(s.StartPlacement(PlacementId.New(), Placement(x.Ann, x.Staff, floor), Jan1, null));
        s = Accept(s.StartPlacement(PlacementId.New(), Placement(x.Bob, x.Lead, x.Brisbane, primary: false), Jan1, null));

        Assert.Equal(aussie, s.WorkCalendarOf(x.Ann, Mar1));
        Assert.Null(s.WorkCalendarOf(x.Bob, Mar1));
    }
}
