using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Xunit;
namespace Calendars.Tests;

public class GenerationTests
{
    private static async Task<JsonObject> Generate(HttpClient client, string jurisdiction, int year, string? definition = null)
    {
        var response = await client.PostAsJsonAsync("/api/holiday-definitions/generate", new { jurisdictionId = jurisdiction, year, definitionId = definition }); Assert.Equal(HttpStatusCode.OK, response.StatusCode); return (await response.Content.ReadFromJsonAsync<JsonObject>())!;
    }
    [Fact]
    public async Task Inheritance_effective_overrides_unobserved_inactive_selection_and_collisions()
    {
        using var host = new CalendarHost(); using var client = host.CreateClient(); var root = await CatalogTests.CreateJurisdiction(client); var local = await CatalogTests.Create(client, "jurisdictions", CatalogTests.Jurisdiction("LOCAL", CatalogTests.Id(root)));
        var input = CatalogTests.Definition(CatalogTests.Id(root)); input["jurisdictionRules"]![0]!["localName"] = null;
        input["jurisdictionRules"]!.AsArray().Add(new JsonObject { ["jurisdictionId"] = CatalogTests.Id(local), ["isObserved"] = true, ["substituteRule"] = "sacredDate", ["localName"] = "Local fixture", ["effectiveFrom"] = "2027-01-01", ["effectiveTo"] = "2027-12-31" });
        var definition = await CatalogTests.Create(client, "holiday-definitions", input);
        var inactive = CatalogTests.Definition(CatalogTests.Id(root)); inactive["isActive"] = false; await CatalogTests.Create(client, "holiday-definitions", inactive);
        var unobserved = CatalogTests.Definition(CatalogTests.Id(root)); unobserved["jurisdictionRules"]!.AsArray().Add(new JsonObject { ["jurisdictionId"] = CatalogTests.Id(local), ["isObserved"] = false, ["substituteRule"] = "noSubstitute" }); await CatalogTests.Create(client, "holiday-definitions", unobserved);
        var generated = await Generate(client, CatalogTests.Id(local), 2027); var item = Assert.Single(generated["items"]!.AsArray()); Assert.Equal("Local fixture", item!["name"]!.GetValue<string>()); Assert.Equal("2027-12-25", item["observedDate"]!.GetValue<string>());
        var inherited = Assert.Single((await Generate(client, CatalogTests.Id(local), 2028))["items"]!.AsArray()); Assert.Equal("Fixture", inherited!["name"]!.GetValue<string>()); Assert.Equal("2028-12-25", inherited["observedDate"]!.GetValue<string>());
        var second = CatalogTests.Definition(CatalogTests.Id(local)); second["name"] = "Coincident"; second["jurisdictionRules"]![0]!["substituteRule"] = "sacredDate"; await CatalogTests.Create(client, "holiday-definitions", second);
        generated = await Generate(client, CatalogTests.Id(local), 2027); Assert.Equal(2, generated["items"]!.AsArray().Count); Assert.Single(generated["conflicts"]!.AsArray()); Assert.Single((await Generate(client, CatalogTests.Id(local), 2027, CatalogTests.Id(definition)))["items"]!.AsArray());
        Assert.Equal(0, (await client.GetFromJsonAsync<JsonObject>("/api/calendar-holidays"))!["total"]!.GetValue<int>());
    }
    [Fact]
    public async Task Preview_uses_same_calculation_and_reports_errors()
    {
        using var host = new CalendarHost(); using var client = host.CreateClient();
        var response = await client.PostAsJsonAsync("/api/holiday-definitions/preview", new { name = "Islamic", rule = new { kind = "lunar", calendar = "Islamic", month = 1, day = 1 }, years = new[] { 2008 }, substituteRule = "noSubstitute" }); Assert.Equal(HttpStatusCode.OK, response.StatusCode); var result = await response.Content.ReadFromJsonAsync<JsonObject>(); Assert.Equal(new[] { "2008-01-09", "2008-12-28" }, result!["items"]!.AsArray().Select(x => x!["calculatedDate"]!.GetValue<string>()));
        response = await client.PostAsJsonAsync("/api/holiday-definitions/preview", new { name = "Invalid date", rule = new { kind = "fixed", month = 2, day = 29 }, years = new[] { 2027 }, substituteRule = "noSubstitute" }); Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode); Assert.NotNull((await response.Content.ReadFromJsonAsync<JsonObject>())!["code"]);
    }
    [Fact]
    public async Task Annual_range_filters_and_calendar_dates_include_cross_year_observation()
    {
        using var host = new CalendarHost(); using var client = host.CreateClient(); var (root, calendar) = await CatalogTests.CreateCalendar(client); var id = CatalogTests.Id(calendar);
        var definition = CatalogTests.Definition(CatalogTests.Id(root)); Calendars.TestSupport.CalendarTestDocuments.FixedObservedRule(definition, 1, 1, "moveToFriday"); await CatalogTests.Create(client, "holiday-definitions", definition);
        await CatalogTests.Create(client, "calendar-holidays", CatalogTests.Holiday(id));
        var leap = CatalogTests.Holiday(id); leap["date"] = "2024-02-29"; leap["name"] = "Leap"; await CatalogTests.Create(client, "calendar-holidays", leap);
        var range = await client.GetFromJsonAsync<JsonObject>($"/api/calendar-holidays?calendarId={id}&from=2027-12-24&to=2027-12-24"); var annual = Assert.Single(range!["items"]!.AsArray()); Assert.Equal("2027-12-24", annual!["date"]!.GetValue<string>());
        range = await client.GetFromJsonAsync<JsonObject>($"/api/calendar-holidays?calendarId={id}&from=2027-02-28&to=2027-03-01"); Assert.Empty(range!["items"]!.AsArray());
        range = await client.GetFromJsonAsync<JsonObject>($"/api/calendar-holidays?calendarId={id}&from=2028-02-29&to=2028-02-29"); Assert.Single(range!["items"]!.AsArray());
        var response = await client.GetAsync($"/api/calendars/{id}/dates?from=2021-12-31&to=2021-12-31"); Assert.Equal(HttpStatusCode.OK, response.StatusCode); var dates = (await response.Content.ReadFromJsonAsync<JsonObject>())!; var day = Assert.Single(dates["items"]!.AsArray()); Assert.False(day!["isWorkingDay"]!.GetValue<bool>()); var holiday = Assert.Single(day["holidays"]!.AsArray()); Assert.Equal("2022-01-01", holiday!["calculatedDate"]!.GetValue<string>()); Assert.Equal("2021-12-31", holiday["observedDate"]!.GetValue<string>());
        var month = await client.GetFromJsonAsync<JsonObject>($"/api/calendars/{id}/dates?from=2027-12-01&to=2027-12-31"); Assert.Equal(31, month!["items"]!.AsArray().Count); Assert.Single(month["items"]![23]!["holidays"]!.AsArray());
    }
}
