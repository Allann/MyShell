using MyShell.CalendarsDomain;
using Xunit;
namespace Calendars.Domain.Tests;

public class CalculationFailureTests
{
    [Theory]
    [InlineData("{\"kind\":\"fixed\",\"month\":99999999999999,\"day\":1}")]
    [InlineData("{\"kind\":\"custom\",\"rules\":{\"ruleType\":\"Formula\",\"formula\":\"EASTER + 999999999999999\"}}")]
    public void Oversized_numbers_are_typed_calculation_errors(string json) => Assert.IsType<CalculationFailed>(CalculationTests.Calculate(json, 2026));
}
