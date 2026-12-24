using System.Net;
using System.Net.Http.Headers;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace Runtime.Tests;

public class RuntimeHttpTests
{
    internal static WebApplicationFactory<MyShell.Runtime.Program> App(string? folder = null) =>
        new WebApplicationFactory<MyShell.Runtime.Program>().WithWebHostBuilder(builder => builder
            .UseSetting("Shell:Token", "test-secret")
            .UseSetting("Shell:Connection", PodmanFixture.Connection)
            .UseSetting("Shell:Origin", "http://localhost")
            // Test classes run at the same time; a shared cache would share their secrets and installed widgets.
            .UseSetting("Shell:CacheFolder", Path.Combine(AppContext.BaseDirectory, "artifacts", "cache", Guid.NewGuid().ToString("N")))
            .UseSetting("Shell:ApprovedFolder", folder ?? Path.Combine(Path.GetTempPath(), "myshell-" + Guid.NewGuid().ToString("N"))));

    [Theory]
    [InlineData(null, "localhost", null, "GET", 401)]
    [InlineData("wrong", "localhost", null, "GET", 401)]
    [InlineData("test-secret", "evil.localhost", null, "GET", 403)]
    [InlineData("test-secret", "localhost", "http://calculator.localhost", "POST", 403)]
    [InlineData("test-secret", "localhost", null, "POST", 403)]
    [InlineData("test-secret", "localhost", "http://localhost", "POST", 404)]
    public async Task RuntimeGuardsRejectUnauthorizedCallers(string? token, string host, string? origin, string method, int expected)
    {
        await using var app = App();
        using var http = app.CreateClient();
        using var request = new HttpRequestMessage(new HttpMethod(method), method == "GET" ? "/api/widgets" : "/api/widgets/missing/capabilities/evaluate");
        if (token is not null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Headers.Host = host;
        if (origin is not null) request.Headers.Add("Origin", origin);
        Assert.Equal((HttpStatusCode)expected, (await http.SendAsync(request)).StatusCode);
    }

    [Fact]
    public async Task AuthorizedEmptyRegistryIsEmpty()
    {
        await using var app = App();
        using var http = app.CreateClient();
        http.DefaultRequestHeaders.Authorization = new("Bearer", "test-secret");
        Assert.Equal("[]", await http.GetStringAsync("/api/widgets"));
    }
}
