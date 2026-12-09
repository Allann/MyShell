using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Reqnroll;
using Xunit;
namespace Calendars.Acceptance;

/// <summary>Binds AustralianSampleData.feature through the widget's public HTTP API and a real SQLite file.</summary>
[Binding, Scope(Tag = "samples")]
public sealed class SampleDataSteps : IDisposable
{
    private readonly string directory = Path.Combine(Path.GetTempPath(), "myshell-calendar-samples", Guid.NewGuid().ToString("N"));
    private readonly AcceptanceHost host;
    private readonly HttpClient client;
    private readonly List<int> created = [];
    private JsonArray days = [];

    public SampleDataSteps() { host = new(Path.Combine(directory, "catalog.db")); client = host.CreateClient(); }
    public void Dispose() { client.Dispose(); host.Dispose(); if (Directory.Exists(directory)) Directory.Delete(directory, true); }

    private async Task<JsonObject> Get(string path)
    {
        using var response = await client.GetAsync(path);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<JsonObject>())!;
    }

    private async Task<JsonArray> Items(string path) => (await Get(path))["items"]!.AsArray();

    [Given("a developer's empty calendar catalog")]
    public async Task EmptyCatalog() => Assert.Equal(0, (await Get("/api/jurisdictions"))["total"]!.GetValue<int>());

    [When("the developer loads the Australian holidays")]
    [When("the developer loads the Australian holidays again")]
    [Given("a developer has loaded the Australian holidays")]
    public async Task LoadHolidays()
    {
        using var response = await client.PostAsync("/api/samples/australian-holidays", null);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        created.Add((await response.Content.ReadFromJsonAsync<JsonObject>())!["created"]!.GetValue<int>());
    }

    [Then("Australia has no time zone and its eight states and territories each name it as parent with their own zone")]
    public async Task Hierarchy()
    {
        var jurisdictions = await Items("/api/jurisdictions?pageSize=200");
        var australia = Assert.Single(jurisdictions, j => j!["code"]!.GetValue<string>() == "AU")!;
        Assert.Null(australia["defaultTimeZone"]);
        var states = jurisdictions.Where(j => j!["parentJurisdictionId"]?.GetValue<string>() == australia["id"]!.GetValue<string>()).ToArray();
        Assert.Equal(8, states.Length);
        Assert.All(states, s => Assert.StartsWith("Australia/", s!["defaultTimeZone"]!.GetValue<string>()));
    }

    [Then(@"the Aussie calendar uses Australia's holidays, Australia\/Sydney and Monday to Friday 9 to 17")]
    public async Task AussieCalendar()
    {
        var australia = (await Items("/api/jurisdictions?search=AU")).Single(j => j!["code"]!.GetValue<string>() == "AU")!;
        var aussie = Assert.Single(await Items("/api/calendars?search=Aussie"))!;
        Assert.Equal((australia["id"]!.GetValue<string>(), "Australia/Sydney", 31, 9, 17),
            (aussie["primaryJurisdictionId"]!.GetValue<string>(), aussie["timeZone"]!.GetValue<string>(), aussie["workingDays"]!.GetValue<int>(),
             aussie["workingDayStart"]!.GetValue<int>(), aussie["workingDayEnd"]!.GetValue<int>()));
    }

    [Then("the second load created nothing")]
    public void SecondLoadCreatedNothing()
    {
        Assert.True(created[0] > 0);
        Assert.Equal(0, created[1]);
    }

    [When("the Aussie calendar shows 1 December 2026 to 30 December 2027")]
    public async Task ShowRange()
    {
        var aussie = Assert.Single(await Items("/api/calendars?search=Aussie"))!;
        days = await Items($"/api/calendars/{aussie["id"]}/dates?from=2026-12-01&to=2027-12-30");
    }

    private JsonNode Day(string date) => days.Single(d => d!["date"]!.GetValue<string>() == date)!;

    private static bool HeldOn(JsonNode holiday, string date) =>
        holiday["observedDate"]!.GetValue<string>() == date ||
        (holiday["calculatedDate"]!.GetValue<string>() == date && (!holiday["isSubstitute"]!.GetValue<bool>() || holiday["isAdditional"]!.GetValue<bool>()));

    [Then("(.*) (holds|does not hold) a holiday on (.*)")]
    public void StateHolds(string state, string held, string date)
    {
        var holds = Day(date)["holidays"]!.AsArray().Any(h => h!["jurisdictions"]!.AsArray().Any(j => j!.GetValue<string>() == state) && HeldOn(h, date));
        Assert.Equal(held == "holds", holds);
    }

    [Then("{word} holds {string} on {word} with {word} as its additional day")]
    public void HoldsWithAdditionalDay(string state, string name, string observed, string additional)
    {
        var holiday = Day(observed)["holidays"]!.AsArray().Single(h => h!["name"]!.GetValue<string>() == name &&
            h["jurisdictions"]!.AsArray().Any(j => j!.GetValue<string>() == state) && h["observedDate"]!.GetValue<string>() == observed)!;
        Assert.Equal(additional, holiday["additionalDate"]?.GetValue<string>());
        Assert.True(HeldOn(holiday, additional));
    }

    [Then("{word} is a working day listing {string} for {word} and {string} for {word}")]
    public void WorkingDayWithStateHolidays(string date, string first, string firstState, string second, string secondState)
    {
        var day = Day(date);
        Assert.True(day["isWorkingDay"]!.GetValue<bool>());
        var holidays = day["holidays"]!.AsArray();
        foreach (var (name, state) in new[] { (first, firstState), (second, secondState) })
            Assert.Contains(holidays, h => h!["name"]!.GetValue<string>() == name && h["source"]!.GetValue<string>() == "subdivision" &&
                h["jurisdictions"]!.AsArray().Select(j => j!.GetValue<string>()).SequenceEqual([state]));
    }

    [Then("{word} is not a working day")]
    public void NotAWorkingDay(string date) => Assert.False(Day(date)["isWorkingDay"]!.GetValue<bool>());
}
