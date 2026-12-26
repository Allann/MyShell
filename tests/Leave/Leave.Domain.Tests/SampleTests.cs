using System.Security.Cryptography;
using System.Text;
using MyShell.LeaveDomain;
using Xunit;
using static Leave.Domain.Tests.Support;

namespace Leave.Domain.Tests;

/// <summary>The developer-only "Load sample leave" command (decided 2026-12-19).</summary>
public class SampleTests
{
    private static readonly DateOnly SampleDay = new(2026, 12, 19);

    private static LeaveBook Sample(DateOnly? on = null) => Accept(LeaveBook.Empty.WithSampleLeave(on ?? SampleDay));

    private static Access Login(LeaveBook book, string login) => book.AccessFor(Subject(login), Admin, SampleDay);

    /// <summary>The id People's and Organisation's samples give a person, so all three describe one company.</summary>
    private static PersonId SamplePerson(string name)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes("myshell-organisation-sample:person:" + name)).AsSpan(0, 16).ToArray();
        bytes[7] = (byte)((bytes[7] & 0x0F) | 0x80);
        return new PersonId(new Guid(bytes));
    }

    [Fact]
    public void The_sample_uses_organisations_sample_people_under_the_same_ids_and_logins()
    {
        var book = Sample();

        Assert.Equal(SamplePerson("Liam O'Brien"), Login(book, "liam.obrien").Self);
        Assert.Equal(SamplePerson("Olivia Hart"), Login(book, "olivia.hart").Self);
    }

    [Fact]
    public void People_and_culture_hold_hr_so_grace_is_an_hr_administrator()
    {
        var book = Sample();

        Assert.True(Login(book, "grace.okafor").IsHrAdministrator);
        Assert.False(Login(book, "liam.obrien").IsHrAdministrator);
    }

    [Fact]
    public void Running_it_again_even_on_a_later_day_adds_and_changes_nothing()
    {
        var once = Sample();

        var twice = Accept(once.WithSampleLeave(SampleDay.AddDays(40)));

        Assert.Empty(twice.FactsSince(once));
    }

    [Fact]
    public void Requests_cover_every_status_and_the_job_share_and_no_manager_cases()
    {
        var book = Sample();
        var jack = book.RequestsOf(SamplePerson("Jack Wilson")).Single();
        var olivia = book.RequestsOf(SamplePerson("Olivia Hart")).Single();

        Assert.Equal([SamplePerson("Hannah Scott"), SamplePerson("Ravi Patel")], book.ApproversOf(jack.Id, SampleDay).Managers);
        Assert.True(book.ApproversOf(olivia.Id, SampleDay).GoesToHr);
        Assert.Equal(RequestStatus.Approved, book.RequestsOf(SamplePerson("Zara Ahmed")).Single().Status);
        Assert.Equal(RequestStatus.Declined, book.RequestsOf(SamplePerson("Mei Chen")).Single().Status);
        Assert.Equal(RequestStatus.Cancelled, book.RequestsOf(SamplePerson("Oliver Green")).Single().Status);
        Assert.NotNull(book.RequestsOf(SamplePerson("Mia Robinson")).Single().PartDayHours);
    }

    [Fact]
    public void Everyone_has_opening_balances_and_accrual_posted_to_the_sample_day()
    {
        var book = Sample();

        var liam = Assert.IsType<Result<PersonLeave>.Accepted>(book.MyLeave(Login(book, "liam.obrien"))).Value;

        var annual = liam.Balances.Single(b => b.Type == LeaveTypeCode.Annual);
        Assert.Contains(annual.Ledger, e => e.Kind == LedgerEntryKind.Opening);
        Assert.Contains(annual.Ledger, e => e.Kind == LedgerEntryKind.Accrual);
    }

    [Fact]
    public void A_job_sharer_at_half_time_earns_half_of_a_full_timer()
    {
        var book = Sample();

        var hannah = book.Ledger(SamplePerson("Hannah Scott"), LeaveTypeCode.Annual).First(e => e.Kind == LedgerEntryKind.Accrual);
        var liam = book.Ledger(SamplePerson("Liam O'Brien"), LeaveTypeCode.Annual).First(e => e.Kind == LedgerEntryKind.Accrual);

        Assert.Equal(liam.Date, hannah.Date);
        Assert.Equal(Hours.Of(liam.Amount.Value / 2).Value, hannah.Amount.Value, 3);
    }

    [Fact]
    public void Kai_was_a_contractor_and_cannot_take_paid_leave_for_that_time()
    {
        var book = Sample();
        var kai = Login(book, "kai.nguyen");

        var result = book.Submit(kai, RequestId.New(), LeaveTypeCode.Annual, SampleDay.AddMonths(-9), SampleDay.AddMonths(-9));

        Assert.Equal(Rejection.NotEligible, Reject(result));
    }

    [Fact]
    public void Paris_staff_have_no_work_calendar_so_cannot_request()
    {
        var book = Sample();

        var result = book.Submit(Login(book, "claire.dubois"), RequestId.New(), LeaveTypeCode.Annual, new(2027, 2, 1), new(2027, 2, 1));

        Assert.Equal(Rejection.NoWorkCalendar, Reject(result));
    }

    [Fact]
    public void The_sample_calendar_gives_the_christmas_2027_case_from_calendars_rules()
    {
        var book = Sample();

        book = Accept(book.Submit(Login(book, "liam.obrien"), RequestId.New(), LeaveTypeCode.Annual, new(2027, 12, 24), new(2027, 12, 31)));

        Assert.Equal(30.4m, book.RequestsOf(SamplePerson("Liam O'Brien")).Single(r => r.From == new DateOnly(2027, 12, 24)).Deduction.Value);
    }

    // ---- Slice 2a, S2-8: once fed by its sources, the sample adds only opening balances --------

    private static PersonCopy FromPeople(string name) => new(SamplePerson(name), 1, name, new(EmploymentType.Employee, new(2025, 1, 1), null));

    [Fact]
    public void Once_fed_it_adds_opening_balances_for_sample_people_it_knows_and_counts_the_rest()
    {
        var fed = LeaveBook.Empty.BootstrapPeople([FromPeople("Liam O'Brien"), FromPeople("Kai Nguyen")], SampleDay);

        var book = Accept(fed.WithSampleLeave(SampleDay, out var skipped));

        Assert.Equal(24, skipped);
        Assert.Equal(SampleDay, Assert.Single(book.Ledger(SamplePerson("Liam O'Brien"), LeaveTypeCode.Annual)).Date);
        Assert.Null(book.DisplayNameOf(SamplePerson("Olivia Hart")));
        Assert.Empty(book.UnitsAsAt(SampleDay));
        Assert.Empty(book.RequestsOf(SamplePerson("Liam O'Brien")));
        Assert.Empty(Accept(book.WithSampleLeave(SampleDay.AddDays(3), out _)).FactsSince(book));
    }

    [Fact]
    public void Once_the_people_have_calendars_with_working_days_their_sample_requests_are_added_once()
    {
        var calendar = CalendarId.New();
        DayOfWeek[] week = [DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday];
        string[] names = ["Jack Wilson", "Hannah Scott", "Zara Ahmed", "Mia Robinson", "Olivia Hart"];
        var fed = LeaveBook.Empty.BootstrapPeople([.. names.Select(FromPeople)], SampleDay)
            .BootstrapOrganisation(new([], [], [], [new(SamplePerson("Zara Ahmed"), new(2025, 1, 1), [SamplePerson("Hannah Scott")])], [],
                [.. names.Except(["Olivia Hart"]).Select(name => new WorkCalendarDocument(SamplePerson(name), new(2025, 1, 1), calendar))]))
            // The 29th, ten days after the sample is loaded, is a holiday.
            .BootstrapCalendars(new([calendar], [], [(calendar, new(2026, week, new Dictionary<DateOnly, string> { [new(2026, 12, 29)] = "Local holiday" })), (calendar, new(2027, week, new Dictionary<DateOnly, string>()))]));

        var book = Accept(fed.WithSampleLeave(SampleDay, out _));

        Assert.Equal(RequestStatus.Requested, Assert.Single(book.RequestsOf(SamplePerson("Jack Wilson"))).Status);
        Assert.Equal(RequestStatus.Approved, Assert.Single(book.RequestsOf(SamplePerson("Zara Ahmed"))).Status);
        Assert.Equal(new DateOnly(2026, 12, 30), Assert.Single(book.RequestsOf(SamplePerson("Mia Robinson"))).From);
        Assert.Empty(book.RequestsOf(SamplePerson("Olivia Hart")));
        Assert.Empty(Accept(book.WithSampleLeave(SampleDay.AddDays(3), out _)).FactsSince(book));
    }

    [Fact]
    public void Fed_by_Organisation_alone_it_adds_no_people()
    {
        var fed = LeaveBook.Empty.BootstrapOrganisation(new([], [], [], [], [], []));

        var book = Accept(fed.WithSampleLeave(SampleDay, out var skipped));

        Assert.Equal(26, skipped);
        Assert.Empty(book.FactsSince(fed));
        Assert.Null(book.DisplayNameOf(SamplePerson("Olivia Hart")));
    }
}
