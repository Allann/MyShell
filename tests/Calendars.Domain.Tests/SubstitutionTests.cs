using MyShell.CalendarsDomain;
using Xunit;
namespace Calendars.Domain.Tests;

public class SubstitutionTests
{
    [Theory]
    [InlineData("2026-12-26", "noSubstitute", "2026-12-26")]
    [InlineData("2026-12-26", "sacredDate", "2026-12-26")]
    [InlineData("2026-12-26", "moveToMonday", "2026-12-28")]
    [InlineData("2027-12-26", "moveToMonday", "2027-12-27")]
    [InlineData("2026-12-26", "moveToFriday", "2026-12-25")]
    [InlineData("2027-12-26", "moveToFriday", "2027-12-24")]
    [InlineData("2026-12-26", "moveToNearestWorkday", "2026-12-25")]
    [InlineData("2027-12-26", "moveToNearestWorkday", "2027-12-27")]
    [InlineData("2026-07-04", "customRule", "2026-07-03")]
    [InlineData("2027-07-04", "customRule", "2027-07-05")]
    [InlineData("2027-12-25", "customRule", "2027-12-27")]
    [InlineData("2021-12-26", "customRule", "2021-12-27")]
    [InlineData("2026-12-26", "customRule", "2026-12-28")]
    [InlineData("2022-01-01", "customRule", "2022-01-03")]
    [InlineData("2023-01-01", "customRule", "2023-01-02")]
    [InlineData("2026-12-25", "moveToMonday", "2026-12-25")]
    public void Applies_source_substitution(string original, string rule, string expected) => Assert.Equal(DateOnly.Parse(expected), HolidayCalculation.Observe(DateOnly.Parse(original), rule));
}
