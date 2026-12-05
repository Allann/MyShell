using System.Diagnostics;
using MyShell.WidgetContracts;

namespace MyShell.Runtime.Domain;

/// <summary>An installed container and the runtime-owned image tag it runs.</summary>
public sealed record Deployment(string Container, string Image);
/// <summary>Where a ready widget is served and what it declared.</summary>
public sealed record Serving(string Origin, WidgetManifest Manifest);

/// <summary>Closed lifecycle of an installed widget. Each state carries only the data valid in it.</summary>
public abstract record WidgetLifecycle
{
    private WidgetLifecycle() { }
    /// <summary>Release being verified (no deployment yet), or container started and awaiting readiness.</summary>
    public sealed record Starting(Deployment? Deployment) : WidgetLifecycle;
    public sealed record Importing(Deployment Deployment) : WidgetLifecycle;
    public sealed record Ready(Deployment Deployment, Serving Serving) : WidgetLifecycle;
    public sealed record Unavailable(Deployment Deployment, Serving Serving) : WidgetLifecycle;
    public sealed record Failed(string Error) : WidgetLifecycle;
    /// <summary>Release withdrawn. Keeps the state it was removed from: never another removal in progress, but possibly a stale removed entry.</summary>
    public sealed record Removing(WidgetLifecycle Prior, string? CleanupError) : WidgetLifecycle;
    public sealed record Removed(WidgetLifecycle Prior) : WidgetLifecycle;

    /// <summary>Health checks move a serving widget between ready and unavailable; other states are unaffected.</summary>
    public static WidgetLifecycle Refresh(WidgetLifecycle current, bool healthy) => current switch
    {
        Ready ready when !healthy => new Unavailable(ready.Deployment, ready.Serving),
        Unavailable unavailable when healthy => new Ready(unavailable.Deployment, unavailable.Serving),
        _ => current,
    };

    public static Removing BeginRemoval(WidgetLifecycle current) => current as Removing ?? new(current, null);

    public static Removing CleanupFailed(WidgetLifecycle current, string error) => BeginRemoval(current) with { CleanupError = error };

    public static Removed CompleteRemoval(WidgetLifecycle current) => current switch
    {
        Removed removed => removed,
        Removing { Prior: Removed removed } => removed,
        Removing removing => new(removing.Prior),
        _ => new(current),
    };

    /// <summary>The container and owned image to clean up, if any were created.</summary>
    public static Deployment? DeploymentOf(WidgetLifecycle current) => current switch
    {
        Starting starting => starting.Deployment,
        Importing importing => importing.Deployment,
        Ready ready => ready.Deployment,
        Unavailable unavailable => unavailable.Deployment,
        Removing removing => DeploymentOf(removing.Prior),
        Removed removed => DeploymentOf(removed.Prior),
        Failed => null,
        _ => throw new UnreachableException(),
    };

    public static string StateName(WidgetLifecycle current) => current switch
    {
        Starting => "starting", Importing => "importing", Ready => "ready", Unavailable => "unavailable",
        Failed => "failed", Removing => "removing", Removed => "removed", _ => throw new UnreachableException(),
    };

    internal static Serving? ServingOf(WidgetLifecycle current) => current switch
    {
        Ready ready => ready.Serving,
        Unavailable unavailable => unavailable.Serving,
        Removing removing => ServingOf(removing.Prior),
        Removed removed => ServingOf(removed.Prior),
        _ => null,
    };

    /// <summary>The origin a widget is reachable at; none once removed.</summary>
    public static string? OriginOf(WidgetLifecycle current) => current switch
    {
        Ready ready => ready.Serving.Origin,
        Unavailable unavailable => unavailable.Serving.Origin,
        Removing removing => OriginOf(removing.Prior),
        _ => null,
    };

    internal static string? ErrorOf(WidgetLifecycle current) => current switch
    {
        Failed failed => failed.Error,
        Removing removing => removing.CleanupError ?? ErrorOf(removing.Prior),
        Removed removed => ErrorOf(removed.Prior),
        _ => null,
    };
}

/// <summary>An installed widget: release identity plus its lifecycle. <see cref="ReleaseImage"/> is absent only when the release was rejected before it could be read.</summary>
public sealed record InstalledWidget(string Id, string Title, string Version, string ReleasePath, string? ReleaseImage, WidgetLifecycle Lifecycle)
{
    /// <summary>The wire status. Once removed, a widget keeps its manifest but has no origin, even if marked removing again.</summary>
    public WidgetStatus ToStatus()
    {
        var deployment = WidgetLifecycle.DeploymentOf(Lifecycle);
        var serving = WidgetLifecycle.ServingOf(Lifecycle);
        return new(Id, Title, Version, WidgetLifecycle.OriginOf(Lifecycle), WidgetLifecycle.StateName(Lifecycle),
            deployment?.Container, deployment?.Image ?? ReleaseImage, ReleasePath, serving?.Manifest, WidgetLifecycle.ErrorOf(Lifecycle));
    }
}
