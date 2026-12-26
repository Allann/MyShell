using System.Collections.Immutable;
namespace MyShell.CalendarsDomain;

/// <summary>
/// One holiday date. IsAdditional: both the calculated (weekend) date and the observed weekday are holidays;
/// AdditionalDate is the one that is the additional holiday (the weekday for additionalMonday, the weekend
/// date for moveToMondayWithAdditionalWeekend).
/// </summary>
public sealed record HolidayOccurrence(Guid? DefinitionId, Guid? CalendarHolidayId, string Name, Guid JurisdictionId, int Year, DateOnly CalculatedDate, DateOnly ObservedDate, bool IsSubstitute, string CalculationMethod, string Source, string HolidayType, bool IsAdditional = false, IReadOnlyList<string>? Jurisdictions = null, DateOnly? AdditionalDate = null)
{
    /// <summary>Whether this holiday is held on the date: its observed date, or its calculated date when that stays a holiday.</summary>
    public bool HeldOn(DateOnly date) => ObservedDate == date || (CalculatedDate == date && (!IsSubstitute || IsAdditional));
    /// <summary>Whether the calendar does not work on the date because of this holiday. Descendant jurisdictions' and optional holidays do not decide it.</summary>
    public bool IsDayOff(DateOnly date) => Source != "subdivision" && HolidayType != "optionalHoliday" && HeldOn(date);
}
public sealed record HolidayConflict(DateOnly Date, IReadOnlyList<string> Names);
public abstract record GenerationResult;
public sealed record GeneratedHolidays(IReadOnlyList<HolidayOccurrence> Items, IReadOnlyList<HolidayConflict> Conflicts) : GenerationResult;
public sealed record GenerationFailed(CalendarError Error) : GenerationResult;
public sealed record NominalCalculation
{
    public int Year { get; }
    public CatalogId? DefinitionId { get; }
    public bool IsSupplemental => DefinitionId.HasValue;
    private NominalCalculation(int year, CatalogId? definitionId) => (Year, DefinitionId) = (year, definitionId);
    public static NominalCalculation Requested(int year) => new(year, null);
    public static NominalCalculation Supplemental(int year, CatalogId definitionId) => new(year, definitionId);
}
public static class HolidayKnowledge
{
    public static IEnumerable<NominalCalculation> PlanDateRange(CatalogSnapshot snapshot, DateOnly from, DateOnly to)
    {
        // Requested Gregorian years retain ordinary Generate validation. Only
        // inferred years are supplementary and may skip absent/unsupported dates.
        for (var year = from.Year; year <= to.Year; year++) yield return NominalCalculation.Requested(year);
        foreach (var definition in snapshot.Entries.OfType<DefinitionEntry>().Where(d => d.IsActive))
            foreach (var year in definition.Rule.CandidateNominalYears(from, to))
                if (year < from.Year || year > to.Year) yield return NominalCalculation.Supplemental(year, definition.Id);
    }
    // Adapts the source public holiday calculation service workflow: resolve
    // ancestors, choose effective local observation, calculate, substitute.
    // Generated occurrences remain derived knowledge; no instance is persisted.
    public static GenerationResult Generate(CatalogSnapshot snapshot, CatalogId jurisdictionId, int year, CatalogId? definitionId = null)
    {
        if (year is < 1 or > 9999) return new GenerationFailed(new("unsupported_year", "Year must be 1..9999"));
        var chain = new List<JurisdictionEntry>(); var current = snapshot.Jurisdictions.FirstOrDefault(j => j.Id == jurisdictionId);
        if (current is null) return new GenerationFailed(new("not_found", "Jurisdiction not found"));
        while (current is not null) { chain.Add(current); current = current.Parent is { } parent ? snapshot.Jurisdictions.FirstOrDefault(j => j.Id == parent) : null; }
        var observed = new List<ObservedDate>();
        foreach (var definition in snapshot.Entries.OfType<DefinitionEntry>().Where(d => d.IsActive && (definitionId is null || d.Id == definitionId)))
        {
            var yearFrom = new DateOnly(year, 1, 1); var yearTo = new DateOnly(year, 12, 31);
            if (!definition.Observations.Any(o => chain.Any(j => j.Id == o.JurisdictionId) && o.Period.From <= yearTo && o.Period.To >= yearFrom)) continue;
            var calculated = definition.Rule.Calculate(year);
            if (calculated is CalculationFailed failed) return new GenerationFailed(failed.Error);
            observed.AddRange(ObservedDates(definition, chain, (CalculatedDates)calculated));
        }
        var code = chain[0].Code.Value;
        return Complete(Substitute(observed).Select(o => o.Occurrence(jurisdictionId, year) with { Jurisdictions = [code] }));
    }
    private sealed record ObservedDate(DefinitionEntry Definition, Observation Observation, DateOnly Date, string Method)
    {
        public DateOnly Observed { get; set; } = Date;
        public bool Weekend => Date.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday;
        /// <summary>Moves forward to a weekday, so it must skip weekdays already taken (AC-25).</summary>
        public bool MovesToWeekday => Weekend && Observation.SubstituteRule is Substitution.MoveToMonday or Substitution.AdditionalMonday or Substitution.MoveToMondayWithAdditionalWeekend;
        public bool IsAdditional => AdditionalDate is not null;
        public DateOnly? AdditionalDate => Observed == Date ? null : Observation.SubstituteRule switch
        {
            Substitution.AdditionalMonday => Observed,
            Substitution.MoveToMondayWithAdditionalWeekend => Date,
            _ => null,
        };
        public HolidayOccurrence Occurrence(CatalogId jurisdictionId, int year) =>
            new(Definition.Id.Value, null, Observation.LocalName?.Value ?? Definition.Name.Value, jurisdictionId.Value, year, Date, Observed, Date != Observed, Method, "public", "publicHoliday", IsAdditional, AdditionalDate: AdditionalDate);
    }
    private static IEnumerable<ObservedDate> ObservedDates(DefinitionEntry definition, IReadOnlyList<JurisdictionEntry> chain, CalculatedDates calculated)
    {
        foreach (var date in calculated.Dates)
        {
            var observation = chain.Select(j => definition.Observations.FirstOrDefault(o => o.JurisdictionId == j.Id && o.Period.Includes(date))).FirstOrDefault(o => o is not null);
            if (observation is { IsObserved: true }) yield return new(definition, observation, date, calculated.Method);
        }
    }
    /// <summary>
    /// Resolves one jurisdiction's substitutes together. Fixed and backward moves are placed first; then
    /// forward weekday moves, in date order, take the first weekday no other holiday holds. An additional
    /// holiday's weekend date stays taken. So Christmas on Saturday and Boxing Day on Sunday give Monday and Tuesday.
    /// </summary>
    private static IReadOnlyList<ObservedDate> Substitute(IReadOnlyList<ObservedDate> dates)
    {
        var taken = new HashSet<DateOnly>();
        foreach (var date in dates.Where(d => !d.MovesToWeekday))
        {
            date.Observed = HolidayCalculation.Observe(date.Date, CatalogJson.EnumText(date.Observation.SubstituteRule));
            taken.Add(date.Observed);
        }
        foreach (var date in dates.Where(d => d.MovesToWeekday).OrderBy(d => d.Date))
        {
            var candidate = HolidayCalculation.Observe(date.Date, "moveToMonday");
            while (taken.Contains(candidate) || candidate.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday) candidate = candidate.AddDays(1);
            date.Observed = candidate; taken.Add(candidate);
        }
        return dates;
    }
    /// <summary>
    /// A calendar's holidays in a range (AC-24): its jurisdiction chain, its descendants and its own calendar
    /// holidays. Identical holidays are listed once with every jurisdiction code they apply to. Descendant-only
    /// holidays have source "subdivision"; only the others decide working days and coincident warnings.
    /// </summary>
    public static GenerationResult CalendarRange(CatalogSnapshot snapshot, CalendarEntry calendar, DateOnly from, DateOnly to, CancellationToken cancellationToken = default)
    {
        var scope = Scope(snapshot, calendar.JurisdictionId);
        var labelled = new List<(HolidayOccurrence Occurrence, string Code)>();
        foreach (var jurisdiction in scope)
        {
            var range = JurisdictionRange(snapshot, jurisdiction.Id, from, to, cancellationToken);
            if (range is GenerationFailed) return range;
            labelled.AddRange(((GeneratedHolidays)range).Items.Select(o => (o, jurisdiction.Code.Value)));
        }
        var own = scope[0].Code.Value;
        var grouped = labelled.GroupBy(l => (l.Occurrence.DefinitionId, l.Occurrence.Name, l.Occurrence.CalculatedDate, l.Occurrence.ObservedDate, l.Occurrence.AdditionalDate))
            .Select(g => { var codes = g.Select(l => l.Code).Distinct().ToArray(); return g.First().Occurrence with { Jurisdictions = codes, Source = codes.Contains(own) ? "public" : "subdivision" }; })
            .ToArray();
        var custom = CustomOccurrences(snapshot, calendar.Id, from, to).Select(o => o with { Jurisdictions = [] }).ToArray();
        var conflicts = Complete(grouped.Where(o => o.Source == "public").Concat(custom)).Conflicts;
        return new GeneratedHolidays(Complete(grouped.Concat(custom)).Items, conflicts);
    }
    /// <summary>The jurisdiction followed by its descendants, breadth first, each level by code.</summary>
    private static IReadOnlyList<JurisdictionEntry> Scope(CatalogSnapshot snapshot, CatalogId root)
    {
        var scope = snapshot.Jurisdictions.Where(j => j.Id == root).ToList();
        for (var index = 0; index < scope.Count; index++)
            scope.AddRange(snapshot.Jurisdictions.Where(j => j.Parent == scope[index].Id).OrderBy(j => j.Code.Value, StringComparer.OrdinalIgnoreCase));
        return scope;
    }
    private static GenerationResult JurisdictionRange(CatalogSnapshot snapshot, CatalogId jurisdiction, DateOnly from, DateOnly to, CancellationToken cancellationToken)
    {
        var occurrences = new List<HolidayOccurrence>();
        foreach (var calculation in PlanDateRange(snapshot, from, to))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var generated = Generate(snapshot, jurisdiction, calculation.Year, calculation.DefinitionId);
            if (generated is GenerationFailed failed)
            {
                if (calculation.IsSupplemental && failed.Error.Code is "invalid_date" or "invalid_lunar_date" or "unsupported_year") continue;
                return failed;
            }
            occurrences.AddRange(((GeneratedHolidays)generated).Items.Where(i => (i.ObservedDate >= from && i.ObservedDate <= to) || (i.CalculatedDate >= from && i.CalculatedDate <= to)));
        }
        return new GeneratedHolidays(occurrences, []);
    }    public static GeneratedHolidays Complete(IEnumerable<HolidayOccurrence> items)
    {
        var ordered = items.OrderBy(i => i.ObservedDate).ThenBy(i => i.Name, StringComparer.OrdinalIgnoreCase).ToArray();
        // Coincident holidays stay visible: those sharing an observed date, and those calculated on the same day
        // even when substitution (AC-25) has separated their observed dates.
        var coincident = ordered.GroupBy(i => i.ObservedDate).Concat(ordered.GroupBy(i => i.CalculatedDate)).Where(g => g.Count() > 1)
            .GroupBy(g => g.Key).Select(g => new HolidayConflict(g.Key, g.SelectMany(x => x).Distinct().Select(i => i.Name).ToArray())).OrderBy(c => c.Date).ToArray();
        return new(ordered, coincident);
    }
    public static GenerationResult Preview(HolidayRule rule, IReadOnlyList<int> years, Substitution substitution)
    {
        if (years.Count is < 1 or > 200) return new GenerationFailed(new("invalid_years", "Supply 1..200 explicit years"));
        var items = new List<HolidayOccurrence>();
        foreach (var year in years.Distinct())
        {
            if (rule.Calculate(year) is CalculationFailed failed) return new GenerationFailed(failed.Error);
            var result = (CalculatedDates)rule.Calculate(year);
            foreach (var date in result.Dates)
            {
                var observed = HolidayCalculation.Observe(date, CatalogJson.EnumText(substitution));
                items.Add(new(null, null, "", Guid.Empty, year, date, observed, date != observed, result.Method, "public", "publicHoliday"));
            }
        }
        return Complete(items);
    }
    public static IEnumerable<HolidayOccurrence> CustomOccurrences(CatalogSnapshot snapshot, CatalogId calendarId, DateOnly from, DateOnly to) => snapshot.Entries.OfType<HolidayEntry>().Where(h => h.CalendarId == calendarId && h.IsActive).SelectMany(h => h.Occurrences(from, to).Select(date => new HolidayOccurrence(null, h.Id.Value, h.Name.Value, Guid.Empty, date.Year, date, date, false, h.IsRecurring ? "annual" : "oneOff", "calendar", CatalogJson.EnumText(h.Kind))));
}
