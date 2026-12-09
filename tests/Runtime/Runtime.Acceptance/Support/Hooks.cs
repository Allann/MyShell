using Reqnroll;
using Reqnroll.UnitTestProvider;

namespace Runtime.Acceptance.Support;

[Binding]
public sealed class Hooks(RuntimeWorld world)
{
    /// <summary>
    /// Scenarios tagged @shell-suite describe shell behaviour. Their agreed test boundary is the shell unit suite
    /// (tests/Platform/Shell.Unit, tests/Platform/WidgetSdk.Unit, tests/Calculator/Calculator.Unit) and Playwright against a stub runtime (tests/Platform/Shell),
    /// so they are reported here as skipped, naming the tests that verify them.
    /// </summary>
    private static readonly Dictionary<string, string> ShellSuite = new(StringComparer.Ordinal)
    {
        ["A disconnected shell observes removal through its fallback"] =
            "Playwright lifecycle.spec.ts 'runtime fallback adds, disables, recovers and removes a declared widget'",
        ["A declared shell action invokes the open presentation's view model"] =
            "Shell.Unit 'declared action is sent once to the exact frame origin and acknowledged'; Playwright commands.spec.ts " +
            "'a view command reaches the open presentation once through the bridge, not the runtime'; Calculator.Unit " +
            "'independent view models do not share state'",
        ["A view action requires an open ready matching presentation"] =
            "Shell.Unit 'commands need a ready widget, a loaded frame and no command in flight', 'removing, removed and failed " +
            "widgets are hidden; every other state stays visible', 'no open view and undeclared actions fail before dispatch'",
        ["A forged message cannot authorize a presentation action or result"] =
            "Shell.Unit 'wrong source, origin, version or request cannot acknowledge an action', 'an unrelated command identity " +
            "or a page-initiated request cannot complete an action', 'the message to the presentation carries only the protocol " +
            "fields, never a runtime credential'; WidgetSdk.Unit presentationCommandReceiver tests",
        ["A missing presentation acknowledgement has unknown outcome"] =
            "Playwright commands.spec.ts 'a missing acknowledgement reports outcome unknown and is never retried'; Shell.Unit " +
            "'a delayed acknowledgement cannot complete a different pending action' (default timeout 3000 ms)",
        ["Developer tools preserve docking and browser session preference"] =
            "Playwright tools.spec.ts 'pop-out replaces the sidebar, docks back, and closing hides tools', 'developer tools " +
            "expose widget details and remember open state on refresh'",
        ["Inspection markers remain accessible and permit normal widget use"] =
            "Playwright inspection.spec.ts 'inspection markers expose contribution metadata without blocking controls'",
    };

    [BeforeScenario("shell-suite", Order = 0)]
    public void VerifiedByShellSuites(ScenarioContext scenario, IUnitTestRuntimeProvider tests) =>
        tests.TestIgnore("Shell behaviour verified by " + ShellSuite[scenario.ScenarioInfo.Title]);

    [AfterScenario]
    public async Task Cleanup()
    {
        // Held simulator work must not keep the runtime from stopping.
        world.Containers.StartGate.Release();
        world.Probe.HealthGate.Release();
        await world.DisposeAsync();
    }
}
