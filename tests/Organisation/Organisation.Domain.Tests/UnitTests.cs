using MyShell.OrganisationDomain;
using Xunit;

namespace Organisation.Domain.Tests;

public class UnitTests
{
    internal static readonly DateOnly Jan1 = new(2026, 1, 1);
    internal static readonly DateOnly Mar1 = new(2026, 3, 1);

    internal static UnitDetails Unit(string code, UnitId? parent = null, string? name = null, UnitType type = UnitType.Team) =>
        new(Code.Parse(code)!.Value, Name.Parse(name ?? code)!.Value, type, parent);

    internal static Structure Accept(Result<Structure> result) =>
        Assert.IsType<Result<Structure>.Accepted>(result).Value;

    internal static Rejection Reject(Result<Structure> result) =>
        Assert.IsType<Result<Structure>.Rejected>(result).Reason;

    [Fact]
    public void A_created_unit_exists_from_its_effective_date_and_not_before()
    {
        var id = UnitId.New();
        var structure = Accept(Structure.Empty.CreateUnit(id, Unit("ACME", type: UnitType.Company), Mar1));

        Assert.Empty(structure.UnitsAsAt(Mar1.AddDays(-1)));
        var unit = Assert.Single(structure.UnitsAsAt(Mar1));
        Assert.Equal(id, unit.Id);
        Assert.Equal("ACME", unit.Details.Code.Value);
        Assert.Equal(Revision.Initial, unit.Revision);
    }

    [Fact]
    public void A_unit_code_already_in_use_is_rejected_regardless_of_case()
    {
        var structure = Accept(Structure.Empty.CreateUnit(UnitId.New(), Unit("ACME"), Jan1));

        Assert.Equal(Rejection.DuplicateCode, Reject(structure.CreateUnit(UnitId.New(), Unit("acme"), Mar1)));
    }

    [Fact]
    public void A_parent_must_be_a_unit_open_on_the_effective_date()
    {
        var parent = UnitId.New();
        var structure = Accept(Structure.Empty.CreateUnit(parent, Unit("ACME"), Mar1));

        Assert.Equal(Rejection.UnknownParent, Reject(structure.CreateUnit(UnitId.New(), Unit("OPS", UnitId.New()), Mar1)));
        Assert.Equal(Rejection.UnknownParent, Reject(structure.CreateUnit(UnitId.New(), Unit("OPS", parent), Jan1)));
        Accept(structure.CreateUnit(UnitId.New(), Unit("OPS", parent), Mar1));
    }

    [Fact]
    public void Changing_a_unit_from_a_date_keeps_its_earlier_history_and_its_id()
    {
        var id = UnitId.New();
        var structure = Accept(Structure.Empty.CreateUnit(id, Unit("PAY", name: "Payroll"), Jan1));

        structure = Accept(structure.ChangeUnit(id, Revision.Initial, Unit("PAYS", name: "Pay Services"), Mar1));

        var before = Assert.Single(structure.UnitsAsAt(Mar1.AddDays(-1)));
        var after = Assert.Single(structure.UnitsAsAt(Mar1));
        Assert.Equal(("PAY", "Payroll"), (before.Details.Code.Value, before.Details.Name.Value));
        Assert.Equal(("PAYS", "Pay Services"), (after.Details.Code.Value, after.Details.Name.Value));
        Assert.Equal(id, after.Id);
        Assert.Equal(Revision.Initial.Next(), after.Revision);
    }

    [Fact]
    public void Fields_changed_from_a_date_carry_forward_through_later_recorded_versions()
    {
        var (oldParent, newParent, team) = (UnitId.New(), UnitId.New(), UnitId.New());
        var feb1 = new DateOnly(2026, 2, 1);
        var structure = Accept(Structure.Empty.CreateUnit(oldParent, Unit("OLD"), Jan1));
        structure = Accept(structure.CreateUnit(newParent, Unit("NEW"), Jan1));
        structure = Accept(structure.CreateUnit(team, Unit("PAY", oldParent, "Payroll"), Jan1));
        structure = Accept(structure.ChangeUnit(team, Revision.Initial, Unit("PAY", oldParent, "Pay Services"), Mar1));

        structure = Accept(structure.ChangeUnit(team, Revision.Initial.Next(), Unit("PAY", newParent, "Payroll"), feb1));

        var february = structure.UnitsAsAt(feb1).Single(u => u.Id == team).Details;
        var march = structure.UnitsAsAt(Mar1).Single(u => u.Id == team).Details;
        Assert.Equal((newParent, "Payroll"), (february.Parent, february.Name.Value));
        Assert.Equal((newParent, "Pay Services"), (march.Parent, march.Name.Value));
    }

    [Fact]
    public void A_carried_forward_code_must_be_free_on_the_later_versions_dates_too()
    {
        var (team, other) = (UnitId.New(), UnitId.New());
        var feb1 = new DateOnly(2026, 2, 1);
        var structure = Accept(Structure.Empty.CreateUnit(team, Unit("PAY", name: "Payroll"), Jan1));
        structure = Accept(structure.ChangeUnit(team, Revision.Initial, Unit("PAY", name: "Pay Services"), Mar1));
        structure = Accept(structure.CreateUnit(other, Unit("WAGES"), Mar1));

        Assert.Equal(Rejection.DuplicateCode, Reject(structure.ChangeUnit(team, Revision.Initial.Next(), Unit("WAGES", name: "Payroll"), feb1)));
    }

    [Fact]
    public void A_change_made_against_an_old_revision_is_rejected()
    {
        var id = UnitId.New();
        var structure = Accept(Structure.Empty.CreateUnit(id, Unit("PAY"), Jan1));
        structure = Accept(structure.ChangeUnit(id, Revision.Initial, Unit("PAY", name: "Renamed"), Mar1));

        Assert.Equal(Rejection.StaleRevision, Reject(structure.ChangeUnit(id, Revision.Initial, Unit("PAY", name: "Clash"), Mar1)));
    }

    [Fact]
    public void A_change_cannot_take_a_code_another_unit_holds_on_those_dates()
    {
        var id = UnitId.New();
        var structure = Accept(Structure.Empty.CreateUnit(id, Unit("PAY"), Jan1));
        structure = Accept(structure.CreateUnit(UnitId.New(), Unit("HR"), Jan1));

        Assert.Equal(Rejection.DuplicateCode, Reject(structure.ChangeUnit(id, Revision.Initial, Unit("hr"), Mar1)));
    }

    [Fact]
    public void Moving_a_unit_under_itself_or_its_descendant_is_rejected()
    {
        var (top, middle, bottom) = (UnitId.New(), UnitId.New(), UnitId.New());
        var structure = Accept(Structure.Empty.CreateUnit(top, Unit("TOP"), Jan1));
        structure = Accept(structure.CreateUnit(middle, Unit("MID", top), Jan1));
        structure = Accept(structure.CreateUnit(bottom, Unit("BOT", middle), Jan1));

        Assert.Equal(Rejection.Cycle, Reject(structure.ChangeUnit(top, Revision.Initial, Unit("TOP", bottom), Mar1)));
        Assert.Equal(Rejection.Cycle, Reject(structure.ChangeUnit(top, Revision.Initial, Unit("TOP", top), Mar1)));
    }

    [Fact]
    public void Moving_a_unit_changes_its_parent_only_from_the_effective_date()
    {
        var (a, b, team) = (UnitId.New(), UnitId.New(), UnitId.New());
        var structure = Accept(Structure.Empty.CreateUnit(a, Unit("A"), Jan1));
        structure = Accept(structure.CreateUnit(b, Unit("B"), Jan1));
        structure = Accept(structure.CreateUnit(team, Unit("TEAM", a), Jan1));

        structure = Accept(structure.ChangeUnit(team, Revision.Initial, Unit("TEAM", b), Mar1));

        Assert.Equal(a, structure.UnitsAsAt(Jan1).Single(u => u.Id == team).Details.Parent);
        Assert.Equal(b, structure.UnitsAsAt(Mar1).Single(u => u.Id == team).Details.Parent);
    }

    [Fact]
    public void Changing_an_unknown_unit_or_from_before_it_existed_is_rejected()
    {
        var id = UnitId.New();
        var structure = Accept(Structure.Empty.CreateUnit(id, Unit("PAY"), Mar1));

        Assert.Equal(Rejection.UnknownUnit, Reject(structure.ChangeUnit(UnitId.New(), Revision.Initial, Unit("X"), Mar1)));
        Assert.Equal(Rejection.NotOpen, Reject(structure.ChangeUnit(id, Revision.Initial, Unit("PAY"), Jan1)));
    }

    [Fact]
    public void A_closed_unit_exists_up_to_its_last_day_and_not_after()
    {
        var id = UnitId.New();
        var structure = Accept(Structure.Empty.CreateUnit(id, Unit("PAY"), Jan1));

        structure = Accept(structure.CloseUnit(id, Revision.Initial, lastDay: Mar1));

        Assert.Single(structure.UnitsAsAt(Mar1));
        Assert.Empty(structure.UnitsAsAt(Mar1.AddDays(1)));
    }

    [Fact]
    public void A_unit_cannot_close_while_a_child_unit_is_open_after_its_last_day()
    {
        var (parent, child) = (UnitId.New(), UnitId.New());
        var structure = Accept(Structure.Empty.CreateUnit(parent, Unit("OPS"), Jan1));
        structure = Accept(structure.CreateUnit(child, Unit("TEAM", parent), Jan1));

        Assert.Equal(Rejection.OpenChildUnits, Reject(structure.CloseUnit(parent, Revision.Initial, Mar1)));

        structure = Accept(structure.CloseUnit(child, Revision.Initial, Mar1));
        Accept(structure.CloseUnit(parent, Revision.Initial, Mar1));
    }

    [Fact]
    public void Closing_checks_the_revision_and_that_the_unit_is_open_on_its_last_day()
    {
        var id = UnitId.New();
        var structure = Accept(Structure.Empty.CreateUnit(id, Unit("PAY"), Mar1));

        Assert.Equal(Rejection.StaleRevision, Reject(structure.CloseUnit(id, Revision.Initial.Next(), Mar1)));
        Assert.Equal(Rejection.NotOpen, Reject(structure.CloseUnit(id, Revision.Initial, Jan1)));
        Assert.Equal(Rejection.UnknownUnit, Reject(structure.CloseUnit(UnitId.New(), Revision.Initial, Mar1)));
    }

    [Fact]
    public void A_closed_units_code_can_be_reused_after_its_last_day()
    {
        var id = UnitId.New();
        var structure = Accept(Structure.Empty.CreateUnit(id, Unit("PAY"), Jan1));
        structure = Accept(structure.CloseUnit(id, Revision.Initial, Mar1));

        Assert.Equal(Rejection.DuplicateCode, Reject(structure.CreateUnit(UnitId.New(), Unit("PAY"), Mar1)));
        Accept(structure.CreateUnit(UnitId.New(), Unit("PAY"), Mar1.AddDays(1)));
    }
}
