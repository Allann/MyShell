using MyShell.Identity;
namespace MyShell.People;

/// <summary>
/// The HTTP capabilities, declared fluently: <see cref="MapApi"/> chains one <c>Add…</c> extension per
/// resource, and each adds that resource's route group. Handlers are in <c>PeopleHandlers.cs</c>.
/// Every request acts as the signed-in person the runtime names (see <see cref="PeopleSettings.Viewer"/>).
/// </summary>
internal static partial class PeopleApi
{
    public static void MapApi(WebApplication app) => app.MapGroup("/api")
        .AddPeople()
        .AddMe()
        .AddLogins()
        .AddRequests()
        .AddPublishing()
        .AddSample();

    private static RouteGroupBuilder AddPeople(this RouteGroupBuilder api)
    {
        var people = api.MapGroup("/people").WithTags("People");
        people.MapGet("", SearchPeople).WithName("SearchPeople").WithSummary("Search people by text and status, paged; each shown as the viewer may see them.").Produces(StatusCodes.Status200OK).ProducesProblem(StatusCodes.Status400BadRequest);
        people.MapGet("/{id:guid}", GetPerson).WithName("GetPerson").WithSummary("A person as the viewer may see them.").Produces(StatusCodes.Status200OK).NotFound();
        people.MapGet("/{id:guid}/name", ResolvePerson).WithName("ResolvePerson").WithSummary("The name a reference to a person shows, deleted people included.").Produces(StatusCodes.Status200OK).NotFound();
        people.MapPost("", CreatePerson).WithName("CreatePerson").WithSummary("HR creates a person with a first employment period.").Produces(StatusCodes.Status201Created).Rejections();
        people.MapPut("/{id:guid}", ChangePerson).WithName("ChangePerson").WithSummary("HR changes a person's record.").Produces(StatusCodes.Status200OK).Rejections();
        people.MapPut("/{id:guid}/periods/{start}", ChangePeriod).WithName("ChangePeriod").WithSummary("HR corrects an employment period, or records or removes its end date.").Produces(StatusCodes.Status200OK).Rejections();
        people.MapPost("/{id:guid}/rehire", Rehire).WithName("Rehire").WithSummary("HR re-hires a person whose latest period has ended.").Produces(StatusCodes.Status200OK).Rejections();
        people.MapPut("/{id:guid}/employee-number", ChangeEmployeeNumber).WithName("ChangeEmployeeNumber").WithSummary("HR changes a person's employee number.").Produces(StatusCodes.Status200OK).Rejections();
        people.MapPut("/{id:guid}/login", LinkLogin).WithName("LinkLogin").WithSummary("HR links a person to a login subject, or removes the link.").Produces(StatusCodes.Status200OK).Rejections();
        people.MapPost("/{id:guid}/delete", DeletePerson).WithName("DeletePerson").WithSummary("HR soft-deletes a person entered in error.").Produces(StatusCodes.Status200OK).Rejections();
        return api;
    }

    private static RouteGroupBuilder AddMe(this RouteGroupBuilder api)
    {
        api.MapGet("/me", WhoAmI).WithTags("People").WithName("WhoAmI").WithSummary("The viewer's own person, or none when their login is not linked, and their HR rights.").Produces(StatusCodes.Status200OK);
        return api;
    }

    private static RouteGroupBuilder AddLogins(this RouteGroupBuilder api)
    {
        api.MapGet("/logins", ListUnlinkedLogins).WithTags("People").WithName("ListUnlinkedLogins").WithSummary("For HR: who has signed in without being linked to a person, and who they may be.").Produces(StatusCodes.Status200OK).ProducesProblem(StatusCodes.Status403Forbidden);
        return api;
    }

    private static RouteGroupBuilder AddRequests(this RouteGroupBuilder api)
    {
        var requests = api.MapGroup("/requests").WithTags("Requests");
        requests.MapGet("", ListRequests).WithName("ListRequests").WithSummary("HR's queue, or the viewer's own requests.").Produces(StatusCodes.Status200OK);
        requests.MapPost("", SubmitRequest).WithName("SubmitRequest").WithSummary("Anyone signed in requests a new person.").Produces(StatusCodes.Status201Created).Rejections();
        requests.MapGet("/{id:guid}/duplicates", ListDuplicates).WithName("ListDuplicates").WithSummary("For HR: people likely to be the requested person.").Produces(StatusCodes.Status200OK).Rejections();
        requests.MapPost("/{id:guid}/approve", ApproveRequest).WithName("ApproveRequest").WithSummary("HR approves, as a new person or as a re-hire.").Produces(StatusCodes.Status200OK).Rejections();
        requests.MapPost("/{id:guid}/decline", DeclineRequest).WithName("DeclineRequest").WithSummary("HR declines, with a reason.").Produces(StatusCodes.Status200OK).Rejections();
        requests.MapPost("/{id:guid}/withdraw", WithdrawRequest).WithName("WithdrawRequest").WithSummary("The requester withdraws a pending request.").Produces(StatusCodes.Status200OK).Rejections();
        return api;
    }

    private static RouteGroupBuilder AddPublishing(this RouteGroupBuilder api)
    {
        var publishing = api.MapGroup("").WithTags("Publishing");
        publishing.MapGet("/snapshot", GetSnapshot).ForTheRuntimeOnly().WithName("GetSnapshot").WithSummary("A page of published profiles and the stream position to follow facts from.").Produces(StatusCodes.Status200OK).ProducesProblem(StatusCodes.Status400BadRequest);
        publishing.MapGet("/facts", ListFacts).ForTheRuntimeOnly().WithName("ListFacts").WithSummary("Published facts after a stream position.").Produces(StatusCodes.Status200OK).ProducesProblem(StatusCodes.Status400BadRequest);
        return api;
    }

    private static RouteGroupBuilder AddSample(this RouteGroupBuilder api)
    {
        api.MapPost("/sample", LoadSample).WithTags("Developer").WithName("LoadSamplePeople").WithSummary("Developer-only: load the sample people; a rerun adds nothing.").Produces(StatusCodes.Status200OK).Rejections();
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
