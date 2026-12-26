using MyShell.LeaveDomain;
using Xunit;
using static Leave.Domain.Tests.Company;
using static Leave.Domain.Tests.Support;

namespace Leave.Domain.Tests;

/// <summary>Leave slice 2b: Calendar's snapshot feeds working days (S2-12, S2-13), and what stops every new request (S2-14).</summary>
public class CalendarFeedTests
{
    private static readonly PersonId Ann = PersonId.New();
    private static readonly CalendarId Other = CalendarId.New();
    private static readonly DayOfWeek[] Mondays = [DayOfWeek.Monday];
    private static readonly DateOnly Monday = new(2027, 4, 5), Friday = new(2027, 4, 9);

    private static LeaveBook AnnWithForty() => Calendars().WithEmployee(Ann, "ann", new(2026, 1, 1)).WithOpening(Ann, new(2027, 1, 1), 40m);

    private static CalendarYear Year(int year, DayOfWeek[] weekdays) => new(year, weekdays, new Dictionary<DateOnly, string>());

    private static CalendarCopy Copy(CalendarId[] calendars, CalendarId[]? retired = null, params (CalendarId, CalendarYear)[] years) => new(calendars, retired ?? [], years);

    [Fact]
    public void The_snapshot_replaces_the_years_it_holds_and_recalculates_open_requests()
    {
        var book = Accept(AnnWithForty().Request("ann", Monday, Friday));

        book = book.BootstrapCalendars(Copy([Aussie], null, (Aussie, Year(2027, Mondays))));

        Assert.Equal(7.6m, Assert.Single(book.RequestsOf(Ann)).Deduction.Value);
    }

    [Fact]
    public void A_calendar_missing_from_the_snapshot_counts_as_retired_until_a_later_one_holds_it_again()
    {
        var book = Accept(AnnWithForty().Request("ann", Monday, Friday)).BootstrapCalendars(Copy([Other]));

        Assert.Equal(38m, Assert.Single(book.RequestsOf(Ann)).Deduction.Value);
        Assert.Equal(Rejection.CalendarRetired, book.RequestsBlockedBecause(Ann, Today));
        Assert.Equal(Rejection.CalendarRetired, Reject(book.Request("ann", new(2027, 5, 3), new(2027, 5, 3))));

        book = book.BootstrapCalendars(Copy([Aussie], null, (Aussie, Year(2027, Mondays))));

        Assert.Null(book.RequestsBlockedBecause(Ann, Today));
    }

    [Fact]
    public void A_calendar_created_later_waits_for_its_working_days()
    {
        var book = AnnWithForty().BootstrapCalendars(Copy([Aussie])).KnowWorkCalendar(Ann, Today, Other).KnowCalendar(Other);
        Assert.Equal(Rejection.CalendarYearUnknown, book.RequestsBlockedBecause(Ann, Today));

        // Last year's days count nothing from today on.
        book = book.KnowCalendarYear(Other, Year(2026, Mondays));
        Assert.Equal(Rejection.CalendarYearUnknown, book.RequestsBlockedBecause(Ann, Today));

        Assert.Null(book.KnowCalendarYear(Other, Year(2028, Mondays)).RequestsBlockedBecause(Ann, Today));
    }

    [Fact]
    public void Someone_without_a_calendar_cannot_request_until_one_is_assigned_even_from_a_later_date()
    {
        var book = AnnWithForty().KnowWorkCalendar(Ann, new(2026, 1, 1), null);
        Assert.Equal(Rejection.NoWorkCalendar, book.RequestsBlockedBecause(Ann, Today));
        Assert.Equal(Rejection.NoWorkCalendar, book.RequestsBlockedBecause(PersonId.New(), Today));

        Assert.Null(book.KnowWorkCalendar(Ann, new(2027, 6, 1), Aussie).RequestsBlockedBecause(Ann, Today));
    }

    [Fact]
    public void Todays_reason_is_given_and_an_assignment_that_has_ended_does_not_help()
    {
        var book = AnnWithForty().KnowWorkCalendar(Ann, Today, Other).RetireCalendar(Other);

        Assert.Equal(Rejection.CalendarRetired, book.RequestsBlockedBecause(Ann, Today));
        Assert.Equal(Rejection.CalendarRetired, book.KnowWorkCalendar(Ann, Today.AddDays(5), null).RequestsBlockedBecause(Ann, Today));
    }

    [Fact]
    public void Being_fed_survives_saving()
    {
        var book = LeaveBook.FromDocument(AnnWithForty().BootstrapCalendars(Copy([Other])).ToDocument());

        Assert.Equal(Rejection.CalendarRetired, book.RequestsBlockedBecause(Ann, Today));
    }
}
