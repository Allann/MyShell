using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Hosting;
using Xunit;

namespace Runtime.Tests;

public class FaultTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TimeoutCancellationAndFailedReadinessHaveObservableCleanup(bool unhealthy)
    {
        var run = "myshell-fault-" + Guid.NewGuid().ToString("N");
        var root = Path.Combine(PodmanFixture.Workspace, "artifacts", run);
        var approved = Path.Combine(root, "approved");
        var image = "localhost/" + run + ":test";
        Directory.CreateDirectory(approved);
        try
        {
            await PodmanFixture.BuildFault(image, unhealthy);
            await using var app = RuntimeHttpTests.App(approved).WithWebHostBuilder(builder => builder
                .UseSetting("Shell:CacheFolder", Path.Combine(root, "cache")).UseSetting("Shell:ResourcePrefix", run));
            using var http = app.CreateClient();
            http.DefaultRequestHeaders.Authorization = new("Bearer", "test-secret");
            http.DefaultRequestHeaders.Add("Origin", "http://localhost");
            await PodmanFixture.Publish(Path.Combine(approved, "calculator"), image, PodmanFixture.Fault);
            JsonObject? widget = null;
            for (var i = 0; i < 130; i++)
            {
                widget = (await http.GetFromJsonAsync<JsonArray>("/api/widgets"))!.OfType<JsonObject>().FirstOrDefault();
                if (widget?["state"]?.GetValue<string>() == (unhealthy ? "failed" : "ready")) break;
                await Task.Delay(500);
            }
            Assert.Equal(unhealthy ? "failed" : "ready", widget?["state"]?.GetValue<string>());
            if (unhealthy)
            {
                Assert.NotEqual(0, (await PodmanFixture.Run("container", "exists", run + "-calculator")).Code);
                Assert.NotEqual(0, (await PodmanFixture.Run("image", "exists", "localhost/" + run + "-calculator:installed")).Code);
                await Task.Delay(300);
                Assert.Empty(Directory.GetDirectories(Path.Combine(root, "cache")));
                return;
            }
            var address = (await PodmanFixture.Run("port", run + "-calculator", "8080/tcp")).Output.Trim();
            using var probe = new HttpClient { BaseAddress = new Uri("http://" + address) };
            var result = await http.PostAsync("/api/widgets/calculator/capabilities/effect", null);
            Assert.Equal(HttpStatusCode.GatewayTimeout, result.StatusCode);
            Assert.Contains("outcome unknown", await result.Content.ReadAsStringAsync());
            await Task.Delay(3000);
            Assert.Equal(1, (await probe.GetFromJsonAsync<JsonObject>("/effects"))!["effects"]!.GetValue<int>());
            using var cancel = new CancellationTokenSource(250);
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => http.PostAsync("/api/widgets/calculator/capabilities/effect", null, cancel.Token));
            await Task.Delay(3000);
            var observed = await probe.GetFromJsonAsync<JsonObject>("/effects");
            Assert.Equal(2, observed!["effects"]!.GetValue<int>());
            Assert.True(observed["cancellations"]!.GetValue<int>() >= 2, "HTTP disconnect cancellation must reach the widget");
            await PodmanFixture.Require("stop", "--time", "1", run + "-calculator");
            Assert.Equal(HttpStatusCode.Conflict, (await http.PostAsync("/api/widgets/calculator/capabilities/effect", null)).StatusCode);
            await PodmanFixture.Require("start", run + "-calculator");
            await Task.Delay(3500);
            Assert.Equal(0, (await probe.GetFromJsonAsync<JsonObject>("/effects"))!["effects"]!.GetValue<int>());
        }
        finally
        {
            await PodmanFixture.Run("rm", "--force", run + "-calculator");
            await PodmanFixture.Run("rmi", "localhost/" + run + "-calculator:installed");
            await PodmanFixture.Run("rmi", image);
        }
    }
}
