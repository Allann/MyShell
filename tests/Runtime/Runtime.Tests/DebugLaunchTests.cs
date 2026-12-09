using Microsoft.AspNetCore.Hosting;
using Xunit;

namespace Runtime.Tests;

[CollectionDefinition("Launch console", DisableParallelization = true)]
public class LaunchConsoleCollection;

[Collection("Launch console")]
public class DebugLaunchTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AuthenticatedLaunchUrlIsPrintedOnlyWhenExplicitlyEnabled(bool enabled)
    {
        var original = Console.Out;
        using var capture = new StringWriter();
        try
        {
            Console.SetOut(capture);
            await using var app = RuntimeHttpTests.App().WithWebHostBuilder(builder => builder.UseSetting("Shell:PrintLaunchUrl", enabled.ToString()));
            using var http = app.CreateClient();
            await http.GetAsync("/");
            var url = "MyShell launch URL: http://localhost/#token=test-secret";
            if (enabled) Assert.Contains(url, capture.ToString());
            else Assert.DoesNotContain(url, capture.ToString());
        }
        finally { Console.SetOut(original); }
    }
}
