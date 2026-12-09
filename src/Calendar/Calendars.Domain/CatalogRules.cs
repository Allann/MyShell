using System.Collections.Immutable;
namespace MyShell.CalendarsDomain;

public static class CatalogRules
{
    public static CatalogChange Save(CatalogSnapshot snapshot, string collection, RecordData data, CatalogId? editing = null)
    {
        var id = editing ?? CatalogId.New(); var existing = snapshot.Find(collection, id);
        CatalogChange Reject(string code, string message) => new(snapshot, new CatalogRejected(new(code, message)));
        if (editing is not null && existing is null) return Reject("not_found", "Record not found");
        if (existing is not null && existing.Version.Value != data.Version) return Reject("stale_revision", "The saved record changed; reload before editing");
        if (existing is CalendarEntry { IsRetired: true }) return Reject("calendar_retired", "A retired calendar cannot be changed");
        // Retirement happens only through Retire; a saved document can neither retire nor restore a calendar.
        var result = Build(snapshot, collection, data with { IsRetired = false }, id, existing?.Version.Next() ?? Revision.Initial);
        if (result is CatalogRejected rejected) return new(snapshot, rejected);
        var entry = ((CatalogSaved)result).Entry;
        return new(new(snapshot.Entries.Where(e => e.Id != id).Append(entry).ToImmutableArray()), result);
    }
    public static CatalogChange Delete(CatalogSnapshot snapshot, string collection, CatalogId id, long version)
    {
        CatalogChange Reject(string code, string message) => new(snapshot, new CatalogRejected(new(code, message)));
        var entry = snapshot.Find(collection, id);
        if (entry is null) return Reject("not_found", "Record not found");
        // Calendars are published: consumers keep copies, so they are retired with a tombstone, never deleted (Data Sharing rule 3).
        if (entry is CalendarEntry) return Reject("retire_instead", "Calendars are retired, not deleted");
        if (entry.Version.Value != version) return Reject("stale_revision", "The saved record changed; reload before deleting");
        var referenced = snapshot.Entries.Any(e => e switch { JurisdictionEntry j => j.Parent == id, CalendarEntry c => c.JurisdictionId == id, HolidayEntry h => h.CalendarId == id, DefinitionEntry d => d.Observations.Any(o => o.JurisdictionId == id), _ => false });
        if (referenced) return Reject("record_in_use", "Remove referencing records before deleting");
        return new(new(snapshot.Entries.Where(e => e.Id != id).ToImmutableArray()), new CatalogDeleted());
    }
    /// <summary>Retires a calendar: final, keeping its holidays and date queries, and published as calendar.retired.</summary>
    public static CatalogChange Retire(CatalogSnapshot snapshot, CatalogId id, long version)
    {
        CatalogChange Reject(string code, string message) => new(snapshot, new CatalogRejected(new(code, message)));
        if (snapshot.Find("calendars", id) is not CalendarEntry calendar) return Reject("not_found", "Record not found");
        if (calendar.IsRetired) return Reject("calendar_retired", "The calendar is already retired");
        if (calendar.Version.Value != version) return Reject("stale_revision", "The saved record changed; reload before retiring");
        var retired = calendar.Retire();
        return new(new(snapshot.Entries.Select(e => e.Id == id ? retired : e).ToImmutableArray()), new CatalogSaved(retired));
    }
    // Persistence rebuilds through the same constructor gate, in dependency order.
    public static CatalogResult Restore(CatalogSnapshot snapshot, string collection, RecordData data)
    {
        var id = CatalogId.Parse(data.Id); var revision = Revision.Parse(data.Version);
        return id is { } validId && revision is { } validRevision ? Build(snapshot, collection, data, validId, validRevision) : new CatalogRejected(new("invalid_record", "Invalid saved identity or revision"));
    }
    private static CatalogResult Build(CatalogSnapshot snapshot, string collection, RecordData data, CatalogId id, Revision version)
    {
        var name = CatalogName.Parse(data.Name); if (name is null) return Invalid("Name is required and must be at most 200 characters");
        return collection switch
        {
            "jurisdictions" => BuildJurisdiction(snapshot, data, id, version, name.Value),
            "calendars" => BuildCalendar(snapshot, data, id, version, name.Value),
            "holiday-definitions" => BuildDefinition(snapshot, data, id, version, name.Value),
            "calendar-holidays" => BuildHoliday(snapshot, data, id, version, name.Value),
            _ => Invalid("Unknown catalog collection")
        };
    }

    private static CatalogRejected Invalid(string message) => new(new("validation_failed", message));
    private static CatalogResult BuildJurisdiction(CatalogSnapshot snapshot, RecordData data, CatalogId id, Revision version, CatalogName name)
    {
        var code = CatalogName.Parse(data.Code); if (code is null) return Invalid("Jurisdiction code is required");
        if (!Enum.TryParse<JurisdictionKind>(data.Type, true, out var kind) || !Enum.IsDefined(kind)) return Invalid("Unknown jurisdiction type");
        // Optional (AC-23): holidays are whole days; a zone that is given must still be known.
        if (!OptionalZone(data.DefaultTimeZone, out var zone)) return Invalid("Unknown time zone");
        CatalogId? parent = null;
        if (data.ParentJurisdictionId is { } parentGuid)
        {
            parent = CatalogId.Parse(parentGuid); if (parent is null || !snapshot.Jurisdictions.Any(j => j.Id == parent)) return Invalid("Parent jurisdiction not found");
            if (HasHierarchyCycle(snapshot, id, parent)) return Invalid("Jurisdiction hierarchy cycle");
        }
        if (snapshot.Jurisdictions.Any(j => j.Id != id && j.Parent == parent && j.Code.Value.Equals(code.Value.Value, StringComparison.OrdinalIgnoreCase))) return Invalid("Duplicate sibling jurisdiction code");
        return new CatalogSaved(new JurisdictionEntry(id, version, name, data.IsActive, code.Value, kind, parent, zone));
    }
    private static bool OptionalZone(string? text, out CalendarZone? zone)
    {
        zone = CalendarZone.Parse(text);
        return zone is not null || string.IsNullOrWhiteSpace(text);
    }
    private static bool HasHierarchyCycle(CatalogSnapshot snapshot, CatalogId id, CatalogId? current)
    {
        var seen = new HashSet<CatalogId> { id };
        while (current is { } ancestor)
        {
            if (!seen.Add(ancestor)) return true;
            current = snapshot.Jurisdictions.FirstOrDefault(j => j.Id == ancestor)?.Parent;
        }
        return false;
    }

    private static CatalogResult BuildCalendar(CatalogSnapshot snapshot, RecordData data, CatalogId id, Revision version, CatalogName name)
    {
        var jurisdiction = CatalogId.Parse(data.PrimaryJurisdictionId); if (jurisdiction is null || !snapshot.Jurisdictions.Any(j => j.Id == jurisdiction)) return Invalid("Primary jurisdiction not found");
        var zone = CalendarZone.Parse(data.TimeZone); if (zone is null) return Invalid("Unknown time zone");
        var working = WorkingPattern.Parse(data.WorkingDays, data.WorkingDayStart, data.WorkingDayEnd); if (working is null) return Invalid("Select working days and whole-hour bounds: start 0..23, end 1..24, start < end");
        return new CatalogSaved(new CalendarEntry(id, version, name, data.IsActive, jurisdiction.Value, zone.Value, working, data.IsRetired));
    }

    private static CatalogResult BuildDefinition(CatalogSnapshot snapshot, RecordData data, CatalogId id, Revision version, CatalogName name)
    {
        var rule = HolidayRule.Parse(data.Rule); if (rule is null) return Invalid("Invalid holiday rule; supply required parameters for its calculation family");
        var observations = ImmutableArray.CreateBuilder<Observation>();
        foreach (var item in data.JurisdictionRules ?? [])
        {
            var jurisdiction = CatalogId.Parse(item.JurisdictionId); if (jurisdiction is null || !snapshot.Jurisdictions.Any(j => j.Id == jurisdiction)) return Invalid("Observation jurisdiction not found");
            if (!Enum.TryParse<Substitution>(item.SubstituteRule, true, out var substitute) || !Enum.IsDefined(substitute)) return Invalid("Unknown substitution rule");
            var period = EffectivePeriod.Parse(item.EffectiveFrom, item.EffectiveTo); if (period is null) return Invalid("Observation effective end precedes start");
            var localName = CatalogName.Parse(item.LocalName); if (!string.IsNullOrWhiteSpace(item.LocalName) && localName is null) return Invalid("Local name must be at most 200 characters");
            if (observations.Any(o => o.JurisdictionId == jurisdiction && o.Period.From <= period.To && o.Period.To >= period.From)) return Invalid("Observation periods for one jurisdiction cannot overlap");
            observations.Add(new(jurisdiction.Value, item.IsObserved, substitute, localName, period, item.Notes));
        }
        return new CatalogSaved(new DefinitionEntry(id, version, name, data.IsActive, rule, observations.ToImmutable(), data.LegislativeReference));
    }

    private static CatalogResult BuildHoliday(CatalogSnapshot snapshot, RecordData data, CatalogId id, Revision version, CatalogName name)
    {
        var calendar = CatalogId.Parse(data.CalendarId); if (calendar is null || !snapshot.Entries.OfType<CalendarEntry>().Any(c => c.Id == calendar)) return Invalid("Calendar not found");
        if (!Enum.TryParse<HolidayKind>(data.HolidayType, true, out var kind) || !Enum.IsDefined(kind)) return Invalid("Unknown holiday type");
        if (data.Date == DateOnly.MinValue) return Invalid("Holiday date is required");
        return new CatalogSaved(new HolidayEntry(id, version, name, data.IsActive, calendar.Value, kind, data.Date, data.IsRecurring, data.Notes));
    }
}
