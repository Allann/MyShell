using System.Diagnostics;
using System.Text.Json;
using MyShell.Runtime;
using MyShell.Runtime.Domain;
using MyShell.WidgetContracts;
using Reqnroll;
using Runtime.Acceptance.Support;
using Xunit;

namespace Runtime.Acceptance.Steps;

/// <summary>
/// RH01–RH04: installation, identity, removal and readiness. Steps that name the shell (home, developer tools, an open
/// view) assert the runtime state the shell projects from; the browser behaviour itself is covered by the Playwright
/// suite (empty.spec.ts, lifecycle.spec.ts, tools.spec.ts).
/// </summary>
[Binding, Scope(Tag = "installation")]
public sealed class InstallationSteps(RuntimeWorld world) : IDisposable
{
    public void Dispose() => _observer?.Dispose();

    private string _id = "sample", _folder = "sample";
    private string? _otherId, _otherFolder;
    private int _port = 8080;
    private string _expectedProblem = "";
    private int _startsBefore, _loadsBefore, _effectsBefore;
    private InstallationRecord? _installed;
    private WidgetStatus? _statusBefore;
    private Observer? _observer;
    private const string Unrelated = "unrelated-container";

    private string Folder => world.FolderOf(_folder);

    private void Remember() => (_startsBefore, _loadsBefore, _effectsBefore) = (world.Containers.Starts, world.Containers.Loads, world.Effects.Entries.Count);

    private async Task EnsureStarted()
    {
        if (world.Agent is null) await world.Start();
    }

    private async Task ReadyInstallation(string id, string folder)
    {
        await world.PublishArchive(id, folder);
        await world.PublishDeclaration(id, folder);
        await EnsureStarted();
        await world.Rescan();
        await world.Until(id, "ready");
    }

    private static async Task Eventually(Func<bool> condition, TimeSpan within, string because)
    {
        var clock = Stopwatch.StartNew();
        while (!condition() && clock.Elapsed < within) await Task.Delay(10);
        Assert.True(condition(), because);
    }

    private IEnumerable<Interaction> Logs => world.Registry.Read().Logs;

    /// <summary>Records hold manifest lists, which compare by reference; their serialized form compares by value.</summary>
    private static void AssertSameRecord(InstallationRecord expected, InstallationRecord actual) =>
        Assert.Equal(JsonSerializer.Serialize(expected, WidgetContractJson.Options), JsonSerializer.Serialize(actual, WidgetContractJson.Options));

    private IReadOnlyList<string> EffectsSince(int index) => world.Effects.Entries.Skip(index).ToList();

    // ---- RH01: start, publication and validation ----

    [Given("an empty approved install folder and no previous installations")]
    public async Task GivenAnEmptyFolderAndNoInstallations()
    {
        Directory.CreateDirectory(world.Approved);
        Assert.Empty(await world.Catalog.Installations(CancellationToken.None));
    }

    [When("the runtime starts")]
    public async Task WhenTheRuntimeStarts()
    {
        await world.Start();
        await world.Rescan();
    }

    [Then("the installed widget list is empty")]
    public void ThenTheInstalledWidgetListIsEmpty() => Assert.Empty(world.Registry.Read().ToContract().Widgets);

    [Then("the shell home and developer tools remain usable")]
    public void ThenTheShellHomeAndToolsRemainUsable()
    {
        // The snapshot the shell home and developer tools render serializes without widgets, and nothing was started.
        var snapshot = world.Registry.Read().ToContract();
        var json = JsonSerializer.Serialize(snapshot, WidgetContractJson.Options);
        Assert.Contains("\"widgets\":[]", json);
        Assert.Equal((0, 0), (world.Containers.Starts, world.Containers.Loads));
    }

    [Given("a release named {string} declaring internal port {int}")]
    public void GivenAReleaseDeclaringPort(string id, int port) => (_id, _port) = (id, port);

    [Given("its image has been copied into an arbitrary approved folder")]
    public async Task GivenItsImageIsInAnArbitraryFolder()
    {
        _folder = "incoming-7f3a";
        await world.PublishArchive(_id, _folder);
        await world.Start();
        await world.Rescan();
        Assert.Null(world.Status(_id));
    }

    [When("the release declaration is published last")]
    public async Task WhenTheDeclarationIsPublishedLast()
    {
        world.Probe.HealthGate.Hold();
        await world.PublishDeclaration(_id, _folder, release => release with { Hosting = release.Hosting with { ContainerPort = _port } });
        world.BeginTick();
        await Eventually(() => world.Status(_id) is { State: "starting", Container: not null }, TimeSpan.FromSeconds(10),
            "The started container did not wait for readiness.");
    }

    [Then("detection is visible before the widget is ready")]
    public void ThenDetectionIsVisibleBeforeReady()
    {
        Assert.Contains(Logs, log => log.Message == "Release detected");
        Assert.NotEqual("ready", world.Status(_id)!.State);
    }

    [Then("its image is verified before and after caching")]
    public void ThenItsImageIsVerifiedBeforeAndAfterCaching()
    {
        var approved = world.Effects.IndexOf(e => e == $"verify {Path.Combine(Folder, "image.tar")} ok");
        var cached = world.Effects.IndexOf(e => e.StartsWith("verify " + world.CacheRoot, StringComparison.Ordinal) && e.EndsWith(" ok", StringComparison.Ordinal));
        var load = world.Effects.IndexOf(e => e.StartsWith("load ", StringComparison.Ordinal));
        Assert.True(approved >= 0 && approved < cached && cached < load, string.Join(" | ", world.Effects.Entries));
    }

    [Then("no contributions are usable before a successful readiness response and matching manifest")]
    public void ThenNoContributionsBeforeReadiness()
    {
        var status = world.Status(_id)!;
        Assert.Null(status.Manifest);
        Assert.Null(status.Origin);
        Assert.DoesNotContain(world.Effects.Entries, e => e.StartsWith("manifest ", StringComparison.Ordinal));
    }

    [Then("the widget becomes ready within {int} seconds when the container service is available")]
    public async Task ThenTheWidgetBecomesReadyWithin(int seconds)
    {
        var clock = Stopwatch.StartNew();
        world.Probe.HealthGate.Release();
        await Eventually(() => world.Status(_id)?.State == "ready", TimeSpan.FromSeconds(seconds), $"{_id} was not ready within {seconds} s.");
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(seconds));
        var health = world.Effects.IndexOf(e => e.StartsWith("health ", StringComparison.Ordinal) && e.EndsWith(" ok", StringComparison.Ordinal));
        var manifest = world.Effects.IndexOf(e => e.StartsWith("manifest ", StringComparison.Ordinal));
        Assert.True(health >= 0 && health < manifest, "The manifest was read before a successful readiness response.");
    }

    [Then("its declared contributions become usable on its own origin")]
    public async Task ThenItsContributionsAreUsableOnItsOwnOrigin()
    {
        var status = world.Status(_id)!;
        var installation = await world.Installation(_id);
        Assert.True(WidgetContractJson.SameManifest(RuntimeWorld.ManifestFor(_id), status.Manifest));
        Assert.Equal(installation.Origin, status.Origin);
        Assert.NotEqual(RuntimeWorld.ShellOrigin, status.Origin);
        Assert.StartsWith("https://" + installation.Id.Value + ".", status.Origin);
        Assert.Equal(_port, world.Containers.Find(installation.Container)!.ContainerPort);
    }

    [Given("^an approved release with (.+)$")]
    public async Task GivenAnApprovedReleaseWithDefect(string defect)
    {
        var folder = world.FolderOf(_folder);
        switch (defect)
        {
            case "a missing image":
                await world.PublishDeclaration(_id);
                _expectedProblem = "image.tar";
                break;
            case "an incorrect image hash":
                await world.PublishArchive(_id);
                await world.PublishDeclaration(_id, change: release => release with { Sha256 = new string('0', 64) });
                _expectedProblem = "SHA-256 mismatch";
                break;
            case "an image changed during caching":
                world.CacheDecorator = cache => new ChangingReleaseCache(cache);
                await world.PublishArchive(_id);
                await world.PublishDeclaration(_id);
                _expectedProblem = "SHA-256 mismatch";
                break;
            case "an unsupported contract version":
                await world.PublishArchive(_id);
                await world.PublishDeclaration(_id, change: release => release with { ContractVersion = 3 });
                _expectedProblem = "Only widget contract versions 1 and 2 are supported.";
                break;
            case "an invalid internal port":
                await world.PublishArchive(_id);
                await world.PublishDeclaration(_id, change: release => release with { Hosting = release.Hosting with { ContainerPort = 0 } });
                _expectedProblem = "Container port must be between 1 and 65535.";
                break;
            case "an invalid widget identity":
                await world.PublishArchive(_id);
                await world.PublishDeclaration(_id, change: release => release with { Manifest = release.Manifest with { Id = "Not A Widget" } });
                _expectedProblem = "Widget id, title or version is invalid.";
                break;
            case "a link in place of a release file":
                await world.PublishArchive(_id);
                var outside = Path.Combine(Path.GetDirectoryName(world.Approved)!, "outside-release.json");
                await File.WriteAllTextAsync(outside, JsonSerializer.Serialize(RuntimeWorld.ReleaseFor(_id), WidgetContractJson.Options));
                File.CreateSymbolicLink(Path.Combine(folder, "release.json"), outside);
                _expectedProblem = "Release links are not accepted.";
                break;
            case "a served manifest unlike its release":
                await world.PublishArchive(_id);
                await world.PublishDeclaration(_id);
                world.Serve(_id, RuntimeWorld.ManifestFor(_id) with { Title = "Something else" });
                _expectedProblem = "Served manifest does not match approved release.";
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(defect), defect, "Unknown release defect.");
        }
    }

    [When("the runtime discovers the release")]
    public async Task WhenTheRuntimeDiscoversTheRelease()
    {
        await EnsureStarted();
        await world.Rescan();
    }

    [Then("no contribution from that release is usable")]
    public void ThenNoContributionIsUsable() =>
        Assert.DoesNotContain(world.Registry.Read().ToContract().Widgets, widget => widget.ReleasePath == Folder && (widget.Manifest is not null || widget.State == "ready"));

    [Then("the release problem is diagnosable")]
    public void ThenTheReleaseProblemIsDiagnosable()
    {
        var entry = world.Registry.Read().ToContract().Widgets.Single(widget => widget.ReleasePath == Folder);
        Assert.Equal("failed", entry.State);
        Assert.Contains(_expectedProblem, entry.Error);
        Assert.Contains(Logs, log => log.Message.Contains(_expectedProblem, StringComparison.Ordinal));
    }

    [Then("no container remains running for that failed attempt")]
    public async Task ThenNoContainerRemains()
    {
        Assert.Empty(world.Containers.Containers);
        Assert.Empty(await world.Catalog.Installations(CancellationToken.None));
        Assert.Empty(Directory.Exists(world.CacheRoot) ? Directory.EnumerateFileSystemEntries(world.CacheRoot) : []);
    }

    [Given("an image in an approved folder without a release declaration")]
    public async Task GivenAnImageWithoutDeclaration()
    {
        await world.PublishArchive(_id);
        await world.Start();
    }

    [When("two safety rescans have completed")]
    public async Task WhenTwoSafetyRescansHaveCompleted()
    {
        await world.Rescan();
        await world.Rescan();
    }

    [Then("no installation or usable contribution is created for that folder")]
    public async Task ThenNoInstallationIsCreated()
    {
        Assert.Empty(world.Registry.Read().Widgets);
        Assert.Empty(await world.Catalog.Installations(CancellationToken.None));
        Assert.Equal((0, 0), (world.Containers.Loads, world.Containers.Starts));
    }

    [Given("an approved release has failed validation or activation")]
    public async Task GivenAReleaseHasFailed()
    {
        // An activation failure: the container starts but serves a manifest unlike its release.
        await world.PublishArchive(_id);
        await world.PublishDeclaration(_id);
        world.Serve(_id, RuntimeWorld.ManifestFor(_id) with { Title = "Something else" });
        await world.Start();
        await world.Rescan();
        await world.Until(_id, "failed");
        Remember();
    }

    [When("the release remains in place through two safety rescans and a runtime restart")]
    public async Task WhenTheReleaseRemainsThroughRescansAndRestart()
    {
        await world.Rescan();
        await world.Rescan();
        await world.Restart();
        await world.Rescan();
        await world.Rescan();
    }

    [Then("its failure remains visible")]
    public void ThenItsFailureRemainsVisible()
    {
        var status = world.Status(_id);
        Assert.Equal("failed", status?.State);
        Assert.Contains("Served manifest does not match approved release.", status!.Error);
    }

    [Then("it is not automatically activated again")]
    public void ThenItIsNotActivatedAgain()
    {
        Assert.Equal((_loadsBefore, _startsBefore), (world.Containers.Loads, world.Containers.Starts));
        Assert.DoesNotContain(EffectsSince(_effectsBefore), e => e.StartsWith("verify ", StringComparison.Ordinal));
    }

    [When("its folder is removed and a corrected complete release is published")]
    public async Task WhenItsFolderIsRemovedAndACorrectedReleaseIsPublished()
    {
        Directory.Delete(Folder, true);
        await world.Rescan();
        await world.Rescan();
        world.Serve(_id, RuntimeWorld.ManifestFor(_id));
        await world.Publish(_id);
        await world.Rescan();
    }

    [Then("the new installation can become ready")]
    public Task ThenTheNewInstallationCanBecomeReady() => world.Until(_id, "ready");

    // ---- RH02: identity ----

    [Given("a complete release for {string} in approved folder {string}")]
    public async Task GivenACompleteReleaseInFolder(string id, string folder)
    {
        (_id, _folder) = (id, folder);
        await world.PublishArchive(id, folder);
        await world.PublishDeclaration(id, folder);
    }

    [Then("exactly one widget entry represents that release")]
    public void ThenExactlyOneEntryRepresentsTheRelease()
    {
        Assert.Single(world.Registry.Read().Widgets, widget => widget.ReleasePath == Folder);
        Assert.Single(world.Registry.Read().Widgets);
    }

    [Then("that entry has identity {string}")]
    public void ThenThatEntryHasIdentity(string id) => Assert.Equal(id, world.Registry.Read().Widgets.Single(widget => widget.ReleasePath == Folder).Id);

    [Then("no widget has identity {string}")]
    public void ThenNoWidgetHasIdentity(string id) => Assert.DoesNotContain(world.Registry.Read().Widgets, widget => widget.Id == id);

    [Given("a ready installation for {string} from approved folder {string}")]
    public async Task GivenAReadyInstallationFromFolder(string id, string folder)
    {
        (_id, _folder) = (id, folder);
        await ReadyInstallation(id, folder);
        _installed = await world.Installation(id);
        _statusBefore = world.Status(id);
        Remember();
    }

    [When("a second complete release for {string} is published in approved folder {string}")]
    public async Task WhenASecondReleaseIsPublished(string id, string folder)
    {
        (_otherId, _otherFolder) = (id, folder);
        await world.PublishArchive(id, folder);
        await world.PublishDeclaration(id, folder);
        await world.Rescan();
        await world.Rescan();
    }

    [Then("the second release is rejected with a diagnosable duplicate identity problem")]
    public void ThenTheSecondReleaseIsRejectedAsADuplicate() => AssertRejectedDuplicate(_otherFolder!);

    private void AssertRejectedDuplicate(string folderName)
    {
        var folder = world.FolderOf(folderName);
        Assert.Contains(Logs, log => log.Message.Contains("Duplicate widget identity", StringComparison.Ordinal) && log.Message.Contains(folder, StringComparison.Ordinal));
        Assert.DoesNotContain(world.Registry.Read().Widgets, widget => widget.ReleasePath == folder && widget.Lifecycle is not WidgetLifecycle.Failed);
    }

    [Then("exactly one installed widget has identity {string}")]
    public async Task ThenExactlyOneInstalledWidgetHasIdentity(string id)
    {
        Assert.Single(await world.Catalog.Installations(CancellationToken.None), record => record.Release.Manifest.Id == id);
        Assert.Single(world.Registry.Read().Widgets, widget => widget.Id == id);
        Assert.Equal(_installed!.ReleaseFolder, world.Status(id)!.ReleasePath);
    }

    [Then("its installation identity, origin, container and contributions are unchanged")]
    public async Task ThenItsInstallationIsUnchanged()
    {
        AssertSameRecord(_installed!, await world.Installation(_id));
        var status = world.Status(_id)!;
        Assert.Equal((_statusBefore!.State, _statusBefore.Origin, _statusBefore.Container), (status.State, status.Origin, status.Container));
        Assert.True(WidgetContractJson.SameManifest(_statusBefore.Manifest!, status.Manifest));
        Assert.Equal((_startsBefore, _loadsBefore), (world.Containers.Starts, world.Containers.Loads));
        Assert.True(world.Containers.Find(_installed!.Container)!.Running);
    }

    [When("approved folder {string} is deleted")]
    public async Task WhenApprovedFolderIsDeleted(string folder)
    {
        Directory.Delete(world.FolderOf(folder), true);
        await world.Rescan();
        await world.Rescan();
    }

    [Then("the first installation remains ready")]
    public async Task ThenTheFirstInstallationRemainsReady()
    {
        Assert.Equal("ready", world.Status(_id)?.State);
        await ThenItsInstallationIsUnchanged();
    }

    [Given("two complete releases with identity {string} in different approved folders")]
    public async Task GivenTwoReleasesWithTheSameIdentity(string id)
    {
        (_id, _folder, _otherFolder) = (id, "alpha-release", "beta-release");
        foreach (var folder in new[] { _folder, _otherFolder })
        {
            await world.PublishArchive(id, folder);
            await world.PublishDeclaration(id, folder);
        }
    }

    [When("the runtime discovers both releases together")]
    public async Task WhenTheRuntimeDiscoversBoth()
    {
        await world.Start();
        await world.Rescan();
        await world.Rescan();
    }

    [Then("exactly one release may own the installed identity {string}")]
    public async Task ThenExactlyOneReleaseOwnsTheIdentity(string id)
    {
        _installed = Assert.Single(await world.Catalog.Installations(CancellationToken.None), record => record.Release.Manifest.Id == id);
        var status = world.Status(id)!;
        Assert.Equal(_installed.ReleaseFolder, status.ReleasePath);
        Assert.Equal("ready", status.State);
        Assert.Single(world.Containers.Containers);
        Assert.Equal(1, world.Containers.Starts);
    }

    [Then("the other release is rejected as a duplicate without modifying the accepted release")]
    public void ThenTheOtherReleaseIsRejected()
    {
        var rejected = _installed!.ReleaseFolder == world.FolderOf(_folder) ? _otherFolder! : _folder;
        AssertRejectedDuplicate(rejected);
        Assert.Equal(_installed.Origin, world.Status(_id)!.Origin);
    }

    // ---- RH03: removal ----

    [Given("a ready widget with an open view")]
    public async Task GivenAReadyWidgetWithAnOpenView()
    {
        world.Containers.AddForeign(Unrelated, new Dictionary<string, string>());
        await world.Publish(_id);
        await world.StartLoop();
        await Eventually(() => world.Status(_id)?.State == "ready", TimeSpan.FromSeconds(10), "The widget did not become ready.");
        _installed = await world.Installation(_id);
        _observer = new Observer(world.Registry);
        Remember();
    }

    [When("its entire approved release folder is deleted")]
    public void WhenItsEntireFolderIsDeleted() => Directory.Delete(Folder, true);

    [Then("its contributions are removed within {int} seconds while live notifications are connected")]
    public async Task ThenItsContributionsAreRemovedWithin(int seconds)
    {
        var revision = world.Registry.Read().Revision;
        var elapsed = TimeSpan.Zero;
        var step = TimeSpan.FromMilliseconds(250);
        // Runtime time moves only as the scenario advances it: removal must be visible before the budget is spent.
        while (world.Status(_id)?.Origin is not null && elapsed < TimeSpan.FromSeconds(seconds))
        {
            await Task.Delay(50);
            world.Time.Advance(step);
            elapsed += step;
            await Task.Delay(50);
        }
        Assert.True(elapsed <= TimeSpan.FromSeconds(seconds));
        Assert.Null(world.Status(_id)!.Origin);
        Assert.DoesNotContain(world.Status(_id)!.State, new[] { "ready", "unavailable" });
        await _observer!.Sees(revision + 1);
    }

    [Then("its open view returns to home")]
    public void ThenItsOpenViewReturnsHome() =>
        // The shell closes a view whose widget is hidden (removing, removed or failed) or has no origin.
        Assert.Contains(world.Status(_id)!.State, new[] { "removing", "removed" });

    [Then("cleanup of its owned container, image tag and cached release is observable")]
    public async Task ThenCleanupIsObservable()
    {
        await Eventually(() => world.Status(_id)?.State == "removed", TimeSpan.FromSeconds(10), "Cleanup did not complete.");
        var effects = EffectsSince(_effectsBefore);
        Assert.Contains("rm " + _installed!.Container, effects);
        Assert.Contains("rmi " + _installed.OwnedImage, effects);
        await Eventually(() => world.Cache.Find(_installed.Id) is null, TimeSpan.FromSeconds(5), "The cached release was not deleted.");
        Assert.Contains(Logs, log => log.Id == _id && log.Message == "Container cleanup complete");
        Assert.Contains(Logs, log => log.Id == _id && log.Message == "Widget removed; image-tag cleanup complete");
    }

    [Then("no removal placeholder remains after cleanup")]
    public async Task ThenNoRemovalPlaceholderRemains()
    {
        Assert.DoesNotContain(world.Registry.Read().Widgets, widget => widget.Lifecycle is WidgetLifecycle.Removing);
        Assert.Equal("removed", world.Status(_id)!.State);
        for (var i = 0; i < 100 && (await world.Catalog.Installations(CancellationToken.None)).Count > 0; i++) await Task.Delay(20);
        Assert.Empty(await world.Catalog.Installations(CancellationToken.None));
    }

    [Then("no unrelated resource is changed")]
    public void ThenNoUnrelatedResourceIsChanged()
    {
        Assert.NotNull(world.Containers.Find(Unrelated));
        Assert.All(EffectsSince(_effectsBefore).Where(e => e.StartsWith("rm", StringComparison.Ordinal)),
            effect => Assert.True(effect == "rm " + _installed!.Container || effect == "rmi " + _installed.OwnedImage, effect));
    }

    [Given("a ready widget with an approved release folder")]
    public async Task GivenAReadyWidgetWithAFolder()
    {
        await ReadyInstallation(_id, _folder);
        _installed = await world.Installation(_id);
        Remember();
    }

    [When("^(the image|the release declaration) is removed but the folder remains$")]
    public async Task WhenAFileIsRemoved(string file)
    {
        File.Delete(Path.Combine(Folder, file == "the image" ? "image.tar" : "release.json"));
        await world.Rescan();
        await world.Rescan();
    }

    [Then("an invalid release problem is visible")]
    public void ThenAnInvalidReleaseProblemIsVisible() =>
        Assert.Single(Logs, log => log.Id == _id && log.Message == "Invalid release: files missing; running widget retained");

    [Then("the installed container is retained")]
    public async Task ThenTheInstalledContainerIsRetained()
    {
        Assert.True(world.Containers.Find(_installed!.Container)!.Running);
        Assert.DoesNotContain(EffectsSince(_effectsBefore), e => e.StartsWith("rm", StringComparison.Ordinal));
        AssertSameRecord(_installed!, await world.Installation(_id));
    }

    [Then("its healthy contributions remain usable")]
    public void ThenItsContributionsRemainUsable()
    {
        var status = world.Status(_id)!;
        Assert.Equal("ready", status.State);
        Assert.True(WidgetContractJson.SameManifest(RuntimeWorld.ManifestFor(_id), status.Manifest));
    }

    // ---- RH04: readiness ----

    [Given("two ready widgets and an open view of the first widget")]
    public async Task GivenTwoReadyWidgets()
    {
        (_id, _otherId) = ("first", "second");
        await world.Publish(_id);
        await world.Publish(_otherId);
        await world.Start();
        await world.Rescan();
        await world.Until(_id, "ready");
        await world.Until(_otherId, "ready");
        _installed = await world.Installation(_id);
        _statusBefore = world.Status(_id);
        Remember();
    }

    [When("the first widget stops responding")]
    public async Task WhenTheFirstWidgetStopsResponding()
    {
        world.Containers.Find(_installed!.Container)!.Responsive = false;
        await world.Rescan();
    }

    [Then("its entries remain visible and disabled")]
    public void ThenItsEntriesRemainVisibleAndDisabled()
    {
        var status = world.Status(_id)!;
        Assert.Equal("unavailable", status.State);
        Assert.True(WidgetContractJson.SameManifest(RuntimeWorld.ManifestFor(_id), status.Manifest));
    }

    [Then("its open view shows unavailable")]
    public void ThenItsOpenViewShowsUnavailable() =>
        // The shell keeps an unavailable widget's view open on its origin and shows it as unavailable.
        Assert.Equal(_statusBefore!.Origin, world.Status(_id)!.Origin);

    [Then("the other widget and shell remain usable")]
    public void ThenTheOtherWidgetRemainsUsable()
    {
        Assert.Equal("ready", world.Status(_otherId!)!.State);
        Assert.NotNull(world.Status(_otherId!)!.Origin);
    }

    [When("the same container responds successfully again")]
    public async Task WhenTheSameContainerRespondsAgain()
    {
        world.Containers.Find(_installed!.Container)!.Responsive = true;
        await world.Rescan();
    }

    [Then("the first widget becomes usable without reinstalling")]
    public async Task ThenTheFirstWidgetBecomesUsableWithoutReinstalling()
    {
        await world.Until(_id, "ready");
        Assert.Equal((_startsBefore, _loadsBefore), (world.Containers.Starts, world.Containers.Loads));
    }

    [Then("its installation identity and origin are unchanged")]
    public async Task ThenItsInstallationIdentityAndOriginAreUnchanged()
    {
        Assert.Equal(_installed!.Id, (await world.Installation(_id)).Id);
        Assert.Equal(_statusBefore!.Origin, world.Status(_id)!.Origin);
    }
}
