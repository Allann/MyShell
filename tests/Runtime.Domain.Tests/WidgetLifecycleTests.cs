using System.Text.Json;
using System.Text.Json.Nodes;
using MyShell.Runtime.Domain;
using MyShell.WidgetContracts;
using Xunit;
using static MyShell.Runtime.Domain.WidgetLifecycle;

namespace Runtime.Domain.Tests;

public class WidgetLifecycleTests
{
    private static readonly WidgetManifest Manifest = new(1, "calculator", "Calculator", "1.0.0", [], []);
    private static readonly Deployment Deployed = new("prefix-calculator", "localhost/prefix-calculator:installed");
    private static readonly Serving Served = new("https://calculator.dev.localhost:7443", Manifest);

    private static InstalledWidget Widget(WidgetLifecycle lifecycle, string? releaseImage = "localhost/calculator:1.0.0") =>
        new("calculator", "Calculator", "1.0.0", "C:/approved/calculator", releaseImage, lifecycle);

    // Every lifecycle the runtime can produce from the first-slice flow.
    public static readonly WidgetLifecycle[] BaseStates =
        [new Starting(null), new Starting(Deployed), new Importing(Deployed), new Ready(Deployed, Served), new Unavailable(Deployed, Served), new Failed("Image SHA-256 mismatch.")];

    public static TheoryData<WidgetLifecycle, string, string?, string?, string?, bool, string?> Projections => new()
    {
        // lifecycle, state, origin, container, image, has manifest, error
        { new Starting(null), "starting", null, null, "localhost/calculator:1.0.0", false, null },
        { new Starting(Deployed), "starting", null, Deployed.Container, Deployed.Image, false, null },
        { new Importing(Deployed), "importing", null, Deployed.Container, Deployed.Image, false, null },
        { new Ready(Deployed, Served), "ready", Served.Origin, Deployed.Container, Deployed.Image, true, null },
        { new Unavailable(Deployed, Served), "unavailable", Served.Origin, Deployed.Container, Deployed.Image, true, null },
        { new Failed("bad"), "failed", null, null, "localhost/calculator:1.0.0", false, "bad" },
        { new Removing(new Ready(Deployed, Served), null), "removing", Served.Origin, Deployed.Container, Deployed.Image, true, null },
        { new Removing(new Failed("bad"), null), "removing", null, null, "localhost/calculator:1.0.0", false, "bad" },
        { new Removing(new Ready(Deployed, Served), "Podman rm: busy"), "removing", Served.Origin, Deployed.Container, Deployed.Image, true, "Podman rm: busy" },
        { new Removed(new Ready(Deployed, Served)), "removed", null, Deployed.Container, Deployed.Image, true, null },
        { new Removed(new Failed("bad")), "removed", null, null, "localhost/calculator:1.0.0", false, "bad" },
        { new Removing(new Removed(new Ready(Deployed, Served)), null), "removing", null, Deployed.Container, Deployed.Image, true, null },
    };

    [Theory, MemberData(nameof(Projections))]
    public void EachStateProjectsTheWireFieldsTheShellReceives(WidgetLifecycle lifecycle, string state, string? origin, string? container, string? image, bool hasManifest, string? error)
    {
        var status = Widget(lifecycle).ToStatus();
        Assert.Equal((state, origin, container, image, hasManifest, error),
            (status.State, status.Origin, status.Container, status.Image, status.Manifest is not null, status.Error));
        Assert.Equal(("calculator", "Calculator", "1.0.0", "C:/approved/calculator"), (status.Id, status.Title, status.Version, status.ReleasePath));
    }

    [Fact]
    public void AReleaseRejectedBeforeItWasReadHasNoImage() =>
        Assert.Null(Widget(new Failed("unreadable"), releaseImage: null).ToStatus().Image);

    [Fact]
    public void HealthMovesOnlyBetweenReadyAndUnavailable()
    {
        Assert.Equal(new Unavailable(Deployed, Served), Refresh(new Ready(Deployed, Served), healthy: false));
        Assert.Equal(new Ready(Deployed, Served), Refresh(new Unavailable(Deployed, Served), healthy: true));
        Assert.Equal(new Ready(Deployed, Served), Refresh(new Ready(Deployed, Served), healthy: true));
        foreach (var other in new WidgetLifecycle[] { new Starting(Deployed), new Importing(Deployed), new Failed("x"), new Removing(new Ready(Deployed, Served), null), new Removed(new Failed("x")) })
            foreach (var healthy in new[] { true, false })
                Assert.Equal(other, Refresh(other, healthy));
    }

    [Fact]
    public void BeginningRemovalTwiceKeepsTheFirstRemoval()
    {
        var removing = BeginRemoval(new Ready(Deployed, Served));
        Assert.Equal(new Removing(new Ready(Deployed, Served), null), removing);
        var failedCleanup = CleanupFailed(removing, "busy");
        Assert.Equal(failedCleanup, BeginRemoval(failedCleanup));
    }

    [Fact]
    public void AFailedCleanupReplacesTheCleanupErrorButKeepsThePriorState() =>
        Assert.Equal(new Removing(new Failed("bad"), "second"), CleanupFailed(CleanupFailed(BeginRemoval(new Failed("bad")), "first"), "second"));

    [Fact]
    public void CompletingRemovalKeepsTheStateBeforeRemoval()
    {
        Assert.Equal(new Removed(new Ready(Deployed, Served)), CompleteRemoval(BeginRemoval(new Ready(Deployed, Served))));
        Assert.Equal(new Removed(new Failed("x")), CompleteRemoval(new Removed(new Failed("x"))));
    }

    [Fact]
    public void TheDeploymentToCleanUpIsFoundThroughRemoval()
    {
        Assert.Equal(Deployed, DeploymentOf(new Removing(new Unavailable(Deployed, Served), "busy")));
        Assert.Equal(Deployed, DeploymentOf(new Starting(Deployed)));
        Assert.Null(DeploymentOf(new Starting(null)));
        Assert.Null(DeploymentOf(new Removed(new Failed("x"))));
    }

    private static readonly Func<WidgetLifecycle, WidgetLifecycle>[] Operations =
    [
        current => BeginRemoval(current), current => CleanupFailed(current, "busy"), current => CompleteRemoval(current),
        current => Refresh(current, true), current => Refresh(current, false),
    ];

    private static IEnumerable<WidgetLifecycle> Reachable(int depth) =>
        depth == 0 ? BaseStates : Reachable(depth - 1).SelectMany(state => Operations.Select(operation => operation(state))).Concat(BaseStates);

    [Fact]
    public void NoSequenceOfOperationsNestsARemovalInProgress()
    {
        // A stale removed entry may be marked removing again; nothing else nests.
        foreach (var state in Reachable(3))
        {
            Assert.False(state is Removing { Prior: Removing }, $"Nested removal: {state}");
            Assert.False(state is Removed { Prior: Removing or Removed }, $"Nested removal: {state}");
        }
    }

    [Fact]
    public void EveryReachableStateConformsToItsSchemaBranch()
    {
        var schema = JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "widget-contract.schema.json")))!["$defs"]!;
        var branches = schema["WidgetStatus"]!["oneOf"]!.AsArray().Select(b => schema[b!["$ref"]!.GetValue<string>()["#/$defs/".Length..]]!.AsObject())
            .ToDictionary(b => b["properties"]!["state"]!["const"]!.GetValue<string>());
        // Only a release rejected before it was read is recorded without a release image; it may then be removed.
        static bool RootedInFailure(WidgetLifecycle state) => state is Failed || state is Removing { Prior: var p } && RootedInFailure(p) || state is Removed { Prior: var q } && RootedInFailure(q);
        foreach (var widget in Reachable(3).Distinct().SelectMany(state => RootedInFailure(state) ? new[] { Widget(state), Widget(state, releaseImage: null) } : [Widget(state)]))
        {
            var state = widget.Lifecycle;
            var status = JsonSerializer.SerializeToNode(widget.ToStatus(), WidgetContractJson.Options)!.AsObject();
            Assert.True(branches.TryGetValue(status["state"]!.GetValue<string>(), out var branch), $"No schema branch for {state}");
            Assert.Equal(branch["required"]!.AsArray().Select(n => n!.GetValue<string>()).Order(), status.Select(p => p.Key).Order());
            foreach (var (name, rule) in branch["properties"]!.AsObject())
                Assert.True(Allows(rule!, status[name]), $"{status["state"]}.{name} = {status[name]?.ToJsonString() ?? "null"} breaks the schema for {state}");
        }
    }

    private static bool Allows(JsonNode rule, JsonNode? value)
    {
        if (rule["const"] is { } constant) return value?.GetValue<string>() == constant.GetValue<string>();
        if (rule["oneOf"] is JsonArray options) return options.Any(option => Allows(option!, value));
        if (rule["$ref"] is not null) return value is JsonObject;
        var types = rule["type"] is JsonArray many ? many.Select(t => t!.GetValue<string>()).ToArray() : [rule["type"]!.GetValue<string>()];
        return value is null ? types.Contains("null") : types.Contains(value.GetValueKind() switch
        {
            JsonValueKind.String => "string", JsonValueKind.Number => "integer", JsonValueKind.Object => "object", _ => "other",
        });
    }

    [Fact]
    public void ACleanupFailureIsReportedInsteadOfTheEarlierFailure() =>
        Assert.Equal("cleanup failed", Widget(CleanupFailed(new Failed("install failed"), "cleanup failed")).ToStatus().Error);

    [Fact]
    public void WhileRemovingWithoutACleanupFailureTheEarlierFailureIsStillReported() =>
        Assert.Equal("install failed", Widget(BeginRemoval(new Failed("install failed"))).ToStatus().Error);
}
