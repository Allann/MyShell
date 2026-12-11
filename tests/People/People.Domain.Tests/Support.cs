using MyShell.PeopleDomain;
using Xunit;

namespace People.Domain.Tests;

/// <summary>Shared builders: a fixed today, the installing administrator, and an HR person set up through the Organisation replica.</summary>
internal static class Support
{
    public static readonly DateOnly Today = new(2026, 12, 11);
    public static readonly LoginSubject Admin = LoginSubject.Parse("admin")!.Value;

    public static LoginSubject Subject(string value) => LoginSubject.Parse(value)!.Value;

    public static PersonDetails Details(string given, string family, string? workEmail = null, DateOnly? dateOfBirth = null, string? preferred = null, string? personalEmail = null) =>
        new(Name.Parse(given)!.Value, Name.Parse(family)!.Value, preferred is null ? null : Name.Parse(preferred),
            workEmail is null ? null : Email.Parse(workEmail), PersonalEmail: personalEmail is null ? null : Email.Parse(personalEmail), DateOfBirth: dateOfBirth);

    public static PeopleDirectory Accept(Result<PeopleDirectory> result) => Assert.IsType<Result<PeopleDirectory>.Accepted>(result).Value;

    public static Rejection Reject(Result<PeopleDirectory> result) => Assert.IsType<Result<PeopleDirectory>.Rejected>(result).Reason;

    /// <summary>The installing administrator, in bootstrap mode while nobody holds HR.</summary>
    public static Access AdminOf(PeopleDirectory directory, DateOnly? on = null) => directory.AccessFor(Admin, Admin, on ?? Today);

    public static Access As(PeopleDirectory directory, string subject, DateOnly? on = null) => directory.AccessFor(Subject(subject), Admin, on ?? Today);

    /// <summary>Whoever holds HR rights today: the administrator in bootstrap mode, otherwise the "hr" login.</summary>
    public static Access Hr(PeopleDirectory directory) => AdminOf(directory) is { HasHrRights: true } admin ? admin : As(directory, "hr");

    /// <summary>Creates a person with HR rights, linked to <paramref name="subject"/> when given.</summary>
    public static PeopleDirectory WithPerson(this PeopleDirectory directory, PersonId id, string given, string family, string? subject = null, DateOnly? start = null, string? workEmail = null)
    {
        var access = Hr(directory);
        directory = Accept(directory.CreatePerson(access, id, Details(given, family, workEmail), EmploymentType.Employee, start ?? Today.AddYears(-1)));
        return subject is null ? directory : Accept(directory.LinkLogin(access, id, Revision.Initial, Subject(subject)));
    }

    /// <summary>A directory where "hr" is linked to Harriet, who holds HR from a year ago.</summary>
    public static PeopleDirectory WithHr(out PersonId hr)
    {
        hr = PersonId.New();
        return PeopleDirectory.Empty.WithPerson(hr, "Harriet", "Reyes", "hr").KnowDesignation(hr, Designation.Hr, Today.AddYears(-1), true);
    }
}
