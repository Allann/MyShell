using System.Net;
using Xunit;

namespace Browser.Runtime.Tests;

public sealed class CommandTimeoutTests(WidgetEnvironment widgets) : IClassFixture<WidgetEnvironment>
{
    [Fact]
    public async Task TimedOutDispatchedCommandReportsUnknownOutcomeEvenIfItLaterCommits()
    {
        await widgets.Run("rm", "--force", widgets.Container("calendar"));
        await widgets.Run("create", "--name", widgets.Container("calendar"), "--publish", "127.0.0.1::8080",
            "--env", "WidgetStatePath=/tmp/value.txt", "--env", "WidgetWriteDelayMs=1500", widgets.Image);
        using var factory = RuntimeHttpTests.CreateFactory().WithWebHostBuilder(widgets.Configure);
        using var http = RuntimeHttpTests.Client(factory);
        http.DefaultRequestHeaders.Authorization = new("Bearer", RuntimeHttpTests.Token);
        http.DefaultRequestHeaders.Add("Origin", "https://shell.localhost:7443");
        (await http.PostAsync("/api/widgets/calendar/start", null)).EnsureSuccessStatusCode();
        using var response = await http.PostAsync("/api/widgets/calendar/command", new StringContent("late commit"));
        Assert.Equal(HttpStatusCode.GatewayTimeout, response.StatusCode);
        Assert.Contains("outcome unknown", await response.Content.ReadAsStringAsync());
        await Task.Delay(1000);
        Assert.Equal("late commit", await widgets.Value("calendar"));
    }
}
