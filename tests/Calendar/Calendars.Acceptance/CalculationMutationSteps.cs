using Calendars.TestSupport;
using Reqnroll;
namespace Calendars.Acceptance;
[Binding]
public sealed class CalculationMutationSteps
{
    [Then("signed custom offset bounds preserve nominal year candidates")]
    public void OffsetBounds() => RangeCalculationContracts.SignedEnvelopes();
    [Then("validated rule boundaries accept only supported shapes")]
    public void Validation() { CalculationMutationContracts.ValidationBoundaries(); CalculationMutationContracts.EasterOracle(); }
    [Then("custom comparison boundaries and actionable failures are preserved")]
    public void Custom() => CalculationMutationContracts.CustomBoundaries();
    [Then("lunar occurrences match an independent Gregorian day scan")]
    public void Lunar() => CalculationMutationContracts.LunarBoundaries();
    [Then("ordinary weekends do not receive sacred-date substitutions")]
    public void Substitution() => CalculationMutationContracts.SubstitutionBoundaries();
}

