using MyShell.Runtime.Domain;
using MyShell.Runtime.Infrastructure;
using MyShell.WidgetContracts;
using Xunit;

namespace Runtime.Infrastructure.Tests;

/// <summary>Each test reopens the same database file through a new catalog instance, as a restarted runtime does.</summary>
public sealed class SqliteInstallationCatalogTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("myshell-catalog-").FullName;
    private string Database => Path.Combine(_folder, "runtime.db");
    private SqliteInstallationCatalog Open() => new(Database);

    private static readonly WidgetRelease Release = new(1,
        new WidgetManifest(1, "calculator", "Calculator", "1.0.0",
            [new WidgetView("main", "Calculator", "/", [new WidgetCommand("clear", "Clear calculator")])],
            [new WidgetCapability("evaluate", "Evaluate", "POST", "/api/evaluate")]),
        new WidgetHosting(8080, "/health", "/widget.json"), "localhost/calculator:1.0.0", new string('A', 64));

    private static InstallationRecord Record(string id, InstallationPhase phase = InstallationPhase.Installing) =>
        new(new InstallationId(id), "C:/approved/" + id, Release, "C:/cache/" + id + "/image.tar",
            "https://" + id + ".dev.localhost:7443", "myshell-" + id, "localhost/myshell-" + id + ":installed", phase);

    [Fact]
    public async Task TheRuntimeIdentityIsCreatedOnceAndSurvivesReopening()
    {
        var first = await Open().RuntimeIdentity(CancellationToken.None);
        Assert.Matches("^r[0-9a-f]{16}$", first.Value);
        Assert.Equal(first, await Open().RuntimeIdentity(CancellationToken.None));
        Assert.Equal(first, await Open().RuntimeIdentity(CancellationToken.None));
    }

    [Fact]
    public async Task SeparateStoresHaveDifferentRuntimeIdentities()
    {
        using var other = new SqliteInstallationCatalogTests();
        Assert.NotEqual(await Open().RuntimeIdentity(CancellationToken.None), await other.Open().RuntimeIdentity(CancellationToken.None));
    }

    [Fact]
    public async Task ASavedInstallationIsReadBackUnchangedAfterReopening()
    {
        await Open().Save(Record("i0000000000000001"), CancellationToken.None);
        var stored = Assert.Single(await Open().Installations(CancellationToken.None));
        Assert.Equal(Record("i0000000000000001") with { Release = stored.Release }, stored);
        Assert.True(WidgetContractJson.SameManifest(Release.Manifest, stored.Release.Manifest));
        Assert.Equal((Release.Hosting, Release.Image, Release.Sha256), (stored.Release.Hosting, stored.Release.Image, stored.Release.Sha256));
    }

    [Fact]
    public async Task SavingAgainRecordsTheNewPhase()
    {
        await Open().Save(Record("i0000000000000001"), CancellationToken.None);
        await Open().Save(Record("i0000000000000001", InstallationPhase.Installed), CancellationToken.None);
        Assert.Equal(InstallationPhase.Installed, Assert.Single(await Open().Installations(CancellationToken.None)).Phase);
    }

    [Fact]
    public async Task DeletingAnInstallationLeavesTheOthers()
    {
        await Open().Save(Record("i0000000000000001"), CancellationToken.None);
        await Open().Save(Record("i0000000000000002"), CancellationToken.None);
        await Open().Delete(new InstallationId("i0000000000000001"), CancellationToken.None);
        Assert.Equal("i0000000000000002", Assert.Single(await Open().Installations(CancellationToken.None)).Id.Value);
    }

    [Fact]
    public async Task TwoInstallationsCannotShareAnOriginOrContainer()
    {
        await Open().Save(Record("i0000000000000001"), CancellationToken.None);
        var clash = Record("i0000000000000002") with { Origin = Record("i0000000000000001").Origin };
        await Assert.ThrowsAnyAsync<InvalidOperationException>(() => Open().Save(clash, CancellationToken.None));
        Assert.Single(await Open().Installations(CancellationToken.None));
    }

    [Fact]
    public async Task ARejectedReleaseIsRememberedAfterReopeningUntilForgotten()
    {
        var rejected = new RejectedRelease("C:/approved/broken", "calculator", "Calculator", "1.0.0", "localhost/calculator:1.0.0", "Image SHA-256 mismatch.");
        var unreadable = new RejectedRelease("C:/approved/unreadable", "unreadable", "unreadable", "", null, "Release links are not accepted.");
        await Open().Reject(rejected, CancellationToken.None);
        await Open().Reject(unreadable, CancellationToken.None);
        await Open().Reject(rejected with { Error = "Served manifest does not match approved release." }, CancellationToken.None);

        Assert.Equal([unreadable, rejected with { Error = "Served manifest does not match approved release." }],
            (await Open().Rejections(CancellationToken.None)).OrderByDescending(r => r.ReleaseFolder));
        await Open().ForgetRejection("C:/approved/broken", CancellationToken.None);
        Assert.Equal([unreadable], await Open().Rejections(CancellationToken.None));
    }

    public void Dispose()
    {
        if (Directory.Exists(_folder)) Directory.Delete(_folder, true);
    }
}
