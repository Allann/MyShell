using System.Text.Json;
using System.Text.Json.Nodes;
using MyShell.WidgetContracts;
using Xunit;

namespace Widget.Contracts.Tests;

/// <summary>Hosting is runtime-facing: the release declares it, the widget manifest does not.</summary>
public class ManifestReleaseSplitTests
{
    private const string ManifestJson = """
        { "contractVersion": 1, "id": "calculator", "title": "Calculator", "version": "1.0.0",
          "views": [ { "id": "main", "title": "Calculator", "path": "/", "commands": [ { "id": "clear", "title": "Clear calculator" } ] } ],
          "capabilities": [ { "id": "evaluate", "title": "Evaluate", "method": "POST", "path": "/api/evaluate" } ] }
        """;

    private static string ReleaseJson(string hosting) => $$"""
        { "contractVersion": 1, "manifest": {{ManifestJson}}, "hosting": {{hosting}},
          "image": "localhost/calculator:1.0.0", "sha256": "{{new string('A', 64)}}" }
        """;

    private static IReadOnlyList<string> Codes(string json) =>
        WidgetContractValidation.Validate(JsonSerializer.Deserialize<WidgetRelease>(json, WidgetContractJson.Options))
            .Select(problem => problem.Code).ToArray();

    [Fact]
    public void AReleaseWithHostingBesideAManifestWithoutHostingIsValid() =>
        Assert.Empty(Codes(ReleaseJson("""{ "containerPort": 8080, "healthPath": "/health", "manifestPath": "/widget.json" }""")));

    [Fact]
    public void HostingDeclaredOnTheReleaseIsValidated() =>
        Assert.Contains("invalid_port", Codes(ReleaseJson("""{ "containerPort": 0, "healthPath": "/health", "manifestPath": "/widget.json" }""")));

    [Fact]
    public void NumbersWrittenAsStringsAreNotAccepted() =>
        Assert.Throws<JsonException>(() => Codes(ReleaseJson("""{ "containerPort": "8080", "healthPath": "/health", "manifestPath": "/widget.json" }""")));

    [Fact]
    public void ASerializedManifestCarriesNoHosting()
    {
        var manifest = JsonSerializer.Deserialize<WidgetManifest>(ManifestJson, WidgetContractJson.Options);
        var serialized = JsonNode.Parse(JsonSerializer.Serialize(manifest, WidgetContractJson.Options))!.AsObject();
        Assert.False(serialized.ContainsKey("hosting"));
    }
}
