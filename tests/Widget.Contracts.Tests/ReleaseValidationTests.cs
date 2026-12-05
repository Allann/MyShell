using System.Text.Json;
using MyShell.WidgetContracts;
using Xunit;

namespace Widget.Contracts.Tests;

public class ReleaseValidationTests
{
    private static readonly string Hash = new('A', 64);

    private static WidgetManifest Manifest(
        string id = "calculator", int port = 8080, string healthPath = "/health",
        IReadOnlyList<WidgetView>? views = null, IReadOnlyList<WidgetCapability>? capabilities = null, int contractVersion = 1) =>
        new(contractVersion, id, "Calculator", "1.0.0", new(port, healthPath, "/widget.json"),
            views ?? [new WidgetView("main", "Calculator", "/", [new WidgetCommand("clear", "Clear calculator")])],
            capabilities ?? [new WidgetCapability("evaluate", "Evaluate", "POST", "/api/evaluate")]);

    private static WidgetRelease Release(WidgetManifest? manifest = null, string image = "localhost/calculator:1.0.0",
        string sha256 = "", int contractVersion = 1) =>
        new(contractVersion, manifest ?? Manifest(), image, sha256 == "" ? Hash : sha256);

    private static IReadOnlyList<string> Codes(WidgetRelease? release) =>
        WidgetContractValidation.Validate(release).Select(problem => problem.Code).ToArray();

    [Fact]
    public void ACompleteReleaseHasNoProblems() => Assert.Empty(Codes(Release()));

    [Fact]
    public void AMissingReleaseIsAProblem() => Assert.Equal(["missing_release"], Codes(null));

    [Theory]
    [InlineData(2, 1)]
    [InlineData(1, 2)]
    [InlineData(0, 0)]
    public void OnlyTheSupportedContractVersionIsAccepted(int releaseVersion, int manifestVersion) =>
        Assert.Contains("unsupported_contract_version", Codes(Release(Manifest(contractVersion: manifestVersion), contractVersion: releaseVersion)));

    [Theory]
    [InlineData("")]
    [InlineData("Calculator")]
    [InlineData("calc/../x")]
    [InlineData("1calc")]
    public void UnsafeWidgetIdentitiesAreRejected(string id) =>
        Assert.Contains("invalid_identity", Codes(Release(Manifest(id: id))));

    [Theory]
    [InlineData(0)]
    [InlineData(65536)]
    [InlineData(-1)]
    public void InternalPortsMustBeValid(int port) =>
        Assert.Contains("invalid_port", Codes(Release(Manifest(port: port))));

    [Theory]
    [InlineData("health")]
    [InlineData("//evil.example/health")]
    [InlineData(@"/a\b")]
    public void HostingPathsMustBeOriginRelative(string path) =>
        Assert.Contains("invalid_path", Codes(Release(Manifest(healthPath: path))));

    [Fact]
    public void ViewsAndCommandsMustBeValidAndUnique()
    {
        Assert.Contains("invalid_contribution", Codes(Release(Manifest(views: [new WidgetView("main", "Main", "//evil.example/", [])]))));
        Assert.Contains("invalid_contribution", Codes(Release(Manifest(views: [null!]))));
        Assert.Contains("duplicate_contribution", Codes(Release(Manifest(views: [new("x", "One", "/", []), new("x", "Two", "/", [])]))));
        Assert.Contains("duplicate_contribution", Codes(Release(Manifest(views: [new("x", "One", "/", [new("c", "C"), new("c", "D")])]))));
        Assert.Contains("invalid_contribution", Codes(Release(Manifest(views: [new("x", "One", "/", [new("Bad Id", "C")])]))));
    }

    [Theory]
    [InlineData("TRACE", "/api/x")]
    [InlineData("POST", "api/x")]
    public void CapabilitiesNeedASupportedMethodAndRelativePath(string method, string path) =>
        Assert.Contains("invalid_contribution", Codes(Release(Manifest(capabilities: [new("evaluate", "Evaluate", method, path)]))));

    [Theory]
    [InlineData("", "AAAA")]
    [InlineData("localhost/x:1", "not-a-hash")]
    public void ArchiveMetadataMustBeComplete(string image, string sha256) =>
        Assert.Contains("invalid_archive", Codes(Release(image: image, sha256: sha256)));

    [Fact]
    public void ProblemMessagesNameTheContributionArea() =>
        Assert.Contains(WidgetContractValidation.Validate(Release(Manifest(views: [null!]))),
            problem => problem.Message.Contains("contribution", StringComparison.OrdinalIgnoreCase));

    [Fact]
    public void ReleaseJsonRoundTripsThroughTheSharedSerializerOptions()
    {
        var json = JsonSerializer.Serialize(Release(), WidgetContractJson.Options);
        var parsed = JsonSerializer.Deserialize<WidgetRelease>(json, WidgetContractJson.Options);
        Assert.Empty(Codes(parsed));
        Assert.True(WidgetContractJson.SameManifest(Manifest(), parsed!.Manifest));
    }

    [Fact]
    public void ServedManifestsDifferingInAnyDeclarationAreNotTheSame()
    {
        Assert.False(WidgetContractJson.SameManifest(Manifest(), Manifest(port: 9090)));
        Assert.False(WidgetContractJson.SameManifest(Manifest(), Manifest(capabilities: [])));
        Assert.False(WidgetContractJson.SameManifest(Manifest(), null));
    }
}
