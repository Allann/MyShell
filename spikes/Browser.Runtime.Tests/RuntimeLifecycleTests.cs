using System.Net;
using System.Net.Http.Json;
using Xunit;

namespace Browser.Runtime.Tests;

public sealed class RuntimeLifecycleTests(WidgetEnvironment widgets) : IClassFixture<WidgetEnvironment>, IAsyncLifetime
{
    public async Task InitializeAsync()
    {
        foreach (var id in widgets.Ids)
            await widgets.Run("stop", "--time", "1", widgets.Container(id));
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task WidgetHostRoutesToItsOwnPageAndRestrictsEmbedding()
    {
        using var factory = RuntimeHttpTests.CreateFactory().WithWebHostBuilder(widgets.Configure);
        using var http = RuntimeHttpTests.Client(factory);
        http.DefaultRequestHeaders.Authorization = new("Bearer", RuntimeHttpTests.Token);
        http.DefaultRequestHeaders.Add("Origin", "https://shell.localhost:7443");
        (await http.PostAsync("/api/widgets/calendar/start", null)).EnsureSuccessStatusCode();
        http.DefaultRequestHeaders.Host = "calendar.localhost:7443";

        using var response = await http.GetAsync("/");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("<h1>Calendar</h1>", await response.Content.ReadAsStringAsync());
        Assert.Contains("frame-ancestors https://shell.localhost:7443", response.Headers.GetValues("Content-Security-Policy").Single());
    }

    [Fact]
    public async Task RunningButUnresponsiveWidgetIsUnavailableWhileItsPeerStaysReady()
    {
        using var factory = RuntimeHttpTests.CreateFactory().WithWebHostBuilder(widgets.Configure);
        using var http = RuntimeHttpTests.Client(factory);
        http.DefaultRequestHeaders.Authorization = new("Bearer", RuntimeHttpTests.Token);
        http.DefaultRequestHeaders.Add("Origin", "https://shell.localhost:7443");
        http.DefaultRequestHeaders.Host = "calendar.localhost:7443";
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await http.GetAsync("/")).StatusCode);
        http.DefaultRequestHeaders.Host = "shell.localhost:7443";
        (await http.PostAsync("/api/widgets/calendar/start", null)).EnsureSuccessStatusCode();
        (await http.PostAsync("/api/widgets/org/start", null)).EnsureSuccessStatusCode();
        await widgets.Run("pause", widgets.Container("calendar"));
        try
        {
            var state = await http.GetFromJsonAsync<WidgetView[]>("/api/widgets");
            Assert.False(Assert.Single(state!, item => item.Id == "calendar").Available);
            Assert.True(Assert.Single(state!, item => item.Id == "org").Available);
        }
        finally { await widgets.Run("unpause", widgets.Container("calendar")); }
        var recovered = await http.GetFromJsonAsync<WidgetView[]>("/api/widgets");
        Assert.True(Assert.Single(recovered!, item => item.Id == "calendar").Available);
    }

    [Fact]
    public async Task StoppedWidgetRejectsCommandsAndDoesNotRunThemAfterRestart()
    {
        using var factory = RuntimeHttpTests.CreateFactory().WithWebHostBuilder(widgets.Configure);
        using var http = RuntimeHttpTests.Client(factory);
        http.DefaultRequestHeaders.Authorization = new("Bearer", RuntimeHttpTests.Token);
        http.DefaultRequestHeaders.Add("Origin", "https://shell.localhost:7443");

        Assert.Equal(HttpStatusCode.Conflict,
            (await http.PostAsync("/api/widgets/calendar/command", new StringContent("must not run"))).StatusCode);
        (await http.PostAsync("/api/widgets/calendar/start", null)).EnsureSuccessStatusCode();
        (await http.PostAsync("/api/widgets/org/start", null)).EnsureSuccessStatusCode();
        Assert.Equal(string.Empty, await widgets.Value("calendar"));

        (await http.PostAsync("/api/widgets/calendar/command", new StringContent("executed once"))).EnsureSuccessStatusCode();
        Assert.Equal("executed once", await widgets.Value("calendar"));
        (await http.PostAsync("/api/widgets/calendar/stop", null)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Conflict,
            (await http.PostAsync("/api/widgets/calendar/command", new StringContent("must not run later"))).StatusCode);

        var state = await http.GetFromJsonAsync<WidgetView[]>("/api/widgets");
        Assert.False(Assert.Single(state!, item => item.Id == "calendar").Available);
        Assert.True(Assert.Single(state!, item => item.Id == "org").Available);
        (await http.PostAsync("/api/widgets/calendar/start", null)).EnsureSuccessStatusCode();
        Assert.Equal("executed once", await widgets.Value("calendar"));
    }
}
