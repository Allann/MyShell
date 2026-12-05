using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Hosting;
using Xunit;

namespace Runtime.Tests;

public class PendingRemovalTests
{
    [Fact]
    public async Task RemovingAnUnreadyReleaseDoesNotWaitForItsReadinessTimeout()
    {
        var run = "myshell-pending-" + Guid.NewGuid().ToString("N");
        var root = Path.Combine(PodmanFixture.Workspace, "artifacts", run);
        var approved = Path.Combine(root, "approved");
        var image = "localhost/" + run + ":test";
        Directory.CreateDirectory(approved);
        try
        {
            await PodmanFixture.BuildFault(image, unhealthy: true);
            await using var app = RuntimeHttpTests.App(approved).WithWebHostBuilder(builder => builder
                .UseSetting("Shell:CacheFolder", Path.Combine(root, "cache")).UseSetting("Shell:ResourcePrefix", run));
            using var http = app.CreateClient();
            http.DefaultRequestHeaders.Authorization = new("Bearer", "test-secret");
            var folder = Path.Combine(approved, "calculator");
            await PodmanFixture.Publish(folder, image, PodmanFixture.Fault);
            for (var i = 0; i < 100; i++)
            {
                var widgets = await http.GetFromJsonAsync<JsonArray>("/api/widgets");
                if (widgets!.Any(w => w?["container"] is not null && w?["state"]?.GetValue<string>() == "starting")) break;
                await Task.Delay(200);
            }
            Assert.Contains("starting", await http.GetStringAsync("/api/widgets"));
            Directory.Delete(folder, true);
            await Task.Delay(6500);
            var state = (await http.GetFromJsonAsync<JsonArray>("/api/widgets"))!.Single()!["state"]!.GetValue<string>();
            Assert.Contains(state, new[] { "removing", "removed" });
            await Task.Delay(2500);
            Assert.NotEqual(0, (await PodmanFixture.Run("container", "exists", run + "-calculator")).Code);
            Assert.Contains("removed", await http.GetStringAsync("/api/widgets"));
        }
        finally
        {
            await PodmanFixture.Run("rm", "--force", run + "-calculator");
            await PodmanFixture.Run("rmi", "localhost/" + run + "-calculator:installed");
            await PodmanFixture.Run("rmi", image);
        }
    }
}
