using System.Text.Json;
using MyShell.CalendarsDomain;
using Xunit;
namespace Calendars.Domain.Tests;

public class CalculationTests
{
    public static CalculationResult Calculate(string json, int year) => HolidayCalculation.Calculate(JsonDocument.Parse(json).RootElement, year);
    [Theory]
    [InlineData("{\"kind\":\"fixed\",\"month\":12,\"day\":25}", 2026, "2026-12-25")]
    [InlineData("{\"kind\":\"fixed\",\"month\":2,\"day\":29}", 2028, "2028-02-29")]
    [InlineData("{\"kind\":\"relativeWeekday\",\"month\":10,\"week\":1,\"dayOfWeek\":1}", 2026, "2026-10-05")]
    [InlineData("{\"kind\":\"relativeWeekday\",\"month\":5,\"week\":-1,\"dayOfWeek\":1}", 2026, "2026-05-25")]
    [InlineData("{\"kind\":\"relativeWeekday\",\"month\":3,\"week\":5,\"dayOfWeek\":1}", 2027, "2027-03-29")]
    [InlineData("{\"kind\":\"easter\",\"offset\":-2}", 2026, "2026-04-03")]
    [InlineData("{\"kind\":\"easter\",\"offset\":0}", 2027, "2027-03-28")]
    [InlineData("{\"kind\":\"easter\",\"offset\":1}", 2028, "2028-04-17")]
    public void Gregorian_rules(string json, int year, string expected) => Assert.Equal(DateOnly.Parse(expected), Assert.Single(Assert.IsType<CalculatedDates>(Calculate(json, year)).Dates));
    [Theory]
    [InlineData("{\"kind\":\"fixed\",\"month\":2,\"day\":29}", 2027)]
    [InlineData("{\"kind\":\"fixed\",\"month\":4,\"day\":31}", 2026)]
    [InlineData("{\"kind\":\"relativeWeekday\",\"month\":2,\"week\":5,\"dayOfWeek\":1}", 2026)]
    [InlineData("{\"kind\":\"relativeWeekday\",\"month\":2,\"week\":0,\"dayOfWeek\":1}", 2026)]
    [InlineData("{\"kind\":\"easter\",\"offset\":0}", 0)]
    public void Invalid_dates_return_failures(string json, int year) => Assert.IsType<CalculationFailed>(Calculate(json, year));
}
