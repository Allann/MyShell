using MyShell.LeaveDomain;
using Xunit;
using static Leave.Domain.Tests.Support;

namespace Leave.Domain.Tests;

/// <summary>Authentication AC-20: Leave follows the login links HR confirms in People.</summary>
public class LoginTests
{
    private static readonly DateOnly SampleDay = new(2026, 12, 19);
    private readonly PersonId ann = PersonId.New();
    private readonly PersonId bo = PersonId.New();

    [Fact]
    public void A_removed_link_no_longer_identifies_anyone()
    {
        var book = LeaveBook.Empty.KnowLogin(Subject("account-1"), ann);

        Assert.Null(As(book.ForgetLogin(Subject("account-1"), ann), "account-1").Self);
    }

    [Fact]
    public void Removing_a_link_that_has_since_moved_to_someone_else_changes_nothing()
    {
        var book = LeaveBook.Empty.KnowLogin(Subject("account-1"), bo);

        Assert.Equal(bo, As(book.ForgetLogin(Subject("account-1"), ann), "account-1").Self);
    }

    [Fact]
    public void Peoples_snapshot_replaces_every_link_and_that_survives_storage()
    {
        var book = LeaveBook.Empty.KnowLogin(Subject("sample"), ann).BootstrapLogins([(Subject("account-1"), bo)]);

        var restored = LeaveBook.FromDocument(book.ToDocument());

        Assert.True(restored.LoginsFedByPeople);
        Assert.Null(As(restored, "sample").Self);
        Assert.Equal(bo, As(restored, "account-1").Self);
    }

    [Fact]
    public void The_sample_links_no_logins_once_People_supplies_them()
    {
        var book = Accept(LeaveBook.Empty.BootstrapLogins([]).WithSampleLeave(SampleDay));

        Assert.Null(As(book, "grace.okafor").Self);
        Assert.NotNull(As(Accept(LeaveBook.Empty.WithSampleLeave(SampleDay)), "grace.okafor").Self);
    }

    [Fact]
    public void The_installing_administrator_stays_hr_administrator_until_someone_who_holds_hr_can_sign_in()
    {
        var nobodyLinked = LeaveBook.Empty.KnowDesignation(ann, Designation.Hr, Today.AddYears(-1), true).KnowLogin(Subject("account-2"), bo);
        var linked = nobodyLinked.KnowLogin(Subject("account-1"), ann);

        Assert.True(AdminOf(nobodyLinked).IsHrAdministrator);
        Assert.False(AdminOf(linked).IsHrAdministrator);
        Assert.True(AdminOf(linked.ForgetLogin(Subject("account-1"), ann)).IsHrAdministrator);
    }
}
