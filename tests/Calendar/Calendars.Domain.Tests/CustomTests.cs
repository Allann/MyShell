using System.Text.Json;
using MyShell.CalendarsDomain;
using Xunit;
namespace Calendars.Domain.Tests;

public class CustomTests
{
    internal static CalculationResult Custom(object rules, int year = 2026) => CalculationTests.Calculate(JsonSerializer.Serialize(new { kind = "custom", rules }), year);
    [Theory]
    [InlineData("EASTER", 2026, "2026-04-05")]
    [InlineData("EASTER - 2", 2027, "2027-03-26")]
    [InlineData("EASTER + 1", 2028, "2028-04-17")]
    [InlineData("FIRST_MONDAY(10)", 2026, "2026-10-05")]
    [InlineData("LAST_SUNDAY(5)", 2026, "2026-05-31")]
    [InlineData("12/25 + 1", 2026, "2026-12-26")]
    [InlineData("1/26 - 1", 2027, "2027-01-25")]
    // ACT Reconciliation Day: the Monday on or after 27 May.
    [InlineData("MONDAY_ON_OR_AFTER(5/27)", 2024, "2024-05-27")]
    [InlineData("MONDAY_ON_OR_AFTER(5/27)", 2025, "2025-06-02")]
    [InlineData("MONDAY_ON_OR_AFTER(5/27)", 2026, "2026-06-01")]
    [InlineData("MONDAY_ON_OR_AFTER(5/27)", 2027, "2027-05-31")]
    [InlineData("friday_on_or_after(12/31)", 2027, "2027-12-31")]
    public void Formula(string formula, int year, string expected) => Assert.Equal(DateOnly.Parse(expected), Assert.Single(Assert.IsType<CalculatedDates>(Custom(new { RuleType = "Formula", Formula = formula }, year)).Dates));
    [Theory]
    [InlineData("LEAP", 2028, true)]
    [InlineData("NOT LEAP", 2027, true)]
    [InlineData("YEAR > 2026", 2027, true)]
    [InlineData("YEAR < 2027", 2026, true)]
    [InlineData("YEAR >= 2027", 2027, true)]
    [InlineData("YEAR <= 2026", 2027, false)]
    [InlineData("YEAR = 2027", 2027, true)]
    [InlineData("YEAR == 2027", 2026, false)]
    [InlineData("YEAR != 2027", 2026, true)]
    [InlineData("YEAR % 4 == 0", 2028, true)]
    public void Conditions(string condition, int year, bool matches)
    {
        var result = Custom(new { ruleType = "Conditional", conditions = new[] { new { condition, formula = "1/1 + 1" } }, defaultFormula = "1/1 + 2" }, year);
        Assert.Equal(new DateOnly(year, 1, matches ? 2 : 3), Assert.Single(Assert.IsType<CalculatedDates>(result).Dates));
    }
    [Fact] public void First_matching_condition_wins() => Assert.Equal(new DateOnly(2027, 1, 2), Assert.Single(Assert.IsType<CalculatedDates>(Custom(new { ruleType = "Conditional", conditions = new[] { new { condition = "YEAR >= 2026", formula = "1/1 + 1" }, new { condition = "YEAR >= 2027", formula = "1/1 + 2" } } }, 2027)).Dates));
    [Theory]
    [InlineData("FIRST", 2)]
    [InlineData("LAST", 4)]
    [InlineData("AVERAGE", 3)]
    public void Composite(string operation, int day) => Assert.Equal(new DateOnly(2026, 1, day), Assert.Single(Assert.IsType<CalculatedDates>(Custom(new { ruleType = "Composite", subRules = new[] { new { formula = "1/1 + 1" }, new { formula = "1/1 + 3" } }, compositeOperation = operation })).Dates));
    [Fact] public void Average_floors_day_number() => Assert.Equal(new DateOnly(2026, 1, 2), Assert.Single(Assert.IsType<CalculatedDates>(Custom(new { ruleType = "Composite", subRules = new[] { new { formula = "1/1 + 1" }, new { formula = "1/1 + 2" } }, compositeOperation = "AVERAGE" })).Dates));
    [Theory]
    [InlineData("")]
    [InlineData("System.IO.File.Delete(\"x\")")]
    [InlineData("FIRST_FUNDAY(10)")]
    [InlineData("FIRST_MONDAY(13)")]
    public void Invalid_formula(string formula) => Assert.IsType<CalculationFailed>(Custom(new { ruleType = "Formula", formula }));
    [Theory]
    [InlineData("{\"kind\":\"custom\",\"rules\":{\"ruleType\":\"Conditional\",\"conditions\":[{\"condition\":\"YEAR % 0 == 0\",\"formula\":\"1/1\"}]}}")]
    [InlineData("{\"kind\":\"custom\",\"rules\":{\"ruleType\":\"Conditional\",\"conditions\":[{\"condition\":\"YEAR > 9999\",\"formula\":\"1/1\"}]}}")]
    [InlineData("{\"kind\":\"custom\",\"rules\":{\"ruleType\":\"Composite\",\"subRules\":[],\"compositeOperation\":\"FIRST\"}}")]
    [InlineData("{\"kind\":\"custom\",\"rules\":{\"ruleType\":\"Composite\",\"subRules\":[{\"formula\":\"1/1\"}],\"compositeOperation\":\"BAD\"}}")]
    public void Invalid_document(string json) => Assert.IsType<CalculationFailed>(CalculationTests.Calculate(json, 2026));
}
