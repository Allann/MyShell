namespace MyShell.LeaveDomain;

/// <summary>One of a person's employment periods from People's published profile. <paramref name="End"/> is the last day worked.</summary>
public sealed record EmploymentPeriod(EmploymentType Type, DateOnly Start, DateOnly? End)
{
    public bool Covers(DateOnly date) => date >= Start && (End is not { } last || date <= last);
}

/// <summary>A person filling a position, from Organisation's placement facts. Only substantive placements count towards FTE.</summary>
public sealed record Placement(PlacementId Id, PersonId Person, decimal FteShare, bool IsSubstantive, DateOnly Start, DateOnly? End = null, UnitId? Unit = null)
{
    public bool Covers(DateOnly date) => date >= Start && (End is not { } last || date <= last);
}

/// <summary>
/// Accrual for the accruing NES types (decided 2026-12-19): each day an employee earns that day's FTE × the yearly rate at
/// 1.0 FTE ÷ the days in that year. Contractors earn nothing. FTE is the sum of the person's substantive placements that day.
/// </summary>
public static class Accrual
{
    /// <summary>What a person earns in one calendar month, posted as one ledger entry once the month has ended.</summary>
    public static Hours ForMonth(IEnumerable<EmploymentPeriod> periods, IEnumerable<Placement> placements, decimal annualRateAtFullTime, int year, int month)
    {
        var first = new DateOnly(year, month, 1);
        return ForDays(periods, placements, annualRateAtFullTime, first, first.AddMonths(1).AddDays(-1));
    }

    /// <summary>What a person earns from <paramref name="from"/> to <paramref name="to"/> inclusive, such as the projection to a request's start.</summary>
    public static Hours ForDays(IEnumerable<EmploymentPeriod> periods, IEnumerable<Placement> placements, decimal annualRateAtFullTime, DateOnly from, DateOnly to)
    {
        var employeePeriods = periods.Where(p => p.Type == EmploymentType.Employee).ToList();
        var substantive = placements.Where(p => p.IsSubstantive).ToList();
        var earned = 0m;
        for (var date = from; date <= to; date = date.AddDays(1))
        {
            if (!employeePeriods.Any(p => p.Covers(date))) continue;
            var fte = substantive.Where(p => p.Covers(date)).Sum(p => p.FteShare);
            earned += fte * annualRateAtFullTime / (DateTime.IsLeapYear(date.Year) ? 366 : 365);
        }
        return Hours.Of(earned);
    }
}
