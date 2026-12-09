using Microsoft.AspNetCore.Hosting;
using Xunit;

namespace Runtime.Tests;

public class PresentationTests
{
    [Fact]
    public async Task RuntimeServesShellAssetsOnlyOnShellHost()
    {
        var folder = Path.Combine(Path.GetTempPath(), "myshell-assets-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        await File.WriteAllTextAsync(Path.Combine(folder, "index.html"), "<h1>Shell assets</h1>");
        try
        {
            await using var app = RuntimeHttpTests.App().WithWebHostBuilder(builder => builder.UseSetting("Shell:StaticFiles", folder));
            using var http = app.CreateClient();
            Assert.Contains("Shell assets", await http.GetStringAsync("/"));
            Assert.Contains("frame-ancestors 'none'", (await http.GetAsync("/")).Headers.GetValues("Content-Security-Policy").Single());
            http.DefaultRequestHeaders.Host = "evil.localhost";
            Assert.Equal(System.Net.HttpStatusCode.NotFound, (await http.GetAsync("/")).StatusCode);
        }
        finally { Directory.Delete(folder, true); }
    }
}
