using MyShell.Identity;
namespace MyShell.Leave;

/// <summary>
/// The HTTP capabilities, declared fluently: <see cref="MapApi"/> chains one <c>Add…</c> extension per resource, and each adds
/// that resource's route group. Handlers are in <c>LeaveHandlers.cs</c>. Every request acts as the signed-in
/// person the runtime names (see <see cref="LeaveSettings.Viewer"/>).
/// </summary>
internal static partial class LeaveApi
{
    public static void MapApi(WebApplication app) => app.MapGroup("/api")
        .AddMyLeave()
        .AddRequests()
        .AddTeam()
        .AddAdministration()
        .AddPublishing()
        .AddDeveloper();

    private static RouteGroupBuilder AddMyLeave(this RouteGroupBuilder api)
    {
        api.MapGet("/me", WhoAmI).WithTags("My leave").WithName("WhoAmI").WithSummary("The viewer's login, their person when linked, and whether they are an HR administrator.").Produces(StatusCodes.Status200OK);
        api.MapGet("/my-leave", GetMyLeave).WithTags("My leave").WithName("GetMyLeave").WithSummary("The viewer's balances, projected balances, ledger and requests, or a message when their login is not linked.").Produces(StatusCodes.Status200OK);
        return api;
    }

    private static RouteGroupBuilder AddRequests(this RouteGroupBuilder api)
    {
        var requests = api.MapGroup("/requests").WithTags("Requests");
        requests.MapPost("/preview", PreviewRequest).WithName("PreviewRequest").WithSummary("The deduction and projected balance a request would have, without submitting it.").Produces(StatusCodes.Status200OK).Rejections();
        requests.MapPost("", SubmitRequest).WithName("SubmitRequest").WithSummary("The viewer requests leave: whole working days, or hours on one working day.").Produces(StatusCodes.Status201Created).Rejections();
        requests.MapPost("/{id:guid}/approve", ApproveRequest).WithName("ApproveRequest").WithSummary("An approver approves a pending request; its deduction is posted.").Produces(StatusCodes.Status200OK).Rejections();
        requests.MapPost("/{id:guid}/decline", DeclineRequest).WithName("DeclineRequest").WithSummary("An approver declines a pending request, with a reason.").Produces(StatusCodes.Status200OK).Rejections();
        requests.MapPost("/{id:guid}/cancel", CancelRequest).WithName("CancelRequest").WithSummary("The requester, or an HR administrator, cancels a request; approved leave is reversed.").Produces(StatusCodes.Status200OK).Rejections();
        api.MapGet("/approvals", ListApprovals).WithTags("Requests").WithName("ListApprovals").WithSummary("Pending requests the viewer may approve.").Produces(StatusCodes.Status200OK);
        return api;
    }

    private static RouteGroupBuilder AddTeam(this RouteGroupBuilder api)
    {
        api.MapGet("/units", ListUnits).WithTags("Who's away").WithName("ListUnits").WithSummary("Organisation units, by name.").Produces(StatusCodes.Status200OK);
        api.MapGet("/whos-away", WhosAway).WithTags("Who's away").WithName("WhosAway").WithSummary("Approved and pending leave in a unit between two dates.").Produces(StatusCodes.Status200OK).ProducesProblem(StatusCodes.Status400BadRequest);
        api.MapGet("/leave-types", ListLeaveTypes).WithTags("Administration").WithName("ListLeaveTypes").WithSummary("The leave types and their settings.").Produces(StatusCodes.Status200OK);
        return api;
    }

    private static RouteGroupBuilder AddAdministration(this RouteGroupBuilder api)
    {
        api.MapPut("/leave-types/{code}", ChangeLeaveType).WithTags("Administration").WithName("ChangeLeaveType").WithSummary("An HR administrator changes a leave type, given its revision.").Produces(StatusCodes.Status200OK).Rejections();
        var people = api.MapGroup("/people").WithTags("Administration");
        people.MapGet("", ListPeople).WithName("ListPeople").WithSummary("For HR administrators: everyone Leave knows.").Produces(StatusCodes.Status200OK).Rejections();
        people.MapGet("/{id:guid}/leave", GetPersonLeave).WithName("GetPersonLeave").WithSummary("A person's leave, for HR administrators.").Produces(StatusCodes.Status200OK).Rejections();
        people.MapPost("/{id:guid}/opening-balances", RecordOpeningBalance).WithName("RecordOpeningBalance").WithSummary("An HR administrator records a person's balance on the day Leave started counting for them, once per type.").Produces(StatusCodes.Status200OK).Rejections();
        people.MapPost("/{id:guid}/adjustments", AdjustBalance).WithName("AdjustBalance").WithSummary("An HR administrator adds or removes hours, with a reason.").Produces(StatusCodes.Status200OK).Rejections();
        people.MapPut("/{id:guid}/hours-per-day", SetHoursPerDay).WithName("SetHoursPerDay").WithSummary("An HR administrator sets a person's hours per working day from a date.").Produces(StatusCodes.Status200OK).Rejections();
        return api;
    }

    private static RouteGroupBuilder AddPublishing(this RouteGroupBuilder api)
    {
        var publishing = api.MapGroup("").WithTags("Publishing");
        publishing.MapGet("/snapshot", GetSnapshot).ForTheRuntimeOnly().WithName("GetSnapshot").WithSummary("Every published request and balance, and the stream position to follow facts from.").Produces(StatusCodes.Status200OK);
        publishing.MapGet("/facts", ListFacts).ForTheRuntimeOnly().WithName("ListFacts").WithSummary("Published facts after a stream position.").Produces(StatusCodes.Status200OK).ProducesProblem(StatusCodes.Status400BadRequest);
        publishing.MapPost("/accrual", PostAccrual).WithName("PostAccrual").WithSummary("Posts accrual for months that have ended; posting again adds nothing.").Produces(StatusCodes.Status200OK);
        return api;
    }

    private static RouteGroupBuilder AddDeveloper(this RouteGroupBuilder api)
    {
        api.MapPost("/sample", LoadSample).WithTags("Developer").WithName("LoadSampleLeave").WithSummary("Developer-only: load the sample leave; a rerun adds nothing.").Produces(StatusCodes.Status200OK).Rejections();
        return api;
    }

    /// <summary>A change can be invalid (400), forbidden (403), refer to an unknown record (404) or conflict with the current state (409).</summary>
    private static RouteHandlerBuilder Rejections(this RouteHandlerBuilder route) => route
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .ProducesProblem(StatusCodes.Status404NotFound)
        .ProducesProblem(StatusCodes.Status409Conflict);
}
