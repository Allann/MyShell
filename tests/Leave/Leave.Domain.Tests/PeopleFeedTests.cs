using MyShell.LeaveDomain;
using Xunit;
using static Leave.Domain.Tests.Company;
using static Leave.Domain.Tests.Support;

namespace Leave.Domain.Tests;

/// <summary>Leave slice 2a: people, their employment and their deletion come from People (S2-1, S2-4, S2-5, S2-6).</summary>
public class PeopleFeedTests
{
    private static readonly DateOnly Learned = new(2027, 1, 11);
    private static readonly DateOnly LongAgo = new(2019, 7, 1);
    private readonly PersonId ann = PersonId.New();
    private readonly PersonId mia = PersonId.New();

    private static PersonCopy Copy(PersonId id, long version, DateOnly start, DateOnly? end = null, string name = "Ann Lee", bool deleted = false, EmploymentType type = EmploymentType.Employee) =>
        new(id, version, name, new(type, start, end), deleted);

    private static LeaveBook FullTime(LeaveBook book, PersonId person, DateOnly from) =>
        book.KnowPlacement(new Placement(PlacementId.New(), person, 1.0m, IsSubstantive: true, from));

    private static IReadOnlyList<string> Names(LeaveBook book) =>
        Assert.IsType<Result<IReadOnlyList<PersonSummary>>.Accepted>(book.People(AdminOf(book))).Value.Select(p => p.DisplayName).ToList();

    private static PersonLeave LeaveOf(LeaveBook book, PersonId person) => Assert.IsType<Result<PersonLeave>.Accepted>(book.LeaveOf(AdminOf(book), person)).Value;

    [Fact]
    public void A_person_registered_in_People_can_be_administered_and_follows_later_changes()
    {
        var book = LeaveBook.Empty.FollowPerson(Copy(ann, 1, LongAgo), Learned);
        Assert.Equal(["Ann Lee"], Names(book));

        Assert.Equal(["Ann Smith"], Names(book.FollowPerson(Copy(ann, 2, LongAgo, name: "Ann Smith"), Learned)));
    }

    [Fact]
    public void An_older_or_repeated_fact_changes_nothing()
    {
        var book = LeaveBook.Empty.FollowPerson(Copy(ann, 2, LongAgo, name: "Ann Smith"), Learned);

        Assert.Equal(["Ann Smith"], Names(book.FollowPerson(Copy(ann, 1, LongAgo), Today).FollowPerson(Copy(ann, 2, LongAgo, name: "Repeated"), Today)));
    }

    [Fact]
    public void Accrual_counts_from_the_day_Leave_learned_of_a_person_not_from_their_employment_start()
    {
        var book = FullTime(LeaveBook.Empty.FollowPerson(Copy(ann, 1, LongAgo), Learned), ann, LongAgo).PostAccrual(Today);

        var accruals = book.Ledger(ann, LeaveTypeCode.Annual);
        Assert.Equal([new DateOnly(2027, 1, 31), new DateOnly(2027, 2, 28)], accruals.Select(e => e.Date));
        // 11 to 31 January is 21 days of 152 hours a year.
        Assert.Equal(Hours.Of(21m * 152 / 365).Value, accruals[0].Amount.Value);
    }

    [Fact]
    public void Someone_who_starts_later_is_counted_from_their_start()
    {
        var start = new DateOnly(2027, 2, 15);
        var book = FullTime(LeaveBook.Empty.FollowPerson(Copy(ann, 1, start), Learned), ann, start).PostAccrual(Today);

        Assert.Equal(Hours.Of(14m * 152 / 365).Value, Assert.Single(book.Ledger(ann, LeaveTypeCode.Annual)).Amount.Value);
        Assert.Equal(start, LeaveOf(book, ann).CountedFrom);
    }

    [Fact]
    public void An_opening_balance_entered_late_is_dated_the_day_counting_started_and_counts_no_month_twice()
    {
        var book = FullTime(LeaveBook.Empty.FollowPerson(Copy(ann, 1, LongAgo), Learned), ann, LongAgo).PostAccrual(Today);
        var before = book.Balance(ann, LeaveTypeCode.Annual).Value;

        book = Accept(book.RecordOpeningBalance(AdminOf(book), ann, LeaveTypeCode.Annual, Hours.Of(80m))).PostAccrual(Today);

        Assert.Equal(Learned, book.Ledger(ann, LeaveTypeCode.Annual).Single(e => e.Kind == LedgerEntryKind.Opening).Date);
        Assert.Equal(before + 80m, book.Balance(ann, LeaveTypeCode.Annual).Value);
        Assert.Equal(Learned, LeaveOf(book, ann).CountedFrom);
    }

    [Fact]
    public void A_rehire_keeps_the_balance_earns_nothing_for_the_gap_and_corrects_nothing()
    {
        var left = new DateOnly(2027, 1, 31);
        var back = new DateOnly(2027, 3, 1);
        var book = FullTime(LeaveBook.Empty.FollowPerson(Copy(ann, 1, LongAgo), Learned), ann, LongAgo)
            .FollowPerson(Copy(ann, 2, LongAgo, left), left).PostAccrual(Today);
        var balance = book.Balance(ann, LeaveTypeCode.Annual).Value;

        book = book.FollowPerson(Copy(ann, 3, back), back).PostAccrual(new(2027, 3, 31));
        Assert.Equal(balance, book.Balance(ann, LeaveTypeCode.Annual).Value);

        book = book.PostAccrual(new(2027, 4, 1));
        Assert.DoesNotContain(book.Ledger(ann, LeaveTypeCode.Annual), e => e.Kind == LedgerEntryKind.Correction);
        Assert.Equal(balance + Hours.Of(31m * 152 / 365).Value, book.Balance(ann, LeaveTypeCode.Annual).Value);
    }

    [Fact]
    public void A_corrected_start_date_replaces_the_period_rather_than_adding_one()
    {
        var book = FullTime(LeaveBook.Empty.FollowPerson(Copy(ann, 1, new(2027, 2, 1)), Learned), ann, LongAgo)
            .FollowPerson(Copy(ann, 2, new(2027, 2, 15)), Learned).PostAccrual(Today);

        Assert.Equal(Hours.Of(14m * 152 / 365).Value, book.Balance(ann, LeaveTypeCode.Annual).Value);
    }

    /// <summary>Ann, on the company calendar with 40 hours, managed by Mia.</summary>
    private LeaveBook Team() => Calendars()
        .FollowPerson(Copy(mia, 1, LongAgo, name: "Mia Fox"), Learned).KnowLogin(Subject("mia"), mia)
        .FollowPerson(Copy(ann, 1, LongAgo), Learned).KnowLogin(Subject("ann"), ann)
        .KnowWorkCalendar(ann, LongAgo, Aussie).KnowReportingLine(ann, LongAgo, [mia])
        .WithOpening(ann, new(2027, 1, 11), 80m);

    private LeaveBook Leave(LeaveBook book, DateOnly from, DateOnly to, bool approve)
    {
        book = Accept(book.Request("ann", from, to));
        var request = book.RequestsOf(ann).Last();
        return approve ? Accept(book.Approve(As(book, "mia"), request.Id, request.Revision)) : book;
    }

    [Fact]
    public void Deletion_hides_the_person_cancels_open_leave_returns_the_hours_and_keeps_past_leave()
    {
        var book = Leave(Team(), new(2027, 3, 1), new(2027, 3, 1), approve: true);
        book = Leave(book, new(2027, 3, 12), new(2027, 3, 16), approve: true);
        book = Leave(book, new(2027, 4, 5), new(2027, 4, 5), approve: false);

        book = book.FollowPerson(Copy(ann, 2, LongAgo, deleted: true), Today);

        Assert.Equal(["Mia Fox"], Names(book));
        Assert.Equal([RequestStatus.Approved, RequestStatus.Cancelled, RequestStatus.Cancelled], book.RequestsOf(ann).Select(r => r.Status));
        Assert.Equal(80m - 7.6m, book.Balance(ann, LeaveTypeCode.Annual).Value);
        Assert.Equal("Ann Lee", book.DisplayNameOf(ann));
        Assert.Empty(book.ApprovalQueue(As(book, "mia")));
    }

    [Fact]
    public void A_deleted_person_earns_nothing_more_and_can_neither_request_nor_have_their_balance_changed()
    {
        var book = FullTime(Team(), ann, LongAgo).PostAccrual(new(2027, 2, 1));
        var balance = book.Balance(ann, LeaveTypeCode.Annual);

        book = book.FollowPerson(Copy(ann, 2, LongAgo, deleted: true), Today).PostAccrual(Today);

        Assert.Equal(balance, book.Balance(ann, LeaveTypeCode.Annual));
        Assert.Equal(balance, book.ProjectedBalance(ann, LeaveTypeCode.Annual, Today));
        Assert.Equal(Rejection.NotEligible, Reject(book.Request("ann", new(2027, 4, 5), new(2027, 4, 5))));
        Assert.Equal(Rejection.UnknownPerson, Reject(book.AdjustBalance(AdminOf(book), ann, LeaveTypeCode.Annual, Today, Hours.Of(1m), "Because")));
    }

    [Fact]
    public void Peoples_snapshot_is_authoritative_and_everything_it_sets_survives_storage()
    {
        PersonId stranger = PersonId.New(), unused = PersonId.New();
        var book = Calendars().WithEmployee(stranger, "Stranger", LongAgo).WithOpening(stranger, new(2027, 1, 1), 10m).WithEmployee(unused, "Unused", LongAgo);

        book = book.BootstrapPeople([Copy(ann, 3, LongAgo), Copy(mia, 2, LongAgo, name: "Mia Fox", deleted: true)], Learned);
        var restored = LeaveBook.FromDocument(book.ToDocument());

        Assert.True(restored.FedByPeople);
        Assert.Equal(["Ann Lee"], Names(restored));
        Assert.Equal("Stranger", restored.DisplayNameOf(stranger));
        Assert.Null(restored.DisplayNameOf(unused));
        Assert.Equal(Learned, LeaveOf(restored, ann).CountedFrom);
        Assert.Equal(["Ann Lee"], Names(restored.FollowPerson(Copy(ann, 3, LongAgo, name: "Repeated"), Today)));
    }

    [Fact]
    public void Someone_Leave_was_already_counting_keeps_the_day_it_started_when_the_snapshot_arrives()
    {
        var start = new DateOnly(2027, 1, 1);
        var book = LeaveBook.Empty.KnowPerson(ann, "Ann (sample)", [new EmploymentPeriod(EmploymentType.Employee, start, null)]);

        book = book.BootstrapPeople([Copy(ann, 1, LongAgo)], Today);

        Assert.Equal(["Ann Lee"], Names(book));
        Assert.Equal(start, LeaveOf(book, ann).CountedFrom);
    }
}
