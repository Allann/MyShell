using System.Text.Json;
using MyShell.WidgetContracts;
using Xunit;

namespace Widget.Contracts.Tests;

/// <summary>Contract version 2: a manifest may declare the events it publishes and consumes, and its snapshot route.</summary>
public class EventDeclarationTests
{
    private static WidgetManifest Manifest(WidgetEvents? events, int version = 2, string id = "calendars") =>
        new(version, id, "Calendars", "1.0.0", [new WidgetView("main", "Calendars", "/", [])], [], events);

    private static WidgetRelease Release(WidgetManifest manifest) =>
        new(manifest.ContractVersion, manifest, new(8090, "/health", "/widget.json"), "localhost/calendars:1.0.0", new string('A', 64));

    private static IReadOnlyList<ContractProblem> Problems(WidgetEvents? events, int version = 2) =>
        WidgetContractValidation.Validate(Release(Manifest(events, version)));

    private static readonly WidgetEvents CalendarEvents =
        new(["calendar.created", "calendar.changed", "calendar.retired"], [], "/api/snapshot");

    [Fact]
    public void APublisherWithASnapshotIsValid() => Assert.Empty(Problems(CalendarEvents));

    [Fact]
    public void AConsumerNamesItsSourceWidgetAndTypePatterns() =>
        Assert.Empty(Problems(new(["orgUnit.created", "reportingLine.changed"], [new("calendars", ["calendar.*"]), new("people", ["person.departed"])], "/api/snapshot")));

    [Fact]
    public void AVersionTwoManifestNeedNotDeclareEvents() => Assert.Empty(Problems(null));

    [Fact]
    public void EventsNeedContractVersionTwo() =>
        Assert.Equal([new ContractProblem("invalid_events", "Event declarations need widget contract version 2.")], Problems(CalendarEvents, version: 1));

    /// <summary>Type names need no widget prefix: ownership comes from the subject namespace, which is the widget id.</summary>
    [Theory]
    [InlineData("calendar")]
    [InlineData("Calendar.created")]
    [InlineData("calendar.")]
    [InlineData("calendar.*")]
    [InlineData("calendar created")]
    [InlineData("calendar.created.>")]
    public void PublishedTypesMustBeWellFormedNames(string type) =>
        Assert.Equal(["invalid_events"], Problems(new([type], [], null)).Select(p => p.Code));

    [Theory]
    [InlineData("calendar")]
    [InlineData("*")]
    [InlineData("calendar.*.x")]
    [InlineData("Calendar.*")]
    public void ConsumedTypePatternsMustBeWellFormed(string pattern) =>
        Assert.Equal(["invalid_events"], Problems(new([], [new("calendars", [pattern])], null)).Select(p => p.Code));

    [Theory]
    [InlineData("Calendars")]
    [InlineData("")]
    public void ConsumedSourcesMustBeWidgetIds(string source) =>
        Assert.Equal(["invalid_events"], Problems(new([], [new(source, ["calendar.*"])], null)).Select(p => p.Code));

    [Fact]
    public void AConsumedSourceNeedsAtLeastOneTypePattern() =>
        Assert.Equal(["invalid_events"], Problems(new([], [new("calendars", [])], null)).Select(p => p.Code));

    [Fact]
    public void ASnapshotNeedsSomethingPublished() =>
        Assert.Equal([new ContractProblem("invalid_events", "A snapshot route needs published event types.")], Problems(new([], [new("calendars", ["calendar.*"])], "/api/snapshot")));

    [Fact]
    public void ASnapshotRouteIsOriginRelative() =>
        Assert.Equal(["invalid_events"], Problems(CalendarEvents with { Snapshot = "//evil.example/snapshot" }).Select(p => p.Code));

    [Fact]
    public void DuplicatesAreRejected()
    {
        Assert.Equal(["duplicate_contribution"], Problems(new(["calendar.created", "calendar.created"], [], null)).Select(p => p.Code));
        Assert.Equal(["duplicate_contribution"], Problems(new([], [new("calendars", ["calendar.*"]), new("calendars", ["calendar.created"])], null)).Select(p => p.Code));
    }

    [Fact]
    public void NullListsAreInvalidNotFatal()
    {
        Assert.Equal(["invalid_events"], Problems(new(null!, [], null)).Select(p => p.Code));
        Assert.Equal(["invalid_events"], Problems(new([], [null!], null)).Select(p => p.Code));
    }

    [Fact]
    public void AVersionOneManifestKeepsItsExactShape()
    {
        const string json = """{"contractVersion":1,"id":"calculator","title":"Calculator","version":"1.0.0","views":[],"capabilities":[]}""";
        var manifest = JsonSerializer.Deserialize<WidgetManifest>(json, WidgetContractJson.Options)!;
        Assert.Null(manifest.Events);
        Assert.Equal(json, JsonSerializer.Serialize(manifest, WidgetContractJson.Options));
    }

    [Fact]
    public void EventDeclarationsRoundTrip()
    {
        var manifest = Manifest(new(["calendar.created"], [new("people", ["person.*"])], null));
        var json = JsonSerializer.Serialize(manifest, WidgetContractJson.Options);
        Assert.Contains("""
            "events":{"publishes":["calendar.created"],"consumes":[{"from":"people","types":["person.*"]}]}
            """.Trim(), json);
        Assert.True(WidgetContractJson.SameManifest(manifest, JsonSerializer.Deserialize<WidgetManifest>(json, WidgetContractJson.Options)));
    }
}
