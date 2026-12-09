using System.Text.Json;
using System.Globalization;
namespace MyShell.CalendarsDomain;

public sealed record CalendarError(string Code, string Message);
public abstract record CalculationResult;
public sealed record CalculatedDates(IReadOnlyList<DateOnly> Dates, string Method) : CalculationResult;
public sealed record CalculationFailed(CalendarError Error) : CalculationResult;
public static class HolidayCalculation
{
    public static CalculationResult Calculate(JsonElement rule, int year)
    {
        if (year is < 1 or > 9999) return Fail("unsupported_year", "Year must be 1 through 9999");
        try
        {
            if (Text(rule, "kind") == "lunar") return Lunar(rule, year);
            var result = Text(rule, "kind") switch
            {
                "fixed" => Fixed(year, Number(rule, "month"), Number(rule, "day")),
                "relativeWeekday" => Weekday(year, Number(rule, "month"), Number(rule, "week"), Number(rule, "dayOfWeek")),
                "easter" => Easter(year).AddDays(Number(rule, "offset")),
                "custom" => CustomCalculation.Parse(Property(rule, "rules")).Evaluate(year),
                _ => (DateOnly?)null
            };
            return result is { } date ? new CalculatedDates(Array.AsReadOnly(new[] { date }), Text(rule, "kind")) : Fail("invalid_rule", "Unsupported holiday rule");
        }
        catch (ArgumentException e) { return Fail("invalid_date", e.Message); }
        catch (InvalidOperationException e) { return Fail("invalid_rule", e.Message); }
        catch (KeyNotFoundException e) { return Fail("invalid_rule", e.Message); }
        catch (OverflowException e) { return Fail("invalid_rule", e.Message); }
        catch (FormatException e) { return Fail("invalid_rule", e.Message); }
    }
    private static CalculationResult Lunar(JsonElement rule, int year)
    {
        var calendar = LunarProfile(Text(rule, "calendar"));
        var start = new DateTime(year, 1, 1); var end = new DateTime(year, 12, 31);
        if (start < calendar.MinSupportedDateTime || end > calendar.MaxSupportedDateTime) return Fail("unsupported_year", "Gregorian year is outside the conversion profile range");
        var month = Number(rule, "month"); var day = Number(rule, "day");
        var leap = rule.EnumerateObject().Any(p => p.Name.Equals("isLeapMonth", StringComparison.OrdinalIgnoreCase) && p.Value.ValueKind == JsonValueKind.True);
        if (!ValidLunarParameters(calendar, month, day, leap)) return Fail("invalid_lunar_date", "Invalid month/day or leap-month parameters");
        var dates = new List<DateOnly>();
        // Enumerate lunar years intersecting the Gregorian year. A January-only
        // conversion loses the second Hijri occurrence (e.g. 2008).
        for (var lunarYear = calendar.GetYear(start); lunarYear <= calendar.GetYear(end); lunarYear++)
        {
            var actualMonth = LunarMonth(calendar, lunarYear, month, leap);
            if (actualMonth == 0) continue;

            var converted = LunarDate(calendar, lunarYear, actualMonth, day);
            if (converted is { } date && date >= start && date <= end) dates.Add(DateOnly.FromDateTime(date));
        }
        return dates.Count == 0 ? Fail("invalid_lunar_date", "No such lunar date in the requested Gregorian year") : new CalculatedDates(dates.Distinct().Order().ToArray(), $"{calendar.GetType().Name}" + (calendar is HijriCalendar ? " (HijriAdjustment=0)" : ""));
    }
    private static DateTime? LunarDate(Calendar calendar, int year, int month, int day)
    {
        // Supported Gregorian years can intersect partial first/last lunar years.
        // A candidate outside the profile must not suppress another valid occurrence.
        try
        {
            if (month > calendar.GetMonthsInYear(year) || day > calendar.GetDaysInMonth(year, month)) return null;
            return calendar.ToDateTime(year, month, day, 0, 0, 0, 0);
        }
        catch (ArgumentOutOfRangeException) { return null; }
    }
    private static Calendar LunarProfile(string name) => name.ToLowerInvariant() switch
    {
        "chinese" => new ChineseLunisolarCalendar(),
        "islamic" or "hijri" => new HijriCalendar { HijriAdjustment = 0 },
        "hebrew" => new HebrewCalendar(),
        _ => throw new ArgumentException("Unknown lunar calendar profile")
    };
    private static bool ValidLunarParameters(Calendar calendar, int month, int day, bool leap) =>
        month >= 1 && month <= (calendar is HebrewCalendar ? 13 : 12) && day is >= 1 and <= 30 && (!leap || calendar is ChineseLunisolarCalendar);
    private static int LunarMonth(Calendar calendar, int year, int month, bool leap)
    {
        if (calendar is not ChineseLunisolarCalendar chinese) return month;
        var leapMonth = chinese.GetLeapMonth(year);
        if (leap) return leapMonth == month + 1 ? leapMonth : 0;
        return leapMonth > 0 && month >= leapMonth ? month + 1 : month;
    }
    internal static CalculationFailed Fail(string code, string message) => new(new(code, message));
    internal static string Text(JsonElement value, string name) => Property(value, name).GetString() ?? "";
    internal static int Number(JsonElement value, string name) => Property(value, name).GetInt32();
    internal static JsonElement Property(JsonElement value, string name)
    {
        foreach (var property in value.EnumerateObject()) if (property.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) return property.Value;
        throw new KeyNotFoundException($"Required field {name} is missing");
    }
    internal static DateOnly Fixed(int year, int month, int day) => new(year, month, day);
    internal static DateOnly Weekday(int year, int month, int week, int day)
    {
        if (week is not (-1 or >= 1 and <= 5) || day is < 1 or > 7) throw new ArgumentException("Week must be 1..5 or -1 and weekday 1..7");
        var target = day % 7;
        var start = new DateOnly(year, month, week == -1 ? DateTime.DaysInMonth(year, month) : 1);
        var offset = week == -1 ? -(((int)start.DayOfWeek - target + 7) % 7) : ((target - (int)start.DayOfWeek + 7) % 7) + 7 * (week - 1);
        var date = start.AddDays(offset);
        if (date.Month != month) throw new ArgumentException("Requested weekday occurrence does not exist");
        return date;
    }
    // Ported from JJs.CalendarManagement.Sdk/HolidayCalculation/HolidayCalculator.cs:
    // Anonymous Gregorian computus, fixed and nth/last weekday kernels. DateOnly and
    // typed errors replace DateTime/exception-or-silent-skipping public behavior.
    internal static DateOnly Easter(int year)
    {
        var a = year % 19; var b = year / 100; var c = year % 100; var d = b / 4; var e = b % 4;
        var f = (b + 8) / 25; var g = (b - f + 1) / 3; var h = (19 * a + b - d - g + 15) % 30;
        var i = c / 4; var k = c % 4; var l = (32 + 2 * e + 2 * i - h - k) % 7; var m = (a + 11 * h + 22 * l) / 451;
        return new(year, (h + l - 7 * m + 114) / 31, (h + l - 7 * m + 114) % 31 + 1);
    }
    // Source SDK substitution families, including its special Christmas/New Year
    // custom handling. Sacred dates deliberately remain on their calculated date.
    public static DateOnly Observe(DateOnly date, string rule)
    {
        if (date.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday)) return date;
        var saturday = date.DayOfWeek == DayOfWeek.Saturday;
        return rule switch
        {
            "moveToMonday" => date.AddDays(saturday ? 2 : 1),
            "moveToFriday" => date.AddDays(saturday ? -1 : -2),
            "moveToNearestWorkday" => date.AddDays(saturday ? -1 : 1),
            "customRule" => ObserveCustom(date, saturday),
            _ => date
        };
    }
    private static DateOnly ObserveCustom(DateOnly date, bool saturday) =>
        (date.Month == 12 && date.Day is 25 or 26) || (date.Month == 1 && date.Day == 1)
            ? date.AddDays(saturday ? 2 : 1)
            : date.AddDays(saturday ? -1 : 1);
}




