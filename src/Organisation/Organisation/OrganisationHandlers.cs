using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using MyShell.OrganisationDomain;
using MyShell.OrganisationInfrastructure;

namespace MyShell.Organisation;

/// <summary>Route handlers: thin mappings from requests to the domain, and from results to JSON or ProblemDetails.</summary>
internal static partial class OrganisationApi
{
    private static readonly HashSet<Rejection> Conflicts =
    [
        Rejection.StaleRevision, Rejection.AlreadyLinked, Rejection.AlreadyCovered, Rejection.OpenChildUnits, Rejection.OpenPositions,
        Rejection.OpenUnitLinks, Rejection.OpenChildLocations, Rejection.OpenPlacements, Rejection.ReportedTo, Rejection.LinkInUse,
    ];

    // ---- Units ---------------------------------------------------------------------------

    private static async Task<IResult> ListUnits(DateOnly? asAt, IOrganisationStore store, TimeProvider clock, CancellationToken ct) =>
        Json((await store.ReadAsync(ct)).UnitsAsAt(asAt ?? Today(clock)));

    private static async Task<IResult> GetUnit(Guid id, IOrganisationStore store, CancellationToken ct) =>
        History((await store.ReadAsync(ct)).ToDocument().Units, u => u.Id.Value == id);

    private static Task<IResult> CreateUnit(UnitInput input, IOrganisationStore store, CancellationToken ct)
    {
        var id = UnitId.New();
        return Input.Unit(input) is { } details && input.EffectiveFrom is { } from
            ? Apply(store, s => s.CreateUnit(id, details, from), s => Created($"/api/units/{id}", UnitHistory(s, id)), null, ct)
            : Invalid("Code, name, type and effectiveFrom are required; designation and parent are optional.");
    }

    private static Task<IResult> ChangeUnit(Guid id, UnitInput input, IOrganisationStore store, CancellationToken ct) =>
        Input.Unit(input) is { } details && Input.Revision(input.Revision) is { } revision && input.EffectiveFrom is { } from
            ? Apply(store, s => s.ChangeUnit(new(id), revision, details, from), s => Json(UnitHistory(s, new(id))), Rejection.UnknownUnit, ct)
            : Invalid("Code, name, type, revision and effectiveFrom are required.");

    private static Task<IResult> CorrectUnit(Guid id, DateOnly from, UnitInput input, IOrganisationStore store, CancellationToken ct) =>
        Input.Unit(input) is { } details && Input.Revision(input.Revision) is { } revision
            ? Apply(store, s => s.CorrectUnit(new(id), revision, from, details), s => Json(UnitHistory(s, new(id))), Rejection.UnknownUnit, ct)
            : Invalid("Code, name, type and revision are required.");

    private static Task<IResult> CloseUnit(Guid id, CloseInput input, IOrganisationStore store, CancellationToken ct) =>
        Input.Revision(input.Revision) is { } revision && input.LastDay is { } lastDay
            ? Apply(store, s => s.CloseUnit(new(id), revision, lastDay), s => Json(UnitHistory(s, new(id))), Rejection.UnknownUnit, ct)
            : Invalid("Revision and lastDay are required.");

    private static EntityDocument<UnitId, UnitDetails> UnitHistory(Structure s, UnitId id) => s.ToDocument().Units.Single(u => u.Id == id);

    // ---- Positions -----------------------------------------------------------------------

    private static async Task<IResult> ListPositions(DateOnly? asAt, IOrganisationStore store, TimeProvider clock, CancellationToken ct) =>
        Json((await store.ReadAsync(ct)).PositionsAsAt(asAt ?? Today(clock)));

    private static async Task<IResult> GetPosition(Guid id, IOrganisationStore store, CancellationToken ct) =>
        History((await store.ReadAsync(ct)).ToDocument().Positions, p => p.Id.Value == id);

    private static Task<IResult> CreatePosition(PositionInput input, IOrganisationStore store, CancellationToken ct)
    {
        var id = PositionId.New();
        return Input.Position(input) is { } details && input.EffectiveFrom is { } from
            ? Apply(store, s => s.CreatePosition(id, details, from), s => Created($"/api/positions/{id}", PositionHistory(s, id)), null, ct)
            : Invalid("Code, title, a positive FTE, unit and effectiveFrom are required.");
    }

    private static Task<IResult> ChangePosition(Guid id, PositionInput input, IOrganisationStore store, CancellationToken ct) =>
        Input.Position(input) is { } details && Input.Revision(input.Revision) is { } revision && input.EffectiveFrom is { } from
            ? Apply(store, s => s.ChangePosition(new(id), revision, details, from), s => Json(PositionHistory(s, new(id))), Rejection.UnknownPosition, ct)
            : Invalid("Code, title, a positive FTE, unit, revision and effectiveFrom are required.");

    private static Task<IResult> CorrectPosition(Guid id, DateOnly from, PositionInput input, IOrganisationStore store, CancellationToken ct) =>
        Input.Position(input) is { } details && Input.Revision(input.Revision) is { } revision
            ? Apply(store, s => s.CorrectPosition(new(id), revision, from, details), s => Json(PositionHistory(s, new(id))), Rejection.UnknownPosition, ct)
            : Invalid("Code, title, a positive FTE, unit and revision are required.");

    private static Task<IResult> ClosePosition(Guid id, CloseInput input, IOrganisationStore store, CancellationToken ct) =>
        Input.Revision(input.Revision) is { } revision && input.LastDay is { } lastDay
            ? Apply(store, s => s.ClosePosition(new(id), revision, lastDay), s => Json(PositionHistory(s, new(id))), Rejection.UnknownPosition, ct)
            : Invalid("Revision and lastDay are required.");

    private static EntityDocument<PositionId, PositionDetails> PositionHistory(Structure s, PositionId id) => s.ToDocument().Positions.Single(p => p.Id == id);

    // ---- Locations -----------------------------------------------------------------------

    private static async Task<IResult> ListLocations(DateOnly? asAt, IOrganisationStore store, TimeProvider clock, CancellationToken ct)
    {
        var s = await store.ReadAsync(ct);
        var date = asAt ?? Today(clock);
        return Json(s.LocationsAsAt(date).Select(l => new
        {
            l.Id, l.Revision, l.Details, l.NeedsAttention,
            EffectiveCalendar = s.EffectiveCalendar(l.Id, date),
            Units = s.UnitsAt(l.Id, date),
        }));
    }

    private static async Task<IResult> GetLocation(Guid id, IOrganisationStore store, CancellationToken ct) =>
        History((await store.ReadAsync(ct)).ToDocument().Locations, l => l.Id.Value == id);

    private static Task<IResult> CreateLocation(LocationInput input, IOrganisationStore store, CancellationToken ct)
    {
        var id = LocationId.New();
        return Input.Location(input) is { } details && input.EffectiveFrom is { } from
            ? Apply(store, s => s.CreateLocation(id, details, from), s => Created($"/api/locations/{id}", LocationHistory(s, id)), null, ct)
            : Invalid("Code, name, type and effectiveFrom are required; a time zone must be a known zone id.");
    }

    private static Task<IResult> ChangeLocation(Guid id, LocationInput input, IOrganisationStore store, CancellationToken ct) =>
        Input.Location(input) is { } details && Input.Revision(input.Revision) is { } revision && input.EffectiveFrom is { } from
            ? Apply(store, s => s.ChangeLocation(new(id), revision, details, from), s => Json(LocationHistory(s, new(id))), Rejection.UnknownLocation, ct)
            : Invalid("Code, name, type, revision and effectiveFrom are required; a time zone must be a known zone id.");

    private static Task<IResult> CorrectLocation(Guid id, DateOnly from, LocationInput input, IOrganisationStore store, CancellationToken ct) =>
        Input.Location(input) is { } details && Input.Revision(input.Revision) is { } revision
            ? Apply(store, s => s.CorrectLocation(new(id), revision, from, details), s => Json(LocationHistory(s, new(id))), Rejection.UnknownLocation, ct)
            : Invalid("Code, name, type and revision are required; a time zone must be a known zone id.");

    private static Task<IResult> CloseLocation(Guid id, CloseInput input, IOrganisationStore store, CancellationToken ct) =>
        Input.Revision(input.Revision) is { } revision && input.LastDay is { } lastDay
            ? Apply(store, s => s.CloseLocation(new(id), revision, lastDay), s => Json(LocationHistory(s, new(id))), Rejection.UnknownLocation, ct)
            : Invalid("Revision and lastDay are required.");

    private static EntityDocument<LocationId, LocationDetails> LocationHistory(Structure s, LocationId id) => s.ToDocument().Locations.Single(l => l.Id == id);

    // ---- Placements ----------------------------------------------------------------------

    private static async Task<IResult> ListPlacements(DateOnly? asAt, IOrganisationStore store, TimeProvider clock, CancellationToken ct) =>
        Json((await store.ReadAsync(ct)).PlacementsAsAt(asAt ?? Today(clock)).Select(p => new
        {
            p.Id, p.Revision, p.Details, Start = p.Span.From, End = p.Span.To == DateOnly.MaxValue ? (DateOnly?)null : p.Span.To,
        }));

    private static async Task<IResult> GetPlacement(Guid id, IOrganisationStore store, CancellationToken ct) =>
        History((await store.ReadAsync(ct)).ToDocument().Placements, p => p.Id.Value == id);

    private static Task<IResult> StartPlacement(PlacementInput input, IOrganisationStore store, CancellationToken ct)
    {
        var id = PlacementId.New();
        return Input.Placement(input) is { } details && input.Start is { } start
            ? Apply(store, s => s.StartPlacement(id, details, start, input.End), s => Created($"/api/placements/{id}", PlacementHistory(s, id)), null, ct)
            : Invalid("Person, position, location, a positive FTE, type and start are required.");
    }

    private static Task<IResult> ChangePlacement(Guid id, PlacementInput input, IOrganisationStore store, CancellationToken ct) =>
        Input.Placement(input) is { } details && Input.Revision(input.Revision) is { } revision && input.EffectiveFrom is { } from
            ? Apply(store, s => s.ChangePlacement(new(id), revision, details, from), s => Json(PlacementHistory(s, new(id))), Rejection.UnknownPlacement, ct)
            : Invalid("Person, position, location, a positive FTE, type, revision and effectiveFrom are required.");

    private static Task<IResult> CorrectPlacement(Guid id, DateOnly from, PlacementInput input, IOrganisationStore store, CancellationToken ct) =>
        Input.Placement(input) is { } details && Input.Revision(input.Revision) is { } revision
            ? Apply(store, s => s.CorrectPlacement(new(id), revision, from, details), s => Json(PlacementHistory(s, new(id))), Rejection.UnknownPlacement, ct)
            : Invalid("Person, position, location, a positive FTE, type and revision are required.");

    private static Task<IResult> EndPlacement(Guid id, CloseInput input, IOrganisationStore store, CancellationToken ct) =>
        Input.Revision(input.Revision) is { } revision && input.LastDay is { } lastDay
            ? Apply(store, s => s.EndPlacement(new(id), revision, lastDay), s => Json(PlacementHistory(s, new(id))), Rejection.UnknownPlacement, ct)
            : Invalid("Revision and lastDay are required.");

    private static EntityDocument<PlacementId, PlacementDetails> PlacementHistory(Structure s, PlacementId id) => s.ToDocument().Placements.Single(p => p.Id == id);

    // ---- Unit–location links -------------------------------------------------------------

    private static async Task<IResult> ListLinks(DateOnly? asAt, IOrganisationStore store, TimeProvider clock, CancellationToken ct)
    {
        var date = asAt ?? Today(clock);
        return Json((await store.ReadAsync(ct)).ToDocument().Links.Where(l => l.From <= date && date <= l.To)
            .Select(l => new { l.Unit, l.Location, l.From, To = l.To == DateOnly.MaxValue ? (DateOnly?)null : l.To }));
    }

    private static Task<IResult> AddLink(LinkInput input, IOrganisationStore store, CancellationToken ct) =>
        input is { Unit: { } unit, Location: { } location, From: { } from }
            ? Apply(store, s => s.LinkUnitLocation(new(unit), new(location), from), _ => Results.Created("/api/unit-locations", input), null, ct)
            : Invalid("Unit, location and from are required.");

    private static Task<IResult> EndLink(LinkInput input, IOrganisationStore store, CancellationToken ct) =>
        input is { Unit: { } unit, Location: { } location, LastDay: { } lastDay }
            ? Apply(store, s => s.UnlinkUnitLocation(new(unit), new(location), lastDay), _ => Results.Ok(input), null, ct)
            : Invalid("Unit, location and lastDay are required.");

    // ---- People, calendars and reporting lines -------------------------------------------

    private static async Task<IResult> ListPeople(IOrganisationStore store, CancellationToken ct) =>
        Json((await store.ReadAsync(ct)).ToDocument().People
            .OrderBy(p => p.Name.Value, StringComparer.CurrentCultureIgnoreCase).Select(p => new { p.Id, Name = Shown(p.Name, p.Standing), p.Start, p.End, p.Standing }));

    /// <summary>A person's name as Organisation shows it: marked when People deleted them or no longer knows them (S2-4, S2-5).</summary>
    private static string Shown(Name name, PersonStanding standing) => standing switch
    {
        PersonStanding.Deleted => name.Value + " (deleted)",
        PersonStanding.UnknownToPeople => name.Value + " (unknown to People)",
        _ => name.Value,
    };

    private static async Task<IResult> ListCalendars(IOrganisationStore store, CancellationToken ct) =>
        Json((await store.ReadAsync(ct)).ToDocument().Calendars
            .OrderBy(c => c.Name.Value, StringComparer.CurrentCultureIgnoreCase).Select(c => new { c.Id, c.Name, c.IsActive, c.IsRetired }));

    private static async Task<IResult> GetReportingLine(Guid id, DateOnly? asAt, IOrganisationStore store, TimeProvider clock, CancellationToken ct)
    {
        var s = await store.ReadAsync(ct);
        var date = asAt ?? Today(clock);
        var person = new PersonId(id);
        if (s.Person(person) is not { } known) return Problem(404, "not_found", "Person not found.");
        var positions = s.PositionsAsAt(date).ToDictionary(p => p.Id);
        object? Describe(PositionId? position) => position is { } p && positions.TryGetValue(p, out var view) ? new { view.Id, view.Details.Code, view.Details.Title } : null;
        var line = s.ManagerOf(person, date);
        return Json(new
        {
            Person = new { Id = person, Name = Shown(known.Name, known.Standing) },
            AsAt = date,
            Position = Describe(line?.Position),
            ManagingPosition = Describe(line?.ManagingPosition),
            Managers = (line?.Managers ?? []).Select(m => new { Id = m, Name = s.Person(m) is { } manager ? Shown(manager.Name, manager.Standing) : null }),
            Steps = (line?.Steps ?? []).Select(step => new { Position = Describe(step.Position), step.Reason, step.Vacant }),
        });
    }

    private static async Task<IResult> WhoAmI(HttpContext http, OrganisationSettings settings) => Json(new { CanChange = await settings.MayChangeAsync(http) });

    // ---- Publishing and the developer sample ---------------------------------------------

    private static async Task<IResult> GetSnapshot(IOrganisationStore store, CancellationToken ct) => Json(await store.SnapshotAsync(ct));

    private static async Task<IResult> ListFacts(long? after, int? limit, IOrganisationStore store, CancellationToken ct) =>
        limit is < 1 or > 500
            ? Problem(400, "validation_failed", "limit must be between 1 and 500.")
            : Json((await store.FactsAfterAsync(after ?? 0, limit ?? 100, ct)).Select(f => new { f.Position, f.Type, f.Effective, f.Recorded, Data = JsonNode.Parse(f.Data) }));

    /// <summary>Once fed by People, the sample places only people People knows; <c>skipped</c> counts the placements it left out (S2-6).</summary>
    private static Task<IResult> LoadSample(IOrganisationStore store, TimeProvider clock, CancellationToken ct)
    {
        var skipped = 0;
        return Apply(store, s => s.WithSampleOrganisation(Today(clock), out skipped),
            s => Json(new { Units = s.UnitsAsAt(Today(clock)).Count, People = s.ToDocument().People.Count, Skipped = skipped }), null, ct);
    }

    // ---- Mapping -------------------------------------------------------------------------

    private static async Task<IResult> Apply(IOrganisationStore store, Func<Structure, Result<Structure>> change, Func<Structure, IResult> accepted, Rejection? notFound, CancellationToken ct) =>
        await store.ChangeAsync(change, ct) switch
        {
            Result<Structure>.Accepted ok => accepted(ok.Value),
            Result<Structure>.Rejected { Reason: var reason } when reason == notFound => Problem(404, "not_found", "Record not found."),
            Result<Structure>.Rejected { Reason: var reason } => Problem(Conflicts.Contains(reason) ? 409 : 400, SnakeCase(reason.ToString()), Describe(reason)),
            _ => Results.StatusCode(500),
        };

    private static IResult History<T>(IEnumerable<T> documents, Func<T, bool> match) =>
        documents.FirstOrDefault(match) is { } document ? Json(document) : Problem(404, "not_found", "Record not found.");

    private static IResult Json(object? value) => Results.Json(value, OrganisationJson.Options);
    private static IResult Created(string location, object value) => new CreatedJson(location, Results.Json(value, OrganisationJson.Options, statusCode: 201));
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
