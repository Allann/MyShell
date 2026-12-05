using System.Text.Json;
namespace MyShell.WidgetContracts;

public sealed record WidgetManifest(int ContractVersion, string Id, string Title, string Version, WidgetHosting Hosting, IReadOnlyList<WidgetView> Views, IReadOnlyList<WidgetCapability> Capabilities);
public sealed record WidgetHosting(int ContainerPort, string HealthPath, string ManifestPath);
public sealed record WidgetView(string Id, string Title, string Path, IReadOnlyList<WidgetCommand> Commands);
public sealed record WidgetCommand(string Id, string Title);
public sealed record WidgetCapability(string Id, string Title, string Method, string Path);
public sealed record WidgetRelease(int ContractVersion, WidgetManifest Manifest, string Image, string Sha256);
public static class WidgetContractJson
{
    public static JsonSerializerOptions Options { get; } = new(JsonSerializerDefaults.Web);
    /// <summary>Records holding lists do not compare structurally; compare canonical JSON instead.</summary>
    public static bool SameManifest(WidgetManifest expected, WidgetManifest? actual) =>
        actual is not null && JsonSerializer.Serialize(expected, Options) == JsonSerializer.Serialize(actual, Options);
}
