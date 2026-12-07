using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Reqnroll;
using Xunit;
namespace Calendars.Acceptance;

public sealed partial class CatalogSteps
{
    [Given("an observed custom formula {string} on a standalone calendar")]
    public async Task LongOffsetCalendar(string formula)
    {
        await SavedCalendar();
        var input = DefinitionInput(Id(jurisdictions["STATE"]), "Long offset");
        input["rule"] = new JsonObject { ["kind"] = "custom", ["rules"] = new JsonObject { ["ruleType"] = "Formula", ["formula"] = formula } };
        input["jurisdictionRules"]![0]!["substituteRule"] = "noSubstitute";
        await Create("holiday-definitions", input);
    }
    [When("I request the calendar date {string}")]
    public async Task OffsetDateQuery(string date) => monthDates = await Dates(calendars["Workshop"], date, date);
    [Then("the date contains the custom occurrence from nominal year {int}")]
    public void LongOffsetVisible(int year) => Assert.Contains(monthDates!["items"]![0]!["holidays"]!.AsArray(), h => h!["year"]!.GetValue<int>() == year);
    private readonly List<JsonObject> duplicateGenerations = [];
    private readonly Dictionary<int, JsonObject> clockResults = new();
    [Given("an active standalone calendar with observed fixed, relative, Easter, lunar and custom definitions")]
    public async Task CompleteCalendar()
    {
        await SavedCalendar();
        var rules = new[] { """{"kind":"fixed","month":12,"day":25}""", """{"kind":"relativeWeekday","month":12,"week":1,"dayOfWeek":1}""", """{"kind":"easter","offset":0}""", """{"kind":"lunar","calendar":"Islamic","month":1,"day":1}""", """{"kind":"custom","rules":{"ruleType":"Formula","formula":"12/31"}}""" };
        var i = 0; foreach (var rule in rules) { var input = DefinitionInput(Id(jurisdictions["STATE"]), "Rule " + i++); input["rule"] = JsonNode.Parse(rule); await Create("holiday-definitions", input); }
    }
    [Given("it has an active calendar-specific holiday")]
    public Task CalendarSpecific() => CreateHoliday("Shutdown", "2026-12-24", "Workshop");
    [When("I preview the month December {int}")]
    public async Task MonthPreview(int year) => monthDates = await Dates(calendars["Workshop"], $"{year}-12-01", $"{year}-12-31");
    [When("I preview the year {int}")]
    public async Task YearPreview(int year) => yearDates = await Dates(calendars["Workshop"], $"{year}-01-01", $"{year}-12-31");
    [Then("December dates and holiday names agree in both previews")]
    public void DecemberAgrees() { var december = yearDates!["items"]!.AsArray().Where(d => d!["date"]!.GetValue<string>().StartsWith("2027-12", StringComparison.Ordinal)).Select(d => d!.ToJsonString()); Assert.Equal(monthDates!["items"]!.AsArray().Select(d => d!.ToJsonString()), december); }
    [Then("each occurrence identifies its definition or calendar-specific source")]
    public void SourcesIdentified() => Assert.All(yearDates!["items"]!.AsArray().SelectMany(d => d!["holidays"]!.AsArray()), h => Assert.NotNull(h![h["source"]!.GetValue<string>() == "public" ? "definitionId" : "calendarHolidayId"]));
    [Then("no saved holiday has been created by previewing")]
    [Then("generation has not saved new calendar holidays")]
    public async Task NoSavedInstances() { var records = (await List("calendar-holidays"))["items"]!.AsArray(); Assert.Single(records); Assert.Equal(Id(holiday!), records[0]!["id"]!.GetValue<string>()); }
    [When("I generate the calendar holidays for {int} twice")]
    public async Task GenerateTwice(int year) { duplicateGenerations.Add(await Generate(Id(jurisdictions["STATE"]), year)); duplicateGenerations.Add(await Generate(Id(jurisdictions["STATE"]), year)); }
    [Then("each response contains each generated occurrence once")]
    public void NoDuplicateInstances() { Assert.True(JsonNode.DeepEquals(duplicateGenerations[0], duplicateGenerations[1])); var items = duplicateGenerations[0]["items"]!.AsArray(); Assert.Equal(5, items.Count); Assert.Equal(items.Count, items.Select(i => i!["definitionId"]!.GetValue<string>() + i["calculatedDate"]!.GetValue<string>()).Distinct().Count()); }
    [Then("its date, observation and source agree with the preview")]
    public void GenerationAgrees() { var preview = yearDates!["items"]!.AsArray().SelectMany(d => d!["holidays"]!.AsArray()).ToArray(); foreach (var item in duplicateGenerations[0]["items"]!.AsArray()) Assert.Contains(preview, p => JsonNode.DeepEquals(item, p)); }
    [Then("calendar-specific holidays are preserved")]
    public async Task CustomPreserved() => Assert.True(JsonNode.DeepEquals(holiday, await Read("calendar-holidays", holiday!)));
    [Given("two observed holiday definitions calculate to the same date in a jurisdiction")]
    public async Task Coincident() { await SavedCalendar(); foreach (var name in new[] { "First", "Second" }) await Create("holiday-definitions", DefinitionInput(Id(jurisdictions["STATE"]), name)); }
    [When("I preview and generate that year")]
    public async Task CollisionPreview() { await YearPreview(2027); generated = await Generate(Id(jurisdictions["STATE"]), 2027); }
    [Then("both holidays are returned with a collision indication")]
    public void CollisionVisible() { Assert.Equal(2, generated!["items"]!.AsArray().Count); Assert.Single(generated["conflicts"]!.AsArray()); Assert.Single(yearDates!["conflicts"]!.AsArray()); Assert.Equal("2027-12-25", yearDates["conflicts"]![0]!["date"]!.GetValue<string>()); Assert.Equal(2, yearDates["items"]!.AsArray().Single(d => d!["date"]!.GetValue<string>() == "2027-12-25")!["holidays"]!.AsArray().Count); }
    // AC-25 (2026-12-06) superseded "or shifted to an invented date": substitutes skip weekdays already taken.
    [Then("neither holiday is silently removed, and the second takes the next free weekday")]
    public void CollisionDates()
    {
        var items = generated!["items"]!.AsArray();
        Assert.All(items, h => Assert.Equal("2027-12-25", h!["calculatedDate"]!.GetValue<string>()));
        Assert.Equal(["2027-12-27", "2027-12-28"], items.Select(h => h!["observedDate"]!.GetValue<string>()).Order());
    }
    [Given("identical definitions, rules and requested years {int} through {int}")]
    public async Task ExplicitYears(int from, int to) { Assert.Equal(2026, from); Assert.Equal(2028, to); await CompleteCalendar(); }
    [When("I preview and generate with the current date set to {string}")]
    public async Task FirstClock(string date)
    {
        host.Clock.Today = DateOnly.Parse(date);
        for (var year = 2026; year <= 2028; year++) clockResults[year] = await Generate(Id(jurisdictions["STATE"]), year);
    }
    [When("I repeat with the current date set to {string}")]
    public async Task SecondClock(string date)
    {
        host.Clock.Today = DateOnly.Parse(date);
        for (var year = 2026; year <= 2028; year++) generatedYears[year] = await Generate(Id(jurisdictions["STATE"]), year);
    }
    [Then("calculated dates, observed dates and occurrence identities are identical")]
    public void ClockIndependent() { foreach (var pair in clockResults) Assert.True(JsonNode.DeepEquals(pair.Value, generatedYears[pair.Key])); }
    [Then("no current-year default changes the explicit request")]
    public void NoCurrentYear() => Assert.All(generatedYears, pair => Assert.All(pair.Value["items"]!.AsArray(), i => Assert.Equal(pair.Key, i!["year"]!.GetValue<int>())));
}
