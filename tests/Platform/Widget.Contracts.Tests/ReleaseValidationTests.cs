using System.Text.Json;
using MyShell.WidgetContracts;
using Xunit;

namespace Widget.Contracts.Tests;

public class ReleaseValidationTests
{
    private static readonly string Hash = new('A', 64);

    private static WidgetManifest Manifest(
        string id = "calculator",
        IReadOnlyList<WidgetView>? views = null, IReadOnlyList<WidgetCapability>? capabilities = null, int contractVersion = 1) =>
        new(contractVersion, id, "Calculator", "1.0.0",
            views ?? [new WidgetView("main", "Calculator", "/", [new WidgetCommand("clear", "Clear calculator")])],
            capabilities ?? [new WidgetCapability("evaluate", "Evaluate", "POST", "/api/evaluate")]);

    private static WidgetRelease Release(WidgetManifest? manifest = null, string image = "localhost/calculator:1.0.0",
        string sha256 = "", int contractVersion = 1, int port = 8080, string healthPath = "/health") =>
        new(contractVersion, manifest ?? Manifest(), new(port, healthPath, "/widget.json"), image, sha256 == "" ? Hash : sha256);

    private static IReadOnlyList<string> Codes(WidgetRelease? release) =>
        WidgetContractValidation.Validate(release).Select(problem => problem.Code).ToArray();

    [Fact]
    public void ACompleteReleaseHasNoProblems() => Assert.Empty(Codes(Release()));

    [Fact]
    public void AMissingReleaseIsAProblem() => Assert.Equal(["missing_release"], Codes(null));

    [Theory]
    [InlineData(3, 3)]
    [InlineData(0, 0)]
    public void OnlyTheSupportedContractVersionsAreAccepted(int releaseVersion, int manifestVersion) =>
        Assert.Contains("unsupported_contract_version", Codes(Release(Manifest(contractVersion: manifestVersion), contractVersion: releaseVersion)));

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void VersionsOneAndTwoAreBothAccepted(int version) =>
        Assert.Empty(Codes(Release(Manifest(contractVersion: version), contractVersion: version)));

    [Theory]
    [InlineData(2, 1)]
    [InlineData(1, 2)]
    public void TheReleaseAndItsManifestMustUseTheSameVersion(int releaseVersion, int manifestVersion) =>
        Assert.Equal(["contract_version_mismatch"], Codes(Release(Manifest(contractVersion: manifestVersion), contractVersion: releaseVersion)));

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
        Assert.Contains("invalid_port", Codes(Release(port: port)));

    [Theory]
    [InlineData("health")]
    [InlineData("//evil.example/health")]
    [InlineData(@"/a\b")]
    public void HostingPathsMustBeOriginRelative(string path) =>
        Assert.Contains("invalid_path", Codes(Release(healthPath: path)));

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

    private static readonly WidgetCapability Evaluate = new("evaluate", "Evaluate", "POST", "/api/evaluate");
    private static readonly WidgetView MainView = new("main", "Calculator", "/", []);

    /// <summary>Each single defect yields exactly one diagnosable problem, with its code and message.</summary>
    public static TheoryData<string, WidgetRelease, string, string> SingleDefects => new()
    {
        { "no image", Release(image: " "), "invalid_archive", "Release image name or SHA-256 is invalid." },
        { "no hash", Release() with { Sha256 = null! }, "invalid_archive", "Release image name or SHA-256 is invalid." },
        { "no manifest", Release() with { Manifest = null! }, "missing_manifest", "Release does not declare a widget manifest." },
        { "unsupported version", Release(Manifest(contractVersion: 3), contractVersion: 3), "unsupported_contract_version", "Only widget contract versions 1 and 2 are supported." },
        { "unsafe id", Release(Manifest(id: "Bad")), "invalid_identity", "Widget id, title or version is invalid." },
        { "no hosting", Release() with { Hosting = null! }, "invalid_port", "Widget hosting is not declared." },
        { "port 0", Release(port: 0), "invalid_port", "Container port must be between 1 and 65535." },
        { "relative health path", Release(healthPath: "health"), "invalid_path", "Health and manifest paths must be origin-relative." },
        { "one invalid view of two", Release(Manifest(views: [MainView, new("other", "Other", "//evil.example/", [])])),
            "invalid_contribution", "A view or view command contribution is invalid." },
        { "duplicate commands in one view of two", Release(Manifest(views: [MainView, new("other", "Other", "/", [new("c", "C"), new("c", "D")])])),
            "duplicate_contribution", "Duplicate view or command contribution id." },
        { "one invalid capability of two", Release(Manifest(capabilities: [Evaluate, new("other", "Other", "TRACE", "/api/other")])),
            "invalid_contribution", "A capability contribution is invalid." },
        { "a null capability", Release(Manifest(capabilities: [null!])), "invalid_contribution", "A capability contribution is invalid." },
        { "a capability with only an unsafe id", Release(Manifest(capabilities: [Evaluate with { Id = "Bad Id" }])),
            "invalid_contribution", "A capability contribution is invalid." },
        { "a capability without a method", Release(Manifest(capabilities: [Evaluate with { Method = null! }])),
            "invalid_contribution", "A capability contribution is invalid." },
        { "invalid duplicate capabilities", Release(Manifest(capabilities: [Evaluate with { Id = "Bad Id" }, Evaluate with { Id = "Bad Id" }])),
            "invalid_contribution", "A capability contribution is invalid." },
        { "duplicate capabilities", Release(Manifest(capabilities: [Evaluate, Evaluate with { Title = "Again" }])),
            "duplicate_contribution", "Duplicate capability contribution id." },
    };

    [Theory]
    [MemberData(nameof(SingleDefects))]
    public void EachDefectIsReportedOnceWithItsCodeAndMessage(string defect, WidgetRelease release, string code, string message)
    {
        Assert.NotEmpty(defect); // Names the theory row in test results.
        Assert.Equal([new ContractProblem(code, message)], WidgetContractValidation.Validate(release));
    }

    [Fact]
    public void AMissingReleaseHasOnlyItsOwnDiagnosableProblem() =>
        Assert.Equal([new ContractProblem("missing_release", "Release declaration is missing or unreadable.")], WidgetContractValidation.Validate(null));

    [Theory]
    [InlineData(1)]
    [InlineData(65535)]
    public void TheWholePortRangeIsAccepted(int port) => Assert.Empty(Codes(Release(port: port)));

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
        Assert.False(WidgetContractJson.SameManifest(Manifest(), Manifest(id: "other")));
        Assert.False(WidgetContractJson.SameManifest(Manifest(), Manifest(capabilities: [])));
        Assert.False(WidgetContractJson.SameManifest(Manifest(), null));
    }
}
