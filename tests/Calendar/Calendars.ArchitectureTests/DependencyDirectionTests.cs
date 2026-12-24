using System.Reflection;
using MyShell.Calendars;
using MyShell.CalendarsDomain;
using MyShell.CalendarsInfrastructure;
using MyShell.WidgetContracts;
using NetArchTest.Rules;
using Xunit;

namespace Calendars.ArchitectureTests;

public class DependencyDirectionTests
{
    private static readonly Assembly Domain = typeof(HolidayCalculation).Assembly;
    private static readonly Assembly Infrastructure = typeof(SqliteCalendarCatalog).Assembly;
    private static readonly Assembly Host = typeof(CalendarDefinition).Assembly;
    private static readonly Assembly Contracts = typeof(PresentationOrigin).Assembly;

    public static TheoryData<Assembly, string[]> AllowedReferences => new()
    {
        { Domain, [] },
        { Infrastructure, ["Calendars.Domain", "Widget.Events"] },
        { Host, ["Calendars.Domain", "Calendars.Infrastructure", "Widget.Contracts", "Widget.Events", "Widget.Identity"] },
        { Contracts, [] }
    };

    [Theory]
    [MemberData(nameof(AllowedReferences))]
    public void AssembliesReferenceOnlyTheirReviewedProjectDependencies(Assembly assembly, string[] allowed)
    {
        var references = assembly.GetReferencedAssemblies().Select(name => name.Name!).Where(name =>
            name.StartsWith("Calendars", StringComparison.Ordinal) || name.StartsWith("Calculator", StringComparison.Ordinal)
            || name.StartsWith("Runtime", StringComparison.Ordinal) || name.StartsWith("Widget.", StringComparison.Ordinal)
            || name.Contains("Spike", StringComparison.OrdinalIgnoreCase) || name.Contains("Shell", StringComparison.OrdinalIgnoreCase));
        Assert.Empty(references.Except(allowed));
    }

    [Fact]
    public void DomainHasNoIoFrameworkOrAdapterDependencies() => AssertNoDependencies(Domain,
        "System.IO", "System.Net", "System.Diagnostics.Process", "Microsoft.AspNetCore", "Microsoft.Extensions.Hosting",
        "Microsoft.Data.Sqlite", "MyShell.CalendarsInfrastructure", "MyShell.Calendars.", "MyShell.Runtime", "MyShell.WidgetContracts");

    [Fact]
    public void InfrastructureDependsInwardAndNeverOnTheHostOrOtherWidgets() => AssertNoDependencies(Infrastructure,
        "MyShell.Calendars.", "MyShell.Runtime", "MyShell.Calculator", "MyShell.WidgetContracts", "Microsoft.AspNetCore");

    [Fact]
    public void HostRemainsIndependentOfRuntimeAndOtherWidgets() => AssertNoDependencies(Host,
        "MyShell.Runtime", "MyShell.Calculator", "JJs", "Shell.Plugin");

    [Fact]
    public void SharedContractsDoNotDependOnTheCalendarOrHostingAdapters() => AssertNoDependencies(Contracts,
        "MyShell.Calendars", "MyShell.Runtime", "MyShell.Calculator", "Microsoft.AspNetCore", "Microsoft.Data.Sqlite");

    private static void AssertNoDependencies(Assembly assembly, params string[] forbidden)
    {
        var result = Types.InAssembly(assembly).ShouldNot().HaveDependencyOnAny(forbidden).GetResult();
        Assert.True(result.IsSuccessful, "Types with forbidden dependencies: " + string.Join(", ", result.FailingTypeNames ?? []));
    }
}
