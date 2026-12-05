using System.Net;
using Podman.Runtime;
using Xunit;
using Xunit.Abstractions;

namespace Podman.Runtime.Tests;

public sealed class ContainerLifecycleTests(ITestOutputHelper output)
{
    private readonly PodmanCli _podman = new(PodmanCliTests.Executable);
    private readonly string _connection = Environment.GetEnvironmentVariable("PODMAN_CONNECTION") ?? "myshell-spike";

    [Fact]
    public async Task ImportedWidgetsSupportIndependentLifecycleAndPersistentState()
    {
        var id = "myshell-spike-" + Guid.NewGuid().ToString("N");
        var image = "localhost/" + id + ":test";
        var peer = id + "-peer";
        var volume = id + "-data";
        var archive = Path.Combine(Workspace(), "artifacts", id + ".tar");
        try
        {
            await Run("volume", "create", volume);
            await Run("build", "--tag", image, "--file",
                Path.Combine(Workspace(), "spikes", "Podman.Widget", "Containerfile"), Workspace());
            await Run("save", "--format", "docker-archive", "--output", archive, image);
            await Run("rmi", image);
            await Run("load", "--input", archive);
            await Run("run", "--detach", "--name", id, "--publish", "127.0.0.1::8080",
                "--volume", volume + ":/data:U", image);

            var address = (await Run("port", id, "8080/tcp")).Trim();
            using var http = new HttpClient { BaseAddress = new Uri("http://" + address), Timeout = TimeSpan.FromSeconds(2) };
            await WaitForHttp(http);
            var response = await http.GetAsync("/health");

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Equal("ready", await response.Content.ReadAsStringAsync());
            Assert.Equal(string.Empty, await http.GetStringAsync("/value"));
            using var write = await http.PostAsync("/value", new StringContent("state survives replacement"));
            write.EnsureSuccessStatusCode();
            output.WriteLine("Archive imported and widget reachable at " + http.BaseAddress);

            Assert.Contains("Application started", await Run("logs", id));
            await Run("run", "--detach", "--name", peer, "--publish", "127.0.0.1::8080", image);
            var peerAddress = (await Run("port", peer, "8080/tcp")).Trim();
            using var peerHttp = new HttpClient { BaseAddress = new Uri("http://" + peerAddress), Timeout = TimeSpan.FromSeconds(2) };
            await WaitForHttp(peerHttp);

            await Run("stop", "--time", "3", id);
            var unavailable = await Record.ExceptionAsync(() => http.GetStringAsync("/health"));
            Assert.True(unavailable is HttpRequestException or TaskCanceledException,
                "A stopped widget must refuse or time out its bounded HTTP request.");
            Assert.Equal("ready", await peerHttp.GetStringAsync("/health"));
            await Run("start", id);
            var restartedAddress = (await Run("port", id, "8080/tcp")).Trim();
            using var restarted = new HttpClient { BaseAddress = new Uri("http://" + restartedAddress), Timeout = TimeSpan.FromSeconds(2) };
            await WaitForHttp(restarted);
            Assert.Equal("ready", await restarted.GetStringAsync("/health"));
            Assert.Equal("state survives replacement", await restarted.GetStringAsync("/value"));
            output.WriteLine("Stop/start leaves the second widget available.");

            await Run("rm", "--force", id);
            await Run("run", "--detach", "--name", id, "--publish", "127.0.0.1::8080",
                "--volume", volume + ":/data:U", image);
            var replacementAddress = (await Run("port", id, "8080/tcp")).Trim();
            using var replacement = new HttpClient { BaseAddress = new Uri("http://" + replacementAddress), Timeout = TimeSpan.FromSeconds(2) };
            await WaitForHttp(replacement);
            Assert.Equal("state survives replacement", await replacement.GetStringAsync("/value"));
            output.WriteLine("HTTP-written state survived replacement using the same named volume.");
        }
        finally
        {
            await Cleanup("rm", "--force", id, peer);
            await Cleanup("volume", "rm", volume);
            await Cleanup("rmi", image);
            File.Delete(archive);
            Assert.Equal(1, (await _podman.RunAsync("--connection", _connection, "container", "exists", id)).ExitCode);
            Assert.Equal(1, (await _podman.RunAsync("--connection", _connection, "container", "exists", peer)).ExitCode);
            Assert.Equal(1, (await _podman.RunAsync("--connection", _connection, "volume", "exists", volume)).ExitCode);
            Assert.Equal(1, (await _podman.RunAsync("--connection", _connection, "image", "exists", image)).ExitCode);
        }
    }

    private async Task<string> Run(params string[] arguments)
    {
        var result = await _podman.RunAsync(["--connection", _connection, .. arguments]);
        Assert.True(result.ExitCode == 0, $"Podman {arguments[0]} failed ({result.ExitCode}): {result.Error}");
        return result.Output;
    }

    private async Task Cleanup(params string[] arguments)
    {
        var result = await _podman.RunAsync(["--connection", _connection, .. arguments]);
        output.WriteLine($"Cleanup {arguments[0]}: {result.ExitCode} {result.Error.Trim()}");
    }

    private static async Task WaitForHttp(HttpClient http)
    {
        for (var attempt = 0; attempt < 50; attempt++)
        {
            try
            {
                using var response = await http.GetAsync("/health");
                return;
            }
            catch (HttpRequestException)
            {
                await Task.Delay(100);
            }
        }
        throw new TimeoutException("Widget did not expose its HTTP endpoint within five seconds.");
    }

    private static string Workspace()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(directory.FullName, "global.json")))
            directory = directory.Parent ?? throw new DirectoryNotFoundException("Cannot find the spike workspace.");
        return directory.FullName;
    }
}
