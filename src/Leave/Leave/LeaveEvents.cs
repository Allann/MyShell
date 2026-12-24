using System.Text.Json;
using Microsoft.Data.Sqlite;
using MyShell.EventDelivery;
using MyShell.LeaveDomain;
using MyShell.LeaveInfrastructure;

namespace MyShell.Leave;

/// <summary>
/// What Leave consumes so far: People's <c>login.linked</c> and <c>login.unlinked</c>, which say whose leave a login may see and
/// request, after bootstrapping the links once from People's snapshot (authentication AC-20). Each is applied in the
/// consumer's transaction. People's profiles, Organisation and Calendar follow in Leave slice 2.
/// </summary>
public sealed class LeaveEvents
{
    public const string PeopleSource = "people";
    private readonly SqliteLeaveStore store;

    public LeaveEvents(string databasePath, TimeProvider clock)
    {
        store = new SqliteLeaveStore(databasePath, clock);
        People = new EventConsumer(PeopleSource, LeaveDefinition.Manifest.Id, () => SqliteLeaveStore.Connect(databasePath), ApplyLoginAsync) { Bootstrap = BootstrapLoginsAsync };
    }

    public EventConsumer People { get; }

    private async Task ApplyLoginAsync(SqliteConnection connection, SqliteTransaction transaction, CloudEvent received, CancellationToken ct)
    {
        Func<LeaveBook, LeaveBook>? change = received.Type switch
        {
            "login.linked" when Link(received.Data) is var link => book => book.KnowLogin(link.Subject, link.Person),
            "login.unlinked" when Link(received.Data) is var link => book => book.ForgetLogin(link.Subject, link.Person),
            // A type People adds later is recorded as seen and otherwise ignored.
            _ => null,
        };
        if (change is null) return;
        await store.ChangeWithinAsync(connection, transaction, book => new Result<LeaveBook>.Accepted(change(book)), ct).ConfigureAwait(false);
    }

    private async Task BootstrapLoginsAsync(SqliteConnection connection, SqliteTransaction transaction, IReadOnlyList<JsonElement> pages, CancellationToken ct)
    {
        var links = pages.SelectMany(page => page.GetProperty("logins").EnumerateArray()).Select(Link).ToList();
        await store.ChangeWithinAsync(connection, transaction, book => new Result<LeaveBook>.Accepted(book.BootstrapLogins(links)), ct).ConfigureAwait(false);
    }

    private static (LoginSubject Subject, PersonId Person) Link(JsonElement data) => (
        LoginSubject.Parse(data.GetProperty("subject").GetString()) ?? throw new FormatException("A login's subject is not valid."),
        new PersonId(data.GetProperty("person").GetGuid()));
}
