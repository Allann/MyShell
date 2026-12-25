using System.Collections.Immutable;

namespace MyShell.LeaveDomain;

public enum LedgerEntryKind { Opening, Accrual, Correction, Adjustment, Deduction, Reversal }

/// <summary>
/// One line of a person's balance for a leave type. Entries are never edited: changes add entries.
/// Accrual and its corrections are dated the last day of the month they belong to.
/// </summary>
public sealed record LedgerEntry(LedgerEntryKind Kind, DateOnly Date, Hours Amount, string? Reason = null);

public sealed partial class LeaveBook
{
    private const string AccrualCorrectionReason = "Accrual recalculated: FTE or employment changed";

    // ---- Replicas set by fakes and the sample; PeopleFeed and OrganisationFeed follow the real sources ----

    /// <summary>
    /// Applies a People profile fact: the person's display name and employment periods. When the latest period has ended, open
    /// requests after the last day worked are cancelled, and those spanning it are cut back to it (AC-8).
    /// </summary>
    public LeaveBook KnowPerson(PersonId person, string displayName, IReadOnlyList<EmploymentPeriod> periods)
    {
        var known = new KnownPerson(person, displayName, [.. periods.OrderBy(p => p.Start)]);
        var book = new LeaveBook(state with { People = state.People.SetItem(person, known) });
        return known.Periods.LastOrDefault()?.End is { } lastDay ? book.EndLeaveAfter(person, lastDay) : book;
    }

    /// <summary>Applies an Organisation placement fact, replacing what was known about the same placement.</summary>
    public LeaveBook KnowPlacement(Placement placement) => new(state with { Placements = state.Placements.SetItem(placement.Id, placement) });

    // ---- Ledger (AC-3) ------------------------------------------------------------------------

    public IReadOnlyList<LedgerEntry> Ledger(PersonId person, LeaveTypeCode type) => LedgerOf(person, type);

    /// <summary>The balance is always the sum of the ledger, including deductions for approved leave not yet taken.</summary>
    public Hours Balance(PersonId person, LeaveTypeCode type) => LedgerOf(person, type).Aggregate(Hours.Zero, (sum, entry) => sum + entry.Amount);

    /// <summary>
    /// An HR administrator records the balance the person had on the day Leave started counting for them, once per type. The day
    /// isn't theirs to choose: a later one would count the months already posted twice (decided 2026-12-25).
    /// </summary>
    public Result<LeaveBook> RecordOpeningBalance(Access access, PersonId person, LeaveTypeCode type, Hours amount) =>
        RecordOpeningBalance(access, person, type, state.People.TryGetValue(person, out var known) ? CountedFrom(known) ?? access.Today : access.Today, amount);

    /// <summary>The same on a stated day, which only the sample and tests may choose.</summary>
    internal Result<LeaveBook> RecordOpeningBalance(Access access, PersonId person, LeaveTypeCode type, DateOnly date, Hours amount)
    {
        if (CheckBalanceChange(access, person, type) is { } rejection) return Rejected(rejection);
        if (LedgerOf(person, type).Any(e => e.Kind == LedgerEntryKind.Opening)) return Rejected(Rejection.OpeningBalanceExists);
        return Accepted(Append(state, person, type, new(LedgerEntryKind.Opening, date, amount, "Opening balance")));
    }

    /// <summary>An HR administrator adds or removes hours, with a reason.</summary>
    public Result<LeaveBook> AdjustBalance(Access access, PersonId person, LeaveTypeCode type, DateOnly date, Hours amount, string? reason)
    {
        if (CheckBalanceChange(access, person, type) is { } rejection) return Rejected(rejection);
        if (string.IsNullOrWhiteSpace(reason)) return Rejected(Rejection.ReasonRequired);
        return Accepted(Append(state, person, type, new(LedgerEntryKind.Adjustment, date, amount, reason.Trim())));
    }

    /// <summary>
    /// Posts accrual for every month that has ended before <paramref name="today"/>, from each person's tracking start:
    /// one entry per person, type and month, and a correcting entry when what a posted month should have earned has changed.
    /// Posting again with nothing changed adds nothing.
    /// </summary>
    public LeaveBook PostAccrual(DateOnly today)
    {
        var next = state;
        foreach (var person in state.People.Values.Where(p => !p.Deleted))
            foreach (var type in state.LeaveTypes.Values)
                next = PostAccrual(next, person, type, today);
        return new(next);
    }

    private State PostAccrual(State current, KnownPerson person, LeaveType type, DateOnly today)
    {
        if (TrackingStart(current, person, type.Code) is not { } trackingStart) return current;
        var placements = PlacementsOf(current, person.Id);
        for (var monthStart = new DateOnly(trackingStart.Year, trackingStart.Month, 1); monthStart.AddMonths(1) <= today; monthStart = monthStart.AddMonths(1))
        {
            var monthEnd = monthStart.AddMonths(1).AddDays(-1);
            var earned = Accrual.ForDays(person.Periods, placements, type.Settings.AnnualRateAtFullTime, Later(monthStart, trackingStart), monthEnd);
            var postedEntries = current.Ledgers.GetValueOrDefault((person.Id, type.Code), [])
                .Where(e => e.Kind is LedgerEntryKind.Accrual or LedgerEntryKind.Correction && e.Date == monthEnd).ToList();
            var posted = postedEntries.Aggregate(Hours.Zero, (sum, e) => sum + e.Amount);
            if (postedEntries.Count == 0 && earned != Hours.Zero)
                current = Append(current, person.Id, type.Code, new(LedgerEntryKind.Accrual, monthEnd, earned));
            else if (postedEntries.Count > 0 && earned != posted)
                current = Append(current, person.Id, type.Code, new(LedgerEntryKind.Correction, monthEnd, earned - posted, AccrualCorrectionReason));
        }
        return current;
    }

    /// <summary>The opening balance's date, or else the day counting started.</summary>
    private static DateOnly? TrackingStart(State current, KnownPerson person, LeaveTypeCode type) =>
        current.Ledgers.GetValueOrDefault((person.Id, type), []).FirstOrDefault(e => e.Kind == LedgerEntryKind.Opening)?.Date
        ?? CountedFrom(person);

    private static IReadOnlyList<Placement> PlacementsOf(State current, PersonId person) => PlacementsIn(current).Where(p => p.Person == person).ToList();

    private static DateOnly Later(DateOnly a, DateOnly b) => a > b ? a : b;

    private Rejection? CheckBalanceChange(Access access, PersonId person, LeaveTypeCode type) =>
        !access.IsHrAdministrator ? Rejection.Forbidden
        : !IsCurrent(person) ? Rejection.UnknownPerson
        : !state.LeaveTypes.ContainsKey(type) ? Rejection.UnknownLeaveType
        : null;

    private ImmutableList<LedgerEntry> LedgerOf(PersonId person, LeaveTypeCode type) => state.Ledgers.GetValueOrDefault((person, type), []);

    private static State Append(State current, PersonId person, LeaveTypeCode type, LedgerEntry entry) =>
        current with { Ledgers = current.Ledgers.SetItem((person, type), current.Ledgers.GetValueOrDefault((person, type), []).Add(entry)) };
}
