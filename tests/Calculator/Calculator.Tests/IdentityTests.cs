using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using MyShell.Tests;

namespace Calculator.Tests;

public sealed class IdentityTests : WidgetIdentityContract<MyShell.Calculator.Program>
{
    protected override WebApplicationFactory<MyShell.Calculator.Program> CreateHost() => new CalculatorHost();
    protected override string ReadablePath => "/presentation/bootstrap";
    protected override IReadOnlyList<string> RuntimeOnlyPaths => [];
}

/// <summary>The calculator running on its own, as in development.</summary>
public sealed class CalculatorHost : WebApplicationFactory<MyShell.Calculator.Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder) => builder.ConfigureAppConfiguration((_, configuration) =>
        configuration.AddInMemoryCollection(new Dictionary<string, string?> { ["MYSHELL_STANDALONE"] = "true" }));
}
