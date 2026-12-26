using System.Text.Json;
using System.Text.Json.Nodes;
using MyShell.LeaveDomain;
using MyShell.LeaveInfrastructure;
using Xunit;

namespace Leave.Infrastructure.Tests;

/// <summary>A clock fixed at 10:00 Brisbane time on 2026-12-19.</summary>
public sealed class FixedClock : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => new(2026, 12, 19, 0, 0, 0, TimeSpan.Zero);
    public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.CreateCustomTimeZone("Test", TimeSpan.FromHours(10), "Test", "Test");
}

public sealed class TempDatabase : IDisposable
{
    private readonly string folder = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "myshell-leave-tests", Guid.NewGuid().ToString("N"));
    public string Path => System.IO.Path.Combine(folder, "leave.db");
    public SqliteLeaveStore Open() => new(Path, new FixedClock());
    public void Dispose() { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
}

/// <summary>Widget-owned SQLite storage: the book and its facts are saved together (AC-7: each fact once, through the outbox).</summary>
public class StoreTests
{
    private static readonly DateOnly Today = new(2026, 12, 19);
    private static readonly LoginSubject Admin = LoginSubject.Parse("admin")!.Value;

    private static LeaveBook Ok(Result<LeaveBook> result) => Assert.IsType<Result<LeaveBook>.Accepted>(result).Value;

    /// <summary>The sample, plus the records it does not make: Calendar's calendars, one of them retired, a work arrangement and a calendar removed from a person.</summary>
    private static LeaveBook Rich()
    {
        var book = Ok(LeaveBook.Empty.WithSampleLeave(Today));
        var liam = book.AccessFor(LoginSubject.Parse("liam.obrien"), Admin, Today).Self!.Value;
        var grace = book.AccessFor(LoginSubject.Parse("grace.okafor"), Admin, Today);
        book = Ok(book.SetHoursPerDay(grace, liam, Today.AddDays(30), 8m));
        return book.BootstrapCalendars(new([CalendarId.New()], [CalendarId.New()], [])).KnowWorkCalendar(liam, Today.AddYears(1), null);
    }

    private static string Json(LeaveBook book) => JsonSerializer.Serialize(book.ToDocument(), LeaveJson.Options);

    [Fact]
    public async Task Everything_Leave_holds_survives_saving_and_reopening()
    {
        using var db = new TempDatabase();
        var rich = Rich();

        await db.Open().ChangeAsync(_ => new Result<LeaveBook>.Accepted(rich));
        var reopened = await db.Open().ReadAsync();

        Assert.Equal(Json(rich), Json(reopened));
        Assert.Empty(reopened.FactsSince(rich));
    }

    [Fact]
    public async Task An_accepted_change_records_its_facts_once_and_in_order()
    {
        using var db = new TempDatabase();

        await db.Open().ChangeAsync(book => book.WithSampleLeave(Today));
        await db.Open().ChangeAsync(book => book.WithSampleLeave(Today));

        var facts = await db.Open().FactsAfterAsync(0, 1000);
        Assert.Equal(Ok(LeaveBook.Empty.WithSampleLeave(Today)).FactsSince(LeaveBook.Empty).Select(f => f.Type), facts.Select(f => f.Type));
        Assert.Equal(Enumerable.Range(1, facts.Count).Select(i => (long)i), facts.Select(f => f.Position));
    }

    [Fact]
    public async Task A_rejected_change_saves_nothing_and_records_nothing()
    {
        using var db = new TempDatabase();
        var store = db.Open();

        var result = await store.ChangeAsync(book => book.Submit(book.AccessFor(LoginSubject.Parse("nobody"), Admin, Today), RequestId.New(), LeaveTypeCode.Annual, Today, Today));

        Assert.IsType<Result<LeaveBook>.Rejected>(result);
        Assert.Empty(await store.FactsAfterAsync(0, 10));
    }

    [Fact]
    public async Task A_request_fact_carries_the_published_request_in_camel_case()
    {
        using var db = new TempDatabase();
        await db.Open().ChangeAsync(book => book.WithSampleLeave(Today));

        var requested = (await db.Open().FactsAfterAsync(0, 1000)).First(f => f.Type == "leave.requested");

        var payload = JsonNode.Parse(requested.Data)!.AsObject();
        Assert.Equal(["id", "version", "number", "person", "type", "from", "to", "partDayHours", "deduction", "status"], payload.Select(p => p.Key));
        Assert.Equal("requested", payload["status"]!.GetValue<string>());
        Assert.Equal("ANNUAL", payload["type"]!.GetValue<string>());
    }

    [Fact]
    public async Task A_balance_fact_carries_the_person_type_and_balance()
    {
        using var db = new TempDatabase();
        await db.Open().ChangeAsync(book => book.WithSampleLeave(Today));

        var balance = (await db.Open().FactsAfterAsync(0, 1000)).First(f => f.Type == "leave.balanceChanged");

        Assert.Equal(["person", "type", "balance"], JsonNode.Parse(balance.Data)!.AsObject().Select(p => p.Key));
    }

    [Fact]
    public async Task The_snapshot_holds_every_request_and_balance_with_the_stream_position()
    {
        using var db = new TempDatabase();
        await db.Open().ChangeAsync(book => book.WithSampleLeave(Today));
        var book = await db.Open().ReadAsync();

        var snapshot = await db.Open().SnapshotAsync();

        Assert.Equal((await db.Open().FactsAfterAsync(0, 1000)).Count, snapshot.Position);
        Assert.Equal(6, snapshot.Requests.Count);
        Assert.Equal(52, snapshot.Balances.Count);
        Assert.All(snapshot.Balances, b => Assert.Equal(book.Balance(b.Person, b.Type), b.Balance));
    }
}
