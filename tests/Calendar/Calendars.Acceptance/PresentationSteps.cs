using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.Json;
using Reqnroll;
using Xunit;

namespace Calendars.Acceptance;

/// <summary>
/// Delegates whole presentation scenarios to the existing real Chrome harness.
/// The harness owns setup, driven UI actions and every observable assertion;
/// these bindings do not substitute HTTP assertions for browser behaviour.
/// Identical aggregate workflows are shared once per acceptance run.
/// </summary>
[Binding]
public sealed class PresentationSteps(ScenarioContext scenario)
{
    private sealed record Workflow(string Config, string Match, int Expected = 1);
    private static readonly Workflow Bridge = new("playwright.config.ts", "bundled bridge");
    private static readonly Workflow Platform = new("platform.config.ts", "real shell installs full Calendar");
    private static readonly ConcurrentDictionary<Workflow, Lazy<Task>> Runs = new();
    private static readonly SemaphoreSlim BrowserPorts = new(1);
    private Task? proof;

    private Workflow[] Plan() => scenario.ScenarioInfo.Title switch
    {
        "Date-range presentation agrees with month and year views" => [new("real.config.ts", "complete calendar workflows")],
        "Editors show recoverable loading and failure states" => [new("playwright.config.ts", "loading empty|stale edits", 2)],
        "Presentation commands accept only the shell parent" => [Bridge],
        "Release views are inspectable and removing the active view returns home" => [Platform],
        "Calendar dates stay local to the selected calendar" or "Two presentations own independent interaction state" => [new("real.config.ts", "real shared catalogs")],
        "Shell commands use the supported widget bridge" => [Bridge, Platform],
        "Calendar cooperates with the existing calculator" => [Platform],
        _ => throw new InvalidOperationException("No browser workflow mapped to " + scenario.ScenarioInfo.Title)
    };

    [Given("a calendar with public and calendar-specific holidays and working patterns")]
    [Given("a Calendar management presentation")]
    [Given("a ready Calendar presentation with its bundled widget SDK")]
    [Given("a validated Calendar release built from the documented scenario")]
    [Given("two Calendar presentations share the same saved calendars")]
    [Given("Calendar is installed with its bundled widget SDK")]
    [Given("a Calendar presentation is ready in the shell")]
    [Given("the calculator is installed and working in the shell")]
    public void BrowserPreconditions()
    {
        Assert.NotEmpty(Plan());
    }
    [Given("each has a holiday on {string}")]
    public void HolidayDate(string date) { Assert.Equal("2027-01-01", date); BrowserPreconditions(); }

    [Given("calendars in {string} and {string}")]
    public void TimeZones(string first, string second)
    {
        Assert.Equal("Australia/Brisbane", first);
        Assert.Equal("America/Los_Angeles", second);
        Assert.NotEmpty(Plan());
    }

    [When("I view December 2027 as a date range, month and part of the year")]
    [When("its list is loading")]
    [When("the successful result is empty")]
    [When("loading fails and I retry successfully")]
    [When("saving an invalid or stale edit fails")]
    [When("the real shell parent sends a valid command from its exact allowed origin")]
    [When("a different window or origin sends the same command")]
    [When("I install it alongside calculator in the real shell")]
    [When("I open a Calendar view and remove Calendar")]
    [When("either calendar is viewed from a browser in another time zone")]
    [When("the first changes its search filter and opens an unsaved edit")]
    [When("the shell invokes each declared Calendar presentation command")]
    [When("I install the Calendar release and open its presentation")]
    [When("Calendar becomes unavailable")]
    [When("I remove Calendar")]
    public Task RunBrowserScenario() => proof ??= RunPlan();

    [When("the first selects {string}, December 2027 and year view")]
    public Task FirstSelection(string calendar) { Assert.Equal("Workshop", calendar); return RunBrowserScenario(); }
    [When("the second selects {string}, March 2028 and month view")]
    public Task SecondSelection(string calendar) { Assert.Equal("Other", calendar); return RunBrowserScenario(); }

    [Then("all three views agree on dates, holidays and working patterns")]
    [Then("opening a calendar detail exposes its saved working days, hours and time zone")]
    [Then("a loading state is visible")]
    [Then("an empty state and a creation action are visible")]
    [Then("the error is shown before the recovered list")]
    [Then("the editor retains my input and explains validation or conflict")]
    [Then("it receives the correlated acknowledgement")]
    [Then("the command is ignored and no calendar state changes")]
    [Then("calendars, jurisdictions, holiday-definitions and calendar-holidays views are declared")]
    [Then("developer tools show Calendar's views and commands")]
    [Then("the shell returns home")]
    [Then("the calculator remains usable")]
    [Then("month boundaries and weekday positions match the selected year and month")]
    [Then("the second presentation keeps its selection, view, filter and editor state")]
    [Then("another caller can calculate holidays without knowing either presentation's state")]
    [Then("the targeted presentation performs the declared action and acknowledges the command")]
    [Then("unrelated Calendar presentations keep their interaction state")]
    [Then("an unknown command fails safely without changing saved calendar knowledge")]
    [Then("Calendar is independently ready and its manifest is valid")]
    [Then("Calendar and calculator have separate origins")]
    [Then("the calculator still calculates correctly")]
    [Then("Calendar's unavailable state is visible")]
    [Then("Calendar's views and commands disappear")]
    [Then("the calculator remains installed and usable")]
    public async Task BrowserAssertionsPassed()
    {
        Assert.NotNull(proof);
        await proof;
    }
    [Then("that holiday remains on {string}")]
    public Task DateUnchanged(string date) { Assert.Equal("2027-01-01", date); return BrowserAssertionsPassed(); }

    private async Task RunPlan()
    {
        foreach (var workflow in Plan())
            await Runs.GetOrAdd(workflow, key => new Lazy<Task>(() => Execute(key))).Value;
    }

    private static async Task Execute(Workflow workflow)
    {
        await BrowserPorts.WaitAsync();
        try
        {
            var root = FindRoot();
            var date = TimeZoneInfo.ConvertTimeBySystemTimeZoneId(DateTimeOffset.UtcNow, "Australia/Brisbane").ToString("yyyy-MM-dd");
            var evidence = Path.Combine(Environment.GetEnvironmentVariable("CALENDAR_QA_EVIDENCE") ?? Path.Combine(root, "TestResults", date), "calendars-acceptance-browser", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(evidence);
            var reportPath = Path.Combine(evidence, "report.json");
            var info = new ProcessStartInfo("node") { WorkingDirectory = Path.Combine(root, "src", "Platform", "Shell"), UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
            foreach (var argument in new[] { "node_modules/@playwright/test/cli.js", "test", "--config", "../../../tests/Calendar/Calendars.Browser/" + workflow.Config, "--grep", workflow.Match, "--reporter=json" }) info.ArgumentList.Add(argument);
            info.Environment["PLAYWRIGHT_JSON_OUTPUT_NAME"] = reportPath;
            info.Environment["CALENDAR_EVIDENCE"] = Path.Combine(evidence, "browser");
            using var process = Process.Start(info) ?? throw new InvalidOperationException("Could not start Chrome acceptance harness");
            var stdout = process.StandardOutput.ReadToEndAsync();
            var stderr = process.StandardError.ReadToEndAsync();
            using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(6));
            try { await process.WaitForExitAsync(deadline.Token); }
            catch (OperationCanceledException) { if (!process.HasExited) process.Kill(true); throw; }
            var output = await stdout;
            var errors = await stderr;
            await File.WriteAllTextAsync(Path.Combine(evidence, "process.log"), output + Environment.NewLine + errors);
            Assert.True(process.ExitCode == 0, workflow.Config + " / " + workflow.Match + Environment.NewLine + output + errors + Environment.NewLine + reportPath);
            using var report = JsonDocument.Parse(await File.ReadAllTextAsync(reportPath));
            var stats = report.RootElement.GetProperty("stats");
            Assert.Equal(workflow.Expected, stats.GetProperty("expected").GetInt32());
            foreach (var key in new[] { "unexpected", "skipped", "flaky" }) Assert.Equal(0, stats.GetProperty(key).GetInt32());
            Assert.Equal(0, report.RootElement.GetProperty("errors").GetArrayLength());
        }
        finally { BrowserPorts.Release(); }
    }
    private static string FindRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "MyShell.slnx"))) directory = directory.Parent;
        return directory?.FullName ?? throw new DirectoryNotFoundException("MyShell solution root not found");
    }
}
