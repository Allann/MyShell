using System.Text.Json;
using MyShell.CalendarsDomain;
using Xunit;
namespace Calendars.Domain.Tests;

/// <summary>
/// AC-23 and AC-25: Australian practice. A weekend holiday usually stays a holiday and gains an
/// additional weekday; weekday substitutes skip days already taken by another holiday.
/// Dates checked against the Fair Work Ombudsman's 2026 and 2027 lists.
/// </summary>
public class AustralianObservanceTests
{
    private CatalogSnapshot snapshot = CatalogSnapshot.Empty;

    private CatalogEntry Save(string collection, RecordData data)
    {
        var change = CatalogRules.Save(snapshot, collection, data);
        Assert.IsType<CatalogSaved>(change.Result);
        snapshot = change.Snapshot;
        return ((CatalogSaved)change.Result).Entry;
    }

    private CatalogId Jurisdiction(string code, string? zone = "Australia/Sydney") =>
        Save("jurisdictions", new RecordData { Name = code, Code = code, Type = "state", DefaultTimeZone = zone }).Id;

    private void Fixed(string name, int month, int day, CatalogId jurisdiction, string substitution) =>
        Save("holiday-definitions", new RecordData
        {
            Name = name,
            Rule = JsonSerializer.SerializeToElement(new { kind = "fixed", month, day }),
            JurisdictionRules = [new ObservationData(jurisdiction.Value, true, substitution, null, null, null, null)],
        });

    private HolidayOccurrence[] Generate(CatalogId jurisdiction, int year)
    {
        var result = HolidayKnowledge.Generate(snapshot, jurisdiction, year);
        return Assert.IsType<GeneratedHolidays>(result).Items.ToArray();
    }

    private static HolidayOccurrence Named(IEnumerable<HolidayOccurrence> items, string name) => items.Single(i => i.Name == name);

    [Fact]
    public void AnAdditionalMondayKeepsTheWeekendHolidayAndAddsTheMonday()
    {
        var state = Jurisdiction("NSW");
        Fixed("Christmas Day", 12, 25, state, "additionalMonday");
        var christmas = Named(Generate(state, 2027), "Christmas Day");
        Assert.Equal((new DateOnly(2027, 12, 25), new DateOnly(2027, 12, 27), true, true),
            (christmas.CalculatedDate, christmas.ObservedDate, christmas.IsSubstitute, christmas.IsAdditional));
    }

    [Fact]
    public void AnAdditionalMondayMarksTheMondayAsTheAdditionalDay()
    {
        var state = Jurisdiction("NSW");
        Fixed("Christmas Day", 12, 25, state, "additionalMonday");
        Assert.Equal(new DateOnly(2027, 12, 27), Named(Generate(state, 2027), "Christmas Day").AdditionalDate);
    }

    [Fact]
    public void AMoveToMondayWithAdditionalWeekendMovesTheHolidayAndKeepsTheWeekendAsTheAdditionalDay()
    {
        var act = Jurisdiction("ACT");
        Fixed("Anzac Day", 4, 25, act, "moveToMondayWithAdditionalWeekend");
        var anzac = Named(Generate(act, 2027), "Anzac Day");
        Assert.Equal((new DateOnly(2027, 4, 25), new DateOnly(2027, 4, 26), true, true, (DateOnly?)new DateOnly(2027, 4, 25)),
            (anzac.CalculatedDate, anzac.ObservedDate, anzac.IsSubstitute, anzac.IsAdditional, anzac.AdditionalDate));
        Assert.True(anzac.HeldOn(new DateOnly(2027, 4, 25)) && anzac.HeldOn(new DateOnly(2027, 4, 26)));
    }

    [Fact]
    public void AMoveToMondayWithAdditionalWeekendChangesNothingForAWeekdayHoliday()
    {
        var act = Jurisdiction("ACT");
        Fixed("Anzac Day", 4, 25, act, "moveToMondayWithAdditionalWeekend");
        var anzac = Named(Generate(act, 2028), "Anzac Day");
        Assert.Equal((new DateOnly(2028, 4, 25), false, false, (DateOnly?)null),
            (anzac.ObservedDate, anzac.IsSubstitute, anzac.IsAdditional, anzac.AdditionalDate));
    }

    [Fact]
    public void AMoveToMondayWithAdditionalWeekendSkipsAMondayAlreadyTaken()
    {
        var act = Jurisdiction("ACT");
        Fixed("Anzac Day", 4, 25, act, "moveToMondayWithAdditionalWeekend");
        Fixed("Local Monday", 4, 26, act, "noSubstitute");
        Assert.Equal(new DateOnly(2027, 4, 27), Named(Generate(act, 2027), "Anzac Day").ObservedDate);
    }

    [Fact]
    public void AnAdditionalMondayChangesNothingForAWeekdayHoliday()
    {
        var state = Jurisdiction("NSW");
        Fixed("Christmas Day", 12, 25, state, "additionalMonday");
        var christmas = Named(Generate(state, 2026), "Christmas Day");
        Assert.Equal((new DateOnly(2026, 12, 25), new DateOnly(2026, 12, 25), false, false),
            (christmas.CalculatedDate, christmas.ObservedDate, christmas.IsSubstitute, christmas.IsAdditional));
    }

    [Fact]
    public void BoxingDayOnSundayAfterChristmasOnSaturdayGainsTuesday()
    {
        var state = Jurisdiction("VIC");
        Fixed("Christmas Day", 12, 25, state, "additionalMonday");
        Fixed("Boxing Day", 12, 26, state, "additionalMonday");
        var items = Generate(state, 2027);
        Assert.Equal(new DateOnly(2027, 12, 27), Named(items, "Christmas Day").ObservedDate);
        Assert.Equal(new DateOnly(2027, 12, 28), Named(items, "Boxing Day").ObservedDate);
        Assert.True(Named(items, "Boxing Day").IsAdditional);
    }

    [Fact]
    public void BoxingDayOnSaturdayAfterAFridayChristmasGainsMonday()
    {
        var state = Jurisdiction("VIC");
        Fixed("Christmas Day", 12, 25, state, "additionalMonday");
        Fixed("Boxing Day", 12, 26, state, "additionalMonday");
        Assert.Equal(new DateOnly(2026, 12, 28), Named(Generate(state, 2026), "Boxing Day").ObservedDate);
    }

    [Fact]
    public void AMovedHolidaySkipsAMondayAlreadyTakenAndIsNoLongerHeldOnTheWeekend()
    {
        var tasmania = Jurisdiction("TAS", "Australia/Hobart");
        Fixed("Christmas Day", 12, 25, tasmania, "additionalMonday");
        Fixed("Boxing Day", 12, 26, tasmania, "moveToMonday");
        var boxing = Named(Generate(tasmania, 2027), "Boxing Day");
        Assert.Equal((new DateOnly(2027, 12, 28), true, false), (boxing.ObservedDate, boxing.IsSubstitute, boxing.IsAdditional));
    }

    [Fact]
    public void ASubstituteSkipsAWeekdayThatIsAlreadyAHoliday()
    {
        var state = Jurisdiction("WA", "Australia/Perth");
        Fixed("Anzac Day", 4, 25, state, "moveToMonday");
        Fixed("Local Monday", 4, 26, state, "noSubstitute");
        Assert.Equal(new DateOnly(2027, 4, 27), Named(Generate(state, 2027), "Anzac Day").ObservedDate);
    }

    [Fact]
    public void AJurisdictionMayHaveNoTimeZoneButAnUnknownZoneIsStillRejected()
    {
        var national = (JurisdictionEntry)Save("jurisdictions", new RecordData { Name = "Australia", Code = "AU", Type = "federal" });
        Assert.Null(national.Zone);
        var rejected = CatalogRules.Save(snapshot, "jurisdictions", new RecordData { Name = "Nowhere", Code = "NO", Type = "state", DefaultTimeZone = "Not/AZone" });
        Assert.Equal("validation_failed", Assert.IsType<CatalogRejected>(rejected.Result).Error.Code);
    }
}
