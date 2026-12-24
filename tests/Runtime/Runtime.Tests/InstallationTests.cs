using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Hosting;
using Xunit;

namespace Runtime.Tests;

public class InstallationTests
{
    [Fact]
    public async Task CompleteReleaseImportsStartsAndRespondsReady()
    {
        var run = "myshell-test-" + Guid.NewGuid().ToString("N");
        var root = Path.Combine(PodmanFixture.Workspace, "artifacts", run);
        var approved = Path.Combine(root, "approved");
        var image = "localhost/" + run + ":test";
        Directory.CreateDirectory(approved);
        try
        {
            await PodmanFixture.BuildCalculator(image);
            await using var app = RuntimeHttpTests.App(approved).WithWebHostBuilder(builder => builder
                .UseSetting("Shell:CacheFolder", Path.Combine(root, "cache"))
                .UseSetting("Shell:ResourcePrefix", run));
            using var http = app.CreateClient();
            http.DefaultRequestHeaders.Authorization = new("Bearer", "test-secret");
            await PodmanFixture.Publish(Path.Combine(approved, "calculator"), image, PodmanFixture.Calculator);
            JsonObject? ready = null;
            for (var i = 0; i < 120 && ready is null; i++)
            {
                var widgets = await http.GetFromJsonAsync<JsonArray>("/api/widgets");
                ready = widgets!.OfType<JsonObject>().FirstOrDefault(w => w["state"]?.GetValue<string>() == "ready");
                if (widgets!.Any(w => w?["state"]?.GetValue<string>() == "failed"))
                    Assert.Fail(widgets!.ToJsonString());
                await Task.Delay(500);
            }
            Assert.NotNull(ready);
            Assert.Equal("calculator", ready["id"]!.GetValue<string>());
            Assert.Equal("Calculator", ready["manifest"]!["title"]!.GetValue<string>());
            using var frameHttp = app.CreateClient();
            frameHttp.DefaultRequestHeaders.Host = new Uri(ready["origin"]!.GetValue<string>()).Authority;
            // The shell signs in first; an embedded page then carries the session cookie.
            using var signIn = new HttpRequestMessage(HttpMethod.Post, "/api/session") { Headers = { { "Origin", "http://localhost" } } };
            using var signedIn = await http.SendAsync(signIn);
            frameHttp.DefaultRequestHeaders.Add("Cookie", signedIn.Headers.GetValues("Set-Cookie").Single().Split(';')[0]);
            var servedManifest = await frameHttp.GetFromJsonAsync<JsonObject>("/widget.json");
            Assert.Equal("calculator", servedManifest!["id"]!.GetValue<string>());
            var bootstrap = await frameHttp.GetFromJsonAsync<JsonObject>("/presentation/bootstrap");
            Assert.Equal("http://localhost", bootstrap!["shellOrigin"]!.GetValue<string>());
            Assert.Equal(System.Net.HttpStatusCode.NotFound, (await frameHttp.GetAsync("/api/widgets")).StatusCode);
            Assert.Contains("frame-ancestors http://localhost", (await frameHttp.GetAsync("/health")).Headers.GetValues("Content-Security-Policy").Single());
            Assert.Contains("ready", (await http.GetStringAsync("/api/logs")).ToLowerInvariant());
            Assert.Equal("evaluate", ready["manifest"]!["capabilities"]![0]!["id"]!.GetValue<string>());
            http.DefaultRequestHeaders.Add("Origin", "http://localhost");
            var evaluated = await http.PostAsJsonAsync("/api/widgets/calculator/capabilities/evaluate", new { left = "2", @operator = "+", right = "3" });
            evaluated.EnsureSuccessStatusCode();
            Assert.Equal("5", (await evaluated.Content.ReadFromJsonAsync<JsonObject>())!["result"]!.GetValue<string>());
            var problem = await http.PostAsJsonAsync("/api/widgets/calculator/capabilities/evaluate", new { left = "1", @operator = "/", right = "0" });
            Assert.Equal(System.Net.HttpStatusCode.BadRequest, problem.StatusCode);
            Assert.Equal("divide_by_zero", (await problem.Content.ReadFromJsonAsync<JsonObject>())!["code"]!.GetValue<string>());
            Assert.Equal(System.Net.HttpStatusCode.NotFound, (await http.PostAsync("/api/widgets/calculator/capabilities/undeclared", null)).StatusCode);
            var container = await PodmanFixture.OwnedContainer(run);
            Assert.Equal(container, ready["container"]!.GetValue<string>());
            Assert.DoesNotContain("calculator", new Uri(ready["origin"]!.GetValue<string>()).Host);
            await PodmanFixture.Require("stop", "--time", "1", container);
            for (var i = 0; i < 70 && !(await http.GetStringAsync("/api/widgets")).Contains("unavailable"); i++) await Task.Delay(100);
            Assert.Contains("unavailable", await http.GetStringAsync("/api/widgets"));
            Assert.Equal(System.Net.HttpStatusCode.Conflict, (await http.PostAsJsonAsync("/api/widgets/calculator/capabilities/evaluate", new { left = "2", @operator = "+", right = "3" })).StatusCode);
            await PodmanFixture.Require("start", container);
            for (var i = 0; i < 70 && !(await http.GetStringAsync("/api/widgets")).Contains("ready"); i++) await Task.Delay(100);
            Assert.Contains("ready", await http.GetStringAsync("/api/widgets"));
            var folder = Path.Combine(approved, "calculator");
            File.Delete(Path.Combine(folder, "release.json"));
            await Task.Delay(5500);
            Assert.Contains("ready", await http.GetStringAsync("/api/widgets"));
            Assert.Contains("invalid", (await http.GetStringAsync("/api/logs")).ToLowerInvariant());
            Directory.Delete(folder, true);
            var timer = System.Diagnostics.Stopwatch.StartNew();
            while (timer.Elapsed < TimeSpan.FromSeconds(7))
            {
                var entries = await http.GetFromJsonAsync<JsonArray>("/api/widgets");
                if (entries!.All(w => w?["state"]?.GetValue<string>() is "removing" or "removed")) break;
                await Task.Delay(100);
            }
            var removed = await http.GetFromJsonAsync<JsonArray>("/api/widgets");
            Assert.All(removed!, w => Assert.Contains(w!["state"]!.GetValue<string>(), new[] { "removing", "removed" }));
            for (var i = 0; i < 100 && (await PodmanFixture.Run("container", "exists", container)).Code == 0; i++)
                await Task.Delay(100);
            Assert.NotEqual(0, (await PodmanFixture.Run("container", "exists", container)).Code);
            Assert.Empty(await PodmanFixture.OwnedImages(run));
        }
        finally
        {
            await PodmanFixture.RemoveOwned(run);
            await PodmanFixture.Run("rmi", image);
        }
    }
}
