using System.Text.Json;
namespace MyShell.CalendarsDomain;

// Every calculated date lies between Jan 1 + Minimum and Dec 31 + Maximum
// of its nominal year. Signed bounds retain the full custom DSL offset range.
public sealed record CalculationOffsetBounds(int Minimum, int Maximum);

public sealed record HolidayRule
{
    public JsonElement Document { get; }
    private HolidayRule(JsonElement document) => Document = document.Clone();
    public static HolidayRule? Parse(JsonElement document)
    {
        try
        {
            var valid = HolidayCalculation.Text(document, "kind") switch
            {
                "fixed" => ValidFixed(document),
                "relativeWeekday" => ValidWeekday(document),
                "easter" => HolidayCalculation.Number(document, "offset") is >= -365 and <= 365,
                "lunar" => ValidLunar(document),
                "custom" => ValidCustom(document),
                _ => false
            };
            return valid ? new(document) : null;
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or KeyNotFoundException or OverflowException or FormatException) { return null; }
    }
    private static bool ValidFixed(JsonElement document)
    {
        _ = new DateOnly(2000, HolidayCalculation.Number(document, "month"), HolidayCalculation.Number(document, "day"));
        return true;
    }
    private static bool ValidWeekday(JsonElement document)
    {
        _ = new DateOnly(2000, HolidayCalculation.Number(document, "month"), 1);
        return HolidayCalculation.Number(document, "week") is (-1 or >= 1 and <= 5) && HolidayCalculation.Number(document, "dayOfWeek") is >= 1 and <= 7;
    }
    private static bool ValidLunar(JsonElement document) =>
        HolidayCalculation.Text(document, "calendar").ToLowerInvariant() is ("chinese" or "islamic" or "hijri" or "hebrew") &&
        HolidayCalculation.Number(document, "month") is >= 1 and <= 13 && HolidayCalculation.Number(document, "day") is >= 1 and <= 30;
    private static bool ValidCustom(JsonElement document)
    {
        _ = CustomCalculation.Parse(HolidayCalculation.Property(document, "rules"));
        return true;
    }
    public CalculationResult Calculate(int year) => HolidayCalculation.Calculate(Document, year);
    public CalculationOffsetBounds OffsetBounds => HolidayCalculation.Text(Document, "kind") switch
    {
        "custom" => CustomCalculation.Parse(HolidayCalculation.Property(Document, "rules")).OffsetBounds,
        "easter" => new(HolidayCalculation.Number(Document, "offset"), HolidayCalculation.Number(Document, "offset")),
        _ => new(0, 0)
    };
    public IEnumerable<int> CandidateNominalYears(DateOnly from, DateOnly to)
    {
        var bounds = OffsetBounds;
        // Invert the calculation envelope, including up to two days either way
        // for observed substitutions. Use long before subtraction, then clamp.
        var first = (long)from.DayNumber - 2 - bounds.Maximum;
        var last = (long)to.DayNumber + 2 - bounds.Minimum;
        if (last < DateOnly.MinValue.DayNumber || first > DateOnly.MaxValue.DayNumber) yield break;
        var firstYear = DateOnly.FromDayNumber((int)Math.Max(DateOnly.MinValue.DayNumber, first)).Year;
        var lastYear = DateOnly.FromDayNumber((int)Math.Min(DateOnly.MaxValue.DayNumber, last)).Year;
        for (var year = firstYear; year <= lastYear; year++) yield return year;
    }
}
