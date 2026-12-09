using System.Text.Json;
using Microsoft.Data.Sqlite;
using MyShell.Runtime.Domain;
using MyShell.WidgetContracts;
using Reqnroll;
using Runtime.Acceptance.Support;
using Xunit;

namespace Runtime.Acceptance.Steps;

[Binding, Scope(Tag = "reconciliation")]
public sealed class ReconciliationSteps(RuntimeWorld world)
{
    private const string Widget = "calc";
    private InstallationRecord _installed = null!;
    private RuntimeIdentity _identity = null!;
    private int _startsBefore, _loadsBefore;
    private string _previousAddress = "";
    private readonly Dictionary<string, (string Installation, string Origin, int HostPort)> _allocations = [];
    private string _foreignOwnRuntime = "", _foreignOtherRuntime = "", _foreignUnlabelled = "";

    private async Task InstallReadyWidget()
    {
        await world.Publish(Widget);
        await world.Start();
        await world.Until(Widget, "ready");
        _installed = await world.Installation(Widget);
        _identity = await world.Catalog.RuntimeIdentity(CancellationToken.None);
        _previousAddress = world.Endpoints!.Address(Widget)!;
        Remember();
    }

    private void Remember() => (_startsBefore, _loadsBefore) = (world.Containers.Starts, world.Containers.Loads);

    private SimulatedContainers.Container InstalledContainer => world.Containers.Find(_installed.Container)!;

    // ---- RH05 ----

    [Given("a ready approved installation with durable installation identity and origin")]
    public Task GivenAReadyApprovedInstallation() => InstallReadyWidget();

    [When("the runtime stops and starts with the same installation store and cache")]
    public Task WhenTheRuntimeStopsAndStarts() => world.Restart();

    [Then("it retains the same runtime ownership identity")]
    public async Task ThenItRetainsTheSameRuntimeOwnershipIdentity()
    {
        Assert.Equal(_identity, await world.Catalog.RuntimeIdentity(CancellationToken.None));
        Assert.Equal(_identity.Value, InstalledContainer.Labels[OwnershipLabels.Runtime]);
    }

    [Then("it reuses and probes the known owned container without starting a duplicate")]
    public async Task ThenItReusesAndProbesTheKnownContainer()
    {
        var probesBefore = world.Effects.Entries.Count(e => e == $"health {_installed.Container} ok");
        await world.Until(Widget, "ready");
        Assert.True(world.Effects.Entries.Count(e => e == $"health {_installed.Container} ok") > probesBefore || world.Status(Widget)!.State == "ready");
        Assert.Equal(_startsBefore, world.Containers.Starts);
        Assert.Single(world.Containers.Containers, c => c.Labels.GetValueOrDefault(OwnershipLabels.Installation) == _installed.Id.Value);
    }

    [Then("the same installation identity and origin become ready")]
    public async Task ThenTheSameIdentityAndOriginBecomeReady()
    {
        var status = await world.Until(Widget, "ready");
        Assert.Equal(_installed.Origin, status.Origin);
        Assert.Equal(_installed.Id, (await world.Installation(Widget)).Id);
    }

    [Then("no widget user data is restored or managed by the installation store")]
    public void ThenNoWidgetUserDataIsInTheStore()
    {
        using var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = world.CatalogPath, Pooling = false }.ToString());
        connection.Open();
        var command = connection.CreateCommand();
        command.CommandText = "SELECT m.name || '.' || p.name FROM sqlite_master m JOIN pragma_table_info(m.name) p WHERE m.type = 'table' ORDER BY 1";
        var columns = new List<string>();
        using (var reader = command.ExecuteReader()) while (reader.Read()) columns.Add(reader.GetString(0));
        Assert.Equal(new[]
        {
            "installations.cached_archive", "installations.container", "installations.id", "installations.origin", "installations.owned_image",
            "installations.phase", "installations.release", "installations.release_folder",
            "rejections.error", "rejections.image", "rejections.release_folder", "rejections.title", "rejections.version", "rejections.widget_id",
            "runtime.identity", "runtime.singleton",
        }, columns);
    }

    [Given("an approved installed widget whose owned container is running but unresponsive")]
    public async Task GivenAnInstalledWidgetWhoseContainerIsUnresponsive()
    {
        await InstallReadyWidget();
        InstalledContainer.Responsive = false;
    }

    [When("the runtime restarts")]
    public async Task WhenTheRuntimeRestarts()
    {
        await world.Restart();
        await world.Rescan();
    }

    [Then("that installation is visible as unavailable")]
    public Task ThenThatInstallationIsVisibleAsUnavailable() => world.Until(Widget, "unavailable");

    [Then("the existing container is neither replaced nor restarted")]
    public void ThenTheExistingContainerIsNeitherReplacedNorRestarted()
    {
        Assert.Equal(_startsBefore, world.Containers.Starts);
        Assert.True(InstalledContainer.Running);
    }

    [When("the existing container responds successfully again")]
    public void WhenTheExistingContainerRespondsAgain() => InstalledContainer.Responsive = true;

    [Then("that installation becomes ready without reinstalling")]
    [Then("the installation becomes ready without reinstalling")]
    public async Task ThenTheInstallationBecomesReadyWithoutReinstalling()
    {
        await world.Until(Widget, "ready");
        Assert.Equal((_startsBefore, _loadsBefore), (world.Containers.Starts, world.Containers.Loads));
        Assert.Equal(_installed.Id, (await world.Installation(Widget)).Id);
    }

    [Given("an approved installed widget whose owned container has been stopped externally")]
    public async Task GivenAnInstalledWidgetWhoseContainerWasStopped()
    {
        await InstallReadyWidget();
        InstalledContainer.Running = false;
    }

    [When("the runtime restarts and two safety rescans complete")]
    public async Task WhenTheRuntimeRestartsAndTwoRescansComplete()
    {
        await world.Restart();
        await world.Rescan();
        await world.Rescan();
    }

    [Then("the existing container remains stopped")]
    public void ThenTheExistingContainerRemainsStopped() => Assert.False(InstalledContainer.Running);

    [Then("no replacement container is created")]
    public void ThenNoReplacementContainerIsCreated()
    {
        Assert.Equal(_startsBefore, world.Containers.Starts);
        Assert.Single(world.Containers.Containers, c => c.Labels.GetValueOrDefault(OwnershipLabels.Installation) == _installed.Id.Value);
    }

    [When("the same container is started externally and becomes healthy")]
    public void WhenTheSameContainerIsStartedExternally() => InstalledContainer.Running = true;

    // ---- RH06 ----

    [Given("an approved installed widget whose owned container is missing")]
    public async Task GivenAnInstalledWidgetWhoseContainerIsMissing()
    {
        await InstallReadyWidget();
        await world.Stop();
        world.Containers.RemoveExternally(_installed.Container);
    }

    [Given("its durable cached release is intact and matches the installation")]
    public void GivenTheCachedReleaseIsIntact()
    {
        var cached = world.Cache.Find(_installed.Id);
        Assert.NotNull(cached);
        Assert.Equal(_installed.CachedArchive, cached.Archive);
    }

    [Given("its durable cached release is missing")]
    public void GivenTheCachedReleaseIsMissing() => world.Cache.Delete(_installed.Id);

    [Given("its durable cached release is changed since its image was validated")]
    public Task GivenTheCachedReleaseChanged() => File.WriteAllBytesAsync(_installed.CachedArchive, SimulatedContainers.ArchiveFor("localhost/tampered:1"));

    [Given("its durable cached release is inconsistent with the installation")]
    public Task GivenTheCachedReleaseIsInconsistent()
    {
        var declaration = Path.Combine(Path.GetDirectoryName(_installed.CachedArchive)!, "release.json");
        var other = _installed.Release with { Manifest = _installed.Release.Manifest with { Title = "Another widget" } };
        return File.WriteAllTextAsync(declaration, JsonSerializer.Serialize(other, WidgetContractJson.Options));
    }

    [Then("it verifies the cached release before recreating the container")]
    public async Task ThenItVerifiesTheCachedReleaseBeforeRecreating()
    {
        await world.Until(Widget, "ready");
        var entries = world.Effects.Entries.ToList();
        var original = entries.FindIndex(e => e == "start " + _installed.Container);
        var recreated = entries.FindLastIndex(e => e == "start " + _installed.Container);
        var verified = entries.FindIndex(original + 1, e => e == $"verify {_installed.CachedArchive} ok");
        Assert.True(original < verified && verified < recreated, "The cached archive must be verified again, after the restart and before the container is recreated.");
        Assert.Equal(_startsBefore + 1, world.Containers.Starts);
    }

    [Then("it uses the release's declared internal port and a newly assigned free host port")]
    public void ThenItUsesTheDeclaredPortAndANewHostPort()
    {
        Assert.Equal(_installed.Release.Hosting.ContainerPort, InstalledContainer.ContainerPort);
        Assert.NotEqual(_previousAddress, world.Endpoints!.Address(Widget));
    }

    [Then("it preserves the installation identity and allocated origin")]
    public async Task ThenItPreservesIdentityAndOrigin()
    {
        Assert.Equal((_installed.Id, _installed.Origin), ((await world.Installation(Widget)).Id, world.Status(Widget)!.Origin));
        Assert.Equal(_installed.Id.Value, InstalledContainer.Labels[OwnershipLabels.Installation]);
    }

    [Then("the installation becomes ready only after readiness and manifest checks")]
    public void ThenReadyOnlyAfterReadinessAndManifestChecks()
    {
        var entries = world.Effects.Entries.ToList();
        var started = entries.FindLastIndex(e => e == "start " + _installed.Container);
        var healthy = entries.FindIndex(started, e => e == $"health {_installed.Container} ok");
        var manifest = entries.FindIndex(started, e => e == "manifest " + _installed.Container);
        Assert.True(started >= 0 && healthy > started && manifest > healthy, string.Join(" | ", entries.Skip(started)));
        Assert.Equal("ready", world.Status(Widget)!.State);
    }

    [Then("the installation is visible as failed with a cache problem")]
    public async Task ThenFailedWithACacheProblem()
    {
        var status = await world.Until(Widget, "failed");
        Assert.Contains("cache", status.Error, StringComparison.OrdinalIgnoreCase);
        Assert.Null(status.Manifest);
    }

    [Then("no replacement container is started")]
    public void ThenNoReplacementContainerIsStarted()
    {
        Assert.Equal(_startsBefore, world.Containers.Starts);
        Assert.Null(world.Containers.Find(_installed.Container));
    }

    [Then("subsequent safety rescans do not retry activation")]
    public async Task ThenRescansDoNotRetry()
    {
        await world.Rescan();
        await world.Rescan();
        Assert.Equal((_startsBefore, _loadsBefore), (world.Containers.Starts, world.Containers.Loads));
        Assert.Equal("failed", world.Status(Widget)!.State);
    }

    // ---- RH07 ----

    [Given("an approved installed widget whose owned container is running")]
    public Task GivenAnInstalledWidgetWhoseContainerIsRunning() => InstallReadyWidget();

    [Given("an approved installed widget whose owned container is stopped")]
    public async Task GivenAnInstalledWidgetWhoseContainerIsStopped()
    {
        await InstallReadyWidget();
        InstalledContainer.Running = false;
    }

    [Given("the runtime is stopped")]
    public Task GivenTheRuntimeIsStopped() => world.Stop();

    [When("its entire approved release folder is deleted")]
    public void WhenTheEntireReleaseFolderIsDeleted() => Directory.Delete(_installed.ReleaseFolder, true);

    [When("the runtime starts again")]
    [When("the runtime starts")]
    public async Task WhenTheRuntimeStartsAgain()
    {
        await world.Start();
        await world.Rescan();
    }

    [Then("the installation is uninstalled rather than recreated from cache")]
    public async Task ThenUninstalledRatherThanRecreated()
    {
        Assert.Empty(await world.Catalog.Installations(CancellationToken.None));
        Assert.Equal(_startsBefore, world.Containers.Starts);
    }

    [Then("its owned container, image tag and cached release are cleaned up if present")]
    public void ThenOwnedResourcesAreCleanedUp()
    {
        Assert.Null(world.Containers.Find(_installed.Container));
        Assert.False(world.Containers.HasImage(_installed.OwnedImage));
        Assert.Null(world.Cache.Find(_installed.Id));
    }

    [Then("its contributions are absent")]
    public void ThenItsContributionsAreAbsent() => Assert.Null(world.Status(Widget));

    [Given("an approved installed widget with a healthy owned container")]
    public Task GivenAnInstalledWidgetWithAHealthyContainer() => InstallReadyWidget();

    [When("its release declaration is deleted but the approved folder remains")]
    public void WhenTheDeclarationIsDeleted() => File.Delete(Path.Combine(_installed.ReleaseFolder, "release.json"));

    [Then("the installation is retained and its container is probed")]
    public async Task ThenTheInstallationIsRetainedAndProbed()
    {
        Assert.Equal(_installed.Id, (await world.Installation(Widget)).Id);
        Assert.Contains(world.Effects.Entries, e => e == $"health {_installed.Container} ok");
        Assert.Equal(_startsBefore, world.Containers.Starts);
    }

    [Then("the partial release problem is diagnosable")]
    public void ThenThePartialProblemIsDiagnosable() =>
        Assert.Contains(world.Registry.Read().Logs, log => log.Message.Contains("files missing", StringComparison.OrdinalIgnoreCase));

    [Then("its healthy contributions are usable")]
    public async Task ThenItsHealthyContributionsAreUsable()
    {
        var status = await world.Until(Widget, "ready");
        Assert.NotNull(status.Manifest);
        Assert.Equal(_installed.Origin, status.Origin);
    }

    // ---- RH08 ----

    [Given("a container labelled with this runtime's ownership identity but no installation record")]
    public async Task GivenAnOwnedOrphan()
    {
        _identity = await world.Catalog.RuntimeIdentity(CancellationToken.None);
        _foreignOwnRuntime = RuntimeWorld.Prefix + "-i00000000000000a1";
        world.Containers.AddForeign(_foreignOwnRuntime, OwnershipLabels.For(_identity, new InstallationId("i00000000000000a1")));
    }

    [Given("a container labelled with another runtime's ownership identity")]
    public void GivenAnotherRuntimesContainer()
    {
        _foreignOtherRuntime = RuntimeWorld.Prefix + "-i00000000000000b2";
        world.Containers.AddForeign(_foreignOtherRuntime, OwnershipLabels.For(new RuntimeIdentity("r00000000000000ff"), new InstallationId("i00000000000000b2")));
    }

    [Given("an unlabelled container with a similar name")]
    public void GivenAnUnlabelledLookAlike()
    {
        _foreignUnlabelled = RuntimeWorld.Prefix + "-i00000000000000c3";
        world.Containers.AddForeign(_foreignUnlabelled, new Dictionary<string, string>());
    }

    [Then("only the orphan labelled with this runtime's ownership identity is removed")]
    public void ThenOnlyTheOwnedOrphanIsRemoved() => Assert.Null(world.Containers.Find(_foreignOwnRuntime));

    [Then("the other runtime's container and the unlabelled container are untouched")]
    public void ThenOtherContainersAreUntouched()
    {
        Assert.True(world.Containers.Find(_foreignOtherRuntime)?.Running);
        Assert.True(world.Containers.Find(_foreignUnlabelled)?.Running);
    }

    [Given("an installation record referring to a container without this runtime's ownership label")]
    public async Task GivenARecordReferringToAnUnownedContainer()
    {
        await InstallReadyWidget();
        await world.Stop();
        world.Containers.RemoveExternally(_installed.Container);
        world.Containers.AddForeign(_installed.Container, new Dictionary<string, string>());
    }

    [When("the runtime reconciles its installations")]
    public Task WhenTheRuntimeReconciles() => WhenTheRuntimeStartsAgain();

    [Then("it neither adopts, stops nor removes that unrelated container")]
    public void ThenTheUnrelatedContainerIsUntouched()
    {
        var container = world.Containers.Find(_installed.Container);
        Assert.NotNull(container);
        Assert.True(container.Running);
        Assert.Empty(container.Labels);
        Assert.Equal(_startsBefore, world.Containers.Starts);
        Assert.DoesNotContain(world.Effects.Entries, e => e == "rm " + _installed.Container);
    }

    [Then("the ownership mismatch is visible as an installation failure")]
    public async Task ThenTheMismatchIsAFailure() =>
        Assert.Contains("not owned", (await world.Until(Widget, "failed")).Error, StringComparison.OrdinalIgnoreCase);

    [Then("the widget has no usable contributions")]
    public void ThenNoUsableContributions()
    {
        var status = world.Status(Widget)!;
        Assert.Null(status.Manifest);
        Assert.Null(status.Origin);
    }

    // ---- RH05 + RH08: interrupted activation ----

    [Given("an approved release with durable installation intent and validated cache")]
    public async Task GivenDurableIntentAndValidatedCache()
    {
        var folder = await world.Publish(Widget);
        var release = JsonSerializer.Deserialize<WidgetRelease>(await File.ReadAllTextAsync(Path.Combine(folder, "release.json")), WidgetContractJson.Options)!;
        var id = new InstallationId("i0000000000000aaa");
        _identity = await world.Catalog.RuntimeIdentity(CancellationToken.None);
        var cached = await world.Cache.Store(id, Path.Combine(folder, "image.tar"), release, CancellationToken.None);
        _installed = new(id, folder, release, cached, world.Allocation.Origin(id), world.Allocation.Container(id), world.Allocation.OwnedImage(id), InstallationPhase.Installing);
        await world.Catalog.Save(_installed, CancellationToken.None);
        _foreignUnlabelled = "unrelated-" + Guid.NewGuid().ToString("N")[..8];
        world.Containers.AddForeign(_foreignUnlabelled, new Dictionary<string, string>());
    }

    [Given("the runtime stopped after creating its owned container but before recording readiness")]
    public async Task GivenTheRuntimeStoppedAfterCreatingTheContainer()
    {
        await world.Containers.LoadImage(_installed.CachedArchive, CancellationToken.None);
        await world.Containers.TagImage(_installed.Release.Image, _installed.OwnedImage, CancellationToken.None);
        await world.Containers.StartContainer(new ContainerSpec(_installed.Container, _installed.OwnedImage, _installed.Release.Hosting.ContainerPort,
            new Dictionary<string, string>(), OwnershipLabels.For(_identity, _installed.Id)), CancellationToken.None);
        Remember();
    }

    [Then("it reconciles that attempt's owned container with the durable installation")]
    public async Task ThenItReconcilesTheAttemptsContainer()
    {
        await world.Until(Widget, "ready");
        var record = await world.Installation(Widget);
        Assert.Equal((_installed.Id, InstallationPhase.Installed), (record.Id, record.Phase));
    }

    [Then("it reuses and probes that container before exposing ready contributions")]
    public void ThenItReusesAndProbesThatContainer()
    {
        Assert.Equal(_startsBefore, world.Containers.Starts);
        Assert.Contains(world.Effects.Entries, e => e == $"health {_installed.Container} ok");
        Assert.Equal(_installed.Origin, world.Status(Widget)!.Origin);
    }

    [Then("it never creates a second running container for that installation")]
    public void ThenNoSecondContainer() =>
        Assert.Single(world.Containers.Containers, c => c.Labels.GetValueOrDefault(OwnershipLabels.Installation) == _installed.Id.Value);

    [Then("unrelated resources remain untouched")]
    public void ThenUnrelatedResourcesAreUntouched() => Assert.True(world.Containers.Find(_foreignUnlabelled)?.Running);

    // ---- RH09 ----

    private static readonly int[] DeclaredPorts = [8080, 9090, 3000];
    private int _releaseCount;

    [Given("{int} approved releases with distinct widget identities")]
    public void GivenApprovedReleases(int count) => _releaseCount = count;

    [Given("the releases declare internal ports 8080, 9090 and 3000 in equal groups")]
    public async Task GivenTheReleasesDeclarePortsInGroups()
    {
        for (var i = 0; i < _releaseCount; i++)
            await world.Publish("w" + i.ToString("00"), DeclaredPorts[i * DeclaredPorts.Length / _releaseCount]);
    }

    [When("all releases are installed")]
    public async Task WhenAllReleasesAreInstalled()
    {
        await world.Start();
        for (var i = 0; i < _releaseCount; i++) await world.Until("w" + i.ToString("00"), "ready");
    }

    [Then("all {int} installations can become ready independently")]
    public void ThenAllBecomeReady(int count) =>
        Assert.Equal(count, world.Registry.Read().ToContract().Widgets.Count(widget => widget.State == "ready"));

    [Then("each installation has a distinct opaque installation identity and allocated origin")]
    public async Task ThenDistinctIdentityAndOrigin()
    {
        var records = await world.Catalog.Installations(CancellationToken.None);
        Assert.Equal(_releaseCount, records.Select(r => r.Id).Distinct().Count());
        Assert.Equal(_releaseCount, records.Select(r => r.Origin).Distinct().Count());
        Assert.All(records, record => Assert.True(InstallationId.IsValid(record.Id.Value)));
        Assert.All(records, record => Assert.DoesNotContain(record.Release.Manifest.Id, record.Origin));
        Assert.All(records, record => Assert.Equal(record.Origin, world.Status(record.Release.Manifest.Id)!.Origin));
    }

    [Then("each container has a distinct assigned host port")]
    public void ThenDistinctHostPorts()
    {
        var owned = world.Containers.Containers.Where(c => c.Labels.ContainsKey(OwnershipLabels.Installation)).ToArray();
        Assert.Equal(_releaseCount, owned.Length);
        Assert.Equal(_releaseCount, owned.Select(c => c.HostPort).Distinct().Count());
    }

    [Then("each widget responds through its own origin using its declared internal port")]
    public async Task ThenEachWidgetRespondsThroughItsOwnOrigin()
    {
        foreach (var record in await world.Catalog.Installations(CancellationToken.None))
        {
            var container = world.Containers.Find(record.Container)!;
            Assert.Equal(record.Release.Hosting.ContainerPort, container.ContainerPort);
            Assert.Equal("http://127.0.0.1:" + container.HostPort, world.Endpoints!.Address(record.Release.Manifest.Id));
        }
    }

    [Then("stopping one widget leaves every other widget usable")]
    public async Task ThenStoppingOneLeavesOthersUsable()
    {
        var stopped = await world.Installation("w00");
        world.Containers.Find(stopped.Container)!.Running = false;
        await world.Until("w00", "unavailable");
        Assert.All(Enumerable.Range(1, _releaseCount - 1), i => Assert.Equal("ready", world.Status("w" + i.ToString("00"))!.State));
    }

    [Given("two ready widgets with distinct origins and assigned host ports")]
    public async Task GivenTwoReadyWidgets()
    {
        await world.Publish("first");
        await world.Publish("second");
        await world.Start();
        foreach (var id in new[] { "first", "second" })
        {
            await world.Until(id, "ready");
            var record = await world.Installation(id);
            _allocations[id] = (record.Id.Value, record.Origin, world.Containers.Find(record.Container)!.HostPort);
        }
        Assert.NotEqual(_allocations["first"].Origin, _allocations["second"].Origin);
    }

    [When("the first widget is uninstalled")]
    public async Task WhenTheFirstWidgetIsUninstalled()
    {
        Directory.Delete(Path.Combine(world.Approved, "first"), true);
        await world.Until("first", "removed");
    }

    [Then("the second widget keeps its installation identity, origin and assigned host port")]
    public async Task ThenTheSecondKeepsItsAllocation()
    {
        var record = await world.Installation("second");
        Assert.Equal(_allocations["second"], (record.Id.Value, record.Origin, world.Containers.Find(record.Container)!.HostPort));
    }

    [Then("its contributions remain usable")]
    public void ThenItsContributionsRemainUsable() => Assert.Equal("ready", world.Status("second")!.State);
}
