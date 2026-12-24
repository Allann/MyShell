using MyShell.Identity;
namespace MyShell.Organisation;

/// <summary>
/// The HTTP capabilities, declared fluently: <see cref="MapApi"/> chains one <c>Add…</c> extension per
/// resource, and each adds that resource's route group. Handlers are in <c>OrganisationHandlers.cs</c>.
/// Everyone signed in may read; every other request needs the right to change Organisation.
/// </summary>
internal static partial class OrganisationApi
{
    public static void MapApi(WebApplication app) => app.MapGroup("/api")
        .ChangesNeed(http => http.RequestServices.GetRequiredService<OrganisationSettings>().MayChangeAsync(http), "Only HR can change Organisation. Ask HR to make this change.")
        .AddMe()
        .AddUnits()
        .AddPositions()
        .AddLocations()
        .AddPlacements()
        .AddUnitLocations()
        .AddPeople()
        .AddCalendars()
        .AddPublishing()
        .AddSample();

    private static RouteGroupBuilder AddMe(this RouteGroupBuilder api)
    {
        api.MapGet("/me", WhoAmI).WithTags("Organisation").WithName("WhoAmI").WithSummary("Whether the viewer may change Organisation.").Produces(StatusCodes.Status200OK);
        return api;
    }

    private static RouteGroupBuilder AddUnits(this RouteGroupBuilder api)
    {
        var units = api.MapGroup("/units").WithTags("Units");
        units.MapGet("", ListUnits).WithName("ListUnits").WithSummary("Units as at a date (default today).").Produces(StatusCodes.Status200OK);
        units.MapGet("/{id:guid}", GetUnit).WithName("GetUnit").WithSummary("A unit's whole history.").Produces(StatusCodes.Status200OK).NotFound();
        units.MapPost("", CreateUnit).WithName("CreateUnit").WithSummary("Create a unit from a date.").Produces(StatusCodes.Status201Created).Rejections();
        units.MapPut("/{id:guid}", ChangeUnit).WithName("ChangeUnit").WithSummary("Change a unit from a date; changed fields carry forward.").Produces(StatusCodes.Status200OK).Rejections();
        units.MapPut("/{id:guid}/versions/{from}", CorrectUnit).WithName("CorrectUnit").WithSummary("Correct the version that starts on a date.").Produces(StatusCodes.Status200OK).Rejections();
        units.MapPost("/{id:guid}/close", CloseUnit).WithName("CloseUnit").WithSummary("Close a unit after its last day.").Produces(StatusCodes.Status200OK).Rejections();
        return api;
    }

    private static RouteGroupBuilder AddPositions(this RouteGroupBuilder api)
    {
        var positions = api.MapGroup("/positions").WithTags("Positions");
        positions.MapGet("", ListPositions).WithName("ListPositions").WithSummary("Positions as at a date (default today).").Produces(StatusCodes.Status200OK);
        positions.MapGet("/{id:guid}", GetPosition).WithName("GetPosition").WithSummary("A position's whole history.").Produces(StatusCodes.Status200OK).NotFound();
        positions.MapPost("", CreatePosition).WithName("CreatePosition").WithSummary("Create a position in a unit from a date.").Produces(StatusCodes.Status201Created).Rejections();
        positions.MapPut("/{id:guid}", ChangePosition).WithName("ChangePosition").WithSummary("Change a position from a date; changed fields carry forward.").Produces(StatusCodes.Status200OK).Rejections();
        positions.MapPut("/{id:guid}/versions/{from}", CorrectPosition).WithName("CorrectPosition").WithSummary("Correct the version that starts on a date.").Produces(StatusCodes.Status200OK).Rejections();
        positions.MapPost("/{id:guid}/close", ClosePosition).WithName("ClosePosition").WithSummary("Close a position after its last day.").Produces(StatusCodes.Status200OK).Rejections();
        return api;
    }

    private static RouteGroupBuilder AddLocations(this RouteGroupBuilder api)
    {
        var locations = api.MapGroup("/locations").WithTags("Locations");
        locations.MapGet("", ListLocations).WithName("ListLocations").WithSummary("Locations as at a date, with effective calendar and linked units.").Produces(StatusCodes.Status200OK);
        locations.MapGet("/{id:guid}", GetLocation).WithName("GetLocation").WithSummary("A location's whole history.").Produces(StatusCodes.Status200OK).NotFound();
        locations.MapPost("", CreateLocation).WithName("CreateLocation").WithSummary("Create a location from a date.").Produces(StatusCodes.Status201Created).Rejections();
        locations.MapPut("/{id:guid}", ChangeLocation).WithName("ChangeLocation").WithSummary("Change a location from a date; changed fields carry forward.").Produces(StatusCodes.Status200OK).Rejections();
        locations.MapPut("/{id:guid}/versions/{from}", CorrectLocation).WithName("CorrectLocation").WithSummary("Correct the version that starts on a date.").Produces(StatusCodes.Status200OK).Rejections();
        locations.MapPost("/{id:guid}/close", CloseLocation).WithName("CloseLocation").WithSummary("Close a location after its last day.").Produces(StatusCodes.Status200OK).Rejections();
        return api;
    }

    private static RouteGroupBuilder AddPlacements(this RouteGroupBuilder api)
    {
        var placements = api.MapGroup("/placements").WithTags("Placements");
        placements.MapGet("", ListPlacements).WithName("ListPlacements").WithSummary("Placements as at a date, with their start and end.").Produces(StatusCodes.Status200OK);
        placements.MapGet("/{id:guid}", GetPlacement).WithName("GetPlacement").WithSummary("A placement's whole history.").Produces(StatusCodes.Status200OK).NotFound();
        placements.MapPost("", StartPlacement).WithName("StartPlacement").WithSummary("Start a placement, optionally with an end date.").Produces(StatusCodes.Status201Created).Rejections();
        placements.MapPut("/{id:guid}", ChangePlacement).WithName("ChangePlacement").WithSummary("Change a placement from a date; changed fields carry forward.").Produces(StatusCodes.Status200OK).Rejections();
        placements.MapPut("/{id:guid}/versions/{from}", CorrectPlacement).WithName("CorrectPlacement").WithSummary("Correct the version that starts on a date.").Produces(StatusCodes.Status200OK).Rejections();
        placements.MapPost("/{id:guid}/end", EndPlacement).WithName("EndPlacement").WithSummary("End a placement after its last day.").Produces(StatusCodes.Status200OK).Rejections();
        return api;
    }

    private static RouteGroupBuilder AddUnitLocations(this RouteGroupBuilder api)
    {
        var links = api.MapGroup("/unit-locations").WithTags("Unit locations");
        links.MapGet("", ListLinks).WithName("ListUnitLocations").WithSummary("Unit–location links in force on a date.").Produces(StatusCodes.Status200OK);
        links.MapPost("", AddLink).WithName("AddUnitLocation").WithSummary("Declare that a unit operates at a location from a date.").Produces(StatusCodes.Status201Created).Rejections();
        links.MapPost("/end", EndLink).WithName("EndUnitLocation").WithSummary("End a unit–location link after its last day.").Produces(StatusCodes.Status200OK).Rejections();
        return api;
    }

    private static RouteGroupBuilder AddPeople(this RouteGroupBuilder api)
    {
        var people = api.MapGroup("/people").WithTags("People");
        people.MapGet("", ListPeople).WithName("ListPeople").WithSummary("Organisation's copy of People's published profiles.").Produces(StatusCodes.Status200OK);
        people.MapGet("/{id:guid}/reporting-line", GetReportingLine).WithName("GetReportingLine").WithSummary("A person's managing position, managers and the steps taken, as at a date.").Produces(StatusCodes.Status200OK).NotFound();
        return api;
    }

    private static RouteGroupBuilder AddCalendars(this RouteGroupBuilder api)
    {
        api.MapGet("/calendars", ListCalendars).WithTags("Calendars").WithName("ListCalendars").WithSummary("Organisation's copy of Calendar's published calendars.").Produces(StatusCodes.Status200OK);
        return api;
    }

    private static RouteGroupBuilder AddPublishing(this RouteGroupBuilder api)
    {
        var publishing = api.MapGroup("").WithTags("Publishing");
        publishing.MapGet("/snapshot", GetSnapshot).ForTheRuntimeOnly().WithName("GetSnapshot").WithSummary("The structure and the stream position to follow facts from.").Produces(StatusCodes.Status200OK);
        publishing.MapGet("/facts", ListFacts).ForTheRuntimeOnly().WithName("ListFacts").WithSummary("Published facts after a stream position.").Produces(StatusCodes.Status200OK).ProducesProblem(StatusCodes.Status400BadRequest);
        return api;
    }

    private static RouteGroupBuilder AddSample(this RouteGroupBuilder api)
    {
        api.MapPost("/sample", LoadSample).WithTags("Developer").WithName("LoadSampleOrganisation").WithSummary("Developer-only: load the sample organisation; a rerun adds nothing.").Produces(StatusCodes.Status200OK).Rejections();
        return api;
    }

    /// <summary>A change can be invalid (400), forbidden (403), refer to an unknown record (404) or conflict with the current state (409).</summary>
    private static RouteHandlerBuilder Rejections(this RouteHandlerBuilder route) => route
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .ProducesProblem(StatusCodes.Status404NotFound)
        .ProducesProblem(StatusCodes.Status409Conflict);

    private static RouteHandlerBuilder NotFound(this RouteHandlerBuilder route) => route.ProducesProblem(StatusCodes.Status404NotFound);
}
