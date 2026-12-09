using System.Text.Json;
namespace MyShell.CalendarsDomain;

/// <summary>
/// Developer sample data (AC-22): Australia, its eight states and territories, their public holidays as
/// real rules, and the "Aussie" calendar. Rules follow the Fair Work Ombudsman's 2026 and 2027 lists
/// (retrieved 2026-12-06). Not included: part-day holidays, holidays observed only in some areas,
/// Victoria's AFL Grand Final Friday (set each year) and Tasmania's Easter Tuesday (public service only).
/// Loading is idempotent: jurisdictions match by code, definitions and the calendar by name, and
/// existing records are left unchanged.
/// </summary>
public static class AustralianHolidays
{
    private const string Country = "AU";
    private const string CalendarName = "Aussie";

    private static readonly (string Code, string Name, string Kind, string Zone)[] States =
    [
        ("ACT", "Australian Capital Territory", "territory", "Australia/Sydney"),
        ("NSW", "New South Wales", "state", "Australia/Sydney"),
        ("NT", "Northern Territory", "territory", "Australia/Darwin"),
        ("QLD", "Queensland", "state", "Australia/Brisbane"),
        ("SA", "South Australia", "state", "Australia/Adelaide"),
        ("TAS", "Tasmania", "state", "Australia/Hobart"),
        ("VIC", "Victoria", "state", "Australia/Melbourne"),
        ("WA", "Western Australia", "state", "Australia/Perth"),
    ];

    private sealed record Observed(string Code, string Substitution = "noSubstitute", string? LocalName = null, string? Notes = null);
    private sealed record Holiday(string Name, object Rule, Observed[] Observations, string? Reference = null);

    private static object Fixed(int month, int day) => new { kind = "fixed", month, day };
    private static object Weekday(int month, int week, int dayOfWeek) => new { kind = "relativeWeekday", month, week, dayOfWeek };
    private static object Easter(int offset) => new { kind = "easter", offset };
    private static Observed[] In(params string[] codes) => codes.Select(code => new Observed(code)).ToArray();
    private const int Monday = 1, Tuesday = 2;

    private static readonly Holiday[] Holidays =
    [
        new("New Year's Day", Fixed(1, 1), [new(Country, "additionalMonday")]),
        new("Australia Day", Fixed(1, 26), [new(Country, "moveToMonday")]),
        new("Good Friday", Easter(-2), In(Country)),
        new("Easter Saturday", Easter(-1), [new("ACT"), new("NSW"), new("NT"), new("QLD", LocalName: "The day after Good Friday"), new("SA"), new("VIC", LocalName: "Saturday before Easter Sunday")]),
        new("Easter Sunday", Easter(0), In("ACT", "NSW", "NT", "QLD", "SA", "VIC", "WA")),
        new("Easter Monday", Easter(1), In(Country)),
        new("Anzac Day", Fixed(4, 25),
        [
            new(Country), new("NSW", "additionalMonday"), new("WA", "additionalMonday"), new("NT", "moveToMonday"), new("QLD", "moveToMonday"),
            new("ACT", "moveToMondayWithAdditionalWeekend", Notes: "ACT law moves Anzac Day to Monday and declares the Sunday an additional holiday; both days are holidays."),
        ]),
        new("Canberra Day", Weekday(3, 2, Monday), In("ACT")),
        new("Reconciliation Day", new { kind = "custom", rules = new { ruleType = "formula", formula = "MONDAY_ON_OR_AFTER(5/27)" } }, In("ACT")),
        new("King's Birthday", Weekday(6, 2, Monday), In("ACT", "NSW", "NT", "SA", "TAS", "VIC")),
        new("King's Birthday (Queensland)", Weekday(10, 1, Monday), [new("QLD", LocalName: "King's Birthday")]),
        new("King's Birthday (Western Australia)", Weekday(9, -1, Monday), [new("WA", LocalName: "King's Birthday", Notes: "Some regional areas hold it on a different date.")]),
        new("Labour Day (March, first Monday)", Weekday(3, 1, Monday), [new("WA", LocalName: "Labour Day")]),
        new("Labour Day (March, second Monday)", Weekday(3, 2, Monday), [new("VIC", LocalName: "Labour Day"), new("TAS", LocalName: "Eight Hours Day")]),
        new("Labour Day (May)", Weekday(5, 1, Monday), [new("QLD", LocalName: "Labour Day"), new("NT", LocalName: "May Day")]),
        new("Labour Day (October)", Weekday(10, 1, Monday), [new("ACT", LocalName: "Labour Day"), new("NSW", LocalName: "Labour Day"), new("SA", LocalName: "Labour Day")]),
        new("Adelaide Cup Day", Weekday(3, 2, Monday), In("SA")),
        new("Picnic Day", Weekday(8, 1, Monday), In("NT")),
        new("Western Australia Day", Weekday(6, 1, Monday), In("WA")),
        new("Melbourne Cup", Weekday(11, 1, Tuesday), [new("VIC", Notes: "Some regional areas hold it on a different date.")]),
        new("Christmas Day", Fixed(12, 25), [new(Country, "additionalMonday")]),
        new("Boxing Day", Fixed(12, 26), [new(Country, "additionalMonday"), new("TAS", "moveToMonday"), new("SA", "additionalMonday", LocalName: "Proclamation Day")]),
    ];

    /// <summary>Adds whatever is missing, in dependency order, through the ordinary validation.</summary>
    public static CatalogChange Load(CatalogSnapshot snapshot)
    {
        var created = 0;
        CatalogRejected? rejected = null;
        void Add(string collection, RecordData data)
        {
            if (rejected is not null) return;
            var change = CatalogRules.Save(snapshot, collection, data);
            if (change.Result is CatalogRejected failed) { rejected = failed; return; }
            snapshot = change.Snapshot; created++;
        }
        var country = FindJurisdiction(snapshot, Country, null);
        if (country is null) Add("jurisdictions", new RecordData { Name = "Australia", Code = Country, Type = "federal" });
        if (rejected is not null) return new(snapshot, rejected);
        var countryId = FindJurisdiction(snapshot, Country, null)!.Value;
        foreach (var (code, name, kind, zone) in States)
            if (FindJurisdiction(snapshot, code, countryId) is null)
                Add("jurisdictions", new RecordData { Name = name, Code = code, Type = kind, ParentJurisdictionId = countryId.Value, DefaultTimeZone = zone });
        foreach (var holiday in Holidays.Where(h => !Exists<DefinitionEntry>(snapshot, h.Name)))
            Add("holiday-definitions", Definition(snapshot, countryId, holiday));
        if (!Exists<CalendarEntry>(snapshot, CalendarName))
            Add("calendars", new RecordData { Name = CalendarName, PrimaryJurisdictionId = countryId.Value, TimeZone = "Australia/Sydney", WorkingDays = 31, WorkingDayStart = 9, WorkingDayEnd = 17 });
        return rejected is not null ? new(snapshot, rejected) : new(snapshot, new CatalogLoaded(created));
    }

    private static CatalogId? FindJurisdiction(CatalogSnapshot snapshot, string code, CatalogId? parent) =>
        snapshot.Jurisdictions.FirstOrDefault(j => j.Parent == parent && j.Code.Value.Equals(code, StringComparison.OrdinalIgnoreCase))?.Id;

    private static bool Exists<T>(CatalogSnapshot snapshot, string name) where T : CatalogEntry =>
        snapshot.Entries.OfType<T>().Any(e => e.Name.Value.Equals(name, StringComparison.OrdinalIgnoreCase));

    private static RecordData Definition(CatalogSnapshot snapshot, CatalogId country, Holiday holiday) => new()
    {
        Name = holiday.Name,
        Rule = JsonSerializer.SerializeToElement(holiday.Rule),
        LegislativeReference = "Fair Work Ombudsman public holiday lists, 2026 and 2027",
        JurisdictionRules = holiday.Observations.Select(o => new ObservationData(
            (o.Code == Country ? country : FindJurisdiction(snapshot, o.Code, country)!.Value).Value,
            true, o.Substitution, o.LocalName, null, null, o.Notes)).ToArray(),
    };
}
