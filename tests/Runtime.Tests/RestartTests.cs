using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace Runtime.Tests;

/// <summary>Restart reconciliation against real Podman: the same cache folder and prefix across runtime instances.</summary>
public class RestartTests
{
    [Fact]
    public async Task RestartsReuseRecreateAndUninstallTheSameInstallation()
    {
        var run = "myshell-restart-" + Guid.NewGuid().ToString("N")[..12];
        var root = Path.Combine(PodmanFixture.Workspace, "artifacts", run);
        var approved = Path.Combine(root, "approved");
        var folder = Path.Combine(approved, "calculator");
        var image = "localhost/" + run + ":test";
        Directory.CreateDirectory(approved);
        WebApplicationFactory<MyShell.Runtime.Program> Runtime() => RuntimeHttpTests.App(approved).WithWebHostBuilder(builder => builder
            .UseSetting("Shell:CacheFolder", Path.Combine(root, "cache")).UseSetting("Shell:ResourcePrefix", run));
        try
        {
            await PodmanFixture.BuildCalculator(image);
            await PodmanFixture.Publish(folder, image, PodmanFixture.Calculator);

            string origin, container, firstId;
            await using (var first = Runtime())
            {
                var ready = await Ready(first);
                (origin, container) = (ready["origin"]!.GetValue<string>(), ready["container"]!.GetValue<string>());
                firstId = await ContainerId(container);
            }
            Assert.Equal("true", await State(container, "{{.State.Running}}"));

            // Restart with the container still running: it is adopted, not replaced or restarted.
            var startedAt = await State(container, "{{.State.StartedAt}}");
            await using (var second = Runtime())
            {
                var ready = await Ready(second);
                Assert.Equal((origin, container), (ready["origin"]!.GetValue<string>(), ready["container"]!.GetValue<string>()));
                await Evaluates(second);
            }
            Assert.Equal((firstId, startedAt), (await ContainerId(container), await State(container, "{{.State.StartedAt}}")));

            // Restart after the container was removed externally: recreated from the verified cache, same origin.
            await PodmanFixture.Require("rm", "--force", container);
            await using (var third = Runtime())
            {
                var ready = await Ready(third);
                Assert.Equal((origin, container), (ready["origin"]!.GetValue<string>(), ready["container"]!.GetValue<string>()));
                await Evaluates(third);
            }
            Assert.NotEqual(firstId, await ContainerId(container));

            // Release folder deleted while stopped: uninstalled at start-up, owned resources cleaned up.
            Directory.Delete(folder, true);
            await using (var fourth = Runtime())
            {
                using var http = Client(fourth);
                // Wait for the whole uninstall (container, image tag, cached release) before stopping this runtime:
                // stopping earlier would cancel it, leaving the rest for the next start to finish.
                var releases = Path.Combine(root, "cache", "releases");
                for (var i = 0; i < 150 && ((await PodmanFixture.OwnedContainers(run)).Length > 0 || (await PodmanFixture.OwnedImages(run)).Length > 0
                    || Directory.GetDirectories(releases).Length > 0); i++) await Task.Delay(100);
                Assert.Empty(await http.GetFromJsonAsync<JsonArray>("/api/widgets") ?? []);
            }
            Assert.Empty(await PodmanFixture.OwnedContainers(run));
            Assert.Empty(await PodmanFixture.OwnedImages(run));
            Assert.Empty(Directory.GetDirectories(Path.Combine(root, "cache", "releases")));
        }
        finally
        {
            await PodmanFixture.RemoveOwned(run);
            await PodmanFixture.Run("rmi", "--ignore", image);
        }
    }

    private static HttpClient Client(WebApplicationFactory<MyShell.Runtime.Program> app)
    {
        var http = app.CreateClient();
        http.DefaultRequestHeaders.Authorization = new("Bearer", "test-secret");
        http.DefaultRequestHeaders.Add("Origin", "http://localhost");
        return http;
    }

    private static async Task<JsonObject> Ready(WebApplicationFactory<MyShell.Runtime.Program> app)
    {
        using var http = Client(app);
        for (var i = 0; i < 120; i++)
        {
            var widgets = (await http.GetFromJsonAsync<JsonArray>("/api/widgets"))!.OfType<JsonObject>().ToArray();
            if (widgets.Any(w => w["state"]?.GetValue<string>() == "failed")) Assert.Fail(new JsonArray([.. widgets.Select(w => w.DeepClone())]).ToJsonString());
            if (widgets.SingleOrDefault(w => w["state"]?.GetValue<string>() == "ready") is { } ready) return ready;
            await Task.Delay(500);
        }
        throw new TimeoutException("The calculator did not become ready: " + await http.GetStringAsync("/api/logs"));
    }

    private static async Task Evaluates(WebApplicationFactory<MyShell.Runtime.Program> app)
    {
        using var http = Client(app);
        var evaluated = await http.PostAsJsonAsync("/api/widgets/calculator/capabilities/evaluate", new { left = "2", @operator = "+", right = "3" });
        evaluated.EnsureSuccessStatusCode();
        Assert.Equal("5", (await evaluated.Content.ReadFromJsonAsync<JsonObject>())!["result"]!.GetValue<string>());
    }

    private static Task<string> ContainerId(string container) => State(container, "{{.Id}}");

    private static async Task<string> State(string container, string format)
    {
        var result = await PodmanFixture.Run("container", "inspect", "--format", format, container);
        Assert.True(result.Code == 0, result.Output);
        return result.Output.Trim();
    }
}
