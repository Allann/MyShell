using MyShell.CalendarsDomain;
using Xunit;
namespace Calendars.Domain.Tests;

public class LunarTests
{
    [Theory]
    [InlineData("Chinese", 2026, "2026-02-17")]
    [InlineData("Chinese", 2027, "2027-02-06")]
    [InlineData("Islamic", 2026, "2026-06-16")]
    [InlineData("Islamic", 2027, "2027-06-05")]
    [InlineData("Hebrew", 2026, "2026-09-12")]
    [InlineData("Hebrew", 2027, "2027-10-02")]
    [InlineData("Islamic", 2008, "2008-01-09,2008-12-28")]
    public void Lunar_occurrences_in_Gregorian_year(string family, int year, string dates)
    {
        var result = Assert.IsType<CalculatedDates>(CalculationTests.Calculate($$"""{"kind":"lunar","calendar":"{{family}}","month":1,"day":1,"isLeapMonth":false}""", year));
        Assert.Equal(dates.Split(',').Select(DateOnly.Parse), result.Dates);
        Assert.Contains(family == "Islamic" ? "HijriCalendar" : family + (family == "Chinese" ? "LunisolarCalendar" : "Calendar"), result.Method);
    }
    [Fact]
    public void Chinese_leap_month_is_distinct()
    {
        var ordinary = Assert.IsType<CalculatedDates>(CalculationTests.Calculate("""{"kind":"lunar","calendar":"Chinese","month":2,"day":1,"isLeapMonth":false}""", 2023));
        var leap = Assert.IsType<CalculatedDates>(CalculationTests.Calculate("""{"kind":"lunar","calendar":"Chinese","month":2,"day":1,"isLeapMonth":true}""", 2023));
        Assert.Contains(new DateOnly(2023, 2, 20), ordinary.Dates); Assert.Contains(new DateOnly(2023, 3, 22), leap.Dates);
        Assert.IsType<CalculationFailed>(CalculationTests.Calculate("""{"kind":"lunar","calendar":"Chinese","month":2,"day":1,"isLeapMonth":true}""", 2026));
    }
    [Theory]
    [InlineData("{\"kind\":\"lunar\",\"calendar\":\"Chinese\",\"month\":1,\"day\":1}", 1800)]
    [InlineData("{\"kind\":\"lunar\",\"calendar\":\"Unknown\",\"month\":1,\"day\":1}", 2026)]
    [InlineData("{\"kind\":\"lunar\",\"calendar\":\"Islamic\",\"month\":13,\"day\":1}", 2026)]
    [InlineData("{\"kind\":\"lunar\",\"calendar\":\"Hebrew\",\"month\":1,\"day\":31}", 2026)]
    [InlineData("{\"kind\":\"lunar\",\"calendar\":\"Chinese\",\"day\":1}", 2026)]
    public void Invalid_lunar_input_has_explicit_failure(string json, int year) => Assert.IsType<CalculationFailed>(CalculationTests.Calculate(json, year));
}
