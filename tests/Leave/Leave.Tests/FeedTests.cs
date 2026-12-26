using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using MyShell.EventDelivery;
using MyShell.Leave;
using MyShell.LeaveDomain;
using MyShell.LeaveInfrastructure;
using MyShell.Tests;
using Xunit;

namespace Leave.Tests;

/// <summary>
/// Leave slice 2a over its real store: People's and Organisation's snapshots and events, shaped as their AsyncAPI documents say,
/// reach what HR and people see (S2-1 to S2-4, S2-6 to S2-9).
/// </summary>
public sealed class FeedTests : IDisposable
{
    private const string Hr = "installing-administrator";
    private static readonly DateOnly Today = DateOnly.FromDateTime(DateTime.Now);
    private readonly LeaveHost host = new();
    private readonly Guid ann = Guid.CreateVersion7(), mia = Guid.CreateVersion7(), unit = Guid.CreateVersion7(), position = Guid.CreateVersion7(), placement = Guid.CreateVersion7();
    private WebApplicationFactory<Program>? platform;

    public void Dispose()
    {
        platform?.Dispose();
        host.Dispose();
    }

    private WebApplicationFactory<Program> Platform => platform ??= host.InThePlatform(Hr);
    private EventConsumer People => Platform.Services.GetRequiredService<LeaveEvents>().People;
    private EventConsumer Calendars => Platform.Services.GetRequiredService<LeaveEvents>().Calendars;
    private EventConsumer Organisation => Platform.Services.GetRequiredService<LeaveEvents>().Organisation;

    private static object Profile(Guid id, long version, string name, string start = "2019-07-01", string? end = null, bool deleted = false, string type = "employee") => new
    {
        id, version, displayName = name, preferredName = (string?)null, workEmail = (string?)null, workPhone = (string?)null,
        employeeNumber = "E000001", employmentType = type, status = "active", start, end, deleted,
    };

    private static byte[] PeoplePage(object[] profiles, object[]? logins = null, long position = 5) =>
        JsonSerializer.SerializeToUtf8Bytes(new { profiles, logins = logins ?? [], position, page = 1, size = 100, total = profiles.Length });

    private byte[] OrganisationSnapshot(Guid? calendar = null) => JsonSerializer.SerializeToUtf8Bytes(new
    {
        structure = new
        {
            units = new[] { new { id = unit, revision = 1, versions = new[] { new { from = "2020-01-01", to = "9999-12-31", details = new { code = "PAY", name = "Payroll", type = "team", parent = (Guid?)null, designation = (string?)null } } } } },
            positions = new[] { new { id = position, revision = 1, versions = new[] { new { from = "2020-01-01", to = "9999-12-31", details = new { code = "CLERK", title = "Clerk", fte = 1, unit, isHead = false, reportsTo = (Guid?)null } } } } },
            placements = new[] { new { id = placement, revision = 1, versions = new[] { new { from = "2020-01-01", to = "9999-12-31", details = PlacementOf(1) } } } },
        },
        reportingLines = new[] { new { type = "reportingLine.changed", effective = "2020-01-01", person = ann, managingPosition = position, managers = new[] { mia } } },
        designations = new[] { new { type = "designation.changed", effective = "2020-01-01", person = mia, designation = "HR", held = true } },
        workCalendars = new[] { new { type = "workCalendar.changed", effective = "2020-01-01", person = ann, calendar } },
        position = 9,
    });

    private object PlacementOf(decimal fte, string type = "substantive") => new { person = ann, position, location = Guid.CreateVersion7(), fte, type, covers = (Guid?)null, isPrimary = true };

    private static CloudEvent Event(string source, long sequence, string type, object data) =>
        new(Guid.CreateVersion7(), source, type, DateTimeOffset.UtcNow, sequence, JsonSerializer.SerializeToElement(data));

    private Task<bool> FromPeople(long sequence, string type, object data) => People.ApplyAsync(Event("people", sequence, type, data), CancellationToken.None);
    private Task<bool> FromOrganisation(long sequence, string type, object data) => Organisation.ApplyAsync(Event("organisation", sequence, type, data), CancellationToken.None);

    private async Task<JsonObject> GetAsync(string subject, string path)
    {
        using var client = Platform.SignedIn(subject);
        return (await client.GetFromJsonAsync<JsonObject>(path))!;
    }

    private async Task<string[]> NamesAsync(string path = "/api/people", string field = "displayName", string subject = Hr) =>
        [.. (await GetAsync(subject, path))["items"]!.AsArray().Select(p => p![field]!.GetValue<string>())];

    [Fact]
    public async Task People_in_Peoples_snapshot_and_events_can_be_administered_until_they_are_deleted()
    {
        await People.ApplySnapshotAsync(PeoplePage([Profile(ann, 1, "Ann Lee"), Profile(Guid.CreateVersion7(), 2, "Gone", deleted: true)]), CancellationToken.None);
        await FromPeople(6, "person.registered", Profile(mia, 1, "Mia Fox"));
        Assert.Equal(["Ann Lee", "Mia Fox"], await NamesAsync());

        await FromPeople(7, "person.profileChanged", Profile(mia, 2, "Mia Hill"));
        await FromPeople(8, "person.deleted", Profile(ann, 2, "Ann Lee", deleted: true));
        await FromPeople(9, "person.somethingNew", new { });

        Assert.Equal(["Mia Hill"], await NamesAsync());
    }

    [Fact]
    public async Task A_linked_person_sees_their_own_leave_and_is_told_when_People_has_not_described_them_yet()
    {
        await People.ApplySnapshotAsync(PeoplePage([], [new { subject = "account-1", person = ann }]), CancellationToken.None);
        var waiting = await GetAsync("account-1", "/api/my-leave");
        Assert.False(waiting["linked"]!.GetValue<bool>());
        Assert.True(waiting["waiting"]!.GetValue<bool>());
        Assert.Contains("People", waiting["message"]!.GetValue<string>(), StringComparison.Ordinal);

        await FromPeople(6, "person.registered", Profile(ann, 1, "Ann Lee"));

        Assert.Equal("Ann Lee", (await GetAsync("account-1", "/api/my-leave"))["leave"]!["displayName"]!.GetValue<string>());
    }

    [Fact]
    public async Task Organisations_snapshot_and_events_set_hr_units_and_who_is_placed()
    {
        await People.ApplySnapshotAsync(PeoplePage([Profile(ann, 1, "Ann Lee"), Profile(mia, 1, "Mia Fox")], [new { subject = "mia", person = mia }]), CancellationToken.None);
        await Organisation.ApplySnapshotAsync(OrganisationSnapshot(Guid.CreateVersion7()), CancellationToken.None);
        Assert.True((await GetAsync("mia", "/api/me"))["isHrAdministrator"]!.GetValue<bool>());
        Assert.Equal(["Payroll"], await NamesAsync("/api/units", "name", "mia"));

        var today = Today.ToString("yyyy-MM-dd");
        Assert.True(await FromOrganisation(10, "orgUnit.changed", new { type = "orgUnit.changed", effective = today, unit, details = new { code = "PAY", name = "Pay Office", type = "team", parent = (Guid?)null, designation = (string?)null } }));
        Assert.True(await FromOrganisation(11, "placement.changed", new { type = "placement.changed", effective = today, placement, details = PlacementOf(0.5m) }));
        Assert.True(await FromOrganisation(12, "position.changed", new { type = "position.changed", effective = today, position, details = new { code = "CLERK", title = "Clerk", fte = 1, unit, isHead = false, reportsTo = (Guid?)null } }));
        Assert.True(await FromOrganisation(13, "reportingLine.changed", new { type = "reportingLine.changed", effective = today, person = ann, managingPosition = (Guid?)null, managers = Array.Empty<Guid>() }));
        Assert.True(await FromOrganisation(14, "workCalendar.changed", new { type = "workCalendar.changed", effective = today, person = ann, calendar = (Guid?)null }));
        Assert.True(await FromOrganisation(15, "placement.ended", new { type = "placement.ended", effective = Today.AddDays(1).ToString("yyyy-MM-dd"), placement, details = (object?)null }));
        Assert.Equal(["Pay Office"], await NamesAsync("/api/units", "name", "mia"));

        var stored = (await new SqliteLeaveStore(host.DatabasePath, TimeProvider.System).ReadAsync()).ToDocument();
        Assert.Equal([1m, 0.5m, null], stored.Organisation!.Placements.Select(p => p.Value?.Fte));
        Assert.Null(stored.WorkCalendars.Last().Calendar);
        Assert.Empty(stored.ReportingLines.Last().Managers);

        await FromOrganisation(16, "designation.changed", new { type = "designation.changed", effective = today, person = mia, designation = "HR", held = false });
        Assert.False((await GetAsync("mia", "/api/me"))["isHrAdministrator"]!.GetValue<bool>());
    }

    [Fact]
    public async Task An_opening_balance_takes_hours_only_and_is_dated_the_day_Leave_learned_of_the_person()
    {
        await People.ApplySnapshotAsync(PeoplePage([Profile(ann, 1, "Ann Lee")]), CancellationToken.None);
        using var hr = Platform.SignedIn(Hr);

        using var response = await hr.PostAsJsonAsync($"/api/people/{ann}/opening-balances", new { type = "ANNUAL", hours = 80 });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var leave = (await response.Content.ReadFromJsonAsync<JsonObject>())!;
        var today = Today.ToString("yyyy-MM-dd");
        Assert.Equal(today, leave["countedFrom"]!.GetValue<string>());
        var entry = leave["balances"]!.AsArray().Single(b => b!["type"]!.GetValue<string>() == "ANNUAL")!["ledger"]!.AsArray().Single()!;
        Assert.Equal((today, 80m), (entry["date"]!.GetValue<string>(), entry["amount"]!.GetValue<decimal>()));
    }

    [Fact]
    public async Task Without_Calendars_working_days_a_request_is_refused_with_the_reason()
    {
        await People.ApplySnapshotAsync(PeoplePage([Profile(ann, 1, "Ann Lee")], [new { subject = "ann", person = ann }]), CancellationToken.None);
        await Organisation.ApplySnapshotAsync(OrganisationSnapshot(Guid.CreateVersion7()), CancellationToken.None);
        using var client = Platform.SignedIn("ann");
        var day = Today.AddDays(14).ToString("yyyy-MM-dd");

        using var response = await client.PostAsJsonAsync("/api/requests", new { type = "ANNUAL", from = day, to = day });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("calendar", (await response.Content.ReadFromJsonAsync<JsonObject>())!["title"]!.GetValue<string>(), StringComparison.Ordinal);
    }

    // ---- Slice 2b: Calendar's working days -----------------------------------------------------

    private static readonly DateOnly Monday = Today.AddDays(14 + (8 - (int)Today.DayOfWeek) % 7);

    private static object WorkingYear(Guid calendar, int year, params DateOnly[] holidays) => new
    {
        calendar, year, workingWeekdays = new[] { "monday", "tuesday", "wednesday", "thursday", "friday" },
        holidays = holidays.Where(h => h.Year == year).Select(date => new { date, name = "Shutdown" }),
    };

    private static byte[] CalendarSnapshot(Guid[] calendars, object[] workingYears, Guid? origin = null) => JsonSerializer.SerializeToUtf8Bytes(new
    {
        origin = origin ?? Guid.NewGuid(), position = 3,
        calendars = calendars.Select(id => new { id, name = "Aussie", isActive = true, isRetired = false, version = 1 }), workingYears,
    });

    private static object[] Years(Guid calendar, params DateOnly[] holidays) => [.. Enumerable.Range(Today.Year, 3).Select(year => WorkingYear(calendar, year, holidays))];

    private Task<bool> FromCalendar(long sequence, string type, object data) => Calendars.ApplyAsync(Event("calendars", sequence, type, data), CancellationToken.None);

    private async Task AnnWorksOnAsync(Guid? calendar)
    {
        await People.ApplySnapshotAsync(PeoplePage([Profile(ann, 1, "Ann Lee")], [new { subject = "ann", person = ann }]), CancellationToken.None);
        await Organisation.ApplySnapshotAsync(OrganisationSnapshot(calendar), CancellationToken.None);
        using var hr = Platform.SignedIn(Hr);
        (await hr.PostAsJsonAsync($"/api/people/{ann}/opening-balances", new { type = "ANNUAL", hours = 80 })).EnsureSuccessStatusCode();
    }

    private async Task<string?> BlockedAsync() => (await GetAsync("ann", "/api/my-leave"))["requestsBlocked"]?.GetValue<string>();

    [Fact]
    public async Task With_Calendars_working_days_leave_is_requested_and_a_later_holiday_recalculates_it()
    {
        var calendar = Guid.CreateVersion7();
        await AnnWorksOnAsync(calendar);
        await Calendars.ApplySnapshotAsync(CalendarSnapshot([calendar], Years(calendar, Monday.AddDays(1))), CancellationToken.None);
        Assert.Null(await BlockedAsync());
        using var client = Platform.SignedIn("ann");

        using var response = await client.PostAsJsonAsync("/api/requests", new { type = "ANNUAL", from = Monday, to = Monday.AddDays(6) });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal(30.4m, (await response.Content.ReadFromJsonAsync<JsonObject>())!["deduction"]!.GetValue<decimal>());

        var holiday = Monday.AddDays(2);
        Assert.True(await FromCalendar(4, "calendar.workingYearChanged", WorkingYear(calendar, holiday.Year, Monday.AddDays(1), holiday)));

        Assert.Equal(22.8m, (await GetAsync("ann", "/api/my-leave"))["leave"]!["requests"]![0]!["deduction"]!.GetValue<decimal>());
    }

    [Fact]
    public async Task My_leave_says_why_no_leave_can_be_requested_until_it_can()
    {
        var (calendar, gone) = (Guid.CreateVersion7(), Guid.CreateVersion7());
        await AnnWorksOnAsync(null);
        Assert.Equal("No work calendar applies to you. Ask HR to check your location.", await BlockedAsync());

        await Calendars.ApplySnapshotAsync(CalendarSnapshot([calendar], Years(calendar)), CancellationToken.None);
        await AssignAsync(10, gone);
        Assert.Equal("Your calendar has been retired or no longer exists. Ask HR to choose a new calendar for your location.", await BlockedAsync());

        var added = Guid.CreateVersion7();
        await FromCalendar(4, "calendar.created", new { id = added, name = "New", isActive = true, version = 1 });
        await AssignAsync(11, added);
        Assert.Equal("Leave is waiting for working days from Calendar.", await BlockedAsync());

        await FromCalendar(5, "calendar.workingYearChanged", WorkingYear(added, Today.Year));
        Assert.Null(await BlockedAsync());

        await FromCalendar(6, "calendar.retired", new { id = added, name = "New", isActive = true, version = 2 });
        Assert.StartsWith("Your calendar has been retired", await BlockedAsync(), StringComparison.Ordinal);

        Task<bool> AssignAsync(long sequence, Guid to) =>
            FromOrganisation(sequence, "workCalendar.changed", new { type = "workCalendar.changed", effective = Today.ToString("yyyy-MM-dd"), person = ann, calendar = to });
    }

    [Fact]
    public async Task The_sample_reports_the_sample_people_it_skipped()
    {
        await People.ApplySnapshotAsync(PeoplePage([Profile(ann, 1, "Ann Lee")]), CancellationToken.None);
        using var hr = Platform.SignedIn(Hr, platformAdministrator: true);

        using var response = await hr.PostAsync("/api/sample", null);

        Assert.Equal(26, (await response.Content.ReadFromJsonAsync<JsonObject>())!["skipped"]!.GetValue<int>());
        Assert.Equal(["Ann Lee"], await NamesAsync());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task An_installation_that_followed_only_login_links_asks_for_Peoples_snapshot_once_more(bool alreadyFollowsPeople)
    {
        var store = new SqliteLeaveStore(host.DatabasePath, TimeProvider.System);
        await store.ChangeAsync(book => new Result<LeaveBook>.Accepted(alreadyFollowsPeople ? book.BootstrapPeople([], Today) : book.BootstrapLogins([])));
        await using var connection = SqliteLeaveStore.Connect(host.DatabasePath);
        await connection.OpenAsync();
        await using (var transaction = connection.BeginTransaction())
        {
            await SqliteInbox.EnsureAsync(connection, transaction);
            await SqliteInbox.SetPositionAsync(connection, transaction, "people", 40);
            await transaction.CommitAsync();
        }

        using var started = Platform.CreateClient();

        Assert.Equal(alreadyFollowsPeople, await SqliteInbox.IsBootstrappedAsync(connection, null, "people"));
    }
}
