using System.Reflection;
using NetArchTest.Rules;
using Xunit;

namespace Runtime.ArchitectureTests;

/// <summary>
/// Dependency direction for the runtime, enforced on compiled assemblies. Mirrors
/// tools/architecture/dependency-rules.json: domains depend only on contracts, adapters on their domain,
/// the host composes; no runtime assembly references a widget or a spike.
/// </summary>
public class DependencyDirectionTests
{
    private static readonly Assembly Contracts = typeof(MyShell.WidgetContracts.WidgetRelease).Assembly;
    private static readonly Assembly Domain = typeof(MyShell.Runtime.Domain.Reconciler).Assembly;
    private static readonly Assembly Infrastructure = typeof(MyShell.Runtime.Infrastructure.PodmanContainerRuntime).Assembly;
    private static readonly Assembly Host = typeof(MyShell.Runtime.RuntimeAgent).Assembly;

    private static string[] ProjectReferences(Assembly assembly) =>
        [.. assembly.GetReferencedAssemblies().Select(name => name.Name!)
            .Where(name => name is "Widget.Contracts" or "Runtime.Domain" or "Runtime.Infrastructure" or "Runtime"
                || name.StartsWith("Calculator", StringComparison.Ordinal) || name.StartsWith("Calendars", StringComparison.Ordinal)
                || name.Contains("Spike", StringComparison.OrdinalIgnoreCase) || name.Contains(".Poc", StringComparison.OrdinalIgnoreCase))
            .Order(StringComparer.Ordinal)];

    public static TheoryData<string, string[]> AllowedReferences => new()
    {
        { "Widget.Contracts", [] },
        { "Runtime.Domain", ["Widget.Contracts"] },
        { "Runtime.Infrastructure", ["Runtime.Domain", "Widget.Contracts"] },
        { "Runtime", ["Runtime.Domain", "Runtime.Infrastructure", "Widget.Contracts"] },
    };

    [Theory]
    [MemberData(nameof(AllowedReferences))]
    public void EachRuntimeAssemblyReferencesOnlyItsAllowedProjects(string assembly, string[] allowed)
    {
        var compiled = new[] { Contracts, Domain, Infrastructure, Host }.Single(candidate => candidate.GetName().Name == assembly);
        // The compiler drops unused references, so an allowed edge may be absent; no other edge may be present.
        Assert.Empty(ProjectReferences(compiled).Except(allowed));
    }

    [Fact]
    public void TheDomainHasNoIoFrameworkOrAdapterDependencies()
    {
        var result = Types.InAssembly(Domain).ShouldNot().HaveDependencyOnAny(
            "System.IO", "System.Net", "System.Diagnostics.Process", "Microsoft.AspNetCore", "Microsoft.Extensions.Hosting",
            "Microsoft.Data.Sqlite", "Yarp", "MyShell.Runtime.Infrastructure").GetResult();
        Assert.True(result.IsSuccessful, "Domain types with forbidden dependencies: " + string.Join(", ", result.FailingTypeNames ?? []));
    }

    [Fact]
    public void ContractsDependOnNothingRuntimeSpecific()
    {
        var result = Types.InAssembly(Contracts).ShouldNot().HaveDependencyOnAny(
            "MyShell.Runtime", "Microsoft.AspNetCore", "Microsoft.Data.Sqlite", "System.IO", "System.Net").GetResult();
        Assert.True(result.IsSuccessful, "Contract types with forbidden dependencies: " + string.Join(", ", result.FailingTypeNames ?? []));
    }

    [Fact]
    public void AdaptersDoNotDependOnTheHost()
    {
        var host = Types.InAssembly(Host).That().ResideInNamespace("MyShell.Runtime").And().DoNotResideInNamespaceMatching(@"^MyShell\.Runtime\.")
            .GetTypes().Select(type => type.FullName!).ToArray();
        Assert.NotEmpty(host);
        var result = Types.InAssembly(Infrastructure).ShouldNot().HaveDependencyOnAny(host).GetResult();
        Assert.True(result.IsSuccessful, "Adapter types depending on the host: " + string.Join(", ", result.FailingTypeNames ?? []));
    }
}
