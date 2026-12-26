using MyShell.Identity;
using MyShell.WidgetContracts;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using MyShell.LeaveDomain;
using MyShell.LeaveInfrastructure;

namespace MyShell.Leave;

/// <summary>Installation settings: the installing administrator's login subject, the viewer when Leave runs standalone and a request names nobody.</summary>
public sealed record LeaveSettings(LoginSubject? Administrator)
{
    public static LeaveSettings From(IConfiguration configuration) => new(LoginSubject.Parse(configuration[IdentityHeaders.AdministratorVariable] ?? configuration["LEAVE_ADMINISTRATOR_SUBJECT"]));

    /// <summary>The viewer: whoever the runtime says is signed in. Standalone, it is whoever the request claims, or the administrator.</summary>
    public LoginSubject? Viewer(HttpContext http) => http.GetCaller() switch
    {
        Caller.User user => LoginSubject.Parse(user.Subject),
        Caller.Standalone { ClaimedSubject: { } claimed } => LoginSubject.Parse(claimed),
        Caller.Standalone => Administrator,
        _ => null,
    };

    /// <summary>The viewer's rights. The owner of a personal PC is always an HR administrator, because nobody else can sign in there.</summary>
    public Access AccessFor(LeaveBook book, HttpContext http, DateOnly today)
    {
        var access = book.AccessFor(Viewer(http), Administrator, today);
        return http.GetCaller() is Caller.User { IsLocalOwner: true } ? access with { IsHrAdministrator = true } : access;
    }
}

/// <summary>Route handlers: thin mappings from requests to the domain, and from results to JSON or ProblemDetails.</summary>
internal static partial class LeaveApi
{
    private const string NotLinkedMessage = "Your login isn't linked to a person";
    private const string NotDescribedMessage = "Your login is linked to a person, but Leave hasn't received their details from People yet.";

    private const string NoCalendarMessage = "No work calendar applies to you. Ask HR to check your location.";
    private const string RetiredMessage = "Your calendar has been retired or no longer exists. Ask HR to choose a new calendar for your location.";

    private static readonly HashSet<Rejection> Conflicts = [Rejection.StaleRevision, Rejection.RequestNotOpen, Rejection.OpeningBalanceExists];

    private static readonly Dictionary<Rejection, string> Messages = new()
    {
        [Rejection.NotLinked] = NotLinkedMessage,
        [Rejection.NotEligible] = "Not eligible: paid leave is for employees, for days of their employment.",
        [Rejection.LeaveTypeInactive] = "This leave type cannot be requested at the moment.",
        [Rejection.NoWorkCalendar] = NoCalendarMessage,
        [Rejection.CalendarRetired] = RetiredMessage,
        [Rejection.CalendarYearUnknown] = "Leave doesn't have your calendar's working days for those dates. Calendar supplies this year and the next two.",
        [Rejection.NoWorkingDays] = "There are no working days in that range.",
        [Rejection.InvalidPartDay] = "A part day is one working day, in quarter hours, less than a full working day.",
        [Rejection.Overlap] = "You already have leave on one of those days.",
        [Rejection.ExceedsLimit] = "This would take the projected balance below the leave type's limit.",
        [Rejection.ReasonRequired] = "A reason is required.",
    };

    /// <summary>Why New request is unavailable, whatever dates are chosen (S2-14).</summary>
    private static readonly Dictionary<Rejection, string> BlockedMessages = new()
    {
        [Rejection.NoWorkCalendar] = NoCalendarMessage,
        [Rejection.CalendarRetired] = RetiredMessage,
        [Rejection.CalendarYearUnknown] = "Leave is waiting for working days from Calendar.",
    };

    // ---- My leave and requests -----------------------------------------------------------

    private static async Task<IResult> WhoAmI(HttpContext http, SqliteLeaveStore store, LeaveSettings settings, TimeProvider clock, CancellationToken ct)
    {
        var book = await store.ReadAsync(ct);
        var access = settings.AccessFor(book, http, Today(clock));
        var person = access.Self is { } self ? new { Id = self, DisplayName = book.DisplayNameOf(self) ?? "(unknown to People)" } : null;
        return Json(new { access.Subject, Person = person, access.IsHrAdministrator });
    }

    private static async Task<IResult> GetMyLeave(HttpContext http, SqliteLeaveStore store, LeaveSettings settings, TimeProvider clock, CancellationToken ct)
    {
        var book = await store.ReadAsync(ct);
        var today = Today(clock);
        return book.MyLeave(settings.AccessFor(book, http, today)) switch
        {
            Result<PersonLeave>.Accepted { Value: var leave } => Json(new { Linked = true, Leave = leave, RequestsBlocked = book.RequestsBlockedBecause(leave.Person, today) is { } reason ? BlockedMessages[reason] : null }),
            Result<PersonLeave>.Rejected { Reason: Rejection.NotLinked } => Json(new { Linked = false, Message = NotLinkedMessage }),
            // The link arrived before the person did.
            Result<PersonLeave>.Rejected { Reason: Rejection.UnknownPerson } => Json(new { Linked = false, Waiting = true, Message = NotDescribedMessage }),
            Result<PersonLeave>.Rejected { Reason: var reason } => Rejected(reason),
            _ => Results.StatusCode(500),
        };
    }

    private static async Task<IResult> PreviewRequest(RequestInput input, HttpContext http, SqliteLeaveStore store, LeaveSettings settings, TimeProvider clock, CancellationToken ct)
    {
        if (Input.Request(input) is not var (type, from, to, partDay)) return await Invalid("type, from and to are required; partDayHours is optional.");
        var book = await store.ReadAsync(ct);
        var access = settings.AccessFor(book, http, Today(clock));
        var id = RequestId.New();
        return book.Submit(access, id, type, from, to, partDay) switch
        {
            Result<LeaveBook>.Accepted { Value: var after } when after.Request(id) is { } request => Json(new
            {
                request.Deduction,
                ProjectedBalance = book.ProjectedBalance(request.Person, type, from),
                Remaining = book.ProjectedBalance(request.Person, type, from) - request.Deduction,
            }),
            Result<LeaveBook>.Rejected { Reason: var reason } => RequestRejected(book, access, reason, from),
            _ => Results.StatusCode(500),
        };
    }

    private static async Task<IResult> SubmitRequest(RequestInput input, HttpContext http, SqliteLeaveStore store, LeaveSettings settings, TimeProvider clock, CancellationToken ct)
    {
        if (Input.Request(input) is not var (type, from, to, partDay)) return await Invalid("type, from and to are required; partDayHours is optional.");
        var today = Today(clock);
        var id = RequestId.New();
        LeaveBook? before = null;
        var result = await store.ChangeAsync(book => (before = book).Submit(settings.AccessFor(book, http, today), id, type, from, to, partDay), ct);
        return result switch
        {
            Result<LeaveBook>.Accepted { Value: var book } => new CreatedJson($"/api/requests/{id}", Results.Json(book.Request(id), LeaveJson.Options, statusCode: 201)),
            Result<LeaveBook>.Rejected { Reason: var reason } => RequestRejected(before!, settings.AccessFor(before!, http, today), reason, from),
            _ => Results.StatusCode(500),
        };
    }

    private static Task<IResult> ApproveRequest(Guid id, RevisionInput input, HttpContext http, SqliteLeaveStore store, LeaveSettings settings, TimeProvider clock, CancellationToken ct) =>
        Input.Revision(input.Revision) is { } revision
            ? ApplyToRequest(http, store, settings, clock, new(id), (b, a) => b.Approve(a, new(id), revision), ct)
            : Invalid("revision is required.");

    private static Task<IResult> DeclineRequest(Guid id, DeclineInput input, HttpContext http, SqliteLeaveStore store, LeaveSettings settings, TimeProvider clock, CancellationToken ct) =>
        Input.Revision(input.Revision) is { } revision && !string.IsNullOrWhiteSpace(input.Reason) && input.Reason.Trim().Length <= 500
            ? ApplyToRequest(http, store, settings, clock, new(id), (b, a) => b.Decline(a, new(id), revision, input.Reason), ct)
            : Invalid("revision and a reason of at most 500 characters are required.");

    private static Task<IResult> CancelRequest(Guid id, RevisionInput input, HttpContext http, SqliteLeaveStore store, LeaveSettings settings, TimeProvider clock, CancellationToken ct) =>
        Input.Revision(input.Revision) is { } revision
            ? ApplyToRequest(http, store, settings, clock, new(id), (b, a) => b.Cancel(a, new(id), revision), ct)
            : Invalid("revision is required.");

    private static Task<IResult> ApplyToRequest(HttpContext http, SqliteLeaveStore store, LeaveSettings settings, TimeProvider clock, RequestId id,
        Func<LeaveBook, Access, Result<LeaveBook>> change, CancellationToken ct) =>
        Apply(http, store, settings, clock, change, (b, _) => Json(b.Request(id)), ct);

    private static async Task<IResult> ListApprovals(HttpContext http, SqliteLeaveStore store, LeaveSettings settings, TimeProvider clock, CancellationToken ct)
    {
        var book = await store.ReadAsync(ct);
        var access = settings.AccessFor(book, http, Today(clock));
        return Json(new
        {
            Items = book.ApprovalQueue(access).Select(request => new
            {
                Request = request,
                DisplayName = book.DisplayNameOf(request.Person) ?? "(unknown to People)",
                ProjectedBalance = book.ProjectedBalance(request.Person, request.Type, request.From),
                book.ApproversOf(request.Id, access.Today).GoesToHr,
            }),
        });
    }

    // ---- Team and administration ---------------------------------------------------------

    private static async Task<IResult> ListUnits(SqliteLeaveStore store, TimeProvider clock, CancellationToken ct) => Json(new { Items = (await store.ReadAsync(ct)).UnitsAsAt(Today(clock)) });

    private static async Task<IResult> WhosAway(Guid? unit, DateOnly? from, DateOnly? to, SqliteLeaveStore store, CancellationToken ct) =>
        unit is { } u && from is { } f && to is { } t && f <= t
            ? Json(new { Items = (await store.ReadAsync(ct)).WhosAway(new(u), f, t) })
            : Problem(400, "validation_failed", "unit, from and to are required, with from on or before to.");

    private static async Task<IResult> ListLeaveTypes(SqliteLeaveStore store, CancellationToken ct) => Json(new { Items = (await store.ReadAsync(ct)).LeaveTypes });

    private static Task<IResult> ChangeLeaveType(string code, LeaveTypeInput input, HttpContext http, SqliteLeaveStore store, LeaveSettings settings, TimeProvider clock, CancellationToken ct) =>
        LeaveTypeCode.Parse(code) is { } type && Input.Revision(input.Revision) is { } revision && Input.Settings(input) is { } changed
            ? Apply(http, store, settings, clock, (b, a) => b.ChangeLeaveType(a, type, revision, changed), (b, _) => Json(b.LeaveType(type)), ct)
            : Invalid("revision, name, annualRateAtFullTime, negativeLimit, requiresApproval and isActive are required.");

    private static async Task<IResult> ListPeople(HttpContext http, SqliteLeaveStore store, LeaveSettings settings, TimeProvider clock, CancellationToken ct)
    {
        var book = await store.ReadAsync(ct);
        return book.People(settings.AccessFor(book, http, Today(clock))) switch
        {
            Result<IReadOnlyList<PersonSummary>>.Accepted { Value: var people } => Json(new { Items = people }),
            Result<IReadOnlyList<PersonSummary>>.Rejected { Reason: var reason } => Rejected(reason),
            _ => Results.StatusCode(500),
        };
    }

    private static async Task<IResult> GetPersonLeave(Guid id, HttpContext http, SqliteLeaveStore store, LeaveSettings settings, TimeProvider clock, CancellationToken ct)
    {
        var book = await store.ReadAsync(ct);
        return PersonLeaveResult(book, settings.AccessFor(book, http, Today(clock)), new(id));
    }

    private static Task<IResult> RecordOpeningBalance(Guid id, OpeningInput input, HttpContext http, SqliteLeaveStore store, LeaveSettings settings, TimeProvider clock, CancellationToken ct) =>
        Input.Opening(input) is var (type, hours)
            ? Apply(http, store, settings, clock, (b, a) => b.RecordOpeningBalance(a, new(id), type, hours), (b, a) => PersonLeaveResult(b, a, new(id)), ct)
            : Invalid("type and hours are required.");

    private static Task<IResult> AdjustBalance(Guid id, BalanceInput input, HttpContext http, SqliteLeaveStore store, LeaveSettings settings, TimeProvider clock, CancellationToken ct) =>
        Input.Balance(input) is var (type, date, hours) && (input.Reason?.Length ?? 0) <= 500
            ? Apply(http, store, settings, clock, (b, a) => b.AdjustBalance(a, new(id), type, date, hours, input.Reason), (b, a) => PersonLeaveResult(b, a, new(id)), ct)
            : Invalid("type, date, hours and a reason of at most 500 characters are required.");

    private static Task<IResult> SetHoursPerDay(Guid id, HoursInput input, HttpContext http, SqliteLeaveStore store, LeaveSettings settings, TimeProvider clock, CancellationToken ct) =>
        input.Effective is { } effective && input.Hours is { } hours
            ? Apply(http, store, settings, clock, (b, a) => b.SetHoursPerDay(a, new(id), effective, hours), (b, a) => PersonLeaveResult(b, a, new(id)), ct)
            : Invalid("effective and hours are required.");

    private static IResult PersonLeaveResult(LeaveBook book, Access access, PersonId person) => book.LeaveOf(access, person) switch
    {
        Result<PersonLeave>.Accepted { Value: var leave } => Json(leave),
        Result<PersonLeave>.Rejected { Reason: var reason } => Rejected(reason),
        _ => Results.StatusCode(500),
    };

    // ---- Publishing and the developer sample ---------------------------------------------

    private static async Task<IResult> GetSnapshot(SqliteLeaveStore store, CancellationToken ct) => Json(await store.SnapshotAsync(ct));

    private static async Task<IResult> ListFacts(long? after, int? limit, SqliteLeaveStore store, CancellationToken ct) =>
        limit is < 1 or > 500
            ? Problem(400, "validation_failed", "limit must be between 1 and 500.")
            : Json(new { Items = (await store.FactsAfterAsync(after ?? 0, limit ?? 100, ct)).Select(f => new { f.Position, f.Type, f.Recorded, Data = JsonNode.Parse(f.Data) }) });

    private static async Task<IResult> PostAccrual(SqliteLeaveStore store, TimeProvider clock, CancellationToken ct)
    {
        await store.ChangeAsync(book => new Result<LeaveBook>.Accepted(book.PostAccrual(Today(clock))), ct);
        return Json(new { (await store.SnapshotAsync(ct)).Position });
    }

    /// <summary>Once fed by People or Organisation, the sample adds only opening balances and requests; <c>skipped</c> counts the sample people Leave doesn't know (S2-8).</summary>
    private static async Task<IResult> LoadSample(HttpContext http, SqliteLeaveStore store, LeaveSettings settings, TimeProvider clock, CancellationToken ct)
    {
        int? skipped = null;
        return await store.ChangeAsync(book => http.GetCaller() is Caller.Standalone || settings.AccessFor(book, http, Today(clock)).IsHrAdministrator
            ? LoadInto(book)
            : new Result<LeaveBook>.Rejected(Rejection.Forbidden), ct) switch
        {
            Result<LeaveBook>.Accepted => Json(new { (await store.SnapshotAsync(ct)).Position, Skipped = skipped }),
            Result<LeaveBook>.Rejected { Reason: var reason } => Rejected(reason),
            _ => Results.StatusCode(500),
        };

        // Null when unfed: the whole sample was loaded.
        Result<LeaveBook> LoadInto(LeaveBook book)
        {
            var result = book.WithSampleLeave(Today(clock), out var unknown);
            skipped = book.FedByPeople || book.FedByOrganisation ? unknown : null;
            return result;
        }
    }

    // ---- Mapping -------------------------------------------------------------------------

    /// <summary>Applies a change as the request's viewer, resolved inside the store's transaction, and maps the outcome.</summary>
    private static async Task<IResult> Apply(HttpContext http, SqliteLeaveStore store, LeaveSettings settings, TimeProvider clock,
        Func<LeaveBook, Access, Result<LeaveBook>> change, Func<LeaveBook, Access, IResult> accepted, CancellationToken ct)
    {
        var today = Today(clock);
        return await store.ChangeAsync(b => change(b, settings.AccessFor(b, http, today)), ct) switch
        {
            Result<LeaveBook>.Accepted { Value: var b } => accepted(b, settings.AccessFor(b, http, today)),
            Result<LeaveBook>.Rejected { Reason: var reason } => Rejected(reason),
            _ => Results.StatusCode(500),
        };
    }

    /// <summary>A refused request; a part day on a day off names the holiday on the requester's calendar.</summary>
    private static IResult RequestRejected(LeaveBook book, Access access, Rejection reason, DateOnly from) =>
        reason == Rejection.NotWorkingDay && access.Self is { } self && book.NotWorkedBecause(self, from) is { } why
            ? Problem(400, "not_working_day", $"{from.ToString("d MMM yyyy", System.Globalization.CultureInfo.InvariantCulture)} is {why}.")
            : Rejected(reason);

    private static IResult Rejected(Rejection reason) => reason switch
    {
        Rejection.Forbidden => Problem(403, "forbidden", "Forbidden."),
        Rejection.UnknownPerson or Rejection.UnknownRequest or Rejection.UnknownLeaveType => Problem(404, "not_found", "Record not found."),
        _ => Problem(Conflicts.Contains(reason) ? 409 : 400, SnakeCase(reason.ToString()), Messages.GetValueOrDefault(reason) ?? Describe(reason)),
    };

    private static IResult Json(object? value) => Results.Json(value, LeaveJson.Options);
    private static Task<IResult> Invalid(string message) => Task.FromResult(Problem(400, "validation_failed", message));

    internal static IResult Problem(int status, string code, string message) =>
        Results.Problem(statusCode: status, title: message, extensions: new Dictionary<string, object?> { ["code"] = code, ["errors"] = new[] { message } });

    private static DateOnly Today(TimeProvider clock) => DateOnly.FromDateTime(clock.GetLocalNow().DateTime);

    private static string SnakeCase(string name) => UpperLetter().Replace(name, m => (m.Index > 0 ? "_" : "") + m.Value.ToLowerInvariant());

    private static string Describe(Rejection reason)
    {
        var text = SnakeCase(reason.ToString()).Replace('_', ' ');
        return char.ToUpperInvariant(text[0]) + text[1..] + ".";
    }

    [GeneratedRegex("[A-Z]")]
    private static partial Regex UpperLetter();

    /// <summary>A JSON body with status 201 and a Location header.</summary>
    private sealed class CreatedJson(string location, IResult json) : IResult
    {
        public Task ExecuteAsync(HttpContext httpContext)
        {
            httpContext.Response.Headers.Location = location;
            return json.ExecuteAsync(httpContext);
        }
    }
}
