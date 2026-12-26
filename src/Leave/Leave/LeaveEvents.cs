using System.Globalization;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using MyShell.EventDelivery;
using MyShell.LeaveDomain;
using MyShell.LeaveInfrastructure;

namespace MyShell.Leave;

/// <summary>
/// What Leave consumes (slice 2a): People's person and login events, which say who there is, when they are employed and whose
/// leave a login may see; and Organisation's units, positions, placements, reporting lines, designations and work calendars,
/// which set accrual, approvers and HR administrators. Each copy is bootstrapped once from its source's snapshot, and each event
/// is applied in the consumer's transaction, with the facts it causes. From Calendar (slice 2b) come the working days requests are
/// counted in; that copy is taken again after Calendar was reset.
/// </summary>
public sealed class LeaveEvents
{
    public const string PeopleSource = "people";
    public const string OrganisationSource = "organisation";
    public const string CalendarSource = "calendars";

    /// <summary>What an event does to the book.</summary>
    private delegate LeaveBook Change(LeaveBook book);

    /// <summary>Every one of these carries the person's whole published profile.</summary>
    private static readonly HashSet<string> PersonTypes = ["person.registered", "person.profileChanged", "person.employmentChanged", "person.departed", "person.deleted"];

    private static readonly Dictionary<string, Func<JsonElement, Change>> OrganisationChanges = new()
    {
        ["orgUnit.created"] = UnitChange, ["orgUnit.changed"] = UnitChange, ["orgUnit.moved"] = UnitChange, ["orgUnit.closed"] = UnitChange,
        ["position.created"] = PositionChange, ["position.changed"] = PositionChange, ["position.closed"] = PositionChange,
        ["placement.started"] = PlacementChange, ["placement.changed"] = PlacementChange, ["placement.ended"] = PlacementChange,
        ["reportingLine.changed"] = ReportingLineChange, ["designation.changed"] = DesignationChange, ["workCalendar.changed"] = WorkCalendarChange,
    };

    private readonly SqliteLeaveStore store;
    private readonly TimeProvider clock;

    public LeaveEvents(string databasePath, TimeProvider clock)
    {
        this.clock = clock;
        store = new SqliteLeaveStore(databasePath, clock);
        People = new EventConsumer(PeopleSource, LeaveDefinition.Manifest.Id, () => SqliteLeaveStore.Connect(databasePath), Apply(PeopleChange)) { Bootstrap = BootstrapPeopleAsync };
        Organisation = new EventConsumer(OrganisationSource, LeaveDefinition.Manifest.Id, () => SqliteLeaveStore.Connect(databasePath), Apply(OrganisationChange)) { Bootstrap = BootstrapOrganisationAsync };
        Calendars = new EventConsumer(CalendarSource, LeaveDefinition.Manifest.Id, () => SqliteLeaveStore.Connect(databasePath), Apply(CalendarChange)) { Bootstrap = BootstrapCalendarsAsync, FollowsResets = true };
    }

    public EventConsumer People { get; }

    public EventConsumer Organisation { get; }

    public EventConsumer Calendars { get; }

    private DateOnly Today => DateOnly.FromDateTime(clock.GetLocalNow().DateTime);

    /// <summary>Applies what an event changes; a type its source adds later is recorded as seen and otherwise ignored.</summary>
    private EventApplier Apply(Func<CloudEvent, Change?> changeOf) => async (connection, transaction, received, ct) =>
    {
        if (changeOf(received) is { } change) await SaveAsync(connection, transaction, change, ct).ConfigureAwait(false);
    };

    private Task SaveAsync(SqliteConnection connection, SqliteTransaction transaction, Change change, CancellationToken ct) =>
        store.ChangeWithinAsync(connection, transaction, book => new Result<LeaveBook>.Accepted(change(book)), ct);

    // ---- People ------------------------------------------------------------------------------

    private Change? PeopleChange(CloudEvent received) => received.Type switch
    {
        "login.linked" => Linked(Link(received.Data)),
        "login.unlinked" => Unlinked(Link(received.Data)),
        _ when PersonTypes.Contains(received.Type) => Followed(Person(received.Data)),
        _ => null,
    };

    private Change Followed(PersonCopy person) => book => book.FollowPerson(person, Today);

    private static Change Linked((LoginSubject Subject, PersonId Person) link) => book => book.KnowLogin(link.Subject, link.Person);

    private static Change Unlinked((LoginSubject Subject, PersonId Person) link) => book => book.ForgetLogin(link.Subject, link.Person);

    private Task BootstrapPeopleAsync(SqliteConnection connection, SqliteTransaction transaction, IReadOnlyList<JsonElement> pages, CancellationToken ct)
    {
        // When a person changed while the pages were read, the latest version is right.
        var people = pages.SelectMany(page => Items(page, "profiles")).Select(Person).GroupBy(p => p.Id).Select(copies => copies.MaxBy(p => p.Version)!).ToList();
        var links = pages.SelectMany(page => Items(page, "logins")).Select(Link).ToList();
        return SaveAsync(connection, transaction, book => book.BootstrapPeople(people, Today).BootstrapLogins(links), ct);
    }

    /// <summary>People's published profile: the parts Leave keeps.</summary>
    private static PersonCopy Person(JsonElement data) => new(
        new PersonId(data.GetProperty("id").GetGuid()),
        data.GetProperty("version").GetInt64(),
        data.GetProperty("displayName").GetString() ?? throw new FormatException("A person has no display name."),
        new EmploymentPeriod(
            data.GetProperty("employmentType").GetString() switch
            {
                "employee" => EmploymentType.Employee,
                "contractor" => EmploymentType.Contractor,
                _ => throw new FormatException("A person's employment type is not known."),
            },
            Date(data, "start"),
            data.GetProperty("end").ValueKind == JsonValueKind.Null ? null : Date(data, "end")),
        data.GetProperty("deleted").GetBoolean());

    private static (LoginSubject Subject, PersonId Person) Link(JsonElement data) => (
        LoginSubject.Parse(data.GetProperty("subject").GetString()) ?? throw new FormatException("A login's subject is not valid."),
        new PersonId(data.GetProperty("person").GetGuid()));

    // ---- Organisation ------------------------------------------------------------------------

    private static Change? OrganisationChange(CloudEvent received) =>
        OrganisationChanges.TryGetValue(received.Type, out var read) ? read(received.Data) : null;

    private static Change UnitChange(JsonElement data)
    {
        var (unit, effective, name) = (new UnitId(data.GetProperty("unit").GetGuid()), Date(data, "effective"), Details(data, UnitName));
        return book => book.FollowUnit(unit, effective, name);
    }

    private static Change PositionChange(JsonElement data)
    {
        var (position, effective, details) = (new PositionId(data.GetProperty("position").GetGuid()), Date(data, "effective"), Details(data, Unit));
        return book => book.FollowPosition(position, effective, details?.Unit);
    }

    private static Change PlacementChange(JsonElement data)
    {
        var (placement, effective, details) = (new PlacementId(data.GetProperty("placement").GetGuid()), Date(data, "effective"), Details(data, Placement));
        return book => book.FollowPlacement(placement, effective, details);
    }

    private static Change ReportingLineChange(JsonElement data)
    {
        var line = ReportingLine(data);
        return book => book.KnowReportingLine(line.Person, line.Effective, line.Managers);
    }

    private static Change DesignationChange(JsonElement data)
    {
        var held = Designation(data);
        return book => book.KnowDesignation(held.Person, held.Designation, held.Effective, held.Held);
    }

    private static Change WorkCalendarChange(JsonElement data)
    {
        var calendar = WorkCalendar(data);
        return book => book.KnowWorkCalendar(calendar.Person, calendar.Effective, calendar.Calendar);
    }

    private Task BootstrapOrganisationAsync(SqliteConnection connection, SqliteTransaction transaction, IReadOnlyList<JsonElement> pages, CancellationToken ct)
    {
        IEnumerable<JsonElement> Structure(string part) => pages.SelectMany(page => Items(page.GetProperty("structure"), part));
        var copy = new OrganisationCopy(
            [.. Structure("units").SelectMany(e => Timeline(e, id => new UnitId(id), UnitName))],
            [.. Structure("positions").SelectMany(e => Timeline(e, id => new PositionId(id), Unit))],
            [.. Structure("placements").SelectMany(e => Timeline(e, id => new PlacementId(id), Placement))],
            [.. pages.SelectMany(page => Items(page, "reportingLines")).Select(ReportingLine)],
            [.. pages.SelectMany(page => Items(page, "designations")).Select(Designation)],
            [.. pages.SelectMany(page => Items(page, "workCalendars")).Select(WorkCalendar)]);
        return SaveAsync(connection, transaction, book => book.BootstrapOrganisation(copy), ct);
    }

    /// <summary>A stored entity's versions as the dated entries its events would have carried, ending with a close when it has one.</summary>
    private static IEnumerable<Following<TId, T>> Timeline<TId, T>(JsonElement entity, Func<Guid, TId> identify, Func<JsonElement, T> read) where T : class
    {
        var id = identify(entity.GetProperty("id").GetGuid());
        var versions = entity.GetProperty("versions").EnumerateArray().OrderBy(v => Date(v, "from")).ToList();
        foreach (var version in versions) yield return new(id, Date(version, "from"), read(version.GetProperty("details")));
        if (versions.Count > 0 && Date(versions[^1], "to") is var last && last < DateOnly.MaxValue) yield return new(id, last.AddDays(1), null);
    }

    private static string UnitName(JsonElement details) => details.GetProperty("name").GetString() ?? throw new FormatException("A unit has no name.");

    private static PositionUnit Unit(JsonElement details) => new(new UnitId(details.GetProperty("unit").GetGuid()));

    private static PlacementDetails Placement(JsonElement details) => new(
        new PersonId(details.GetProperty("person").GetGuid()),
        new PositionId(details.GetProperty("position").GetGuid()),
        details.GetProperty("fte").GetDecimal(),
        details.GetProperty("type").GetString() switch
        {
            "substantive" => true,
            "acting" => false,
            _ => throw new FormatException("A placement's type is not known."),
        });

    private static ReportingLineDocument ReportingLine(JsonElement data) => new(
        new PersonId(data.GetProperty("person").GetGuid()), Date(data, "effective"), [.. data.GetProperty("managers").EnumerateArray().Select(m => new PersonId(m.GetGuid()))]);

    private static DesignationDocument Designation(JsonElement data) => new(
        new PersonId(data.GetProperty("person").GetGuid()),
        LeaveDomain.Designation.Parse(data.GetProperty("designation").GetString()) ?? throw new FormatException("A designation is not valid."),
        Date(data, "effective"),
        data.GetProperty("held").GetBoolean());

    private static WorkCalendarDocument WorkCalendar(JsonElement data) => new(
        new PersonId(data.GetProperty("person").GetGuid()), Date(data, "effective"),
        data.GetProperty("calendar") is { ValueKind: not JsonValueKind.Null } calendar ? new CalendarId(calendar.GetGuid()) : null);

    // ---- Calendar ----------------------------------------------------------------------------

    private static Change? CalendarChange(CloudEvent received) => received.Type switch
    {
        "calendar.created" or "calendar.changed" => Known(new(received.Data.GetProperty("id").GetGuid())),
        "calendar.retired" => Retired(new(received.Data.GetProperty("id").GetGuid())),
        "calendar.workingYearChanged" => Counted(WorkingYear(received.Data)),
        _ => null,
    };

    private static Change Known(CalendarId calendar) => book => book.KnowCalendar(calendar);

    private static Change Retired(CalendarId calendar) => book => book.RetireCalendar(calendar);

    private static Change Counted((CalendarId Calendar, CalendarYear Year) working) => book => book.KnowCalendarYear(working.Calendar, working.Year);

    private Task BootstrapCalendarsAsync(SqliteConnection connection, SqliteTransaction transaction, IReadOnlyList<JsonElement> pages, CancellationToken ct)
    {
        var calendars = pages.SelectMany(page => Items(page, "calendars")).Select(c => (Id: new CalendarId(c.GetProperty("id").GetGuid()), IsRetired: c.GetProperty("isRetired").GetBoolean())).ToList();
        var copy = new CalendarCopy([.. calendars.Select(c => c.Id)], [.. calendars.Where(c => c.IsRetired).Select(c => c.Id)], [.. pages.SelectMany(page => Items(page, "workingYears")).Select(WorkingYear)]);
        return SaveAsync(connection, transaction, book => book.BootstrapCalendars(copy), ct);
    }

    /// <summary>A calendar's published working weekdays and holidays for one year.</summary>
    private static (CalendarId Calendar, CalendarYear Year) WorkingYear(JsonElement data) => (
        new CalendarId(data.GetProperty("calendar").GetGuid()),
        new CalendarYear(
            data.GetProperty("year").GetInt32(),
            [.. Items(data, "workingWeekdays").Select(day => Enum.Parse<DayOfWeek>(day.GetString()!, ignoreCase: true))],
            Items(data, "holidays").ToDictionary(h => Date(h, "date"), h => h.GetProperty("name").GetString() ?? throw new FormatException("A holiday has no name."))));

    // ---- Reading JSON ------------------------------------------------------------------------

    private static IEnumerable<JsonElement> Items(JsonElement parent, string name) => parent.GetProperty(name).EnumerateArray();

    /// <summary>An event's details, or null when it says the entity has closed or ended.</summary>
    private static T? Details<T>(JsonElement data, Func<JsonElement, T> read) where T : class =>
        data.GetProperty("details") is { ValueKind: not JsonValueKind.Null } details ? read(details) : null;

    private static DateOnly Date(JsonElement data, string name) => DateOnly.ParseExact(data.GetProperty(name).GetString()!, "yyyy-MM-dd", CultureInfo.InvariantCulture);
}
