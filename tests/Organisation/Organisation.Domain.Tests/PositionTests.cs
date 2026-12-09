using MyShell.OrganisationDomain;
using Xunit;
using static Organisation.Domain.Tests.UnitTests;

namespace Organisation.Domain.Tests;

public class PositionTests
{
    internal static PositionDetails Position(string code, UnitId unit, bool head = false, decimal fte = 1m, PositionId? reportsTo = null) =>
        new(Code.Parse(code)!.Value, Name.Parse(code + " title")!.Value, Fte.Parse(fte)!.Value, unit, head, reportsTo);

    private static (Structure Structure, UnitId Unit) WithUnit()
    {
        var unit = UnitId.New();
        return (Accept(Structure.Empty.CreateUnit(unit, Unit("OPS"), Jan1)), unit);
    }

    [Fact]
    public void A_position_in_an_open_unit_exists_from_its_effective_date()
    {
        var (structure, unit) = WithUnit();
        var id = PositionId.New();

        structure = Accept(structure.CreatePosition(id, Position("P1", unit), Mar1));

        Assert.Empty(structure.PositionsAsAt(Mar1.AddDays(-1)));
        var position = Assert.Single(structure.PositionsAsAt(Mar1));
        Assert.Equal((id, unit, Revision.Initial), (position.Id, position.Details.Unit, position.Revision));
    }

    [Fact]
    public void A_position_needs_a_unit_open_throughout_its_dates()
    {
        var (structure, unit) = WithUnit();

        Assert.Equal(Rejection.UnknownUnit, Reject(structure.CreatePosition(PositionId.New(), Position("P1", UnitId.New()), Mar1)));
        Assert.Equal(Rejection.UnknownUnit, Reject(structure.CreatePosition(PositionId.New(), Position("P1", unit), Jan1.AddDays(-1))));
    }

    [Fact]
    public void Position_codes_are_unique_but_separate_from_unit_codes()
    {
        var (structure, unit) = WithUnit();
        structure = Accept(structure.CreatePosition(PositionId.New(), Position("P1", unit), Jan1));

        Assert.Equal(Rejection.DuplicateCode, Reject(structure.CreatePosition(PositionId.New(), Position("p1", unit), Mar1)));
        Accept(structure.CreatePosition(PositionId.New(), Position("OPS", unit), Mar1));
    }

    [Fact]
    public void A_unit_has_at_most_one_head_position_on_any_date()
    {
        var (structure, unit) = WithUnit();
        structure = Accept(structure.CreatePosition(PositionId.New(), Position("HEAD", unit, head: true), Mar1));

        Assert.Equal(Rejection.SecondHead, Reject(structure.CreatePosition(PositionId.New(), Position("HEAD2", unit, head: true), Mar1.AddDays(5))));
        Assert.Equal(Rejection.SecondHead, Reject(structure.CreatePosition(PositionId.New(), Position("HEAD2", unit, head: true), Jan1)));
        Accept(structure.CreatePosition(PositionId.New(), Position("STAFF", unit), Mar1));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-0.5)]
    [InlineData(0.123)]
    public void An_fte_must_be_positive_with_at_most_two_decimal_places(double value) =>
        Assert.Null(Fte.Parse((decimal)value));

    [Fact]
    public void A_unit_cannot_close_while_a_position_in_it_is_open_after_its_last_day()
    {
        var (structure, unit) = WithUnit();
        structure = Accept(structure.CreatePosition(PositionId.New(), Position("P1", unit), Jan1));

        Assert.Equal(Rejection.OpenPositions, Reject(structure.CloseUnit(unit, Revision.Initial, Mar1)));
    }
}
