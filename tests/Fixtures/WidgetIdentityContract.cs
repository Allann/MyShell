using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace MyShell.Tests;

/// <summary>
/// Authentication slice 1, the widget's side: what every widget does with requests that did, and did not, come through the
/// runtime. Each widget's test project includes this file and derives from it.
/// </summary>
public abstract class WidgetIdentityContract<TProgram> where TProgram : class
{
    private const string Secret = "the-ingress-secret-of-this-installation";

    protected abstract WebApplicationFactory<TProgram> CreateHost();
    /// <summary>Something a signed-in person may read.</summary>
    protected abstract string ReadablePath { get; }
    /// <summary>Reads meant only for the runtime.</summary>
    protected virtual IReadOnlyList<string> RuntimeOnlyPaths => [];

    [Theory]
    [InlineData(null)]
    [InlineData("a-guess")]
    public async Task InThePlatformARequestWithoutTheInstallationSecretIsRefused(string? secret)
    {
        using var host = CreateHost();

        var status = await Get(host, Secret, ReadablePath, secret, "user", "administrator");

        Assert.Equal(HttpStatusCode.Unauthorized, status);
    }

    [Theory]
    [InlineData(null, "administrator")]
    [InlineData("someone", "administrator")]
    [InlineData("user", null)]
    [InlineData("user", " ")]
    public async Task InThePlatformARequestThatDoesNotSayWhoIsAskingIsRefused(string? caller, string? subject)
    {
        using var host = CreateHost();

        var status = await Get(host, Secret, ReadablePath, Secret, caller, subject);

        Assert.Equal(HttpStatusCode.Unauthorized, status);
    }

    [Fact]
    public async Task InThePlatformASignedInPersonIsServed()
    {
        using var host = CreateHost();

        var status = await Get(host, Secret, ReadablePath, Secret, "user", "administrator");

        Assert.Equal(HttpStatusCode.OK, status);
    }

    [Fact]
    public async Task HealthAndTheManifestNeedNoIdentity()
    {
        using var host = CreateHost();

        var statuses = new[] { await Get(host, Secret, "/health"), await Get(host, Secret, "/widget.json") };

        Assert.All(statuses, status => Assert.Equal(HttpStatusCode.OK, status));
    }

    [Fact]
    public async Task AWidgetNeitherInThePlatformNorDeclaredStandaloneRefusesEveryone()
    {
        using var host = CreateHost();

        var status = await Get(host, configuredSecret: null, ReadablePath, caller: "user", subject: "administrator");

        Assert.Equal(HttpStatusCode.Unauthorized, status);
    }

    [Fact]
    public async Task OnlyTheRuntimeMayReadWhatIsMeantForOtherWidgets()
    {
        using var host = CreateHost();

        foreach (var path in RuntimeOnlyPaths)
        {
            Assert.Equal((path, HttpStatusCode.Forbidden), (path, await Get(host, Secret, path, Secret, "user", "administrator")));
            Assert.Equal((path, HttpStatusCode.OK), (path, await Get(host, Secret, path, Secret, "runtime")));
        }
    }

    private static async Task<HttpStatusCode> Get(WebApplicationFactory<TProgram> host, string? configuredSecret, string path, string? secret = null, string? caller = null, string? subject = null)
    {
        using var configured = host.WithWebHostBuilder(builder => builder.ConfigureAppConfiguration((_, configuration) =>
            configuration.AddInMemoryCollection(new Dictionary<string, string?> { ["MYSHELL_STANDALONE"] = null, ["MYSHELL_INGRESS_SECRET"] = configuredSecret })));
        using var client = configured.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        if (secret is not null) request.Headers.Add("X-MyShell-Ingress", secret);
        if (caller is not null) request.Headers.Add("X-MyShell-Caller", caller);
        if (subject is not null) request.Headers.TryAddWithoutValidation("X-MyShell-Subject", subject);
        using var response = await client.SendAsync(request);
        return response.StatusCode;
    }
}
