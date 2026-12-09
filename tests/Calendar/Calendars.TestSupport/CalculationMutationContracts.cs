using System.Globalization;
using System.Text.Json;
using MyShell.CalendarsDomain;
using Xunit;
namespace Calendars.TestSupport;

// Shared public-domain contracts: independently asserted by unit tests and a Gherkin scenario.
public static class CalculationMutationContracts
{
    private static JsonElement Json(object value) => JsonSerializer.SerializeToElement(value);
    private static object Fixed(int month = 1, int day = 1) => new { kind = "fixed", month, day };
    private static void Parsed(object rule, bool valid)
    {
        var parsed = HolidayRule.Parse(Json(rule));
        Assert.Equal(valid, parsed is not null);
        if (parsed is not null) Assert.Equal(Json(rule).GetRawText(), parsed.Document.GetRawText());
    }
    private static CalculationResult Calculate(object rule, int year = 2026) => HolidayCalculation.Calculate(Json(rule), year);
    private static void Failure(object rule, string code, int year = 2026)
    {
        var error = Assert.IsType<CalculationFailed>(Calculate(rule, year)).Error;
        Assert.Equal(code, error.Code); Assert.False(string.IsNullOrWhiteSpace(error.Message));
        if (code == "invalid_lunar_date" && Json(rule).TryGetProperty("month", out var month) && (month.GetInt32() is 0 or 13 or 14 || Json(rule).GetProperty("day").GetInt32() is 0 or 31 || Json(rule).GetProperty("calendar").GetString() != "Chinese" && Json(rule).GetProperty("isLeapMonth").GetBoolean())) Assert.Equal("Invalid month/day or leap-month parameters",error.Message);
    }
    public static void ValidationBoundaries()
    {
        foreach (var month in new[] { 0, 1, 12, 13 })
        foreach (var day in new[] { 0, 1, 29, 31, 32 })
            Parsed(Fixed(month, day), month is 1 or 12 && day is >= 1 and <= 31);
        Parsed(Fixed(2,29), true); Parsed(Fixed(2,30), false);
        foreach (var month in new[] { 0, 1, 12, 13 })
        foreach (var week in new[] { -2, -1, 0, 1, 5, 6 })
        foreach (var day in new[] { 0, 1, 7, 8 })
            Parsed(new { kind = "relativeWeekday", month, week, dayOfWeek = day }, month is >= 1 and <= 12 && week is -1 or >= 1 and <= 5 && day is >= 1 and <= 7);
        foreach (var offset in new[] { -366, -365, 0, 365, 366 }) Parsed(new { kind = "easter", offset }, offset is >= -365 and <= 365);
        foreach (var calendar in new[] { "chinese", "islamic", "hijri", "hebrew", "Unknown" })
        foreach (var month in new[] { 0, 1, 13, 14 })
        foreach (var day in new[] { 0, 1, 30, 31 })
            Parsed(new { kind = "lunar", calendar, month, day }, calendar != "Unknown" && month is >= 1 and <= 13 && day is >= 1 and <= 30);
        Parsed(new { kind = "unknown" }, false); Parsed(new { kind = "fixed", month = 1 }, false);
        Parsed(new { kind = "fixed", month = "bad", day = 1 }, false);
        Parsed(new { kind = "easter", offset = 999999999999L }, false);
        Parsed(new { kind = "custom", rules = new { ruleType = "Formula", formula = "EASTER + 999999999999999" } }, false);
        Parsed(new { kind = "custom", rules = new { ruleType = "Formula", formula = "EASTER" } }, true);
        Parsed(new { kind = "custom", rules = new { ruleType = "Formula", formula = "BAD" } }, false);
        Parsed(new { kind = "custom", rules = new { ruleType = "Conditional", conditions = Array.Empty<object>() } }, false);
        Parsed(new { kind = "custom", rules = new { ruleType = "Composite", subRules = Array.Empty<object>(), compositeOperation = "FIRST" } }, false);
        foreach (var year in new[] { 1, 9999 })
            Assert.Equal(new DateOnly(year,1,1), Assert.Single(Assert.IsType<CalculatedDates>(Calculate(Fixed(), year)).Dates));
        foreach (var year in new[] { 0, 10000 }) Failure(Fixed(), "unsupported_year", year);
        Failure(new { kind = "unknown" }, "invalid_rule");
        Failure(new { kind = "fixed", month = 1 }, "invalid_rule");
        Assert.Contains("Required field day",Assert.IsType<CalculationFailed>(Calculate(new { kind="fixed", month=1 })).Error.Message);
        Failure(new { kind = (string?)null }, "invalid_rule");
        Failure(new { kind = "fixed", month = "bad", day = 1 }, "invalid_rule");
        Failure(new { kind = "fixed", month = 999999999999L, day = 1 }, "invalid_rule");
        Failure(Fixed(2,30), "invalid_date");
        foreach (var week in new[] { -2, 0, 6 }) Failure(new { kind = "relativeWeekday", month = 1, week, dayOfWeek = 1 }, "invalid_date");
        foreach (var day in new[] { 0, 8 }) Failure(new { kind = "relativeWeekday", month = 1, week = 1, dayOfWeek = day }, "invalid_date");
        Failure(new { kind = "relativeWeekday", month = 2, week = 5, dayOfWeek = 1 }, "invalid_date");
    }
    public static void CustomBoundaries()
    {
        object Rule(object rules) => new { kind = "custom", rules };
        foreach (var condition in new[] { "YEAR <= 2026", "YEAR > 2026", "YEAR < 2026", "YEAR >= 2026", "YEAR == 2026", "YEAR != 2026" })
        foreach (var year in new[] { 2025, 2026, 2027 })
        {
            var expected = condition switch { "YEAR <= 2026" => year <= 2026, "YEAR > 2026" => year > 2026, "YEAR < 2026" => year < 2026, "YEAR >= 2026" => year >= 2026, "YEAR == 2026" => year == 2026, _ => year != 2026 };
            var rule = Rule(new { ruleType = "Conditional", conditions = new[] { new { condition, formula = "1/1" } }, defaultFormula = "1/2" });
            Assert.Equal(new DateOnly(year,1,expected ? 1 : 2), Assert.Single(Assert.IsType<CalculatedDates>(Calculate(rule,year)).Dates));
        }
        foreach (var rules in new object[] {
            new { ruleType = "Conditional", conditions = Array.Empty<object>() },
            new { ruleType = "Conditional", conditions = new[] { new { condition = "BAD", formula = "1/1" } } },
            new { ruleType = "Conditional", conditions = new[] { new { condition = "YEAR % 0 == 0", formula = "1/1" } } },
            new { ruleType = "Conditional", conditions = new[] { new { condition = "YEAR > 9999", formula = "1/1" } } },
            new { ruleType = "Composite", subRules = Array.Empty<object>(), compositeOperation = "FIRST" },
            new { ruleType = "Composite", subRules = new[] { new { formula = "1/1" } }, compositeOperation = "BAD" },
            new { ruleType = "Formula", formula = "BAD" }, new { ruleType = "BAD" } }) Failure(Rule(rules), "invalid_date");
        Failure(Rule(new { ruleType = "Formula", formula = "EASTER + 999999999999999" }), "invalid_rule");
        foreach (var formula in new[] { "first_sunday(1)", "last_monday(12)", "1/1", "EASTER+0" })
            Assert.IsType<CalculatedDates>(Calculate(Rule(new { ruleType = "formula", formula })));
    }
    public static void LunarBoundaries()
    {
        foreach (var (name, calendar) in new (string, Calendar)[] { ("Chinese", new ChineseLunisolarCalendar()), ("Hijri", new HijriCalendar { HijriAdjustment = 0 }), ("Hebrew", new HebrewCalendar()) })
        {
            object Rule(int month, int day, bool leap = false) => new { kind = "lunar", calendar = name, month, day, isLeapMonth = leap };
            Failure(Rule(1,1), "unsupported_year", calendar.MinSupportedDateTime.Year-1);
            if (calendar.MaxSupportedDateTime.Year < 9999) Failure(Rule(1,1), "unsupported_year", calendar.MaxSupportedDateTime.Year);
            foreach (var month in new[] { 0, 14 }) Failure(Rule(month,1), "invalid_lunar_date");
            foreach (var day in new[] { 0, 31 }) Failure(Rule(1,day), "invalid_lunar_date");
            if (name != "Chinese") Failure(Rule(1,1,true), "invalid_lunar_date");
            if (name != "Hebrew") Failure(Rule(13,1), "invalid_lunar_date");
            // The independent oracle scans Gregorian days; production converts lunar years.
            foreach (var year in new[] { 2023, 2024, 2026, 2008, 2030, calendar.MinSupportedDateTime.Month == 1 && calendar.MinSupportedDateTime.Day == 1 ? calendar.MinSupportedDateTime.Year : calendar.MinSupportedDateTime.Year + 1, calendar.MaxSupportedDateTime.Month == 12 && calendar.MaxSupportedDateTime.Day == 31 ? calendar.MaxSupportedDateTime.Year : calendar.MaxSupportedDateTime.Year - 1 })
            foreach (var month in new[] { 1, 3, 12, 13 })
            foreach (var day in new[] { 1, 29, 30 })
            {
                if (month == 13 && name != "Hebrew") continue;
                var expected = new List<DateOnly>();
                for (var number = new DateOnly(year,1,1).DayNumber; number <= new DateOnly(year,12,31).DayNumber; number++)
                {
                    var date = DateOnly.FromDayNumber(number).ToDateTime(TimeOnly.MinValue);
                    var actualMonth = calendar.GetMonth(date);
                    if (calendar is ChineseLunisolarCalendar chinese)
                    {
                        var leapMonth = chinese.GetLeapMonth(chinese.GetYear(date));
                        if (actualMonth == leapMonth) continue;
                        if (leapMonth > 0 && actualMonth > leapMonth) actualMonth--;
                    }
                    if (actualMonth == month && calendar.GetDayOfMonth(date) == day) expected.Add(DateOnly.FromDateTime(date));
                }
                var result = Calculate(Rule(month,day),year);
                if (expected.Count == 0) { var error=Assert.IsType<CalculationFailed>(result).Error; Assert.Equal("invalid_lunar_date",error.Code); Assert.False(string.IsNullOrWhiteSpace(error.Message)); }
                else { Assert.True(result is CalculatedDates, $"{name} {year} {month}/{day}: {result}"); var success=Assert.IsType<CalculatedDates>(result); Assert.Equal(expected,success.Dates); Assert.Equal(calendar.GetType().Name+(name == "Hijri" ? " (HijriAdjustment=0)" : ""),success.Method); }
            }
        }
        Failure(new { kind = "lunar", calendar = "Chinese", month = 1, day = 1, isLeapMonth = true }, "invalid_lunar_date", 2023);
        Failure(new { kind = "lunar", calendar = "Unknown", month = 1, day = 1 }, "invalid_date");
        Failure(new { kind = "lunar", calendar = "Chinese", month = 2, day = 1, isLeapMonth = true }, "invalid_lunar_date", 2026);
    }
    public static void EasterOracle()
    {
        // Gauss computus independently checks the production Meeus/Jones/Butcher kernel.
        for (var year = 1583; year <= 9999; year++)
        {
            var a=year%19; var b=year%4; var c=year%7; var century=year/100;
            var p=(13+8*century)/25; var q=century/4;
            var m=(15-p+century-q)%30; var n=(4+century-q)%7;
            var d=(19*a+m)%30; var e=(2*b+4*c+6*d+n)%7;
            var expected=new DateOnly(year,3,22).AddDays(d+e);
            if (d==29 && e==6 || d==28 && e==6 && a>10) expected=expected.AddDays(-7);
            Assert.Equal(expected,Assert.Single(Assert.IsType<CalculatedDates>(Calculate(new { kind="easter", offset=0 },year)).Dates));
        }
    }
    public static void SubstitutionBoundaries()
    {
        foreach (var date in new[] { new DateOnly(2026,12,12), new DateOnly(2026,7,25), new DateOnly(2026,8,1), new DateOnly(2026,1,3) })
            Assert.Equal(date.AddDays(-1), HolidayCalculation.Observe(date,"customRule"));
    }
}




