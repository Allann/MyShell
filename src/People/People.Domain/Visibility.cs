namespace MyShell.PeopleDomain;

/// <summary>How much of a person a viewer may see (see the People agreement's visibility table).</summary>
public enum Visibility
{
    /// <summary>Name and employee number: everyone else.</summary>
    Basic,
    /// <summary>The published profile and emergency contacts: the person's current managers.</summary>
    Manager,
    /// <summary>The whole record: the person themselves and HR.</summary>
    Full,
}

/// <summary>
/// The published profile: what People's events and snapshot carry. Personal contacts, date of birth and
/// emergency contacts are never part of it. Status is as at the date it was produced.
/// </summary>
public sealed record PublishedProfile(
    PersonId Id,
    long Version,
    string DisplayName,
    Name? PreferredName,
    Email? WorkEmail,
    Phone? WorkPhone,
    EmployeeNumber EmployeeNumber,
    EmploymentType EmploymentType,
    Status Status,
    DateOnly Start,
    DateOnly? End,
    bool Deleted);

/// <summary>What a reference to a person resolves to for anyone: name and employee number, and whether they were deleted.</summary>
public sealed record PersonReference(PersonId Id, string DisplayName, EmployeeNumber EmployeeNumber, bool Deleted);

/// <summary>A person as one viewer may see them: sections the viewer may not see are null.</summary>
public sealed record PersonView(
    PersonId Id,
    Visibility Visibility,
    string DisplayName,
    EmployeeNumber EmployeeNumber,
    PublishedProfile? Profile = null,
    IReadOnlyList<EmergencyContact>? EmergencyContacts = null,
    PersonDetails? Details = null,
    IReadOnlyList<EmploymentPeriod>? Periods = null,
    LoginSubject? Login = null,
    string? LoginName = null,
    Revision? Revision = null);

/// <summary>One page of search results, 1-based, with the total number of matches.</summary>
public sealed record PersonPage(IReadOnlyList<PersonView> Items, int Total, int Page, int Size);

public sealed partial class PeopleDirectory
{
    public const int DefaultPageSize = 25;

    /// <summary>
    /// Directory search (AC-4): people who are not deleted, ordered by display name, each shown as <paramref name="access"/> may see them.
    /// Text matches display name, legal names and employee number, ignoring case. The status filter only matches people whose
    /// status the viewer may see, so it never reveals another person's status.
    /// </summary>
    public PersonPage Search(Access access, string? text, Status? status, int page = 1, int size = DefaultPageSize)
    {
        var term = text?.Trim();
        var matches = people.Values
            .Where(p => !p.Deleted)
            .Where(p => string.IsNullOrEmpty(term) || Contains(p.Details.DisplayName, term) || Contains(p.Details.LegalGivenNames.Value, term)
                || Contains(p.Details.FamilyName.Value, term) || Contains(p.EmployeeNumber.Value, term))
            .Where(p => status is not { } wanted || (VisibilityOf(access, p) != Visibility.Basic && p.StatusOn(access.Today) == wanted))
            .OrderBy(p => p.Details.DisplayName, StringComparer.OrdinalIgnoreCase).ThenBy(p => p.EmployeeNumber.Value, StringComparer.OrdinalIgnoreCase)
            .ToList();
        return new([.. matches.Skip((page - 1) * size).Take(size).Select(p => View(access, p))], matches.Count, page, size);
    }

    private static bool Contains(string value, string term) => value.Contains(term, StringComparison.OrdinalIgnoreCase);

    /// <summary>The viewer's own person, in full; null when their login is not linked (AC-7).</summary>
    public PersonView? WhoAmI(Access access) => access.Self is { } self ? View(access, people[self]) : null;

    /// <summary>A person as <paramref name="access"/> may see them; null when unknown, or deleted for anyone but HR.</summary>
    public PersonView? Profile(Access access, PersonId id) =>
        people.TryGetValue(id, out var person) && (!person.Deleted || access.HasHrRights) ? View(access, person) : null;

    /// <summary>What <paramref name="access"/> may see of <paramref name="person"/> (AC-4a).</summary>
    private Visibility VisibilityOf(Access access, Person person) =>
        access.HasHrRights || access.Self == person.Id ? Visibility.Full
        : access.Self is { } self && state.Organisation.Manages(self, person.Id, access.Today) ? Visibility.Manager
        : Visibility.Basic;

    private PersonView View(Access access, Person person) => VisibilityOf(access, person) switch
    {
        Visibility.Full => new(person.Id, Visibility.Full, person.Details.DisplayName, person.EmployeeNumber, Published(person, access.Today),
            person.Details.EmergencyContacts, person.Details, person.Periods.OrderBy(p => p.Start).ToList(), person.Login, UsernameOf(person.Login), person.Revision),
        Visibility.Manager => new(person.Id, Visibility.Manager, person.Details.DisplayName, person.EmployeeNumber, Published(person, access.Today),
            person.Details.EmergencyContacts),
        _ => new(person.Id, Visibility.Basic, person.Details.DisplayName, person.EmployeeNumber),
    };

    /// <summary>The published profile of <paramref name="person"/>, with status as at <paramref name="today"/> (AC-5).</summary>
    internal static PublishedProfile Published(Person person, DateOnly today) => new(
        person.Id, person.Revision.Value, person.Details.DisplayName, person.Details.PreferredName, person.Details.WorkEmail, person.Details.WorkPhone,
        person.EmployeeNumber, person.Current.Type, person.StatusOn(today), person.Current.Start, person.Current.End, person.Deleted);
}
