using System.Diagnostics;
using Microsoft.AspNetCore.Hosting;
using Xunit;

namespace Runtime.Tests;

/// <summary>Stopping the runtime must not wait on connected shells or on runtime background work.</summary>
public class ShutdownTests
{
    [Fact]
    public async Task StoppingWithAConnectedChangeStreamFinishesPromptly()
    {
        var root = Path.Combine(Path.GetTempPath(), "myshell-shutdown-" + Guid.NewGuid().ToString("N"));
        var app = RuntimeHttpTests.App(Path.Combine(root, "approved")).WithWebHostBuilder(builder => builder
            .UseSetting("Shell:CacheFolder", Path.Combine(root, "cache")));
        app.UseKestrel(0);
        app.StartServer();
        using var http = app.CreateClient();
        http.DefaultRequestHeaders.Authorization = new("Bearer", "test-secret");
        http.DefaultRequestHeaders.Host = "localhost";
        using var response = await http.GetAsync("/api/changes", HttpCompletionOption.ResponseHeadersRead);
        response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync();
        Assert.True(await stream.ReadAsync(new byte[1]) > 0, "The change stream sent no initial snapshot.");

        var stopping = Stopwatch.StartNew();
        await app.DisposeAsync();
        stopping.Stop();

        Assert.True(stopping.Elapsed < TimeSpan.FromSeconds(5), $"Shutdown took {stopping.Elapsed.TotalSeconds:F1} s with a shell connected.");
        try { Directory.Delete(root, true); } catch (IOException) { }
    }
}
