using MyShell.LeaveDomain;
using Xunit;
using static Leave.Domain.Tests.Support;

namespace Leave.Domain.Tests;

/// <summary>Viewer and roles (decided 2026-12-19): the login subject links to a person; HR administrators hold Organisation's HR designation.</summary>
public class AccessTests
{
    [Fact]
    public void The_installing_administrator_is_hr_administrator_while_nobody_holds_hr()
    {
        var access = AdminOf(LeaveBook.Empty);

        Assert.True(access.IsHrAdministrator);
    }

    [Fact]
    public void Once_someone_holds_hr_the_installing_administrator_is_not_hr_administrator()
    {
        var book = WithHr(out _);

        var access = AdminOf(book);

        Assert.False(access.IsHrAdministrator);
    }

    [Fact]
    public void A_linked_login_holding_hr_is_hr_administrator_and_knows_who_they_are()
    {
        var book = WithHr(out var harriet);

        var access = As(book, "hr");

        Assert.Equal(harriet, access.Self);
        Assert.True(access.IsHrAdministrator);
    }

    [Fact]
    public void A_login_with_no_linked_person_has_no_self()
    {
        var book = WithHr(out _);

        var access = As(book, "stranger");

        Assert.Null(access.Self);
        Assert.False(access.IsHrAdministrator);
    }

    [Fact]
    public void Hr_ends_when_the_designation_is_no_longer_held()
    {
        var book = WithHr(out var harriet).KnowDesignation(harriet, Designation.Hr, Today, false);

        Assert.True(As(book, "hr", Today.AddDays(-1)).IsHrAdministrator);
        Assert.False(As(book, "hr").IsHrAdministrator);
    }
}
