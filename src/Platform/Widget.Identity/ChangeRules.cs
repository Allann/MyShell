using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace MyShell.Identity;

/// <summary>Who may change what a widget holds, for widgets everyone signed in may read.</summary>
public static class ChangeRules
{
    /// <summary>
    /// Refuses every request in the group that is not a plain read, unless <paramref name="mayChange"/> accepts it or the
    /// endpoint <see cref="ChangesNothing"/>. An endpoint added later is covered without being mentioned.
    /// </summary>
    public static RouteGroupBuilder ChangesNeed(this RouteGroupBuilder group, Func<HttpContext, ValueTask<bool>> mayChange, string refusal) =>
        group.AddEndpointFilter(async (context, next) => IsRead(context.HttpContext) || await mayChange(context.HttpContext)
            ? await next(context)
            : Results.Problem(statusCode: StatusCodes.Status403Forbidden, title: refusal, extensions: new Dictionary<string, object?> { ["code"] = "forbidden", ["errors"] = new[] { refusal } }));

    /// <summary>Marks an endpoint that only calculates, though its method is not GET.</summary>
    public static TBuilder ChangesNothing<TBuilder>(this TBuilder endpoint) where TBuilder : IEndpointConventionBuilder => endpoint.WithMetadata(new OnlyCalculates());

    private static bool IsRead(HttpContext context) =>
        HttpMethods.IsGet(context.Request.Method) || HttpMethods.IsHead(context.Request.Method) || context.GetEndpoint()?.Metadata.GetMetadata<OnlyCalculates>() is not null;

    private sealed record OnlyCalculates;
}
