using MyShell.LeaveDomain;
using Xunit;

namespace Leave.Domain.Tests;

/// <summary>AC-4: counting the working days of a request from Leave's copy of a calendar.</summary>
public class WorkingDayTests
{
    private static readonly CalendarId Aussie = CalendarId.New();

    private static readonly DayOfWeek[] MondayToFriday = [DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday];

    /// <summary>Fair Work's 2027 national list: Christmas (Sat 25) and Boxing Day (Sun 26) give additional holidays on Mon 27 and Tue 28.</summary>
    private static CalendarYear Year2027() => new(2027, MondayToFriday, new Dictionary<DateOnly, string>
    {
        [new(2027, 12, 25)] = "Christmas Day",
        [new(2027, 12, 26)] = "Boxing Day",
        [new(2027, 12, 27)] = "Christmas Day (additional)",
        [new(2027, 12, 28)] = "Boxing Day (additional)",
    });

    private static CalendarYear Year2028() => new(2028, MondayToFriday, new Dictionary<DateOnly, string> { [new(2028, 1, 3)] = "New Year's Day (additional)" });

    [Fact]
    public void Christmas_eve_to_new_years_eve_2027_counts_only_the_working_days_that_are_not_holidays()
    {
        var calendars = CalendarReplica.Empty.Know(Aussie, Year2027());

        var days = Assert.IsType<Result<IReadOnlyList<DateOnly>>.Accepted>(calendars.WorkingDays(Aussie, new(2027, 12, 24), new(2027, 12, 31))).Value;

        Assert.Equal([new(2027, 12, 24), new(2027, 12, 29), new(2027, 12, 30), new DateOnly(2027, 12, 31)], days);
    }

    [Fact]
    public void A_range_across_new_year_uses_both_years()
    {
        var calendars = CalendarReplica.Empty.Know(Aussie, Year2027()).Know(Aussie, Year2028());

        var days = Assert.IsType<Result<IReadOnlyList<DateOnly>>.Accepted>(calendars.WorkingDays(Aussie, new(2027, 12, 30), new(2028, 1, 4))).Value;

        Assert.Equal([new(2027, 12, 30), new(2027, 12, 31), new DateOnly(2028, 1, 4)], days);
    }

    [Fact]
    public void A_range_in_a_year_Leave_has_no_copy_of_is_rejected()
    {
        var calendars = CalendarReplica.Empty.Know(Aussie, Year2027());

        var result = calendars.WorkingDays(Aussie, new(2027, 12, 30), new(2028, 1, 4));

        Assert.Equal(Rejection.CalendarYearUnknown, Assert.IsType<Result<IReadOnlyList<DateOnly>>.Rejected>(result).Reason);
    }

    [Fact]
    public void A_range_ending_before_it_starts_is_rejected()
    {
        var calendars = CalendarReplica.Empty.Know(Aussie, Year2027());

        var result = calendars.WorkingDays(Aussie, new(2027, 12, 31), new(2027, 12, 24));

        Assert.Equal(Rejection.InvalidRange, Assert.IsType<Result<IReadOnlyList<DateOnly>>.Rejected>(result).Reason);
    }

    [Fact]
    public void A_retired_calendar_blocks_new_working_day_counts()
    {
        var calendars = CalendarReplica.Empty.Know(Aussie, Year2027()).Retire(Aussie);

        var result = calendars.WorkingDays(Aussie, new(2027, 12, 24), new(2027, 12, 31));

        Assert.Equal(Rejection.CalendarRetired, Assert.IsType<Result<IReadOnlyList<DateOnly>>.Rejected>(result).Reason);
    }

    [Fact]
    public void The_reason_a_date_is_not_worked_names_the_holiday()
    {
        var calendars = CalendarReplica.Empty.Know(Aussie, Year2027());

        Assert.Equal("Boxing Day (additional)", calendars.NotWorkedBecause(Aussie, new(2027, 12, 28)));
        Assert.Equal("not a working day", calendars.NotWorkedBecause(Aussie, new(2027, 12, 18)));
        Assert.Null(calendars.NotWorkedBecause(Aussie, new(2027, 12, 29)));
    }
}
