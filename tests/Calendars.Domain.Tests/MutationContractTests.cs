using Calendars.TestSupport;
using Xunit;
namespace Calendars.Domain.Tests;
public class MutationContractTests
{
    [Fact] public void Signed_offset_envelopes_bound_nominal_year_search() => RangeCalculationContracts.SignedEnvelopes();
    [Fact] public void Easter_matches_independent_Gauss_computus() => CalculationMutationContracts.EasterOracle();
    [Fact] public void Validated_rule_boundaries() => CalculationMutationContracts.ValidationBoundaries();
    [Fact] public void Custom_condition_and_error_boundaries() => CalculationMutationContracts.CustomBoundaries();
    [Fact] public void Lunar_dates_match_independent_day_scan() => CalculationMutationContracts.LunarBoundaries();
    [Fact] public void Ordinary_weekends_do_not_use_sacred_substitutions() => CalculationMutationContracts.SubstitutionBoundaries();
}

