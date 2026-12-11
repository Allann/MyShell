using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Data.Sqlite;
using MyShell.EventDelivery;
using MyShell.PeopleDomain;
using MyShell.PeopleInfrastructure;
using Xunit;

namespace People.Infrastructure.Tests;

/// <summary>A clock fixed at 10:00 Brisbane time on 2026-12-11.</summary>
public sealed class FixedClock : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => new(2026, 12, 11, 0, 0, 0, TimeSpan.Zero);
    public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.CreateCustomTimeZone("Test", TimeSpan.FromHours(10), "Test", "Test");
}

public sealed class TempDatabase : IDisposable
{
    private readonly string folder = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "myshell-people-tests", Guid.NewGuid().ToString("N"));
    public string Path => System.IO.Path.Combine(folder, "people.db");
    public SqlitePeopleStore Open() => new(Path, new FixedClock());
    public void Dispose() { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
}

public class StoreTests
{
    private static readonly DateOnly Today = new(2026, 12, 11);
    private static readonly LoginSubject Admin = LoginSubject.Parse("admin")!.Value;

    private static Access Hr(PeopleDirectory d) => d.AccessFor(Admin, Admin, Today);
    private static PeopleDirectory Ok(Result<PeopleDirectory> result) => Assert.IsType<Result<PeopleDirectory>.Accepted>(result).Value;

    private static PersonDetails Details(string given, string family) => new(Name.Parse(given)!.Value, Name.Parse(family)!.Value);

    /// <summary>Every protected value Ann's record holds; none may appear in a payload or snapshot.</summary>
    private static readonly string[] Protected =
        ["ann.private@home.example", "0499 123 456", "7 Secret Lane", "Hidden Town 4999", "1983-04-05", "Sam Secret", "Spouse", "0488 765 432", "sam@secret.example", "ann-login"];

    private static PersonDetails AnnFull(string family = "Lee") => Details("Ann", family) with
    {
        WorkEmail = Email.Parse("ann@work.example"),
        PersonalEmail = Email.Parse("ann.private@home.example"),
        PersonalPhone = Phone.Parse("0499 123 456"),
        HomeAddress = ["7 Secret Lane", "Hidden Town 4999"],
        DateOfBirth = new DateOnly(1983, 4, 5),
        EmergencyContacts = [new EmergencyContact(Name.Parse("Sam Secret")!.Value, Name.Parse("Spouse"), Phone.Parse("0488 765 432")!.Value, Email.Parse("sam@secret.example"))],
    };

    /// <summary>A directory that uses every kind of record, so a round trip exercises all of the document.</summary>
    private static PeopleDirectory Rich(out PersonId ann)
    {
        ann = PersonId.New();
        var bo = PersonId.New();
        var d = PeopleDirectory.Empty.WithNumbering(new EmployeeNumbering("P", 4));
        d = Ok(d.CreatePerson(Hr(d), ann, AnnFull(), EmploymentType.Contractor, Today.AddYears(-2)));
        d = Ok(d.LinkLogin(Hr(d), ann, Revision.Initial, LoginSubject.Parse("ann-login")));
        d = Ok(d.ChangePeriod(Hr(d), ann, Revision.Initial.Next(), Today.AddYears(-2), EmploymentType.Contractor, Today.AddYears(-2), Today.AddYears(-1)));
        d = Ok(d.Rehire(Hr(d), ann, Revision.Parse(3)!.Value, EmploymentType.Employee, Today.AddMonths(-6)));
        d = Ok(d.ChangeEmployeeNumber(Hr(d), ann, Revision.Parse(4)!.Value, EmployeeNumber.Parse("A-1")!.Value));
        d = Ok(d.CreatePerson(Hr(d), bo, Details("Bo", "Ng"), EmploymentType.Employee, Today));
        d = Ok(d.Delete(Hr(d), bo, Revision.Initial));
        var request = RequestId.New();
        d = Ok(d.SubmitRequest(Hr(d), request, new NewPerson(Details("Nina", "Novak"), EmploymentType.Employee, Today.AddDays(7), "note"), new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.FromHours(10))));
        d = Ok(d.DeclineRequest(Hr(d), request, "Not funded"));
        return d.KnowReportingLine(bo, Today.AddYears(-1), [ann]).KnowDesignation(ann, Designation.Hr, Today.AddDays(30), true);
    }

    private static string Json(DirectoryDocument document) => JsonSerializer.Serialize(document, PeopleJson.Options);

    [Fact]
    public async Task An_accepted_change_is_durable_and_its_facts_are_recorded_in_order()
    {
        using var db = new TempDatabase();
        var (a, b) = (PersonId.New(), PersonId.New());

        await db.Open().ChangeAsync(d => d.CreatePerson(Hr(d), a, Details("Ann", "Lee"), EmploymentType.Employee, Today));
        await db.Open().ChangeAsync(d => d.CreatePerson(Hr(d), b, Details("Bo", "Ng"), EmploymentType.Employee, Today));

        var reopened = db.Open();
        Assert.Equal(2, (await reopened.ReadAsync()).Search(Hr(PeopleDirectory.Empty), null, null).Total);
        var facts = await reopened.FactsAfterAsync(0, 100);
        Assert.Equal([(1L, "person.registered"), (2L, "person.registered")], facts.Select(f => (f.Position, f.Type)));
        Assert.Equal(b.Value.ToString(), JsonNode.Parse(facts[1].Data)!["id"]!.GetValue<string>());
    }

    [Fact]
    public async Task Facts_are_appended_to_the_shared_outbox_as_plain_json_for_the_relay_to_publish()
    {
        using var db = new TempDatabase();
        var ann = PersonId.New();
        await db.Open().ChangeAsync(d => d.CreatePerson(Hr(d), ann, Details("Ann", "Lee") with { WorkEmail = Email.Parse("ann@work.example") }, EmploymentType.Employee, Today));
        await db.Open().ChangeAsync(d => d.ChangePeriod(Hr(d), ann, Revision.Initial, Today, EmploymentType.Employee, Today, Today.AddDays(30)));

        await using var connection = SqlitePeopleStore.Connect(db.Path);
        await connection.OpenAsync();
        var pending = await SqliteOutbox.PendingAsync(connection, 100);
        Assert.Equal(["person.registered", "person.departed"], pending.Select(p => p.Type));
        Assert.All(pending, p => Assert.Equal(7, p.Id.Version));
        var registered = JsonNode.Parse(pending[0].Data)!.AsObject();
        Assert.Equal(ann.Value.ToString(), registered["id"]!.GetValue<string>());
        Assert.Equal(1, registered["version"]!.GetValue<long>());
        Assert.Equal("Ann Lee", registered["displayName"]!.GetValue<string>());
        Assert.Equal("ann@work.example", registered["workEmail"]!.GetValue<string>());
        Assert.Equal("E000001", registered["employeeNumber"]!.GetValue<string>());
        Assert.Equal("employee", registered["employmentType"]!.GetValue<string>());
        Assert.Equal("active", registered["status"]!.GetValue<string>());
        Assert.Equal("2026-12-11", registered["start"]!.GetValue<string>());
        Assert.False(registered["deleted"]!.GetValue<bool>());
        var departed = JsonNode.Parse(pending[1].Data)!.AsObject();
        Assert.Equal("2027-01-10", departed["lastDay"]!.GetValue<string>());
        Assert.Equal(2, departed["version"]!.GetValue<long>());
    }

    [Fact]
    public async Task A_rejected_change_writes_nothing()
    {
        using var db = new TempDatabase();
        var store = db.Open();

        var result = await store.ChangeAsync(d => d.CreatePerson(d.AccessFor(null, Admin, Today), PersonId.New(), Details("Ann", "Lee"), EmploymentType.Employee, Today));

        Assert.IsType<Result<PeopleDirectory>.Rejected>(result);
        Assert.Empty((await store.ReadAsync()).ToDocument().People);
        Assert.Empty(await store.FactsAfterAsync(0, 100));
    }

    [Fact]
    public async Task Concurrent_edits_from_one_revision_let_exactly_one_win()
    {
        using var db = new TempDatabase();
        var ann = PersonId.New();
        await db.Open().ChangeAsync(d => d.CreatePerson(Hr(d), ann, Details("Ann", "Lee"), EmploymentType.Employee, Today));

        var results = await Task.WhenAll(Enumerable.Range(0, 6).Select(i => Task.Run(() =>
            db.Open().ChangeAsync(d => d.ChangePerson(Hr(d), ann, Revision.Initial, Details("Ann", "Lee " + i))))));

        Assert.Single(results.OfType<Result<PeopleDirectory>.Accepted>());
        Assert.All(results.OfType<Result<PeopleDirectory>.Rejected>(), r => Assert.Equal(Rejection.StaleRevision, r.Reason));
    }

    [Fact]
    public async Task Every_kind_of_record_survives_a_round_trip()
    {
        using var db = new TempDatabase();
        var rich = Rich(out _);

        await db.Open().ChangeAsync(_ => new Result<PeopleDirectory>.Accepted(rich));

        Assert.Equal(Json(rich.ToDocument()), Json((await db.Open().ReadAsync()).ToDocument()));
    }

    [Fact]
    public async Task Protected_fields_never_appear_in_event_payloads_or_snapshots()
    {
        using var db = new TempDatabase();
        var store = db.Open();
        await store.ChangeAsync(_ => new Result<PeopleDirectory>.Accepted(PeopleDirectory.Empty));
        PersonId ann = default;
        // Replay the rich history through the store so every kind of fact is recorded.
        await store.ChangeAsync(_ => new Result<PeopleDirectory>.Accepted(Rich(out ann)));
        await store.ChangeAsync(d => d.ChangePerson(Hr(d), ann, d.Profile(Hr(d), ann)!.Revision!.Value, AnnFull("Lee-Smith")));
        await store.ChangeAsync(d => d.Delete(Hr(d), ann, d.Profile(Hr(d), ann)!.Revision!.Value));

        var facts = await store.FactsAfterAsync(0, 500);
        Assert.Contains(facts, f => f.Type == "person.registered");
        Assert.Contains(facts, f => f.Type == "person.profileChanged");
        Assert.Contains(facts, f => f.Type == "person.deleted");
        var snapshot = JsonSerializer.Serialize(await store.SnapshotAsync(1, 100), PeopleJson.Options);
        foreach (var text in facts.Select(f => f.Data).Append(snapshot))
            foreach (var secret in Protected)
                Assert.DoesNotContain(secret, text, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Ann Lee-Smith", snapshot);
    }

    [Fact]
    public async Task The_snapshot_pages_published_profiles_including_tombstones_with_the_stream_position()
    {
        using var db = new TempDatabase();
        var store = db.Open();
        await store.ChangeAsync(d => Ok(d.WithSamplePeople(Today)) is var s ? new Result<PeopleDirectory>.Accepted(s) : null!);

        var first = await store.SnapshotAsync(1, 10);
        var last = await store.SnapshotAsync(4, 10);

        Assert.Equal(30, first.Total);
        Assert.Equal(10, first.Profiles.Count);
        Assert.Equal(30, last.Total);
        Assert.Empty(last.Profiles);
        Assert.Equal((await store.FactsAfterAsync(0, 500)).Max(f => f.Position), first.Position);
        var all = new List<PublishedProfile>();
        for (var page = 1; page <= 3; page++) all.AddRange((await store.SnapshotAsync(page, 10)).Profiles);
        Assert.Equal(30, all.Select(p => p.Id).Distinct().Count());
        Assert.Single(all, p => p.Deleted);
    }
}
