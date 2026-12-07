using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Xunit;
namespace Calendars.Tests;

public class RangeOffsetTests
{
    private static async Task<(JsonObject Calendar, JsonObject Definition)> CalendarDefinition(HttpClient client)
    {
        var (root, calendar) = await CatalogTests.CreateCalendar(client);
        return (calendar, CatalogTests.Definition(CatalogTests.Id(root)));
    }

    [Theory]
    [InlineData("Formula", "1/1 +800", "", 2025)]
    [InlineData("Formula", "12/31 -800", "", 2029)]
    [InlineData("Formula", "1/1 +800", "", 1)]
    [InlineData("Formula", "12/31 -800", "", 9999)]
    [InlineData("Conditional", "1/1 +800", "", 2025)]
    [InlineData("ConditionalFallback", "12/31 -800", "", 2029)]
    [InlineData("Composite", "1/1 +800", "FIRST", 2025)]
    [InlineData("Composite", "12/31 -800", "LAST", 2029)]
    [InlineData("Composite", "1/1 +800", "AVERAGE", 2025)]
    public async Task Date_queries_retain_the_public_preview_occurrence(string kind, string formula, string operation, int year)
    {
        using var host = new CalendarHost(); using var client = host.CreateClient();
        var (calendar, input) = await CalendarDefinition(client);
        JsonObject rules = kind switch {
            "Formula" => new() { ["ruleType"] = "Formula", ["formula"] = formula },
            "Composite" => new() { ["ruleType"] = "Composite", ["compositeOperation"] = operation, ["subRules"] = new JsonArray(new JsonObject { ["formula"] = formula }, new JsonObject { ["formula"] = formula }) },
            _ => new() { ["ruleType"] = "Conditional", ["conditions"] = new JsonArray(new JsonObject { ["condition"] = "YEAR < 2000", ["formula"] = "1/1" }, new JsonObject { ["condition"] = kind == "Conditional" ? "YEAR > 2000" : "YEAR < 2000", ["formula"] = formula }), ["defaultFormula"] = formula }
        };
        input["rule"] = new JsonObject { ["kind"] = "custom", ["rules"] = rules };
        input["jurisdictionRules"]![0]!["substituteRule"] = "noSubstitute";
        await CatalogTests.Create(client, "holiday-definitions", input);
        using var previewResponse = await client.PostAsJsonAsync("/api/holiday-definitions/preview", new JsonObject { ["rule"] = input["rule"]!.DeepClone(), ["years"] = new JsonArray(year), ["substituteRule"] = "noSubstitute" });
        previewResponse.EnsureSuccessStatusCode();
        var preview = (await previewResponse.Content.ReadFromJsonAsync<JsonObject>())!["items"]![0]!;
        var date = preview["calculatedDate"]!.GetValue<string>();
        var result = await client.GetFromJsonAsync<JsonObject>($"/api/calendars/{CatalogTests.Id(calendar)}/dates?from={date}&to={date}");
        Assert.Contains(result!["items"]![0]!["holidays"]!.AsArray(), h => h!["year"]!.GetValue<int>() == year && h["calculatedDate"]!.GetValue<string>() == date);
    }

    [Fact]
    public async Task Requested_year_still_reports_invalid_leap_day()
    {
        using var host = new CalendarHost(); using var client = host.CreateClient();
        var (calendar, input) = await CalendarDefinition(client); input["rule"] = JsonNode.Parse("""{"kind":"fixed","month":2,"day":29}""");
        await CatalogTests.Create(client, "holiday-definitions", input);
        using var response = await client.GetAsync($"/api/calendars/{CatalogTests.Id(calendar)}/dates?from=2027-03-01&to=2027-03-01");
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("invalid_date", (await response.Content.ReadFromJsonAsync<JsonObject>())!["code"]!.GetValue<string>());
    }

    [Fact]
    public async Task Multi_year_offset_observed_in_previous_year_remains_visible()
    {
        using var host = new CalendarHost(); using var client = host.CreateClient();
        var (calendar, input) = await CalendarDefinition(client);
        input["rule"] = JsonNode.Parse("""{"kind":"custom","rules":{"ruleType":"Formula","formula":"1/1 +1095"}}""");
        input["jurisdictionRules"]![0]!["substituteRule"] = "moveToFriday";
        await CatalogTests.Create(client, "holiday-definitions", input);
        var result = await client.GetFromJsonAsync<JsonObject>($"/api/calendars/{CatalogTests.Id(calendar)}/dates?from=2027-12-31&to=2027-12-31");
        var occurrence = Assert.Single(result!["items"]![0]!["holidays"]!.AsArray());
        Assert.Equal(2025, occurrence!["year"]!.GetValue<int>());
        Assert.Equal("2028-01-01", occurrence["calculatedDate"]!.GetValue<string>());
        Assert.Equal("2027-12-31", occurrence["observedDate"]!.GetValue<string>());
    }
}
