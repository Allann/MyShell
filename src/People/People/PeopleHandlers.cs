using MyShell.Identity;
using MyShell.WidgetContracts;
using System.Globalization;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using MyShell.PeopleDomain;
using MyShell.PeopleInfrastructure;

namespace MyShell.People;

/// <summary>
/// Installation settings: the installing administrator's login subject, who has HR rights in bootstrap mode and is the
/// viewer when People runs standalone and a request names nobody, and the employee number format.
/// </summary>
public sealed record PeopleSettings(LoginSubject? Administrator, EmployeeNumbering? Numbering)
{
    public static PeopleSettings From(IConfiguration configuration)
    {
        var prefix = configuration["PEOPLE_EMPLOYEE_NUMBER_PREFIX"];
        var digits = int.TryParse(configuration["PEOPLE_EMPLOYEE_NUMBER_DIGITS"], CultureInfo.InvariantCulture, out var d) && d is >= 1 and <= 12 ? d : (int?)null;
        var numbering = prefix is null && digits is null ? null : new EmployeeNumbering(prefix ?? EmployeeNumbering.Default.Prefix, digits ?? EmployeeNumbering.Default.Digits);
        return new(LoginSubject.Parse(configuration[IdentityHeaders.AdministratorVariable] ?? configuration["PEOPLE_ADMINISTRATOR_SUBJECT"]), numbering);
    }

    /// <summary>The viewer: whoever the runtime says is signed in. Standalone, it is whoever the request claims, or the administrator.</summary>
    public LoginSubject? Viewer(HttpContext http) => http.GetCaller() switch
    {
        Caller.User user => LoginSubject.Parse(user.Subject),
        Caller.Standalone { ClaimedSubject: { } claimed } => LoginSubject.Parse(claimed),
        Caller.Standalone => Administrator,
        _ => null,
    };

    public Access AccessFor(PeopleDirectory directory, HttpContext http, DateOnly today) =>
        directory.AccessFor(Viewer(http), Administrator, today) with { IsLocalOwner = http.GetCaller() is Caller.User { IsLocalOwner: true } };
}

/// <summary>Route handlers: thin mappings from requests to the domain, and from results to JSON or ProblemDetails.</summary>
internal static partial class PeopleApi
{
    private static readonly HashSet<Rejection> Conflicts = [Rejection.StaleRevision, Rejection.RequestNotPending, Rejection.Deleted];

    // ---- People --------------------------------------------------------------------------

    private static async Task<IResult> SearchPeople(string? text, string? status, int? page, int? size, HttpContext http, IPeopleStore store, PeopleSettings settings, TimeProvider clock, CancellationToken ct)
    {
        if (!Input.TryStatus(status, out var wanted)) return Problem(400, "validation_failed", "status must be pending, active or departed.");
        if (page is < 1 || size is < 1 or > 200) return Problem(400, "validation_failed", "page must be at least 1 and size between 1 and 200.");
        var directory = await store.ReadAsync(ct);
        return Json(directory.Search(settings.AccessFor(directory, http, Today(clock)), text, wanted, page ?? 1, size ?? PeopleDirectory.DefaultPageSize));
    }

    private static async Task<IResult> GetPerson(Guid id, HttpContext http, IPeopleStore store, PeopleSettings settings, TimeProvider clock, CancellationToken ct)
    {
        var directory = await store.ReadAsync(ct);
        return directory.Profile(settings.AccessFor(directory, http, Today(clock)), new(id)) is { } view ? Json(view) : NotFoundProblem();
    }

    private static async Task<IResult> ResolvePerson(Guid id, IPeopleStore store, CancellationToken ct) =>
        (await store.ReadAsync(ct)).Resolve(new(id)) is { } reference ? Json(reference) : NotFoundProblem();

    private static Task<IResult> CreatePerson(PersonInput input, HttpContext http, IPeopleStore store, PeopleSettings settings, TimeProvider clock, CancellationToken ct)
    {
        var id = PersonId.New();
        return Input.NewPerson(input) is { } person
            ? Apply(http, store, settings, clock, (d, a) => d.CreatePerson(a, id, person.Details, person.Type, person.Start), (d, a) => Created($"/api/people/{id}", d.Profile(a, id)!), ct)
            : Invalid("Legal given names, family name, employmentType (employee or contractor) and start are required; other fields must be valid when given.");
    }

    private static Task<IResult> ChangePerson(Guid id, PersonInput input, HttpContext http, IPeopleStore store, PeopleSettings settings, TimeProvider clock, CancellationToken ct) =>
        Input.Person(input) is { } details && Input.Revision(input.Revision) is { } revision
            ? Apply(http, store, settings, clock, (d, a) => d.ChangePerson(a, new(id), revision, details), Profile(id), ct)
            : Invalid("Legal given names, family name and revision are required; other fields must be valid when given.");

    private static Task<IResult> ChangePeriod(Guid id, string start, PeriodInput input, HttpContext http, IPeopleStore store, PeopleSettings settings, TimeProvider clock, CancellationToken ct) =>
        DateOnly.TryParseExact(start, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var periodStart)
            && Input.Revision(input.Revision) is { } revision && Input.Type(input.EmploymentType) is { } type && input.Start is { } newStart
            ? Apply(http, store, settings, clock, (d, a) => d.ChangePeriod(a, new(id), revision, periodStart, type, newStart, input.End), Profile(id), ct)
            : Invalid("The period's start date in the path, revision, employmentType and start are required; end is optional.");

    private static Task<IResult> Rehire(Guid id, PeriodInput input, HttpContext http, IPeopleStore store, PeopleSettings settings, TimeProvider clock, CancellationToken ct) =>
        Input.Revision(input.Revision) is { } revision && Input.Type(input.EmploymentType) is { } type && input.Start is { } start
            ? Apply(http, store, settings, clock, (d, a) => d.Rehire(a, new(id), revision, type, start), Profile(id), ct)
            : Invalid("Revision, employmentType and start are required.");

    private static Task<IResult> ChangeEmployeeNumber(Guid id, NumberInput input, HttpContext http, IPeopleStore store, PeopleSettings settings, TimeProvider clock, CancellationToken ct) =>
        Input.Revision(input.Revision) is { } revision && EmployeeNumber.Parse(input.EmployeeNumber) is { } number
            ? Apply(http, store, settings, clock, (d, a) => d.ChangeEmployeeNumber(a, new(id), revision, number), Profile(id), ct)
            : Invalid("Revision and an employee number of at most 20 characters without spaces are required.");

    private static Task<IResult> LinkLogin(Guid id, LoginInput input, HttpContext http, IPeopleStore store, PeopleSettings settings, TimeProvider clock, CancellationToken ct) =>
        Input.Revision(input.Revision) is { } revision
            ? Apply(http, store, settings, clock, (d, a) => d.LinkLogin(a, new(id), revision, LoginSubject.Parse(input.LoginSubject)), Profile(id), ct)
            : Invalid("Revision is required; a blank login subject removes the link.");

    private static Task<IResult> DeletePerson(Guid id, RevisionInput input, HttpContext http, IPeopleStore store, PeopleSettings settings, TimeProvider clock, CancellationToken ct) =>
        Input.Revision(input.Revision) is { } revision
            ? Apply(http, store, settings, clock, (d, a) => d.Delete(a, new(id), revision), Profile(id), ct)
            : Invalid("Revision is required.");

    private static Func<PeopleDirectory, Access, IResult> Profile(Guid id) => (d, a) => Json(d.Profile(a, new(id)));

    private static async Task<IResult> WhoAmI(HttpContext http, IPeopleStore store, PeopleSettings settings, TimeProvider clock, CancellationToken ct)
    {
        var directory = await RecordSignInAsync(http, store, clock, ct);
        var access = settings.AccessFor(directory, http, Today(clock));
        return Json(new { access.Subject, (http.GetCaller() as Caller.User)?.Username, Person = directory.WhoAmI(access), HrRights = access.HasHrRights, access.IsHr, Bootstrap = access.IsBootstrapAdministrator, LocalOwner = access.IsLocalOwner });
    }

    /// <summary>
    /// Remembers who signed in, so HR can link them (AC-17). The owner of a personal PC needs no link, the runtime is nobody,
    /// and standalone nobody signs in. Writes only when there is something new.
    /// </summary>
    private static async Task<PeopleDirectory> RecordSignInAsync(HttpContext http, IPeopleStore store, TimeProvider clock, CancellationToken ct)
    {
        var directory = await store.ReadAsync(ct);
        if (http.GetCaller() is not Caller.User { IsLocalOwner: false } user || LoginSubject.Parse(user.Subject) is not { } subject) return directory;
        PeopleDirectory Record(PeopleDirectory current) => current.SignedIn(subject, user.Username, user.Email, clock.GetUtcNow());
        if (ReferenceEquals(Record(directory), directory)) return directory;
        return await store.ChangeAsync(d => new Result<PeopleDirectory>.Accepted(Record(d)), ct) is Result<PeopleDirectory>.Accepted { Value: var recorded } ? recorded : directory;
    }

    private static async Task<IResult> ListUnlinkedLogins(HttpContext http, IPeopleStore store, PeopleSettings settings, TimeProvider clock, CancellationToken ct)
    {
        var directory = await store.ReadAsync(ct);
        var access = settings.AccessFor(directory, http, Today(clock));
        return access.HasHrRights ? Json(new { Items = directory.UnlinkedLogins(access) }) : Rejected(Rejection.Forbidden);
    }

    // ---- Requests ------------------------------------------------------------------------

    private static async Task<IResult> ListRequests(HttpContext http, IPeopleStore store, PeopleSettings settings, TimeProvider clock, CancellationToken ct)
    {
        var directory = await store.ReadAsync(ct);
        var requests = directory.Requests(settings.AccessFor(directory, http, Today(clock)));
        return Json(new { Items = requests, Requesters = requests.Select(r => r.Requester).Distinct().ToDictionary(r => r.Value, r => directory.NameOf(r) ?? r.Value) });
    }

    private static Task<IResult> SubmitRequest(PersonInput input, HttpContext http, IPeopleStore store, PeopleSettings settings, TimeProvider clock, CancellationToken ct)
    {
        var id = RequestId.New();
        return Input.NewPerson(input) is { } request
            ? Apply(http, store, settings, clock, (d, a) => d.SubmitRequest(a, id, request, clock.GetUtcNow()), (d, a) => Created($"/api/requests/{id}", RequestOf(d, a, id)), ct)
            : Invalid("Legal given names, family name, employmentType and start are required; other fields must be valid when given.");
    }

    private static async Task<IResult> ListDuplicates(Guid id, HttpContext http, IPeopleStore store, PeopleSettings settings, TimeProvider clock, CancellationToken ct)
    {
        var directory = await store.ReadAsync(ct);
        var access = settings.AccessFor(directory, http, Today(clock));
        if (!access.HasHrRights) return Problem(403, "forbidden", "Forbidden.");
        return directory.Requests(access).FirstOrDefault(r => r.Id.Value == id) is { } request
            ? Json(new { Items = directory.LikelyDuplicates(access, request.Submitted.Details) })
            : NotFoundProblem();
    }

    private static Task<IResult> ApproveRequest(Guid id, ApproveInput input, HttpContext http, IPeopleStore store, PeopleSettings settings, TimeProvider clock, CancellationToken ct)
    {
        NewPerson? corrected = null;
        if (input.Corrected is { } values && (corrected = Input.NewPerson(values)) is null) return Invalid("Corrected values must be a valid request.");
        var request = new RequestId(id);
        return input.As switch
        {
            "new" => ApplyRequest(http, store, settings, clock, request, (d, a) => d.ApproveAsNewPerson(a, request, PersonId.New(), corrected), ct),
            "rehire" when input.Person is { } person && Input.Revision(input.Revision) is { } revision =>
                ApplyRequest(http, store, settings, clock, request, (d, a) => d.ApproveAsRehire(a, request, new(person), revision, corrected), ct),
            _ => Invalid("as must be \"new\", or \"rehire\" with the person and their revision."),
        };
    }

    private static Task<IResult> DeclineRequest(Guid id, DeclineInput input, HttpContext http, IPeopleStore store, PeopleSettings settings, TimeProvider clock, CancellationToken ct) =>
        input.Reason is { } reason && !string.IsNullOrWhiteSpace(reason) && reason.Trim().Length <= 500
            ? ApplyRequest(http, store, settings, clock, new(id), (d, a) => d.DeclineRequest(a, new(id), reason), ct)
            : Invalid("A reason of at most 500 characters is required.");

    private static Task<IResult> WithdrawRequest(Guid id, HttpContext http, IPeopleStore store, PeopleSettings settings, TimeProvider clock, CancellationToken ct) =>
        ApplyRequest(http, store, settings, clock, new(id), (d, a) => d.WithdrawRequest(a, new(id)), ct);

    private static Task<IResult> ApplyRequest(HttpContext http, IPeopleStore store, PeopleSettings settings, TimeProvider clock, RequestId id,
        Func<PeopleDirectory, Access, Result<PeopleDirectory>> change, CancellationToken ct) =>
        Apply(http, store, settings, clock, change, (d, a) => Json(RequestOf(d, a, id)), ct);

    private static RequestView? RequestOf(PeopleDirectory directory, Access access, RequestId id) => directory.Requests(access).FirstOrDefault(r => r.Id == id);

    // ---- Publishing and the developer sample ---------------------------------------------

    private static async Task<IResult> GetSnapshot(int? page, int? size, IPeopleStore store, CancellationToken ct) =>
        page is < 1 || size is < 1 or > 500
            ? Problem(400, "validation_failed", "page must be at least 1 and size between 1 and 500.")
            : Json(await store.SnapshotAsync(page ?? 1, size ?? 100, ct));

    private static async Task<IResult> ListFacts(long? after, int? limit, IPeopleStore store, CancellationToken ct) =>
        limit is < 1 or > 500
            ? Problem(400, "validation_failed", "limit must be between 1 and 500.")
            : Json(new { Items = (await store.FactsAfterAsync(after ?? 0, limit ?? 100, ct)).Select(f => new { f.Position, f.Type, f.Recorded, Data = JsonNode.Parse(f.Data) }) });

    private static async Task<IResult> LoadSample(HttpContext http, IPeopleStore store, PeopleSettings settings, TimeProvider clock, CancellationToken ct) =>
        await store.ChangeAsync(d => http.GetCaller() is Caller.Standalone || settings.AccessFor(d, http, Today(clock)).HasHrRights
            ? Numbered(d, settings).WithSamplePeople(Today(clock))
            : new Result<PeopleDirectory>.Rejected(Rejection.Forbidden), ct) switch
        {
            Result<PeopleDirectory>.Accepted { Value: var d } => Json(new { People = d.ToDocument().People.Count, Facts = (await store.SnapshotAsync(1, 1, ct)).Position }),
            Result<PeopleDirectory>.Rejected { Reason: var reason } => Rejected(reason),
            _ => Results.StatusCode(500),
        };

    // ---- Mapping -------------------------------------------------------------------------

    /// <summary>Applies a change as the request's viewer, resolved inside the store's transaction, and maps the outcome.</summary>
    private static async Task<IResult> Apply(HttpContext http, IPeopleStore store, PeopleSettings settings, TimeProvider clock,
        Func<PeopleDirectory, Access, Result<PeopleDirectory>> change, Func<PeopleDirectory, Access, IResult> accepted, CancellationToken ct)
    {
        var today = Today(clock);
        return await store.ChangeAsync(d => change(Numbered(d, settings), settings.AccessFor(d, http, today)), ct) switch
        {
            Result<PeopleDirectory>.Accepted { Value: var d } => accepted(d, settings.AccessFor(d, http, today)),
            Result<PeopleDirectory>.Rejected { Reason: var reason } => Rejected(reason),
            _ => Results.StatusCode(500),
        };
    }

    private static PeopleDirectory Numbered(PeopleDirectory directory, PeopleSettings settings) =>
        settings.Numbering is { } numbering ? directory.WithNumbering(numbering) : directory;

    private static IResult Rejected(Rejection reason) => reason switch
    {
        Rejection.Forbidden => Problem(403, "forbidden", "Forbidden."),
        Rejection.UnknownPerson or Rejection.UnknownRequest => NotFoundProblem(),
        _ => Problem(Conflicts.Contains(reason) ? 409 : 400, SnakeCase(reason.ToString()), Describe(reason)),
    };

    private static IResult Json(object? value) => Results.Json(value, PeopleJson.Options);
    private static IResult Created(string location, object? value) => new CreatedJson(location, Results.Json(value, PeopleJson.Options, statusCode: 201));
    private static Task<IResult> Invalid(string message) => Task.FromResult(Problem(400, "validation_failed", message));
    private static IResult NotFoundProblem() => Problem(404, "not_found", "Record not found.");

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
