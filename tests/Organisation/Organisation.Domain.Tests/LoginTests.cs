using MyShell.OrganisationDomain;
using Xunit;
using static Organisation.Domain.Tests.LocationTests;
using static Organisation.Domain.Tests.PlacementTests;
using static Organisation.Domain.Tests.PositionTests;
using static Organisation.Domain.Tests.UnitTests;

namespace Organisation.Domain.Tests;

/// <summary>Authentication AC-20 and AC-21: Organisation follows login links, and HR, whoever fills the HR unit, changes it.</summary>
public class LoginTests
{
    private static readonly LoginSubject Administrator = Subject("administrator"), Account = Subject("account-1");

    private static LoginSubject Subject(string value) => LoginSubject.Parse(value)!.Value;

    private static bool MayChange(Structure structure, LoginSubject? subject, DateOnly? on = null) => structure.MayChange(subject, Administrator, on ?? Mar1);

    /// <summary>Ann fills a position in Operations, the HR unit from March.</summary>
    private static Structure WithHr(out PersonId ann)
    {
        var x = Build();
        ann = x.Ann;
        var s = Accept(x.Structure.ChangeUnit(x.Ops, Revision.Initial, Unit("OPS") with { Designation = Designation.Hr }, Mar1));
        return Accept(s.StartPlacement(PlacementId.New(), Placement(x.Ann, x.Staff, x.Brisbane), Jan1, null));
    }

    [Fact]
    public void Whoever_holds_HR_with_a_linked_login_may_change_Organisation()
    {
        var structure = WithHr(out var ann).KnowLogin(Account, ann);

        Assert.True(MayChange(structure, Account));
        Assert.False(MayChange(structure, Account, Mar1.AddDays(-1)));
        Assert.False(MayChange(structure, Subject("someone else")));
        Assert.False(MayChange(structure, null));
    }

    [Fact]
    public void The_installing_administrator_may_until_someone_who_holds_HR_can_sign_in()
    {
        var nobodyLinked = WithHr(out var ann).KnowLogin(Subject("not-hr"), PersonId.New());
        var linked = nobodyLinked.KnowLogin(Account, ann);

        Assert.True(MayChange(Structure.Empty, Administrator));
        Assert.True(MayChange(nobodyLinked, Administrator));
        Assert.False(MayChange(linked, Administrator));
        Assert.True(MayChange(linked.ForgetLogin(Account, ann), Administrator));
    }

    [Fact]
    public void Removing_a_link_that_has_since_moved_to_someone_else_changes_nothing()
    {
        var structure = WithHr(out var ann).KnowLogin(Account, ann);

        Assert.True(MayChange(structure.ForgetLogin(Account, PersonId.New()), Account));
        Assert.False(MayChange(structure.ForgetLogin(Account, ann), Account));
    }

    [Fact]
    public void Peoples_snapshot_replaces_every_link_and_that_survives_storage()
    {
        var structure = WithHr(out var ann).KnowLogin(Subject("old"), ann).BootstrapLogins([new(Account, ann)]);

        var restored = Structure.FromDocument(structure.ToDocument());

        Assert.True(MayChange(restored, Account));
        Assert.False(MayChange(restored, Subject("old")));
    }
}
