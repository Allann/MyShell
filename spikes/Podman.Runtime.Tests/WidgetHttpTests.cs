using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace Podman.Runtime.Tests;

public sealed class WidgetHttpTests
{
    [Fact]
    public async Task SlowFixtureCanCommitAfterItsCallerStopsWaiting()
    {
        var path = Path.Combine(Path.GetTempPath(), "myshell-delayed-" + Guid.NewGuid().ToString("N"));
        try
        {
            using var factory = CreateFactory(path).WithWebHostBuilder(builder => builder.UseSetting("WidgetWriteDelayMs", "1500"));
            using var http = factory.CreateClient();
            var write = http.PostAsync("/value", new StringContent("late commit"));
            await Task.Delay(200);
            Assert.False(write.IsCompleted);
            (await write).EnsureSuccessStatusCode();
            Assert.Equal("late commit", await http.GetStringAsync("/value"));
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public async Task ReadinessIsObservableWithoutAContainerOrBrowser()
    {
        using var factory = new WebApplicationFactory<Program>();
        using var http = factory.CreateClient();

        Assert.Equal("ready", await http.GetStringAsync("/health"));
    }

    [Fact]
    public async Task WidgetServesItsOwnNamedWebPage()
    {
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            builder.UseSetting("WidgetName", "Calendar"));
        using var http = factory.CreateClient();

        var html = await http.GetStringAsync("/");

        Assert.Contains("<h1>Calendar</h1>", html);
        Assert.Contains("/widget.js", html);
    }

    [Fact]
    public async Task ValueWrittenThroughHttpSurvivesApplicationReplacement()
    {
        var directory = Path.Combine(Path.GetTempPath(), "myshell-widget-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "value.txt");
        try
        {
            using (var factory = CreateFactory(path))
            using (var http = factory.CreateClient())
            {
                Assert.Equal(string.Empty, await http.GetStringAsync("/value"));
                using var response = await http.PostAsync("/value", new StringContent("retained across hosts"));
                Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
            }

            using var replacement = CreateFactory(path);
            using var replacementHttp = replacement.CreateClient();
            Assert.Equal("retained across hosts", await replacementHttp.GetStringAsync("/value"));
        }
        finally
        {
            File.Delete(path);
            Directory.Delete(directory);
        }
    }

    private static WebApplicationFactory<Program> CreateFactory(string path) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder.UseSetting("WidgetStatePath", path));
}
