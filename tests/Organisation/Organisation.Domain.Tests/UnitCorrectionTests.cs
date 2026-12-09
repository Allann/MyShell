using MyShell.OrganisationDomain;
using Xunit;
using static Organisation.Domain.Tests.UnitTests;

namespace Organisation.Domain.Tests;

public class UnitCorrectionTests
{
    [Fact]
    public void A_correction_fixes_one_version_for_its_whole_period_and_leaves_the_others()
    {
        var id = UnitId.New();
        var structure = Accept(Structure.Empty.CreateUnit(id, Unit("PYA", name: "Payroll"), Jan1));
        structure = Accept(structure.ChangeUnit(id, Revision.Initial, Unit("PYA", name: "Pay Services"), Mar1));

        structure = Accept(structure.CorrectUnit(id, Revision.Initial.Next(), versionFrom: Jan1, Unit("PAY", name: "Payroll")));

        var january = Assert.Single(structure.UnitsAsAt(Jan1));
        Assert.Equal("PAY", Assert.Single(structure.UnitsAsAt(Mar1.AddDays(-1))).Details.Code.Value);
        Assert.Equal(("PYA", "Pay Services"), (structure.UnitsAsAt(Mar1)[0].Details.Code.Value, structure.UnitsAsAt(Mar1)[0].Details.Name.Value));
        Assert.Equal(Revision.Initial.Next().Next(), january.Revision);
    }

    [Fact]
    public void A_correction_must_name_the_first_day_of_a_recorded_version()
    {
        var id = UnitId.New();
        var structure = Accept(Structure.Empty.CreateUnit(id, Unit("PAY"), Jan1));

        Assert.Equal(Rejection.NoVersionFrom, Reject(structure.CorrectUnit(id, Revision.Initial, Mar1, Unit("PAY", name: "Fixed"))));
        Assert.Equal(Rejection.UnknownUnit, Reject(structure.CorrectUnit(UnitId.New(), Revision.Initial, Jan1, Unit("PAY"))));
        Assert.Equal(Rejection.StaleRevision, Reject(structure.CorrectUnit(id, Revision.Initial.Next(), Jan1, Unit("PAY"))));
    }

    [Fact]
    public void A_correction_is_validated_like_any_other_edit()
    {
        var (top, child, other) = (UnitId.New(), UnitId.New(), UnitId.New());
        var structure = Accept(Structure.Empty.CreateUnit(top, Unit("TOP"), Jan1));
        structure = Accept(structure.CreateUnit(child, Unit("CHILD", top), Jan1));
        structure = Accept(structure.CreateUnit(other, Unit("LATE"), Mar1));

        Assert.Equal(Rejection.DuplicateCode, Reject(structure.CorrectUnit(top, Revision.Initial, Jan1, Unit("child"))));
        Assert.Equal(Rejection.Cycle, Reject(structure.CorrectUnit(top, Revision.Initial, Jan1, Unit("TOP", child))));
        Assert.Equal(Rejection.UnknownParent, Reject(structure.CorrectUnit(child, Revision.Initial, Jan1, Unit("CHILD", other))));
    }
}
