using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Serialization;
namespace MyShell.CalendarsDomain;

public readonly record struct CatalogId
{
    public Guid Value { get; }
    private CatalogId(Guid value) => Value = value;
    public static CatalogId New() => new(Guid.CreateVersion7());
    public static CatalogId? Parse(Guid value) => value == Guid.Empty ? null : new(value);
    public override string ToString() => Value.ToString();
}
public readonly record struct Revision
{
    public long Value { get; }
    private Revision(long value) => Value = value;
    public static Revision Initial => new(1);
    public Revision Next() => new(checked(Value + 1));
    public static Revision? Parse(long value) => value < 1 ? null : new(value);
}
public readonly record struct CatalogName
{
    public string Value { get; }
    private CatalogName(string value) => Value = value;
    public static CatalogName? Parse(string? value) => string.IsNullOrWhiteSpace(value) || value.Length > 200 ? null : new(value.Trim());
}
public readonly record struct CalendarZone
{
    public string Value { get; }
    private CalendarZone(string value) => Value = value;
    public static CalendarZone? Parse(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        try { return new(TimeZoneInfo.FindSystemTimeZoneById(value).Id); } catch (TimeZoneNotFoundException) { return null; } catch (InvalidTimeZoneException) { return null; }
    }
}
public sealed record WorkingPattern
{
    public int Days { get; }
    public int Start { get; }
    public int End { get; }
    private WorkingPattern(int days, int start, int end) => (Days, Start, End) = (days, start, end);
    public static WorkingPattern? Parse(int days, int start, int end) => days is < 1 or > 127 || start is < 0 or > 23 || end is < 1 or > 24 || start >= end ? null : new(days, start, end);
    public bool Includes(DateOnly date) => Includes(date.DayOfWeek);
    /// <summary>The working weekdays, Monday first.</summary>
    public IEnumerable<DayOfWeek> Weekdays => Enumerable.Range(1, 7).Select(day => (DayOfWeek)(day % 7)).Where(Includes);
    private bool Includes(DayOfWeek day) => (Days & (1 << (((int)day + 6) % 7))) != 0;
}
public enum JurisdictionKind { Federal, State, Territory, Local, Regional, Special }
public enum HolidayKind { PublicHoliday, BankHoliday, RestrictedTradingDay, Custom, OptionalHoliday }
public enum Substitution { NoSubstitute, MoveToMonday, MoveToFriday, SacredDate, MoveToNearestWorkday, CustomRule, AdditionalMonday, MoveToMondayWithAdditionalWeekend }
public sealed record EffectivePeriod
{
    public DateOnly From { get; }
    public DateOnly To { get; }
    private EffectivePeriod(DateOnly from, DateOnly to) => (From, To) = (from, to);
    public static EffectivePeriod? Parse(DateOnly? from, DateOnly? to) => (from ?? DateOnly.MinValue) > (to ?? DateOnly.MaxValue) ? null : new(from ?? DateOnly.MinValue, to ?? DateOnly.MaxValue);
    public bool Includes(DateOnly date) => date >= From && date <= To;
}
public sealed record Observation
{
    public CatalogId JurisdictionId { get; }
    public bool IsObserved { get; }
    public Substitution SubstituteRule { get; }
    public CatalogName? LocalName { get; }
    public EffectivePeriod Period { get; }
    public string? Notes { get; }
    internal Observation(CatalogId jurisdictionId, bool isObserved, Substitution substituteRule, CatalogName? localName, EffectivePeriod period, string? notes) => (JurisdictionId, IsObserved, SubstituteRule, LocalName, Period, Notes) = (jurisdictionId, isObserved, substituteRule, localName, period, notes);
}
public abstract record CatalogEntry
{
    public CatalogId Id { get; }
    public Revision Version { get; }
    public CatalogName Name { get; }
    public bool IsActive { get; }
    internal CatalogEntry(CatalogId id, Revision version, CatalogName name, bool isActive) => (Id, Version, Name, IsActive) = (id, version, name, isActive);
    public abstract string Collection { get; }
}
public sealed record JurisdictionEntry : CatalogEntry
{
    public CatalogName Code { get; }
    public JurisdictionKind Kind { get; }
    public CatalogId? Parent { get; }
    /// <summary>Optional: holidays are whole days. It pre-fills new calendars; a smaller jurisdiction's zone supersedes its parent's.</summary>
    public CalendarZone? Zone { get; }
    internal JurisdictionEntry(CatalogId id, Revision version, CatalogName name, bool active, CatalogName code, JurisdictionKind kind, CatalogId? parent, CalendarZone? zone) : base(id, version, name, active) => (Code, Kind, Parent, Zone) = (code, kind, parent, zone);
    public override string Collection => "jurisdictions";
}
public sealed record CalendarEntry : CatalogEntry
{
    public CatalogId JurisdictionId { get; }
    public CalendarZone Zone { get; }
    public WorkingPattern Working { get; }
    /// <summary>Retired calendars are a published tombstone: kept, still calculable, never changed again.</summary>
    public bool IsRetired { get; }
    internal CalendarEntry(CatalogId id, Revision version, CatalogName name, bool active, CatalogId jurisdictionId, CalendarZone zone, WorkingPattern working, bool retired = false) : base(id, version, name, active) => (JurisdictionId, Zone, Working, IsRetired) = (jurisdictionId, zone, working, retired);
    internal CalendarEntry Retire() => new(Id, Version.Next(), Name, IsActive, JurisdictionId, Zone, Working, retired: true);
    public override string Collection => "calendars";
}
public sealed record DefinitionEntry : CatalogEntry
{
    public HolidayRule Rule { get; }
    public ImmutableArray<Observation> Observations { get; }
    public string? LegislativeReference { get; }
    internal DefinitionEntry(CatalogId id, Revision version, CatalogName name, bool active, HolidayRule rule, ImmutableArray<Observation> observations, string? reference) : base(id, version, name, active) => (Rule, Observations, LegislativeReference) = (rule, observations, reference);
    public override string Collection => "holiday-definitions";
}
public sealed record HolidayEntry : CatalogEntry
{
    public CatalogId CalendarId { get; }
    public HolidayKind Kind { get; }
    public DateOnly Date { get; }
    public bool IsRecurring { get; }
    public string? Notes { get; }
    internal HolidayEntry(CatalogId id, Revision version, CatalogName name, bool active, CatalogId calendarId, HolidayKind kind, DateOnly date, bool recurring, string? notes) : base(id, version, name, active) => (CalendarId, Kind, Date, IsRecurring, Notes) = (calendarId, kind, date, recurring, notes);
    public override string Collection => "calendar-holidays";
    public IEnumerable<DateOnly> Occurrences(DateOnly from, DateOnly to)
    {
        if (!IsRecurring) { if (Date >= from && Date <= to) yield return Date; yield break; }
        for (var year = from.Year; year <= to.Year; year++) if (Date.Day <= DateTime.DaysInMonth(year, Date.Month)) { var occurrence = new DateOnly(year, Date.Month, Date.Day); if (occurrence >= from && occurrence <= to) yield return occurrence; }
    }
}
// Transport/persistence documents are deliberately permissive; CatalogRules is
// the single conversion into valid immutable aggregates.
public sealed record RecordData
{
    public Guid Id { get; init; }
    public long Version { get; init; }
    public string? Name { get; init; }
    public bool IsActive { get; init; } = true;
    public string? Code { get; init; }
    public string? Type { get; init; }
    public Guid? ParentJurisdictionId { get; init; }
    public string? DefaultTimeZone { get; init; }
    public Guid PrimaryJurisdictionId { get; init; }
    public string? TimeZone { get; init; }
    public int WorkingDays { get; init; }
    public int WorkingDayStart { get; init; }
    public int WorkingDayEnd { get; init; }
    public JsonElement Rule { get; init; }
    public ObservationData[]? JurisdictionRules { get; init; }
    public string? LegislativeReference { get; init; }
    public bool IsRetired { get; init; }
    public Guid CalendarId { get; init; }
    public string? HolidayType { get; init; }
    public DateOnly Date { get; init; }
    public bool IsRecurring { get; init; }
    public string? Notes { get; init; }
}
public sealed record ObservationData(Guid JurisdictionId, bool IsObserved, string? SubstituteRule, string? LocalName, DateOnly? EffectiveFrom, DateOnly? EffectiveTo, string? Notes);
public sealed record CatalogSnapshot(ImmutableArray<CatalogEntry> Entries)
{
    public static CatalogSnapshot Empty { get; } = new([]);
    public CatalogEntry? Find(string collection, CatalogId id) => Entries.FirstOrDefault(e => e.Collection == collection && e.Id == id);
    public ImmutableArray<JurisdictionEntry> Jurisdictions => Entries.OfType<JurisdictionEntry>().ToImmutableArray();
}
public abstract record CatalogResult;
public sealed record CatalogSaved(CatalogEntry Entry) : CatalogResult;
public sealed record CatalogDeleted : CatalogResult;
/// <summary>Sample data was loaded; Created counts the records that were missing.</summary>
public sealed record CatalogLoaded(int Created) : CatalogResult;
public sealed record CatalogRejected(CalendarError Error) : CatalogResult;
public sealed record CatalogChange(CatalogSnapshot Snapshot, CatalogResult Result);
/// <summary>The catalog, its published working years, the position of the latest published fact and the origin its positions belong to.</summary>
public sealed record PublishedCatalog(CatalogSnapshot Catalog, IReadOnlyList<WorkingYear> WorkingYears, long Position, Guid Origin);
public interface ICalendarCatalog
{
    Task<CatalogSnapshot> ReadAsync(CancellationToken cancellationToken = default);
    Task<CatalogResult> ChangeAsync(Func<CatalogSnapshot, CatalogChange> change, CancellationToken cancellationToken = default);
    /// <summary>Publishes every working year that differs from the one last published (a new year, a new installation).</summary>
    Task PublishWorkingYearsAsync(CancellationToken cancellationToken = default);
    /// <summary>What a consumer starts from, read at one moment so it can follow facts from there.</summary>
    Task<PublishedCatalog> ReadPublishedAsync(CancellationToken cancellationToken = default);
}
public static class CatalogJson
{
    public static JsonSerializerOptions Options { get; } = new(JsonSerializerDefaults.Web) { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };
    public static string EnumText<T>(T value) where T : struct, Enum => JsonNamingPolicy.CamelCase.ConvertName(value.ToString());
    public static object ToDocument(CatalogEntry entry) => entry switch
    {
        JurisdictionEntry j => new { id = j.Id.Value, version = j.Version.Value, name = j.Name.Value, isActive = j.IsActive, code = j.Code.Value, type = EnumText(j.Kind), parentJurisdictionId = j.Parent?.Value, defaultTimeZone = j.Zone?.Value },
        CalendarEntry c => new { id = c.Id.Value, version = c.Version.Value, name = c.Name.Value, isActive = c.IsActive, isRetired = c.IsRetired, primaryJurisdictionId = c.JurisdictionId.Value, timeZone = c.Zone.Value, workingDays = c.Working.Days, workingDayStart = c.Working.Start, workingDayEnd = c.Working.End },
        DefinitionEntry d => new { id = d.Id.Value, version = d.Version.Value, name = d.Name.Value, isActive = d.IsActive, rule = d.Rule.Document, jurisdictionRules = d.Observations.Select(o => new { jurisdictionId = o.JurisdictionId.Value, isObserved = o.IsObserved, substituteRule = EnumText(o.SubstituteRule), localName = o.LocalName?.Value, effectiveFrom = o.Period.From == DateOnly.MinValue ? (DateOnly?)null : o.Period.From, effectiveTo = o.Period.To == DateOnly.MaxValue ? (DateOnly?)null : o.Period.To, notes = o.Notes }), legislativeReference = d.LegislativeReference },
        HolidayEntry h => new { id = h.Id.Value, version = h.Version.Value, name = h.Name.Value, isActive = h.IsActive, calendarId = h.CalendarId.Value, holidayType = EnumText(h.Kind), date = h.Date, isRecurring = h.IsRecurring, notes = h.Notes },
        _ => throw new InvalidOperationException("Unknown catalog aggregate")
    };
}
