using MyShell.Runtime.Domain;
using MyShell.Runtime.Infrastructure;
using Xunit;

namespace Runtime.Tests;

/// <summary>The Podman adapter's published address, against a real container.</summary>
public class PodmanPublishedAddressTests
{
    [Fact]
    public async Task RegressionAContainerWithoutAPublishedPortHasNoAddressInsteadOfAnUnparsableOne()
    {
        // Start-up crashed when `podman port` printed nothing for a container that was not serving yet: the address
        // became "http://" and the health probe threw UriFormatException, which stopped the runtime.
        var run = "myshell-port-" + Guid.NewGuid().ToString("N")[..12];
        var image = "localhost/" + run + ":test";
        var runtime = new PodmanContainerRuntime(new PodmanOptions(PodmanFixture.Executable, PodmanFixture.Connection));
        try
        {
            await PodmanFixture.BuildFault(image, unhealthy: false);
            await runtime.StartContainer(new ContainerSpec(run, image, 8080, new Dictionary<string, string>(), new Dictionary<string, string>()), CancellationToken.None);

            var address = await runtime.PublishedAddress(run, 8080, CancellationToken.None);
            Assert.True(Uri.TryCreate(address, UriKind.Absolute, out var uri) && uri.Port > 0, address);

            await PodmanFixture.Require("stop", "--time", "1", run);
            await Assert.ThrowsAsync<InvalidOperationException>(() => runtime.PublishedAddress(run, 8080, CancellationToken.None));
        }
        finally
        {
            await PodmanFixture.Run("rm", "--force", "--ignore", run);
            await PodmanFixture.Run("rmi", "--ignore", image);
        }
    }
}
