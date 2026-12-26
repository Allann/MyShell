using System.Text.Json.Nodes;
using MyShell.CalendarsDomain;
using Xunit;
namespace Calendars.Domain.Tests;

/// <summary>Leave slice 2b, S2-11: what Calendar publishes about each calendar's working days.</summary>
public class WorkingYearTests
{
    private static readonly DateOnly Today = new(2026, 12, 26);

    private static (CatalogSnapshot Snapshot, CalendarEntry Calendar) Aussie()
    {
        var snapshot = AustralianHolidays.Load(CatalogSnapshot.Empty).Snapshot;
        return (snapshot, snapshot.Entries.OfType<CalendarEntry>().Single());
    }

    private static CatalogSnapshot Save(CatalogSnapshot snapshot, string collection, RecordData data, CatalogId? id = null)
    {
        var change = CatalogRules.Save(snapshot, collection, data, id);
        Assert.IsType<CatalogSaved>(change.Result);
        return change.Snapshot;
    }

    private static CatalogSnapshot WithHoliday(CatalogSnapshot snapshot, CalendarEntry calendar, string name, string type, DateOnly date) =>
        Save(snapshot, "calendar-holidays", new RecordData { Name = name, CalendarId = calendar.Id.Value, HolidayType = type, Date = date });

    private static RecordData Data(CalendarEntry calendar, bool active = true, int days = 31) => new()
    {
        Name = calendar.Name.Value, IsActive = active, Version = calendar.Version.Value, PrimaryJurisdictionId = calendar.JurisdictionId.Value,
        TimeZone = calendar.Zone.Value, WorkingDays = days, WorkingDayStart = 9, WorkingDayEnd = 17,
    };

    private static string[] Holidays(CatalogSnapshot snapshot, int year) =>
        [.. JsonNode.Parse(WorkingYears.Of(snapshot, Today).Single(y => y.Year == year).Data)!["holidays"]!.AsArray().Select(h => $"{h!["date"]} {h["name"]}")];

    [Fact]
    public void Each_calendar_publishes_this_year_and_the_next_two()
    {
        var (snapshot, calendar) = Aussie();

        var years = WorkingYears.Of(snapshot, Today);

        Assert.Equal([(calendar.Id, 2026), (calendar.Id, 2027), (calendar.Id, 2028)], years.Select(y => (y.Calendar, y.Year)));
        var data = JsonNode.Parse(years[0].Data)!.AsObject();
        Assert.Equal(["calendar", "holidays", "workingWeekdays", "year"], data.Select(p => p.Key).Order());
        Assert.Equal((calendar.Id.Value, 2026), (data["calendar"]!.GetValue<Guid>(), data["year"]!.GetValue<int>()));
        Assert.Equal(["monday", "tuesday", "wednesday", "thursday", "friday"], data["workingWeekdays"]!.AsArray().Select(d => d!.GetValue<string>()));
    }

    [Fact]
    public void Holidays_are_the_dates_held_with_additional_days_named_and_state_holidays_left_out()
    {
        var (snapshot, _) = Aussie();

        // The national holidays Leave's sample recorded independently on 2026-12-19.
        Assert.Equal(["2026-01-01 New Year's Day", "2026-01-26 Australia Day", "2026-04-03 Good Friday", "2026-04-06 Easter Monday", "2026-04-25 Anzac Day",
            "2026-12-25 Christmas Day", "2026-12-26 Boxing Day", "2026-12-28 Boxing Day (additional)"], Holidays(snapshot, 2026));
        Assert.Equal(["2027-01-01 New Year's Day", "2027-01-26 Australia Day", "2027-03-26 Good Friday", "2027-03-29 Easter Monday", "2027-04-25 Anzac Day",
            "2027-12-25 Christmas Day", "2027-12-26 Boxing Day", "2027-12-27 Christmas Day (additional)", "2027-12-28 Boxing Day (additional)"], Holidays(snapshot, 2027));
        Assert.Equal(["2028-01-01 New Year's Day", "2028-01-03 New Year's Day (additional)", "2028-01-26 Australia Day", "2028-04-14 Good Friday", "2028-04-17 Easter Monday",
            "2028-04-25 Anzac Day", "2028-12-25 Christmas Day", "2028-12-26 Boxing Day"], Holidays(snapshot, 2028));
    }

    [Fact]
    public void The_calendars_own_holidays_count_unless_optional_and_share_a_date_by_name()
    {
        var (snapshot, calendar) = Aussie();
        snapshot = WithHoliday(snapshot, calendar, "Shutdown", "custom", new(2026, 12, 25));
        snapshot = WithHoliday(snapshot, calendar, "Picnic", "optionalHoliday", new(2026, 11, 2));

        var holidays = Holidays(snapshot, 2026);

        Assert.Contains("2026-12-25 Christmas Day, Shutdown", holidays);
        Assert.DoesNotContain(holidays, h => h.Contains("Picnic"));
    }

    [Fact]
    public void An_inactive_calendar_still_publishes_but_a_retired_one_does_not()
    {
        var (snapshot, calendar) = Aussie();
        var inactive = Save(snapshot, "calendars", Data(calendar, active: false, days: 1), calendar.Id);

        Assert.Equal(["monday"], JsonNode.Parse(WorkingYears.Of(inactive, Today)[0].Data)!["workingWeekdays"]!.AsArray().Select(d => d!.GetValue<string>()));
        Assert.Empty(WorkingYears.Of(CatalogRules.Retire(snapshot, calendar.Id, calendar.Version.Value).Snapshot, Today));
    }

    [Fact]
    public void A_year_whose_holidays_cannot_be_calculated_is_left_out()
    {
        var (snapshot, calendar) = Aussie();
        // The 29th of February exists in 2028 only.
        snapshot = Save(snapshot, "holiday-definitions", new RecordData
        {
            Name = "Leap day", Rule = System.Text.Json.JsonSerializer.SerializeToElement(new { kind = "fixed", month = 2, day = 29 }),
            JurisdictionRules = [new ObservationData(calendar.JurisdictionId.Value, true, "noSubstitute", null, null, null, null)],
        });

        Assert.Equal([2028], WorkingYears.Of(snapshot, Today).Select(y => y.Year));
    }
}
