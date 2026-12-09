using System.Text.Json;
using MyShell.CalendarsDomain;
using Xunit;
namespace Calendars.TestSupport;

public static class RangeCalculationContracts
{
    public static HolidayRule Rule(object rules) => Assert.IsType<HolidayRule>(HolidayRule.Parse(JsonSerializer.SerializeToElement(new { kind = "custom", rules })));
    public static HolidayRule Formula(string formula) => Rule(new { ruleType = "Formula", formula });
    public static void SignedEnvelopes()
    {
        Assert.Equal(new CalculationOffsetBounds(800, 800), Formula("1/1 +800").OffsetBounds);
        Assert.Equal(new CalculationOffsetBounds(-800, -800), Formula("EASTER -800").OffsetBounds);
        Assert.Equal(new CalculationOffsetBounds(0, 0), Formula("LAST_SUNDAY(12)").OffsetBounds);
        var conditional = Rule(new { ruleType = "Conditional", conditions = new[] { new { condition = "YEAR > 2000", formula = "1/1 -800" }, new { condition = "LEAP", formula = "EASTER +900" } }, defaultFormula = "12/31 +1200" });
        Assert.Equal(new CalculationOffsetBounds(-800, 1200), conditional.OffsetBounds);
        Assert.Equal(new CalculationOffsetBounds(-800, 900), Rule(new { ruleType = "Conditional", conditions = new[] { new { condition = "YEAR > 2000", formula = "1/1 -800" }, new { condition = "LEAP", formula = "EASTER +900" } } }).OffsetBounds);
        foreach (var (operation, expected) in new[] { ("FIRST", -801), ("LAST", 800), ("AVERAGE", -1) })
            Assert.Equal(new CalculationOffsetBounds(expected, expected), Rule(new { ruleType = "Composite", compositeOperation = operation, subRules = new[] { new { formula = "1/1 -801" }, new { formula = "12/31 +800" } } }).OffsetBounds);
        foreach (var offset in new[] { -365, 0, 365 })
            Assert.Equal(new CalculationOffsetBounds(offset, offset), Assert.IsType<HolidayRule>(HolidayRule.Parse(JsonSerializer.SerializeToElement(new { kind = "easter", offset }))).OffsetBounds);
        foreach (var document in new[] { """{"kind":"fixed","month":2,"day":29}""", """{"kind":"relativeWeekday","month":2,"week":5,"dayOfWeek":1}""", """{"kind":"lunar","calendar":"Chinese","month":1,"day":1}""" })
        {
            var rule = Assert.IsType<HolidayRule>(HolidayRule.Parse(JsonDocument.Parse(document).RootElement));
            Assert.Equal(new CalculationOffsetBounds(0, 0), rule.OffsetBounds);
            Assert.Equal(new[] { 2027 }, rule.CandidateNominalYears(new(2027, 6, 1), new(2027, 6, 30)));
        }
        Assert.Equal(new[] { 2024, 2025 }, Formula("1/1 +800").CandidateNominalYears(new(2027, 3, 12), new(2027, 3, 12)));
        Assert.Equal(new[] { 2029, 2030 }, Formula("12/31 -800").CandidateNominalYears(new(2027, 10, 22), new(2027, 10, 22)));
        // Inverse observation padding must include a Jan 1 sacred date observed in December.
        Assert.Equal(new[] { 2021, 2022 }, Formula("1/1").CandidateNominalYears(new(2021, 12, 31), new(2021, 12, 31)));
        Assert.Equal(new[] { 1 }, Formula("1/1").CandidateNominalYears(DateOnly.MinValue, DateOnly.MinValue));
        Assert.Equal(new[] { 9999 }, Formula("12/31").CandidateNominalYears(DateOnly.MaxValue, DateOnly.MaxValue));
        // An inverse envelope touching either representable endpoint still intersects.
        Assert.Equal(new[] { 1 }, Formula("1/1 +2").CandidateNominalYears(DateOnly.MinValue, DateOnly.MinValue));
        Assert.Equal(new[] { 9999 }, Formula("12/31 -2").CandidateNominalYears(DateOnly.MaxValue, DateOnly.MaxValue));
        Assert.Empty(Formula("1/1 +2147483647").CandidateNominalYears(DateOnly.MinValue, DateOnly.MaxValue));
        Assert.Empty(Formula("1/1 -2147483647").CandidateNominalYears(DateOnly.MinValue, DateOnly.MaxValue));
        foreach (var sign in new[] { "+", "-" })
        {
            var extreme = Formula($"1/1 {sign}2147483647");
            Assert.Equal("invalid_date", Assert.IsType<CalculationFailed>(extreme.Calculate(2027)).Error.Code);
            Assert.Equal("unsupported_year", Assert.IsType<CalculationFailed>(extreme.Calculate(0)).Error.Code);
            var formula = $"1/1 {sign}2147483647";
            Assert.Equal(extreme.OffsetBounds, Rule(new { ruleType = "Composite", compositeOperation = "AVERAGE", subRules = new[] { new { formula }, new { formula }, new { formula } } }).OffsetBounds);
        }
        Assert.Equal(new[] { 1 }, Formula("1/1 +800").CandidateNominalYears(new(3, 3, 12), new(3, 3, 12)));
        Assert.Equal(new[] { 9999 }, Formula("12/31 -800").CandidateNominalYears(new(9997, 10, 22), new(9997, 10, 22)));
        var snapshot = CatalogSnapshot.Empty;
        CatalogEntry Save(string collection, RecordData data)
        {
            var change = CatalogRules.Save(snapshot, collection, data);
            var saved = Assert.IsType<CatalogSaved>(change.Result); snapshot = change.Snapshot; return saved.Entry;
        }
        var jurisdiction = Save("jurisdictions", new() { Name = "Range", Code = "RANGE", Type = "federal", DefaultTimeZone = "UTC" });
        DefinitionEntry Definition(string formula, bool active = true) => Assert.IsType<DefinitionEntry>(Save("holiday-definitions", new() { Name = formula, IsActive = active, Rule = Formula(formula).Document, JurisdictionRules = [new(jurisdiction.Id.Value, true, "noSubstitute", null, null, null, null)] }));
        var longOffset = Definition("1/1 +800");
        Definition("1/1 -800", false);
        Definition("1/1");
        var plan = HolidayKnowledge.PlanDateRange(snapshot, new(2027, 3, 12), new(2028, 3, 12)).ToArray();
        Assert.Equal(new[] { NominalCalculation.Requested(2027), NominalCalculation.Requested(2028), NominalCalculation.Supplemental(2024, longOffset.Id), NominalCalculation.Supplemental(2025, longOffset.Id), NominalCalculation.Supplemental(2026, longOffset.Id) }, plan);
        Assert.All(plan, calculation =>
        {
            if (calculation.Year is 2027 or 2028)
            {
                Assert.False(calculation.IsSupplemental);
                Assert.Null(calculation.DefinitionId);
            }
            else
            {
                Assert.True(calculation.IsSupplemental);
                Assert.Equal(longOffset.Id, calculation.DefinitionId);
            }
        });
        Assert.Equal(new[] { NominalCalculation.Requested(2027) }, HolidayKnowledge.PlanDateRange(CatalogSnapshot.Empty, new(2027, 3, 12), new(2027, 3, 12)));
    }
}
