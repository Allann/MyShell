using MyShell.LeaveDomain;
using Xunit;
using static Leave.Domain.Tests.Support;

namespace Leave.Domain.Tests;

/// <summary>
/// A small company for request tests: one Monday-to-Friday calendar with the 2027–28 Christmas holidays, and people linked to
/// logins, each full time on that calendar unless stated. Nobody holds HR, so the installing administrator is HR administrator.
/// </summary>
internal static class Company
{
    public static readonly CalendarId Aussie = CalendarId.New();

    private static readonly DayOfWeek[] MondayToFriday = [DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday];

    public static LeaveBook Calendars() => LeaveBook.Empty
        .KnowCalendarYear(Aussie, new(2027, MondayToFriday, new Dictionary<DateOnly, string>
        {
            [new(2027, 12, 25)] = "Christmas Day",
            [new(2027, 12, 26)] = "Boxing Day",
            [new(2027, 12, 27)] = "Christmas Day (additional)",
            [new(2027, 12, 28)] = "Boxing Day (additional)",
        }))
        .KnowCalendarYear(Aussie, new(2028, MondayToFriday, new Dictionary<DateOnly, string> { [new(2028, 1, 3)] = "New Year's Day (additional)" }));

    /// <summary>Adds a person linked to <paramref name="login"/>, employed from <paramref name="start"/> on the company calendar.</summary>
    public static LeaveBook WithEmployee(this LeaveBook book, PersonId person, string login, DateOnly start, decimal fte = 1.0m, EmploymentType type = EmploymentType.Employee, UnitId? unit = null) =>
        book.KnowPerson(person, login, [new EmploymentPeriod(type, start, null)])
            .KnowPlacement(new Placement(PlacementId.New(), person, fte, IsSubstantive: true, start, Unit: unit))
            .KnowWorkCalendar(person, start, Aussie)
            .KnowLogin(Subject(login), person);

    public static LeaveBook WithOpening(this LeaveBook book, PersonId person, DateOnly date, decimal hours, LeaveTypeCode? type = null) =>
        Accept(book.RecordOpeningBalance(AdminOf(book), person, type ?? LeaveTypeCode.Annual, date, Hours.Of(hours)));

    public static Result<LeaveBook> Request(this LeaveBook book, string login, DateOnly from, DateOnly to, decimal? partDayHours = null, LeaveTypeCode? type = null) =>
        book.Submit(As(book, login), RequestId.New(), type ?? LeaveTypeCode.Annual, from, to, partDayHours is { } hours ? Hours.Of(hours) : null);
}
