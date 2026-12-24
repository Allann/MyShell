using System.Collections.Immutable;

namespace MyShell.PeopleDomain;

/// <summary>Someone who has signed in and opened People. Only <paramref name="Subject"/> identifies them; the rest is what they were called last.</summary>
public sealed record SeenLogin(LoginSubject Subject, string? Username, string? Email, DateTimeOffset FirstSeen);

/// <summary>A person HR may link a login to: only a suggestion, because anyone could have given themselves the same email.</summary>
public sealed record SuggestedPerson(PersonId Id, string DisplayName, EmployeeNumber EmployeeNumber, Revision Revision);

/// <summary>A login nobody has linked to a person yet, and who it may belong to.</summary>
public sealed record UnlinkedLogin(LoginSubject Subject, string? Username, string? Email, DateTimeOffset FirstSeen, SuggestedPerson? Suggestion);

/// <summary>A login and the person HR confirmed it belongs to.</summary>
public sealed record LoginLink(LoginSubject Subject, PersonId Person);

/// <summary>A published fact about a link: <c>login.linked</c> or <c>login.unlinked</c>.</summary>
public sealed record LoginFact(string Type, LoginSubject Subject, PersonId Person);

/// <summary>Authentication slice 3: logins people have signed in with, and the links HR confirms.</summary>
public sealed partial class PeopleDirectory
{
    /// <summary>Records that someone signed in, or what their account is called now. Returns this directory when nothing is new.</summary>
    public PeopleDirectory SignedIn(LoginSubject subject, string? username, string? email, DateTimeOffset now)
    {
        var known = state.Logins.GetValueOrDefault(subject);
        var seen = new SeenLogin(subject, username, email, known?.FirstSeen ?? now);
        return seen == known ? this : new(state with { Logins = state.Logins.SetItem(subject, seen) });
    }

    /// <summary>For HR: the logins linked to nobody, oldest first. Nobody else sees any.</summary>
    public IReadOnlyList<UnlinkedLogin> UnlinkedLogins(Access access)
    {
        if (!access.HasHrRights) return [];
        var linked = people.Values.Select(p => p.ActiveLogin).OfType<LoginSubject>().ToHashSet();
        return [.. state.Logins.Values.Where(l => !linked.Contains(l.Subject)).OrderBy(l => l.FirstSeen).ThenBy(l => l.Subject.Value, StringComparer.Ordinal)
            .Select(l => new UnlinkedLogin(l.Subject, l.Username, l.Email, l.FirstSeen, SuggestionFor(l, access.Today)))];
    }

    /// <summary>What to call whoever uses a login: the person it is linked to, or else its account's name.</summary>
    public string? NameOf(LoginSubject subject) =>
        people.Values.FirstOrDefault(p => p.ActiveLogin == subject)?.Details.DisplayName ?? UsernameOf(subject);

    /// <summary>The links of the people <paramref name="profiles"/> describe.</summary>
    public IReadOnlyList<LoginLink> LoginLinks(IEnumerable<PublishedProfile> profiles) =>
        [.. profiles.Select(p => people[p.Id]).Where(p => p.ActiveLogin is not null).Select(p => new LoginLink(p.ActiveLogin!.Value, p.Id))];

    /// <summary>
    /// The facts that turn a copy of <paramref name="before"/>'s links into this directory's. Links end before others start, so a
    /// login that moves between people never belongs to two.
    /// </summary>
    public IReadOnlyList<LoginFact> LoginFactsSince(PeopleDirectory before)
    {
        var changed = people.Values.OrderBy(p => p.Id.Value).Select(p => (p.Id, Old: before.people.GetValueOrDefault(p.Id)?.ActiveLogin, New: p.ActiveLogin)).Where(c => c.Old != c.New).ToList();
        return
        [
            .. changed.Where(c => c.Old is not null).Select(c => new LoginFact("login.unlinked", c.Old!.Value, c.Id)),
            .. changed.Where(c => c.New is not null).Select(c => new LoginFact("login.linked", c.New!.Value, c.Id)),
        ];
    }

    private string? UsernameOf(LoginSubject? login) => login is { } subject ? state.Logins.GetValueOrDefault(subject)?.Username : null;

    private SuggestedPerson? SuggestionFor(SeenLogin login, DateOnly today) =>
        Email.Parse(login.Email) is { } email && people.Values.FirstOrDefault(p => p.Login is null && Counts(p, today) && p.Details.WorkEmail is { } theirs && theirs.Matches(email)) is { } person
            ? new(person.Id, person.Details.DisplayName, person.EmployeeNumber, person.Revision)
            : null;
}
