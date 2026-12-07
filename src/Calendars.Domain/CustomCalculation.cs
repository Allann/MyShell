using System.Collections.Immutable;
using System.Text.Json;
using System.Text.RegularExpressions;
namespace MyShell.CalendarsDomain;
// Adapted from the source SDK's EvaluateCustomFormula/EvaluateConditionalRule/
// EvaluateCompositeRule vocabulary. Parsing creates a closed, immutable AST;
// arbitrary code and malformed/nonmatching documents cannot become dates.
internal abstract record CustomCalculation
{
    internal abstract DateOnly Evaluate(int year);
    internal abstract CalculationOffsetBounds OffsetBounds { get; }
    internal static CustomCalculation Parse(JsonElement document)
    {
        return HolidayCalculation.Text(document, "ruleType").ToUpperInvariant() switch
        {
            "FORMULA" => ParseFormula(HolidayCalculation.Text(document, "formula")),
            "CONDITIONAL" => ParseConditional(document),
            "COMPOSITE" => ParseComposite(document),
            _ => throw new ArgumentException("Unsupported custom rule type")
        };
    }
    private static CustomCalculation ParseConditional(JsonElement document)
    {
        var branches = HolidayCalculation.Property(document, "conditions").EnumerateArray().Select(item => new Branch(ParseCondition(HolidayCalculation.Text(item, "condition")), ParseFormula(HolidayCalculation.Text(item, "formula")))).ToImmutableArray();
        if (branches.Length == 0) throw new ArgumentException("Conditional rule requires branches");
        var fallback = document.EnumerateObject().FirstOrDefault(p => p.Name.Equals("defaultFormula", StringComparison.OrdinalIgnoreCase)).Value;
        return new Conditional(branches, fallback.ValueKind == JsonValueKind.String ? ParseFormula(fallback.GetString()!) : null);
    }
    private static CustomCalculation ParseComposite(JsonElement document)
    {
        var formulas = HolidayCalculation.Property(document, "subRules").EnumerateArray().Select(item => ParseFormula(HolidayCalculation.Text(item, "formula"))).ToImmutableArray();
        if (formulas.Length == 0) throw new ArgumentException("Composite requires at least one subrule");
        var operation = HolidayCalculation.Text(document, "compositeOperation").ToUpperInvariant() switch { "FIRST" => CompositeOperation.First, "LAST" => CompositeOperation.Last, "AVERAGE" => CompositeOperation.Average, _ => throw new ArgumentException("Unsupported composite operation") };
        return new Composite(formulas, operation);
    }
    private static CustomCalculation ParseFormula(string text)
    {
        text = Regex.Replace(text.ToUpperInvariant(), @"\s+", "");
        var easter = Regex.Match(text, @"^EASTER(?:([+-])([0-9]+))?$");
        if (easter.Success) return new EasterFormula(ParseOffset(easter.Groups[1].Value, easter.Groups[2].Value));
        var fixedDate = Regex.Match(text, @"^([0-9]{1,2})/([0-9]{1,2})(?:([+-])([0-9]+))?$");
        if (fixedDate.Success)
        {
            var month = int.Parse(fixedDate.Groups[1].Value); var day = int.Parse(fixedDate.Groups[2].Value);
            _ = new DateOnly(2000, month, day);
            return new FixedFormula(month, day, ParseOffset(fixedDate.Groups[3].Value, fixedDate.Groups[4].Value));
        }
        var weekday = Regex.Match(text, @"^(FIRST|LAST)_(MONDAY|TUESDAY|WEDNESDAY|THURSDAY|FRIDAY|SATURDAY|SUNDAY)\(([0-9]{1,2})\)$");
        if (weekday.Success)
        {
            var month = int.Parse(weekday.Groups[3].Value); _ = new DateOnly(2000, month, 1);
            var day = (int)Enum.Parse<DayOfWeek>(weekday.Groups[2].Value, true); return new WeekdayFormula(month, weekday.Groups[1].Value == "FIRST" ? 1 : -1, day == 0 ? 7 : day);
        }
        var onOrAfter = Regex.Match(text, @"^(MONDAY|TUESDAY|WEDNESDAY|THURSDAY|FRIDAY|SATURDAY|SUNDAY)_ON_OR_AFTER\(([0-9]{1,2})/([0-9]{1,2})\)$");
        if (onOrAfter.Success)
        {
            var month = int.Parse(onOrAfter.Groups[2].Value); var day = int.Parse(onOrAfter.Groups[3].Value);
            _ = new DateOnly(2000, month, day);
            return new OnOrAfterFormula(month, day, Enum.Parse<DayOfWeek>(onOrAfter.Groups[1].Value, true));
        }
        throw new ArgumentException("Unsupported or empty formula; use EASTER +/- N, FIRST/LAST_WEEKDAY(month), WEEKDAY_ON_OR_AFTER(M/D) or M/D +/- N");
    }
    private static int ParseOffset(string sign, string digits) => digits.Length == 0 ? 0 : checked(int.Parse(digits) * (sign == "-" ? -1 : 1));
    private static YearCondition ParseCondition(string text)
    {
        text = Regex.Replace(text.ToUpperInvariant(), @"\s+", "");
        if (text is "LEAP" or "NOTLEAP") return new LeapCondition(text == "LEAP");
        var match = Regex.Match(text, @"^YEAR(?:%([0-9]+))?(>=|<=|==|!=|=|>|<)([0-9]+)$");
        if (!match.Success) throw new ArgumentException("Unsupported year condition");
        int? divisor = match.Groups[1].Success ? int.Parse(match.Groups[1].Value) : null;
        if (divisor == 0) throw new ArgumentException("Modulo divisor cannot be zero");
        return new ComparisonCondition(divisor, match.Groups[2].Value, int.Parse(match.Groups[3].Value));
    }
    private sealed record EasterFormula(int Offset) : CustomCalculation { internal override CalculationOffsetBounds OffsetBounds => new(Offset, Offset); internal override DateOnly Evaluate(int year) => HolidayCalculation.Easter(year).AddDays(Offset); }
    private sealed record FixedFormula(int Month, int Day, int Offset) : CustomCalculation { internal override CalculationOffsetBounds OffsetBounds => new(Offset, Offset); internal override DateOnly Evaluate(int year) => new DateOnly(year, Month, Day).AddDays(Offset); }
    /// <summary>The first given weekday on or after M/D, for example ACT Reconciliation Day, MONDAY_ON_OR_AFTER(5/27).</summary>
    private sealed record OnOrAfterFormula(int Month, int Day, DayOfWeek Weekday) : CustomCalculation { internal override CalculationOffsetBounds OffsetBounds => new(0, 6); internal override DateOnly Evaluate(int year) { var start = new DateOnly(year, Month, Day); return start.AddDays(((int)Weekday - (int)start.DayOfWeek + 7) % 7); } }
    private sealed record WeekdayFormula(int Month, int Week, int Day) : CustomCalculation { internal override CalculationOffsetBounds OffsetBounds => new(0, 0); internal override DateOnly Evaluate(int year) => HolidayCalculation.Weekday(year, Month, Week, Day); }
    private sealed record Branch(YearCondition Condition, CustomCalculation Formula);
    private abstract record YearCondition { internal abstract bool Matches(int year); }
    private sealed record LeapCondition(bool Expected) : YearCondition { internal override bool Matches(int year) => DateTime.IsLeapYear(year) == Expected; }
    private sealed record ComparisonCondition(int? Divisor, string Operator, int Right) : YearCondition
    {
        internal override bool Matches(int year)
        {
            var left = Divisor is { } divisor ? year % divisor : year;
            return Compare(left, Operator, Right);
        }
        private static bool Compare(int left, string operation, int right) => operation switch
        {
            "==" or "=" => left == right,
            "!=" => left != right,
            _ => CompareOrder(left, operation, right)
        };
        private static bool CompareOrder(int left, string operation, int right) => operation switch
        {
            ">=" => left >= right,
            "<=" => left <= right,
            ">" => left > right,
            "<" => left < right,
            _ => false
        };
    }
    private sealed record Conditional(ImmutableArray<Branch> Branches, CustomCalculation? Fallback) : CustomCalculation
    {
        internal override CalculationOffsetBounds OffsetBounds
        {
            get
            {
                var bounds = Branches.Select(b => b.Formula.OffsetBounds).ToList();
                if (Fallback is not null) bounds.Add(Fallback.OffsetBounds);
                return new(bounds.Min(b => b.Minimum), bounds.Max(b => b.Maximum));
            }
        }
        internal override DateOnly Evaluate(int year) => (Branches.FirstOrDefault(b => b.Condition.Matches(year))?.Formula ?? Fallback ?? throw new ArgumentException("No matching condition and no default formula")).Evaluate(year);
    }
    private enum CompositeOperation { First, Last, Average }
    private sealed record Composite(ImmutableArray<CustomCalculation> Formulas, CompositeOperation Operation) : CustomCalculation
    {
        internal override CalculationOffsetBounds OffsetBounds
        {
            get
            {
                var bounds = Formulas.Select(f => f.OffsetBounds).ToArray();
                return Operation switch
                {
                    CompositeOperation.First => new(bounds.Min(b => b.Minimum), bounds.Min(b => b.Maximum)),
                    CompositeOperation.Last => new(bounds.Max(b => b.Minimum), bounds.Max(b => b.Maximum)),
                    _ => new((int)decimal.Floor((decimal)bounds.Sum(b => (long)b.Minimum) / bounds.Length), (int)decimal.Floor((decimal)bounds.Sum(b => (long)b.Maximum) / bounds.Length))
                };
            }
        }
        internal override DateOnly Evaluate(int year)
        {
            var dates = Formulas.Select(f => f.Evaluate(year)).ToArray();
            return Operation switch { CompositeOperation.First => dates.Min(), CompositeOperation.Last => dates.Max(), _ => DateOnly.FromDayNumber((int)(dates.Sum(d => (long)d.DayNumber) / dates.Length)) };
        }
    }
}

