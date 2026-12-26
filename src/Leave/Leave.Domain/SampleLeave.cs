using System.Security.Cryptography;
using System.Text;

namespace MyShell.LeaveDomain;

/// <summary>
/// The developer-only "Load sample leave" command (decided 2026-12-19). It holds Organisation's 25 sample people under the same ids
/// and logins as People's sample, and seeds the replicas Leave consumes to match the People and Organisation samples: placements and
/// FTE, units, reporting lines, the HR designation and work calendars. The Brisbane calendar's 2026–2028 working days and holidays
/// were recorded from Calendar's Australian sample rules (the "Aussie" calendar: Monday to Friday, national holidays). Paris has no
/// calendar, as in Organisation's sample. It adds opening balances, posts accrual, and makes requests in every status, including a
/// job share, someone with no manager and a part day. Kai Nguyen, a contractor who became an employee as in People's sample, is placed
/// in Platform by this sample only. Once loaded, running it again on any day adds and changes nothing.
/// </summary>
public sealed partial class LeaveBook
{
    /// <summary>Organisation's sample people with their managers, as Organisation's sample organisation resolves them.</summary>
    private static readonly (string Name, string[] Managers)[] OrganisationSample =
    [
        ("Olivia Hart", []),
        ("Marcus Webb", ["Olivia Hart"]),
        ("Priya Nair", ["Olivia Hart"]),
        ("Tom Fischer", ["Priya Nair"]),
        ("Claire Dubois", ["Olivia Hart"]),
        ("Julien Moreau", ["Claire Dubois"]),
        ("Amelie Laurent", ["Claire Dubois"]),
        ("Grace Okafor", ["Marcus Webb"]),
        ("Daniel Kim", ["Grace Okafor"]),
        ("Sofia Rossi", ["Grace Okafor"]),
        ("Liam O'Brien", ["Marcus Webb"]),
        ("Mei Chen", ["Liam O'Brien"]),
        ("Hannah Scott", ["Liam O'Brien"]),
        ("Ravi Patel", ["Liam O'Brien"]),
        ("Jack Wilson", ["Hannah Scott", "Ravi Patel"]),
        ("Zara Ahmed", ["Hannah Scott", "Ravi Patel"]),
        ("Noah Taylor", ["Priya Nair"]),
        ("Emma Clarke", ["Noah Taylor"]),
        ("Lucas Brown", ["Noah Taylor"]),
        ("Isla Murphy", ["Noah Taylor"]),
        ("Ethan Wright", ["Claire Dubois"]),
        ("Chloe Martin", ["Ethan Wright"]),
        ("Oliver Green", ["Chloe Martin"]),
        ("Ava Thompson", ["Chloe Martin"]),
        ("Mia Robinson", ["Julien Moreau"]),
    ];

    private static readonly (string Code, string Name)[] SampleUnits =
    [
        ("NOVA", "Nova Holdings"), ("CORP", "Corporate Services"), ("OPS", "Operations"), ("TECH", "Technology"),
        ("PC", "People & Culture"), ("FIN", "Finance"), ("DEL", "Service Delivery"), ("ENG", "Engineering"),
        ("PAY", "Payroll"), ("SUP", "Customer Support"), ("PLAT", "Platform"),
    ];

    /// <summary>Organisation's sample substantive placements: (person, unit, FTE share). Hannah and Ravi job-share the Payroll Lead.</summary>
    private static readonly (string Person, string Unit, decimal Fte)[] SamplePlacements =
    [
        ("Olivia Hart", "NOVA", 1m), ("Marcus Webb", "CORP", 1m), ("Priya Nair", "OPS", 1m), ("Tom Fischer", "OPS", 1m),
        ("Claire Dubois", "TECH", 1m), ("Julien Moreau", "TECH", 1m), ("Amelie Laurent", "TECH", 1m),
        ("Grace Okafor", "PC", 1m), ("Daniel Kim", "PC", 1m), ("Sofia Rossi", "PC", 1m),
        ("Liam O'Brien", "FIN", 1m), ("Mei Chen", "FIN", 1m),
        ("Hannah Scott", "PAY", 0.5m), ("Ravi Patel", "PAY", 0.5m), ("Jack Wilson", "PAY", 1m), ("Zara Ahmed", "PAY", 1m),
        ("Noah Taylor", "DEL", 1m), ("Emma Clarke", "SUP", 1m), ("Lucas Brown", "SUP", 1m), ("Isla Murphy", "SUP", 1m),
        ("Ethan Wright", "ENG", 1m), ("Chloe Martin", "PLAT", 1m), ("Oliver Green", "PLAT", 1m), ("Ava Thompson", "PLAT", 1m),
        ("Mia Robinson", "PLAT", 1m),
    ];

    private static readonly string[] SampleHr = ["Grace Okafor", "Daniel Kim", "Sofia Rossi"];
    private static readonly string[] SampleSupport = ["Emma Clarke", "Lucas Brown", "Isla Murphy"];
    private static readonly string[] SampleParis = ["Claire Dubois", "Julien Moreau", "Amelie Laurent"];

    /// <summary>The Aussie calendar's holidays, 2026–2028, as Calendar's rules generate them (recorded 2026-12-19).</summary>
    private static readonly (int Year, int Month, int Day, string Name)[] SampleHolidays =
    [
        (2026, 1, 1, "New Year's Day"), (2026, 1, 26, "Australia Day"), (2026, 4, 3, "Good Friday"), (2026, 4, 6, "Easter Monday"),
        (2026, 4, 25, "Anzac Day"), (2026, 12, 25, "Christmas Day"), (2026, 12, 26, "Boxing Day"), (2026, 12, 28, "Boxing Day (additional)"),
        (2027, 1, 1, "New Year's Day"), (2027, 1, 26, "Australia Day"), (2027, 3, 26, "Good Friday"), (2027, 3, 29, "Easter Monday"),
        (2027, 4, 25, "Anzac Day"), (2027, 12, 25, "Christmas Day"), (2027, 12, 26, "Boxing Day"),
        (2027, 12, 27, "Christmas Day (additional)"), (2027, 12, 28, "Boxing Day (additional)"),
        (2028, 1, 1, "New Year's Day"), (2028, 1, 3, "New Year's Day (additional)"), (2028, 1, 26, "Australia Day"),
        (2028, 4, 14, "Good Friday"), (2028, 4, 17, "Easter Monday"), (2028, 4, 25, "Anzac Day"),
        (2028, 12, 25, "Christmas Day"), (2028, 12, 26, "Boxing Day"),
    ];

    private static readonly DayOfWeek[] MondayToFriday = [DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday];

    private static CalendarId SampleCalendar => new(SampleGuid("leave-sample:calendar:Aussie"));

    public Result<LeaveBook> WithSampleLeave(DateOnly today) => WithSampleLeave(today, out _);

    /// <summary>
    /// Once People or Organisation feeds Leave, the sample writes to no copy they feed: it adds only opening balances for the
    /// sample people Leave knows and, for those whose working days it has, their requests (S2-16), and <paramref name="skipped"/> counts the others (S2-8).
    /// </summary>
    public Result<LeaveBook> WithSampleLeave(DateOnly today, out int skipped)
    {
        skipped = 0;
        if (FedByPeople || FedByOrganisation) return WithSampleBalances(today, out skipped);
        if (state.People.ContainsKey(SamplePerson("Olivia Hart"))) return Accepted(state);
        var baseline = new DateOnly(today.Year - 1, 1, 1);
        var book = this;

        foreach (var year in SampleHolidays.GroupBy(h => h.Year))
            book = book.KnowCalendarYear(SampleCalendar, new(year.Key, MondayToFriday, year.ToDictionary(h => new DateOnly(h.Year, h.Month, h.Day), h => h.Name)));
        foreach (var (code, name) in SampleUnits) book = book.KnowUnit(SampleUnit(code), name);

        foreach (var (name, managers) in OrganisationSample)
        {
            var person = SamplePerson(name);
            book = book.KnowPerson(person, name, [new EmploymentPeriod(EmploymentType.Employee, baseline, null)])
                .KnowReportingLine(person, baseline, managers.Select(SamplePerson));
            if (!SampleParis.Contains(name)) book = book.KnowWorkCalendar(person, baseline, SampleCalendar);
        }
        foreach (var (name, unit, fte) in SamplePlacements)
            book = book.KnowPlacement(new Placement(new(SampleGuid("leave-sample:placement:" + name)), SamplePerson(name), fte, IsSubstantive: true, baseline, Unit: SampleUnit(unit)));
        foreach (var name in SampleHr) book = book.KnowDesignation(SamplePerson(name), Designation.Hr, baseline, true);

        // Tom Fischer acts as Delivery Manager while Noah Taylor is away, so Support reports to him for that time.
        book = book.KnowPlacement(new Placement(new(SampleGuid("leave-sample:placement:Tom Fischer acting")), SamplePerson("Tom Fischer"), 1m, IsSubstantive: false, today.AddDays(-14), today.AddDays(60), SampleUnit("DEL")));
        foreach (var name in SampleSupport)
            book = book.KnowReportingLine(SamplePerson(name), today.AddDays(-14), [SamplePerson("Tom Fischer")]).KnowReportingLine(SamplePerson(name), today.AddDays(61), [SamplePerson("Noah Taylor")]);

        // Kai Nguyen: a contractor until six months ago, then an employee, as in People's sample.
        var kai = SamplePerson("Kai Nguyen");
        var switched = new DateOnly(today.Year, today.Month, 1).AddMonths(-6);
        book = book.KnowPerson(kai, "Kai Nguyen", [new EmploymentPeriod(EmploymentType.Contractor, baseline, switched.AddDays(-1)), new EmploymentPeriod(EmploymentType.Employee, switched, null)])
            .KnowWorkCalendar(kai, baseline, SampleCalendar)
            .KnowReportingLine(kai, baseline, [SamplePerson("Chloe Martin")])
            .KnowPlacement(new Placement(new(SampleGuid("leave-sample:placement:Kai Nguyen")), kai, 1m, IsSubstantive: true, baseline, Unit: SampleUnit("PLAT")));

        // Once People supplies the links, who a login belongs to comes only from it.
        if (!LoginsFedByPeople)
            foreach (var name in OrganisationSample.Select(p => p.Name).Append("Kai Nguyen")) book = book.KnowLogin(LoginSubject.Parse(SampleLogin(name))!.Value, SamplePerson(name));

        var hr = new Access(null, null, IsHrAdministrator: true, today);
        var opening = new DateOnly(today.Year, 1, 1);
        Rejection? failure = null;
        void Apply(Func<LeaveBook, Result<LeaveBook>> change)
        {
            if (failure is not null) return;
            var result = change(book);
            if (result is Result<LeaveBook>.Accepted ok) book = ok.Value;
            else failure = ((Result<LeaveBook>.Rejected)result).Reason;
        }

        foreach (var (name, _) in OrganisationSample)
        {
            Apply(b => b.RecordOpeningBalance(hr, SamplePerson(name), LeaveTypeCode.Annual, opening, SampleOpening(name, LeaveTypeCode.Annual)));
            Apply(b => b.RecordOpeningBalance(hr, SamplePerson(name), LeaveTypeCode.Personal, opening, SampleOpening(name, LeaveTypeCode.Personal)));
        }
        book = book.PostAccrual(today);

        return failure is { } reason ? Rejected(reason) : Accepted(WithSampleRequests(book, today).state);
    }

    /// <summary>
    /// Adds the sample people's requests, once each. One that Leave refuses, because a person is unknown, has no calendar or already
    /// has leave then, or whose approver has changed, is left out: the people and their structure may no longer be the sample's.
    /// </summary>
    private static LeaveBook WithSampleRequests(LeaveBook book, DateOnly today)
    {
        Access As(string name) => new(LoginSubject.Parse(SampleLogin(name)), SamplePerson(name), false, today);
        void Try(Func<LeaveBook, Result<LeaveBook>> change)
        {
            if (change(book) is Result<LeaveBook>.Accepted accepted) book = accepted.Value;
        }
        void Submit(string name, DateOnly from, DateOnly to, Hours? partDay = null, Func<LeaveBook, LeaveRequest, Result<LeaveBook>>? then = null)
        {
            var id = new RequestId(SampleGuid("leave-sample:request:" + name));
            if (book.Request(id) is not null) return;
            Try(b => b.Submit(As(name), id, LeaveTypeCode.Annual, from, to, partDay));
            if (then is not null && book.Request(id) is { } request) Try(b => then(b, request));
        }

        var inTwoWeeks = NextMonday(today.AddDays(14));
        Submit("Jack Wilson", inTwoWeeks, inTwoWeeks.AddDays(4));
        var inThreeWeeks = NextMonday(today.AddDays(21));
        Submit("Zara Ahmed", inThreeWeeks, inThreeWeeks.AddDays(2), then: (b, r) => b.Approve(As("Hannah Scott"), r.Id, r.Revision));
        Submit("Mei Chen", inThreeWeeks, inThreeWeeks.AddDays(1), then: (b, r) => b.Decline(As("Liam O'Brien"), r.Id, r.Revision, "Sample: month-end close that week."));
        Submit("Oliver Green", inTwoWeeks, inTwoWeeks, then: (b, r) => b.Cancel(As("Oliver Green"), r.Id, r.Revision));
        var inFiveWeeks = NextMonday(today.AddDays(35));
        Submit("Olivia Hart", inFiveWeeks, inFiveWeeks.AddDays(4));
        var partDay = NextWorkingDay(book, SamplePerson("Mia Robinson"), today.AddDays(10));
        Submit("Mia Robinson", partDay, partDay, Hours.Of(3.5m));
        return book;
    }

    private Result<LeaveBook> WithSampleBalances(DateOnly today, out int skipped)
    {
        var names = OrganisationSample.Select(p => p.Name).Append("Kai Nguyen").Where(name => IsCurrent(SamplePerson(name))).ToList();
        skipped = OrganisationSample.Length + 1 - names.Count;
        var hr = new Access(null, null, IsHrAdministrator: true, today);
        var openings = from name in names from type in new[] { LeaveTypeCode.Annual, LeaveTypeCode.Personal }
                       where LedgerOf(SamplePerson(name), type).All(e => e.Kind != LedgerEntryKind.Opening) select (Name: name, Type: type);
        Result<LeaveBook> result = Accepted(state);
        foreach (var (name, type) in openings)
        {
            if (result is not Result<LeaveBook>.Accepted { Value: var book }) return result;
            result = book.RecordOpeningBalance(hr, SamplePerson(name), type, SampleOpening(name, type));
        }
        return result is Result<LeaveBook>.Accepted { Value: var opened } ? Accepted(WithSampleRequests(opened, today).state) : result;
    }

    private static Hours SampleOpening(string name, LeaveTypeCode type) => Hours.Of(type == LeaveTypeCode.Annual ? 38m + name.Length % 5 * 7.6m : 30.4m);

    private static DateOnly NextMonday(DateOnly date)
    {
        while (date.DayOfWeek != DayOfWeek.Monday) date = date.AddDays(1);
        return date;
    }

    private static DateOnly NextWorkingDay(LeaveBook book, PersonId person, DateOnly date)
    {
        while (book.NotWorkedBecause(person, date) is not null) date = date.AddDays(1);
        return date;
    }

    /// <summary>A sample login subject, such as liam.obrien, as People's sample links it.</summary>
    private static string SampleLogin(string name) =>
        string.Join('.', name.ToLowerInvariant().Split(' ').Select(part => new string([.. part.Where(char.IsLetter)])));

    /// <summary>The id Organisation's and People's samples give a person of this name, so all three describe the same people.</summary>
    private static PersonId SamplePerson(string name) => new(SampleGuid("myshell-organisation-sample:person:" + name));

    private static UnitId SampleUnit(string code) => new(SampleGuid("leave-sample:unit:" + code));

    private static Guid SampleGuid(string key)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(key)).AsSpan(0, 16).ToArray();
        bytes[7] = (byte)((bytes[7] & 0x0F) | 0x80); // a fixed, name-based version nibble, as Organisation's sample uses
        return new Guid(bytes);
    }
}
