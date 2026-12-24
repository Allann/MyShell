using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MyShell.Calendars;
using Reqnroll;
using Xunit;
namespace Calendars.Acceptance;

public sealed class AcceptanceHost(string path) : WebApplicationFactory<Program>
{
    public AcceptanceClock Clock { get; } = new();
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(new Dictionary<string, string?> { ["MYSHELL_STANDALONE"] = "true", ["CALENDARS_DATA_PATH"] = path }));
        builder.ConfigureServices(services => services.AddSingleton<TimeProvider>(Clock));
    }
}
public sealed class AcceptanceClock : TimeProvider
{
    public DateOnly Today { get; set; } = new(2026, 1, 1);
    public override DateTimeOffset GetUtcNow() => new(Today.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc));
}
[Binding]
public sealed class CalculationSteps : IDisposable
{
    private readonly string directory = Path.Combine(Path.GetTempPath(), "myshell-calendar-acceptance", Guid.NewGuid().ToString("N"));
    private readonly AcceptanceHost host;
    private readonly HttpClient client;
    private JsonObject rule = new();
    private HttpResponseMessage? response;
    private JsonObject? result;
    private string family = "";
    private int year = 2026;
    private DateOnly original;
    private JsonObject? ordinary;
    public CalculationSteps() { host = new(Path.Combine(directory, "catalog.db")); client = host.CreateClient(); }
    public void Dispose() { client.Dispose(); host.Dispose(); if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    private static JsonObject Node(object value) => JsonSerializer.SerializeToNode(value)!.AsObject();
    [Given("the holiday rule {string}")]
    public void HolidayRule(string description)
    {
        rule = description switch
        {
            "December 25" => Node(new { kind = "fixed", month = 12, day = 25 }),
            "February 29" => Node(new { kind = "fixed", month = 2, day = 29 }),
            "April 31" => Node(new { kind = "fixed", month = 4, day = 31 }),
            "first Monday of October" => Node(new { kind = "relativeWeekday", month = 10, week = 1, dayOfWeek = 1 }),
            "second Sunday of May" => Node(new { kind = "relativeWeekday", month = 5, week = 2, dayOfWeek = 7 }),
            "last Monday of May" => Node(new { kind = "relativeWeekday", month = 5, week = -1, dayOfWeek = 1 }),
            "fifth Monday of March" => Node(new { kind = "relativeWeekday", month = 3, week = 5, dayOfWeek = 1 }),
            "fifth Monday of February" => Node(new { kind = "relativeWeekday", month = 2, week = 5, dayOfWeek = 1 }),
            "Gregorian Easter minus 2" => Node(new { kind = "easter", offset = -2 }),
            "Gregorian Easter" => Node(new { kind = "easter", offset = 0 }),
            "Gregorian Easter plus 1" => Node(new { kind = "easter", offset = 1 }),
            _ => throw new ArgumentException(description)
        };
    }
    [When("I preview the rule for year {int}")]
    [When("I preview the rule for Gregorian year {int}")]
    public async Task Preview(int requestedYear)
    {
        year = requestedYear; response = await client.PostAsJsonAsync("/api/holiday-definitions/preview", new { name = "Fixture", rule, years = new[] { year }, substituteRule = "noSubstitute" }); result = await response.Content.ReadFromJsonAsync<JsonObject>();
    }
    [Then("its calculated date is {string}")]
    public void DateIs(string expected) { Assert.Equal(HttpStatusCode.OK, response!.StatusCode); Assert.Equal(expected, Assert.Single(result!["items"]!.AsArray())!["calculatedDate"]!.GetValue<string>()); }
    [Then("the preview reports {string} for that year")]
    public void CalculationError(string reason)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response!.StatusCode); Assert.NotNull(result!["code"]);
        Assert.Contains(reason == "occurrence does not exist" ? "occurrence" : reason == "date does not exist" ? "date" : "", result["title"]!.GetValue<string>(), StringComparison.OrdinalIgnoreCase);
    }
    [Then("it does not report a successful substitute date")]
    [Then("it does not silently return January 1")]
    public void NoSuccess() { Assert.Null(result!["items"]); Assert.NotNull(result["code"]); }
    [Given("a lunar rule using {string} month {int} day {int}")]
    public void Lunar(string requestedFamily, int month, int day) { family = requestedFamily; rule = Node(new { kind = "lunar", calendar = family, month, day, isLeapMonth = false }); }
    [Given("its conversion profile and supported range are declared")]
    public void Profile() { Assert.Contains(family, new[] { "Chinese", "Islamic", "Hebrew" }); }
    [Then("its calculated dates in that Gregorian year are {string}")]
    public void LunarDates(string dates) { Assert.Equal(HttpStatusCode.OK, response!.StatusCode); Assert.Equal(dates.Split(',', StringSplitOptions.TrimEntries), result!["items"]!.AsArray().Select(i => i!["calculatedDate"]!.GetValue<string>())); }
    [Then("the result identifies the exact conversion profile")]
    public void IdentifiesProfile() => Assert.All(result!["items"]!.AsArray(), item => Assert.Contains(family switch { "Chinese" => "ChineseLunisolarCalendar", "Islamic" => "HijriCalendar (HijriAdjustment=0)", _ => "HebrewCalendar" }, item!["calculationMethod"]!.GetValue<string>()));
    [Given("an Islamic month 1 day 1 rule with the zero-adjustment Hijri profile")]
    public void Islamic() => Lunar("Islamic", 1, 1);
    [Then("neither is lost by selecting only the lunar year on January 1")]
    public void TwoOccurrences() => Assert.Equal(2, result!["items"]!.AsArray().Count);
    [Given("Chinese ordinary-month and leap-month rules for the same month and day")]
    public void ChineseLeap() => Lunar("Chinese", 2, 1);
    [When("I preview a supported year containing that leap month")]
    public async Task LeapYear() { await Preview(2023); ordinary = result!.DeepClone().AsObject(); rule["isLeapMonth"] = true; await Preview(2023); }
    [Then("each rule identifies its own distinct Gregorian occurrence")]
    public void DistinctLeap() { Assert.Equal("2023-02-20", ordinary!["items"]![0]!["calculatedDate"]!.GetValue<string>()); DateIs("2023-03-22"); }
    [When("I preview a year without that leap month")]
    public Task WithoutLeap() => Preview(2026);
    [Then("the leap-month rule reports no such lunar date rather than an ordinary-month occurrence")]
    public void NoLeap() { Assert.Equal(HttpStatusCode.BadRequest, response!.StatusCode); NoSuccess(); }
    [Given("a lunar rule with {string}")]
    public void InvalidLunar(string problem)
    {
        Lunar("Chinese", 1, 1); year = 2026;
        switch (problem) { case "unknown lunar family": rule["calendar"] = "Unknown"; break; case "missing lunar month": rule.Remove("month"); break; case "missing lunar day": rule.Remove("day"); break; case "nonexistent lunar date": rule["day"] = 31; break; case "year outside the conversion range": year = 1800; break; default: throw new ArgumentException(problem); }
    }
    [When("I request its calculation")]
    public Task Calculate() => Preview(year);
    [Then("the result reports a validation error")]
    [Then("an actionable calculation error is reported")]
    public void Invalid() { Assert.Equal(HttpStatusCode.BadRequest, response!.StatusCode); Assert.NotNull(result!["code"]); Assert.False(string.IsNullOrWhiteSpace(result["title"]!.GetValue<string>())); }
    [Given("a custom formula {string}")]
    public void Formula(string formula) => rule = Node(new { kind = "custom", rules = new { ruleType = "Formula", formula } });
    [Given("a custom conditional rule whose first condition is {string}")]
    public void Conditional(string condition) => rule = Node(new { kind = "custom", rules = new { ruleType = "Conditional", conditions = new[] { new { condition, formula = "1/1 + 1" } }, defaultFormula = "1/1 + 2" } });
    [Given("the matching formula is {string} and default formula is {string}")]
    public void BranchFormulas(string formula, string fallback) { Assert.Equal(formula, rule["rules"]!["conditions"]![0]!["formula"]!.GetValue<string>()); Assert.Equal(fallback, rule["rules"]!["defaultFormula"]!.GetValue<string>()); }
    [Given("conditional branches in this order")]
    public void Branches(Table branches) => rule = Node(new { kind = "custom", rules = new { ruleType = "Conditional", conditions = branches.Rows.Select(r => new { condition = r["condition"], formula = r["formula"] }) } });
    [Given("a composite rule combining {string} and {string} using {string}")]
    public void Composite(string first, string last, string operation) => rule = Node(new { kind = "custom", rules = new { ruleType = "Composite", subRules = new[] { new { formula = first }, new { formula = last } }, compositeOperation = operation } });
    [Then("the calculation contains no local time or time-zone conversion")]
    public void DateOnlyResult() => Assert.All(result!["items"]!.AsArray(), item => Assert.Matches(@"^\d{4}-\d{2}-\d{2}$", item!["calculatedDate"]!.GetValue<string>()));
    [Given("the custom rule problem {string}")]
    public void CustomProblem(string problem)
    {
        switch (problem)
        {
            case "empty formula": Formula(""); break;
            case "unsupported formula": Formula("RUN_SYSTEM_CODE()"); break;
            case "malformed rule document": rule = Node(new { kind = "custom", rules = "not an object" }); break;
            case "no matching condition and no default": Conditional("YEAR > 9999"); rule["rules"]!.AsObject().Remove("defaultFormula"); break;
            case "modulo divisor zero": Conditional("YEAR % 0 == 0"); break;
            case "composite with no subrules": Composite("1/1", "1/2", "FIRST"); rule["rules"]!["subRules"] = new JsonArray(); break;
            case "unsupported composite operation": Composite("1/1", "1/2", "INVALID"); break;
            case "invalid month or weekday": Formula("FIRST_FUNDAY(13)"); break;
            default: throw new ArgumentException(problem);
        }
    }
    [When("I validate and preview the rule for year {int}")]
    public Task ValidatePreview(int requestedYear) => Preview(requestedYear);
    [Then("saved definitions remain unchanged")]
    public async Task Unchanged() => Assert.Equal(0, (await client.GetFromJsonAsync<JsonObject>("/api/holiday-definitions"))!["total"]!.GetValue<int>());
    [Given("an observed holiday calculated on {string}")]
    public void Original(string date) { original = DateOnly.Parse(date); rule = Node(new { kind = "fixed", month = original.Month, day = original.Day }); }
    [When("I apply substitution {string}")]
    public async Task Substitute(string description)
    {
        var substitute = description switch { "no substitute" => "noSubstitute", "sacred date" => "sacredDate", "move to Monday" => "moveToMonday", "move to Friday" => "moveToFriday", "nearest weekday" => "moveToNearestWorkday", "custom substitution" => "customRule", _ => throw new ArgumentException(description) };
        response = await client.PostAsJsonAsync("/api/holiday-definitions/preview", new { name = "Fixture", rule, years = new[] { original.Year }, substituteRule = substitute }); result = await response.Content.ReadFromJsonAsync<JsonObject>();
    }
    [Then("its observed date is {string}")]
    public void Observed(string expected) { Assert.Equal(HttpStatusCode.OK, response!.StatusCode); Assert.Equal(expected, Assert.Single(result!["items"]!.AsArray())!["observedDate"]!.GetValue<string>()); }
    [Then("both its original and observed dates remain visible")]
    public void BothDates() { var item = Assert.Single(result!["items"]!.AsArray()); Assert.Equal(original.ToString("yyyy-MM-dd"), item!["calculatedDate"]!.GetValue<string>()); Assert.NotNull(item["observedDate"]); }
}
