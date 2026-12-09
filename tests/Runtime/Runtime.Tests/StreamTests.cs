using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Xunit;

namespace Runtime.Tests;

public class StreamTests
{
    [Fact]
    public async Task AuthenticatedSnapshotAndStreamDescribeTheSameRegistry()
    {
        await using var app = RuntimeHttpTests.App();
        using var http = app.CreateClient();
        http.DefaultRequestHeaders.Authorization = new("Bearer", "test-secret");
        var snapshot = await http.GetFromJsonAsync<JsonObject>("/api/snapshot");
        Assert.Empty(snapshot!["widgets"]!.AsArray());
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(3));
        using var response = await http.GetAsync("/api/changes", HttpCompletionOption.ResponseHeadersRead, stop.Token);
        response.EnsureSuccessStatusCode();
        Assert.Equal("text/event-stream", response.Content.Headers.ContentType!.MediaType);
        using var reader = new StreamReader(await response.Content.ReadAsStreamAsync(stop.Token));
        var line = await reader.ReadLineAsync(stop.Token);
        Assert.StartsWith("data: ", line);
        Assert.Empty(JsonNode.Parse(line![6..])!["widgets"]!.AsArray());
        stop.Cancel();
        using var unauthorized = app.CreateClient();
        Assert.Equal(System.Net.HttpStatusCode.Unauthorized, (await unauthorized.GetAsync("/api/changes")).StatusCode);
    }
}
