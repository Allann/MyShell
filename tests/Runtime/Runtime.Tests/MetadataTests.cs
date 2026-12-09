using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using Xunit;

namespace Runtime.Tests;

public class MetadataTests
{
    [Theory]
    [InlineData("[{\"id\":\"main\",\"title\":\"Main\",\"path\":\"//evil.example/\",\"commands\":[]}]")]
    [InlineData("[null]")]
    [InlineData("[{\"id\":\"x\",\"title\":\"One\",\"path\":\"/\",\"commands\":[]},{\"id\":\"x\",\"title\":\"Two\",\"path\":\"/\",\"commands\":[]}]")]
    public async Task InvalidContributionsAreRejectedBeforeContainerImport(string views)
    {
        var root = Path.Combine(Path.GetTempPath(), "myshell-metadata-" + Guid.NewGuid().ToString("N"));
        var folder = Path.Combine(root, "sample");
        Directory.CreateDirectory(folder);
        try
        {
            byte[] bytes = [1, 2, 3];
            await File.WriteAllBytesAsync(Path.Combine(folder, "image.tar"), bytes);
            var metadata = JsonSerializer.SerializeToNode(new
            {
                contractVersion = 1, image = "localhost/sample:test",
                hosting = new { containerPort = 8080, healthPath = "/health", manifestPath = "/widget.json" }, sha256 = Convert.ToHexString(SHA256.HashData(bytes)),
                manifest = new { contractVersion = 1, id = "sample", title = "Sample", version = "1", capabilities = Array.Empty<object>() }
            })!;
            metadata["manifest"]!["views"] = JsonNode.Parse(views);
            await File.WriteAllTextAsync(Path.Combine(folder, "release.json"), metadata.ToJsonString());
            await using var app = RuntimeHttpTests.App(root);
            using var http = app.CreateClient();
            http.DefaultRequestHeaders.Authorization = new("Bearer", "test-secret");
            JsonObject? failed = null;
            for (var i = 0; i < 60 && failed is null; i++)
            {
                failed = (await http.GetFromJsonAsync<JsonArray>("/api/widgets"))!.OfType<JsonObject>().SingleOrDefault(w => w["state"]?.GetValue<string>() == "failed");
                await Task.Delay(100);
            }
            Assert.NotNull(failed);
            Assert.Contains("contribution", failed["error"]!.GetValue<string>(), StringComparison.OrdinalIgnoreCase);
        }
        finally { Directory.Delete(root, true); }
    }
}
