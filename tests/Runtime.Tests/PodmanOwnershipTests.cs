using MyShell.Runtime.Domain;
using MyShell.Runtime.Infrastructure;
using Xunit;

namespace Runtime.Tests;

/// <summary>The Podman adapter at its boundary: ownership labels, inspection and listing against real containers.</summary>
public class PodmanOwnershipTests
{
    [Fact]
    public async Task LabelledContainersAreObservedRunningOrStoppedAndOnlyTheirOwnerFindsThem()
    {
        var run = "myshell-owner-" + Guid.NewGuid().ToString("N")[..12];
        var image = "localhost/" + run + ":test";
        var runtime = new PodmanContainerRuntime(new PodmanOptions(PodmanFixture.Executable, PodmanFixture.Connection));
        var owner = new RuntimeIdentity("r" + Guid.NewGuid().ToString("N")[..16]);
        var installation = new InstallationId("i" + Guid.NewGuid().ToString("N")[..16]);
        var owned = run + "-owned";
        var unlabelled = run + "-unlabelled";
        try
        {
            await PodmanFixture.BuildFault(image, unhealthy: false);
            await runtime.StartContainer(new ContainerSpec(owned, image, 8080, new Dictionary<string, string>(), OwnershipLabels.For(owner, installation)), CancellationToken.None);
            await runtime.StartContainer(new ContainerSpec(unlabelled, image, 8080, new Dictionary<string, string>(), new Dictionary<string, string>()), CancellationToken.None);

            var observed = await runtime.Inspect(owned, CancellationToken.None);
            Assert.NotNull(observed);
            Assert.True(observed.Running);
            Assert.True(OwnershipLabels.OwnedBy(observed, owner));
            Assert.Equal(installation.Value, observed.Labels[OwnershipLabels.Installation]);
            Assert.False(OwnershipLabels.OwnedBy((await runtime.Inspect(unlabelled, CancellationToken.None))!, owner));

            var listed = await runtime.ListLabelled(OwnershipLabels.Runtime, owner.Value, CancellationToken.None);
            Assert.Equal([owned], listed.Select(container => container.Name));

            await PodmanFixture.Require("stop", "--time", "1", owned);
            Assert.False((await runtime.Inspect(owned, CancellationToken.None))!.Running);
            Assert.False(Assert.Single(await runtime.ListLabelled(OwnershipLabels.Runtime, owner.Value, CancellationToken.None)).Running);

            await runtime.RemoveContainer(owned, CancellationToken.None);
            Assert.Null(await runtime.Inspect(owned, CancellationToken.None));
            Assert.Empty(await runtime.ListLabelled(OwnershipLabels.Runtime, owner.Value, CancellationToken.None));
        }
        finally
        {
            await PodmanFixture.Run("rm", "--force", "--ignore", owned);
            await PodmanFixture.Run("rm", "--force", "--ignore", unlabelled);
            await PodmanFixture.Run("rmi", "--ignore", image);
        }
    }
}
