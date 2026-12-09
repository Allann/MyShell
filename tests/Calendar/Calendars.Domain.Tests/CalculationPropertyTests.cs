using System.Text.Json;
using CsCheck;
using MyShell.CalendarsDomain;
using Xunit;

namespace Calendars.Domain.Tests;

public class CalculationPropertyTests
{
    [Fact]
    public void Signed_formula_and_composite_candidates_contain_every_calculated_and_observed_nominal_year() =>
        Gen.Select(Gen.Int[20, 9979], Gen.Int[-5000, 5000], Gen.Int[-5000, 5000]).Sample((year, firstOffset, secondOffset) =>
        {
            var first = $"1/1 {(firstOffset < 0 ? '-' : '+')}{Math.Abs(firstOffset)}";
            var second = $"12/31 {(secondOffset < 0 ? '-' : '+')}{Math.Abs(secondOffset)}";
            var rules = new[] {
                Calendars.TestSupport.RangeCalculationContracts.Formula(first),
                Calendars.TestSupport.RangeCalculationContracts.Rule(new { ruleType = "Conditional", conditions = new[] { new { condition = "LEAP", formula = first } }, defaultFormula = second }),
                Calendars.TestSupport.RangeCalculationContracts.Rule(new { ruleType = "Composite", compositeOperation = "FIRST", subRules = new[] { new { formula = first }, new { formula = second } } }),
                Calendars.TestSupport.RangeCalculationContracts.Rule(new { ruleType = "Composite", compositeOperation = "LAST", subRules = new[] { new { formula = first }, new { formula = second } } }),
                Calendars.TestSupport.RangeCalculationContracts.Rule(new { ruleType = "Composite", compositeOperation = "AVERAGE", subRules = new[] { new { formula = first }, new { formula = second } } })
            };
            foreach (var rule in rules)
            {
                var calculated = Assert.Single(Assert.IsType<CalculatedDates>(rule.Calculate(year)).Dates);
                Assert.InRange(calculated.DayNumber, new DateOnly(year, 1, 1).DayNumber + rule.OffsetBounds.Minimum, new DateOnly(year, 12, 31).DayNumber + rule.OffsetBounds.Maximum);
                foreach (var displacement in new[] { -2, 0, 2 })
                {
                    var observed = calculated.AddDays(displacement);
                    Assert.Contains(year, rule.CandidateNominalYears(observed, observed));
                }
            }
            var date = Assert.Single(Assert.IsType<CalculatedDates>(rules[0].Calculate(year)).Dates);
            Assert.InRange(rules[0].CandidateNominalYears(date, date).Count(), 1, 2);
        }, seed: "0N0XIzNsQ0O2", iter: 1000, threads: 1);
    private static readonly Gen<DateOnly> InteriorDate = Gen.Int[1, DateOnly.MaxValue.DayNumber - 2].Select(DateOnly.FromDayNumber);
    private static readonly Gen<string> MovingRule = Gen.OneOf(Gen.Const("moveToMonday"), Gen.Const("moveToFriday"), Gen.Const("moveToNearestWorkday"), Gen.Const("customRule"));

    [Fact]
    public void GregorianEasterIsSundayBetweenMarch22AndApril25() => Gen.Int[1583, 9999].Sample(year =>
    {
        var date = Result(new { kind = "easter", offset = 0 }, year);
        Assert.Equal(DayOfWeek.Sunday, date.DayOfWeek);
        Assert.InRange(date, new DateOnly(year, 3, 22), new DateOnly(year, 4, 25));
    }, seed: "0N0XIzNsQ0O2", iter: 1000, threads: 1);

    [Fact]
    public void LastWeekdayStaysInTheMonthAndHasNoLaterOccurrence() =>
        Gen.Select(Gen.Int[1, 9998], Gen.Int[1, 12], Gen.Int[1, 7]).Sample((year, month, weekday) =>
        {
            var date = Result(new { kind = "relativeWeekday", month, week = -1, dayOfWeek = weekday }, year);
            Assert.Equal((year, month), (date.Year, date.Month));
            Assert.Equal(weekday % 7, (int)date.DayOfWeek);
            Assert.NotEqual(month, date.AddDays(7).Month);
        }, seed: "0N0XIzNsQ0O2", iter: 1000, threads: 1);

    [Fact]
    public void MovingObservationLandsOnAWeekdayWithinTwoDaysAndIsIdempotent() =>
        Gen.Select(InteriorDate, MovingRule).Sample((date, rule) =>
        {
            var observed = HolidayCalculation.Observe(date, rule);
            Assert.DoesNotContain(observed.DayOfWeek, new[] { DayOfWeek.Saturday, DayOfWeek.Sunday });
            Assert.InRange(Math.Abs(observed.DayNumber - date.DayNumber), 0, 2);
            Assert.Equal(observed, HolidayCalculation.Observe(observed, rule));
            if (date.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday)) Assert.Equal(date, observed);
        }, seed: "0N0XIzNsQ0O2", iter: 1000, threads: 1);

    [Fact]
    public void SacredAndUnsubstitutedDatesNeverMove() => InteriorDate.Sample(date =>
    {
        Assert.Equal(date, HolidayCalculation.Observe(date, "sacredDate"));
        Assert.Equal(date, HolidayCalculation.Observe(date, "noSubstitute"));
    }, seed: "0N0XIzNsQ0O2", iter: 1000, threads: 1);

    [Fact]
    public void ParsedRulesOwnTheirDocumentAfterTheInputIsDisposed() =>
        Gen.Select(Gen.Int[1, 9999], Gen.Int[1, 12], Gen.Int[1, 28]).Sample((year, month, day) =>
        {
            HolidayRule rule;
            using (var input = JsonDocument.Parse(JsonSerializer.Serialize(new { kind = "fixed", month, day })))
                rule = Assert.IsType<HolidayRule>(HolidayRule.Parse(input.RootElement));
            Assert.Equal(new DateOnly(year, month, day), Assert.Single(Assert.IsType<CalculatedDates>(rule.Calculate(year)).Dates));
        }, seed: "0N0XIzNsQ0O2", iter: 1000, threads: 1);

    private static DateOnly Result<T>(T rule, int year) => Assert.Single(Assert.IsType<CalculatedDates>(
        HolidayCalculation.Calculate(JsonSerializer.SerializeToElement(rule), year)).Dates);
}
