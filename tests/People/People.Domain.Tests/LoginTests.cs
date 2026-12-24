using MyShell.PeopleDomain;
using Xunit;
using static People.Domain.Tests.Support;

namespace People.Domain.Tests;

/// <summary>Authentication AC-17 to AC-20: who has signed in, whom HR links them to, and what other widgets are told.</summary>
public class LoginTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 11, 9, 0, 0, TimeSpan.Zero);

    private static PeopleDirectory SignedIn(PeopleDirectory directory, string subject, string? username = null, string? email = null, DateTimeOffset? at = null) =>
        directory.SignedIn(Subject(subject), username, email, at ?? Now);

    private static UnlinkedLogin Single(PeopleDirectory directory) => Assert.Single(directory.UnlinkedLogins(Hr(directory)));

    [Fact]
    public void A_first_sign_in_appears_to_HR_as_an_unlinked_login()
    {
        var directory = SignedIn(WithHr(out _), "account-1", "ann.lee", "ann@example.com");

        var login = Single(directory);

        Assert.Equal((Subject("account-1"), "ann.lee", "ann@example.com", Now), (login.Subject, login.Username, login.Email, login.FirstSeen));
    }

    [Fact]
    public void Only_HR_sees_who_has_signed_in()
    {
        var directory = SignedIn(WithHr(out _).WithPerson(PersonId.New(), "Bo", "Ng", "bo"), "account-1");

        Assert.Empty(directory.UnlinkedLogins(As(directory, "bo")));
    }

    [Fact]
    public void Someone_with_the_same_work_email_is_suggested_and_not_linked()
    {
        var ann = PersonId.New();
        var directory = SignedIn(WithHr(out _).WithPerson(ann, "Ann", "Lee", workEmail: "Ann@Example.com"), "account-1", "ann.lee", "ann@example.com");

        Assert.Equal((ann, "Ann Lee"), (Single(directory).Suggestion!.Id, Single(directory).Suggestion!.DisplayName));
        Assert.Null(As(directory, "account-1").Self);
    }

    [Fact]
    public void Nobody_is_suggested_who_is_linked_departed_or_deleted_already()
    {
        PersonId departed = PersonId.New(), deleted = PersonId.New();
        var directory = WithHr(out _)
            .WithPerson(PersonId.New(), "Linked", "Lee", "other-account", workEmail: "linked@example.com")
            .WithPerson(departed, "Departed", "Lee", workEmail: "departed@example.com")
            .WithPerson(deleted, "Deleted", "Lee", workEmail: "deleted@example.com");
        directory = Accept(directory.ChangePeriod(Hr(directory), departed, Revision.Initial, Today.AddYears(-1), EmploymentType.Employee, Today.AddYears(-1), Today.AddDays(-1)));
        directory = Accept(directory.Delete(Hr(directory), deleted, Revision.Initial));

        foreach (var name in new[] { "linked", "departed", "deleted" }) directory = SignedIn(directory, name, email: name + "@example.com");

        Assert.All(directory.UnlinkedLogins(Hr(directory)), login => Assert.Null(login.Suggestion));
    }

    [Fact]
    public void Linking_a_login_takes_it_off_the_list_and_removing_the_link_puts_it_back()
    {
        var ann = PersonId.New();
        var directory = SignedIn(WithHr(out _).WithPerson(ann, "Ann", "Lee"), "account-1");

        var linked = Accept(directory.LinkLogin(Hr(directory), ann, Revision.Initial, Subject("account-1")));
        var removed = Accept(linked.LinkLogin(Hr(linked), ann, Revision.Initial.Next(), null));

        Assert.Empty(linked.UnlinkedLogins(Hr(linked)));
        Assert.Equal(ann, As(linked, "account-1").Self);
        Assert.Equal(Subject("account-1"), Single(removed).Subject);
        Assert.Null(As(removed, "account-1").Self);
    }

    [Fact]
    public void Renaming_an_account_keeps_its_link_and_a_new_account_with_the_old_name_gets_none()
    {
        var ann = PersonId.New();
        var directory = SignedIn(WithHr(out _).WithPerson(ann, "Ann", "Lee", "account-1"), "account-1", "ann.lee");

        directory = SignedIn(SignedIn(directory, "account-1", "ann.smith"), "account-2", "ann.lee");

        Assert.Equal(ann, As(directory, "account-1").Self);
        Assert.Null(As(directory, "account-2").Self);
        Assert.Equal((Subject("account-2"), "ann.lee"), (Single(directory).Subject, Single(directory).Username));
        Assert.Equal("ann.smith", directory.Profile(Hr(directory), ann)!.LoginName);
    }

    [Fact]
    public void Signing_in_again_unchanged_changes_nothing_and_a_new_name_keeps_the_first_time()
    {
        var directory = SignedIn(WithHr(out _), "account-1", "ann.lee");

        Assert.Same(directory, SignedIn(directory, "account-1", "ann.lee", at: Now.AddDays(1)));
        var renamed = Single(SignedIn(directory, "account-1", "ann.smith", at: Now.AddDays(1)));

        Assert.Equal(("ann.smith", Now), (renamed.Username, renamed.FirstSeen));
    }

    [Fact]
    public void The_list_survives_storage()
    {
        var directory = SignedIn(WithHr(out _), "account-1", "ann.lee", "ann@example.com");

        Assert.Equal(Single(directory), Single(PeopleDirectory.FromDocument(directory.ToDocument())));
    }

    [Fact]
    public void Linking_replacing_and_removing_a_login_are_published_with_the_old_link_ending_first()
    {
        var ann = PersonId.New();
        var none = WithHr(out _).WithPerson(ann, "Ann", "Lee");
        var linked = Accept(none.LinkLogin(Hr(none), ann, Revision.Initial, Subject("account-1")));
        var replaced = Accept(linked.LinkLogin(Hr(linked), ann, Revision.Initial.Next(), Subject("account-2")));
        var removed = Accept(replaced.LinkLogin(Hr(replaced), ann, Revision.Initial.Next().Next(), null));

        Assert.Equal([new LoginFact("login.linked", Subject("account-1"), ann)], linked.LoginFactsSince(none));
        Assert.Equal([new LoginFact("login.unlinked", Subject("account-1"), ann), new LoginFact("login.linked", Subject("account-2"), ann)], replaced.LoginFactsSince(linked));
        Assert.Equal([new LoginFact("login.unlinked", Subject("account-2"), ann)], removed.LoginFactsSince(replaced));
        Assert.Empty(removed.LoginFactsSince(removed));
    }

    [Fact]
    public void Deleting_a_person_ends_their_link()
    {
        var ann = PersonId.New();
        var linked = SignedIn(WithHr(out _).WithPerson(ann, "Ann", "Lee", "account-1"), "account-1");

        var deleted = Accept(linked.Delete(Hr(linked), ann, Revision.Initial.Next()));

        Assert.Equal([new LoginFact("login.unlinked", Subject("account-1"), ann)], deleted.LoginFactsSince(linked));
        Assert.Equal(Subject("account-1"), Single(deleted).Subject);
    }

    [Fact]
    public void The_installing_administrator_keeps_HR_rights_until_someone_who_holds_HR_can_sign_in()
    {
        var hr = PersonId.New();
        var directory = PeopleDirectory.Empty.WithPerson(hr, "Harriet", "Reyes").KnowDesignation(hr, Designation.Hr, Today.AddYears(-1), true);
        Assert.True(AdminOf(directory).HasHrRights);

        var linked = Accept(directory.LinkLogin(AdminOf(directory), hr, Revision.Initial, Subject("hr")));
        Assert.False(AdminOf(linked).HasHrRights);
        Assert.True(As(linked, "hr").HasHrRights);

        var removed = Accept(linked.LinkLogin(As(linked, "hr"), hr, Revision.Initial.Next(), null));
        Assert.True(AdminOf(removed).HasHrRights);
        Assert.True(AdminOf(Accept(linked.Delete(As(linked, "hr"), hr, Revision.Initial.Next()))).HasHrRights);
    }
}
