using MyShell.LeaveDomain;
using Xunit;

namespace Leave.Domain.Tests;

/// <summary>AC-3: accrual is calculated daily, pro-rated by FTE from substantive placements, and summed per calendar month.</summary>
public class AccrualTests
{
    private const decimal AnnualLeaveAtFullTime = 152m;

    private static readonly PersonId Ann = PersonId.New();

    private static EmploymentPeriod Employee(DateOnly start, DateOnly? end = null) => new(EmploymentType.Employee, start, end);

    private static Placement Substantive(decimal fte, DateOnly start, DateOnly? end = null) => new(PlacementId.New(), Ann, fte, IsSubstantive: true, start, end);

    private static Hours Accrued(IEnumerable<EmploymentPeriod> periods, IEnumerable<Placement> placements, int year, int month) =>
        Accrual.ForMonth(periods, placements, AnnualLeaveAtFullTime, year, month);

    [Fact]
    public void A_full_time_employee_earns_a_month_of_the_yearly_rate_by_days()
    {
        var hours = Accrued([Employee(new(2026, 1, 1))], [Substantive(1.0m, new(2026, 1, 1))], 2027, 1);

        Assert.Equal(12.9096m, hours.Value);
    }

    [Fact]
    public void A_part_timer_earns_in_proportion_to_their_fte()
    {
        var hours = Accrued([Employee(new(2026, 1, 1))], [Substantive(0.6m, new(2026, 1, 1))], 2027, 2);

        Assert.Equal(6.9962m, hours.Value);
    }

    [Fact]
    public void An_fte_change_mid_month_earns_each_part_at_its_own_fte()
    {
        var placements = new[] { Substantive(1.0m, new(2026, 1, 1), new(2027, 6, 15)), Substantive(0.6m, new(2027, 6, 16)) };

        var hours = Accrued([Employee(new(2026, 1, 1))], placements, 2027, 6);

        Assert.Equal(9.9945m, hours.Value);
    }

    [Fact]
    public void Accrual_begins_on_the_employment_start_date()
    {
        var hours = Accrued([Employee(new(2027, 1, 10))], [Substantive(1.0m, new(2027, 1, 10))], 2027, 1);

        Assert.Equal(9.1616m, hours.Value);
    }

    [Fact]
    public void A_leap_year_divides_by_366_days()
    {
        var hours = Accrued([Employee(new(2026, 1, 1))], [Substantive(1.0m, new(2026, 1, 1))], 2028, 2);

        Assert.Equal(12.0437m, hours.Value);
    }

    [Fact]
    public void A_contractor_period_earns_nothing_and_accrual_starts_with_the_employee_period()
    {
        var periods = new[] { new EmploymentPeriod(EmploymentType.Contractor, new(2026, 6, 1), new(2027, 1, 9)), Employee(new(2027, 1, 10)) };

        var hours = Accrued(periods, [Substantive(1.0m, new(2026, 6, 1))], 2027, 1);

        Assert.Equal(9.1616m, hours.Value);
    }

    [Fact]
    public void Acting_placements_and_days_without_a_substantive_placement_earn_nothing()
    {
        var acting = new Placement(PlacementId.New(), Ann, 1.0m, IsSubstantive: false, new(2027, 1, 1));

        var hours = Accrued([Employee(new(2026, 1, 1))], [acting], 2027, 1);

        Assert.Equal(0m, hours.Value);
    }

    [Fact]
    public void Nothing_is_earned_after_the_last_day_worked()
    {
        var hours = Accrued([Employee(new(2026, 1, 1), new(2027, 1, 9))], [Substantive(1.0m, new(2026, 1, 1))], 2027, 1);

        Assert.Equal(3.7479m, hours.Value);
    }

    [Fact]
    public void Hours_are_stored_to_four_places_and_shown_to_two()
    {
        var hours = Hours.Of(12.909589m);

        Assert.Equal(12.9096m, hours.Value);
        Assert.Equal("12.91", hours.ToString());
    }
}
