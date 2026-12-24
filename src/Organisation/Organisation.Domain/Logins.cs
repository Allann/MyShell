using System.Collections.Immutable;

namespace MyShell.OrganisationDomain;

/// <summary>A login and the person HR confirmed in People that it belongs to.</summary>
public sealed record LoginLink(LoginSubject Subject, PersonId Person);

/// <summary>Authentication slice 3: the login links People publishes, and who may change Organisation because of them.</summary>
public sealed partial class Structure
{
    /// <summary>
    /// Whether <paramref name="subject"/> may change Organisation on <paramref name="today"/>: whoever holds <c>HR</c>, or, until one
    /// of them has a linked login and so can sign in to use it, the installing <paramref name="administrator"/>. The same rule as in
    /// People and Leave.
    /// </summary>
    public bool MayChange(LoginSubject? subject, LoginSubject? administrator, DateOnly today)
    {
        if (subject is not { } viewer) return false;
        var holders = HoldersOf(Designation.Hr, today).ToHashSet();
        return state.Logins.TryGetValue(viewer, out var person) && holders.Contains(person)
            || viewer == administrator && !state.Logins.Values.Any(holders.Contains);
    }

    /// <summary>Applies People's <c>login.linked</c>.</summary>
    public Structure KnowLogin(LoginSubject subject, PersonId person) => new(state with { Logins = state.Logins.SetItem(subject, person) });

    /// <summary>Applies People's <c>login.unlinked</c>. A login that has since been linked to someone else stays theirs.</summary>
    public Structure ForgetLogin(LoginSubject subject, PersonId person) =>
        state.Logins.TryGetValue(subject, out var linked) && linked == person ? new(state with { Logins = state.Logins.Remove(subject) }) : this;

    /// <summary>Applies the links in People's snapshot, which are authoritative. When a login moved while the pages were read, the later page is right.</summary>
    public Structure BootstrapLogins(IEnumerable<LoginLink> links) =>
        new(state with { Logins = ImmutableDictionary<LoginSubject, PersonId>.Empty.SetItems(links.Select(l => KeyValuePair.Create(l.Subject, l.Person))) });
}
