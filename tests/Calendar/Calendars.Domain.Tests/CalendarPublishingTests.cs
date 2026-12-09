using System.Text.Json.Nodes;
using MyShell.CalendarsDomain;
using Xunit;
namespace Calendars.Domain.Tests;

/// <summary>Event delivery amendment: calendars are retired, never deleted, and every visible change is a published fact.</summary>
public class CalendarPublishingTests
{
    private static (CatalogSnapshot Snapshot, CalendarEntry Calendar) WithCalendar()
    {
        var jurisdiction = Saved(CatalogRules.Save(CatalogSnapshot.Empty, "jurisdictions", new RecordData { Name = "Australia", Code = "AU", Type = "federal" }));
        var change = CatalogRules.Save(jurisdiction.Snapshot, "calendars", CalendarData(jurisdiction.Entry.Id.Value));
        return (change.Snapshot, (CalendarEntry)((CatalogSaved)change.Result).Entry);
    }

    private static RecordData CalendarData(Guid jurisdiction, string name = "Aussie", bool active = true, long version = 0, string zone = "Australia/Brisbane") =>
        new() { Name = name, IsActive = active, Version = version, PrimaryJurisdictionId = jurisdiction, TimeZone = zone, WorkingDays = 31, WorkingDayStart = 9, WorkingDayEnd = 17 };

    private static (CatalogSnapshot Snapshot, CatalogEntry Entry) Saved(CatalogChange change) => (change.Snapshot, ((CatalogSaved)change.Result).Entry);

    private static string Code(CatalogChange change) => Assert.IsType<CatalogRejected>(change.Result).Error.Code;

    [Fact]
    public void New_records_get_version_7_ids()
    {
        var (_, calendar) = WithCalendar();
        Assert.Equal(7, calendar.Id.Value.Version);
        Assert.Equal(7, CatalogId.New().Value.Version);
    }

    [Fact]
    public void Retiring_a_calendar_keeps_it_marks_it_retired_and_advances_its_version()
    {
        var (snapshot, calendar) = WithCalendar();

        var retired = CatalogRules.Retire(snapshot, calendar.Id, calendar.Version.Value);

        var entry = Assert.IsType<CalendarEntry>(Assert.IsType<CatalogSaved>(retired.Result).Entry);
        Assert.True(entry.IsRetired);
        Assert.Equal(calendar.Version.Next(), entry.Version);
        Assert.Equal(calendar.Name, entry.Name);
        Assert.Same(entry, retired.Snapshot.Find("calendars", calendar.Id));
    }

    [Fact]
    public void Retirement_is_final_and_checks_the_revision()
    {
        var (snapshot, calendar) = WithCalendar();
        Assert.Equal("stale_revision", Code(CatalogRules.Retire(snapshot, calendar.Id, calendar.Version.Value + 1)));
        Assert.Equal("not_found", Code(CatalogRules.Retire(snapshot, CatalogId.New(), 1)));

        var retired = CatalogRules.Retire(snapshot, calendar.Id, calendar.Version.Value);

        Assert.Equal("calendar_retired", Code(CatalogRules.Retire(retired.Snapshot, calendar.Id, calendar.Version.Value + 1)));
        Assert.Equal("calendar_retired", Code(CatalogRules.Save(retired.Snapshot, "calendars", CalendarData(calendar.JurisdictionId.Value, "Renamed", version: 2), calendar.Id)));
    }

    [Fact]
    public void A_calendar_cannot_be_retired_or_unretired_by_saving_it()
    {
        var (snapshot, calendar) = WithCalendar();
        var data = CalendarData(calendar.JurisdictionId.Value, version: 1) with { IsRetired = true };

        var saved = Assert.IsType<CalendarEntry>(Assert.IsType<CatalogSaved>(CatalogRules.Save(snapshot, "calendars", data, calendar.Id).Result).Entry);
        var created = Assert.IsType<CalendarEntry>(Assert.IsType<CatalogSaved>(CatalogRules.Save(snapshot, "calendars", data with { Version = 0 }).Result).Entry);

        Assert.False(saved.IsRetired);
        Assert.False(created.IsRetired);
    }

    [Fact]
    public void Calendars_are_retired_instead_of_deleted_while_other_records_stay_deletable()
    {
        var (snapshot, calendar) = WithCalendar();

        Assert.Equal("retire_instead", Code(CatalogRules.Delete(snapshot, "calendars", calendar.Id, calendar.Version.Value)));
        var holiday = Saved(CatalogRules.Save(snapshot, "calendar-holidays", new RecordData { Name = "Shutdown", CalendarId = calendar.Id.Value, HolidayType = "custom", Date = new(2026, 12, 24) }));
        Assert.IsType<CatalogDeleted>(CatalogRules.Delete(holiday.Snapshot, "calendar-holidays", holiday.Entry.Id, 1).Result);
    }

    [Fact]
    public void A_retired_calendar_survives_a_restore()
    {
        var (snapshot, calendar) = WithCalendar();
        var retired = (CalendarEntry)((CatalogSaved)CatalogRules.Retire(snapshot, calendar.Id, 1).Result).Entry;
        var document = JsonNode.Parse(System.Text.Json.JsonSerializer.Serialize(CatalogJson.ToDocument(retired), CatalogJson.Options))!;
        var data = System.Text.Json.JsonSerializer.Deserialize<RecordData>(document.ToJsonString(), CatalogJson.Options)!;
        var jurisdictionOnly = new CatalogSnapshot([.. snapshot.Entries.OfType<JurisdictionEntry>()]);

        var restored = Assert.IsType<CalendarEntry>(Assert.IsType<CatalogSaved>(CatalogRules.Restore(jurisdictionOnly, "calendars", data)).Entry);

        Assert.True(document["isRetired"]!.GetValue<bool>());
        Assert.True(restored.IsRetired);
    }

    // ---- Published facts -----------------------------------------------------------------

    private static IReadOnlyList<(string Type, JsonObject Data)> Facts(CatalogSnapshot before, CatalogSnapshot after) =>
        CalendarFacts.Between(before, after).Select(f => (f.Type, JsonNode.Parse(f.Data)!.AsObject())).ToArray();

    [Fact]
    public void Creating_a_calendar_publishes_its_id_name_active_state_and_version()
    {
        var (snapshot, calendar) = WithCalendar();
        var before = new CatalogSnapshot([.. snapshot.Entries.Where(e => e is not CalendarEntry)]);

        var (type, data) = Assert.Single(Facts(before, snapshot));

        Assert.Equal("calendar.created", type);
        Assert.Equal(calendar.Id.Value, data["id"]!.GetValue<Guid>());
        Assert.Equal("Aussie", data["name"]!.GetValue<string>());
        Assert.True(data["isActive"]!.GetValue<bool>());
        Assert.Equal(1, data["version"]!.GetValue<long>());
        Assert.Equal(4, data.Count);
    }

    [Theory]
    [InlineData("Renamed", true)]
    [InlineData("Aussie", false)]
    public void Renaming_or_changing_the_active_state_publishes_a_change(string name, bool active)
    {
        var (snapshot, calendar) = WithCalendar();

        var after = CatalogRules.Save(snapshot, "calendars", CalendarData(calendar.JurisdictionId.Value, name, active, version: 1), calendar.Id).Snapshot;

        var (type, data) = Assert.Single(Facts(snapshot, after));
        Assert.Equal("calendar.changed", type);
        Assert.Equal((name, active, 2L), (data["name"]!.GetValue<string>(), data["isActive"]!.GetValue<bool>(), data["version"]!.GetValue<long>()));
    }

    [Fact]
    public void Changes_consumers_do_not_hold_publish_nothing()
    {
        var (snapshot, calendar) = WithCalendar();

        var after = CatalogRules.Save(snapshot, "calendars", CalendarData(calendar.JurisdictionId.Value, version: 1, zone: "Australia/Sydney"), calendar.Id).Snapshot;
        var withJurisdiction = CatalogRules.Save(after, "jurisdictions", new RecordData { Name = "Queensland", Code = "QLD", Type = "state" }).Snapshot;

        Assert.Empty(Facts(snapshot, after));
        Assert.Empty(Facts(after, withJurisdiction));
    }

    [Fact]
    public void Retiring_publishes_the_tombstone()
    {
        var (snapshot, calendar) = WithCalendar();

        var (type, data) = Assert.Single(Facts(snapshot, CatalogRules.Retire(snapshot, calendar.Id, 1).Snapshot));

        Assert.Equal("calendar.retired", type);
        Assert.Equal((calendar.Id.Value, 2L), (data["id"]!.GetValue<Guid>(), data["version"]!.GetValue<long>()));
    }
}
