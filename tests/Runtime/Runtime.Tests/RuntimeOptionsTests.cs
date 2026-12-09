using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Options;
using Xunit;

namespace Runtime.Tests;

/// <summary>The runtime validates its configuration at start-up and names the setting that is wrong.</summary>
public class RuntimeOptionsTests
{
    private static WebApplicationFactory<MyShell.Runtime.Program> Configured(string setting, string? value) =>
        RuntimeHttpTests.App().WithWebHostBuilder(builder => builder.UseSetting(setting, value));

    [Theory]
    [InlineData("Shell:Connection", null)]
    [InlineData("Shell:Connection", " ")]
    [InlineData("Shell:Token", null)]
    [InlineData("Shell:Origin", "not a url")]
    [InlineData("Shell:Origin", "/relative")]
    [InlineData("Shell:ResourcePrefix", "Has Spaces")]
    [InlineData("Shell:Port", "70000")]
    public void StartupRefusesInvalidConfigurationNamingTheSetting(string setting, string? value)
    {
        using var app = Configured(setting, value);
        var error = Assert.ThrowsAny<Exception>(() => app.CreateClient());
        var validation = FindValidation(error);
        Assert.NotNull(validation);
        Assert.Contains(setting.Split(':')[1], validation.Message);
    }

    [Fact]
    public async Task AValidConfigurationStarts()
    {
        await using var app = RuntimeHttpTests.App();
        using var http = app.CreateClient();
        http.DefaultRequestHeaders.Authorization = new("Bearer", "test-secret");
        Assert.Equal(System.Net.HttpStatusCode.OK, (await http.GetAsync("/api/snapshot")).StatusCode);
    }

    private static OptionsValidationException? FindValidation(Exception? error)
    {
        for (; error is not null; error = error.InnerException)
        {
            if (error is OptionsValidationException validation) return validation;
            if (error is AggregateException aggregate) return aggregate.InnerExceptions.Select(FindValidation).FirstOrDefault(found => found is not null);
        }
        return null;
    }
}
