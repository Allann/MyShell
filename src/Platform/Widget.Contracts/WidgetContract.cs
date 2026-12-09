using System.Text.Json;
namespace MyShell.WidgetContracts;

/// <summary>What the shell and other widgets see: identity, views with their commands, and capabilities.</summary>
public sealed record WidgetManifest(int ContractVersion, string Id, string Title, string Version, IReadOnlyList<WidgetView> Views, IReadOnlyList<WidgetCapability> Capabilities,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] WidgetEvents? Events = null);
/// <summary>Contract version 2: the event types a widget publishes (under its own id), the sources and type patterns it consumes, and the route serving its snapshot.</summary>
public sealed record WidgetEvents(IReadOnlyList<string> Publishes, IReadOnlyList<EventSubscription> Consumes,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] string? Snapshot = null);
/// <summary>Events consumed from one source widget, by type name or a trailing-wildcard pattern such as <c>calendar.*</c>.</summary>
public sealed record EventSubscription(string From, IReadOnlyList<string> Types);
/// <summary>Runtime-facing: how to reach a started widget container. Declared by the release, not the manifest.</summary>
public sealed record WidgetHosting(int ContainerPort, string HealthPath, string ManifestPath);
public sealed record WidgetView(string Id, string Title, string Path, IReadOnlyList<WidgetCommand> Commands);
/// <summary>A view command. A developer-only command is shown and dispatched only while the shell's developer tools are open; it is omitted from JSON when false.</summary>
public sealed record WidgetCommand(string Id, string Title,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)] bool DeveloperOnly = false);
public sealed record WidgetCapability(string Id, string Title, string Method, string Path);
/// <summary>An approved release: the widget's manifest plus what the runtime needs to install and run it.</summary>
public sealed record WidgetRelease(int ContractVersion, WidgetManifest Manifest, WidgetHosting Hosting, string Image, string Sha256);
public static class WidgetContractJson
{
    /// <summary>Web naming, but numbers must be JSON numbers, as the schema states.</summary>
    public static JsonSerializerOptions Options { get; } = new(JsonSerializerDefaults.Web) { NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.Strict };
    /// <summary>Records holding lists do not compare structurally; compare canonical JSON instead.</summary>
    public static bool SameManifest(WidgetManifest expected, WidgetManifest? actual) =>
        actual is not null && JsonSerializer.Serialize(expected, Options) == JsonSerializer.Serialize(actual, Options);
}
