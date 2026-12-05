using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Xunit;

namespace Runtime.Tests;

public class ReleaseValidationTests
{
    [Fact]
    public async Task IncompletePublicationStaysInactiveAndBadHashIsDiagnosable()
    {
        var root = Path.Combine(Path.GetTempPath(), "myshell-validation-" + Guid.NewGuid().ToString("N"));
        var folder = Path.Combine(root, "arbitrary-release-folder");
        Directory.CreateDirectory(folder);
        try
        {
            await File.WriteAllTextAsync(Path.Combine(folder, "image.tar"), "not an image");
            await using var app = RuntimeHttpTests.App(root);
            using var http = app.CreateClient();
            http.DefaultRequestHeaders.Authorization = new("Bearer", "test-secret");
            await Task.Delay(5500);
            Assert.Empty((await http.GetFromJsonAsync<JsonArray>("/api/widgets"))!);
            await File.WriteAllTextAsync(Path.Combine(folder, "release.json"), """
                {"contractVersion":1,"image":"localhost/sample:1.0.0","sha256":"AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA","manifest":{"contractVersion":1,"id":"sample","title":"Sample","version":"1.0.0","views":[],"capabilities":[]},"hosting":{"containerPort":8080,"healthPath":"/health","manifestPath":"/widget.json"}}
                """);
            JsonObject? failed = null;
            for (var i = 0; i < 70 && failed is null; i++)
            {
                var entries = await http.GetFromJsonAsync<JsonArray>("/api/widgets");
                failed = entries!.OfType<JsonObject>().FirstOrDefault(x => x["state"]?.GetValue<string>() == "failed");
                await Task.Delay(100);
            }
            Assert.NotNull(failed);
            Assert.Single((await http.GetFromJsonAsync<JsonArray>("/api/widgets"))!);
            Assert.Equal("sample", failed["id"]!.GetValue<string>());
            Assert.Contains("SHA-256", failed["error"]!.GetValue<string>());
            Assert.Null(failed["origin"]);
            var logs = await http.GetStringAsync("/api/logs");
            Assert.Contains("SHA-256", logs);
        }
        finally { Directory.Delete(root, true); }
    }
}
