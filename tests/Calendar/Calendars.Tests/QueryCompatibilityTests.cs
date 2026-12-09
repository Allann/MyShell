using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Xunit;
namespace Calendars.Tests;

public class QueryCompatibilityTests
{
    [Fact]
    public async Task Management_preserves_source_search_fields_and_orderings()
    {
        using var host = new CalendarHost(); using var client = host.CreateClient(); var root = await CatalogTests.Create(client, "jurisdictions", CatalogTests.Jurisdiction("A")); await CatalogTests.Create(client, "jurisdictions", CatalogTests.Jurisdiction("Z"));
        var ordered = (await client.GetFromJsonAsync<JsonObject>("/api/jurisdictions?order=code_desc"))!["items"]!.AsArray(); Assert.Equal("Z", ordered[0]!["code"]!.GetValue<string>());
        var calendar = await CatalogTests.Create(client, "calendars", CatalogTests.Calendar(CatalogTests.Id(root)));
        Assert.Single((await client.GetFromJsonAsync<JsonObject>("/api/calendars?search=Brisbane"))!["items"]!.AsArray());
        var utc = CatalogTests.Calendar(CatalogTests.Id(root)); utc["name"] = "UTC office"; utc["timeZone"] = "UTC"; await CatalogTests.Create(client, "calendars", utc);
        Assert.Equal("UTC office", (await client.GetFromJsonAsync<JsonObject>("/api/calendars?order=timezone_desc"))!["items"]![0]!["name"]!.GetValue<string>());
        var created = (await client.GetFromJsonAsync<JsonObject>("/api/jurisdictions?order=created"))!["items"]!.AsArray().Select(x => x!["id"]!.GetValue<string>()).ToArray();
        Assert.Equal(created.Order(StringComparer.OrdinalIgnoreCase), created);
        var fixedInput = CatalogTests.Definition(CatalogTests.Id(root)); fixedInput["legislativeReference"] = "Special reference"; await CatalogTests.Create(client, "holiday-definitions", fixedInput);
        var easterInput = CatalogTests.Definition(CatalogTests.Id(root)); easterInput["rule"] = JsonNode.Parse("""{"kind":"easter","offset":0}"""); await CatalogTests.Create(client, "holiday-definitions", easterInput);
        Assert.Single((await client.GetFromJsonAsync<JsonObject>("/api/holiday-definitions?search=Special"))!["items"]!.AsArray());
        Assert.Equal("easter", (await client.GetFromJsonAsync<JsonObject>("/api/holiday-definitions?order=method"))!["items"]![0]!["rule"]!["kind"]!.GetValue<string>());
        var onlyEaster = (await client.GetFromJsonAsync<JsonObject>("/api/holiday-definitions?calculationMethod=easter"))!["items"]!.AsArray(); Assert.Equal("easter", Assert.Single(onlyEaster)!["rule"]!["kind"]!.GetValue<string>());
        var one = CatalogTests.Holiday(CatalogTests.Id(calendar)); one["name"] = "A later"; one["date"] = "2026-12-25"; await CatalogTests.Create(client, "calendar-holidays", one);
        one = CatalogTests.Holiday(CatalogTests.Id(calendar)); one["name"] = "Z earlier"; await CatalogTests.Create(client, "calendar-holidays", one);
        Assert.Equal("Z earlier", (await client.GetFromJsonAsync<JsonObject>("/api/calendar-holidays?order=name_desc"))!["items"]![0]!["name"]!.GetValue<string>());
        Assert.Equal("A later", (await client.GetFromJsonAsync<JsonObject>("/api/calendar-holidays?order=date_desc"))!["items"]![0]!["name"]!.GetValue<string>());
        Assert.Equal("Z earlier", (await client.GetFromJsonAsync<JsonObject>("/api/calendar-holidays?from=2027-12-24&to=2027-12-25&order=name_desc"))!["items"]![0]!["name"]!.GetValue<string>());
        one = CatalogTests.Holiday(CatalogTests.Id(calendar)); one["holidayType"] = "optionalHoliday"; one["name"] = "Optional"; await CatalogTests.Create(client, "calendar-holidays", one);
        Assert.Equal("Optional", (await client.GetFromJsonAsync<JsonObject>("/api/calendar-holidays?order=type_desc"))!["items"]![0]!["name"]!.GetValue<string>());
    }
    [Fact]
    public async Task Huge_page_is_empty_instead_of_overflowing_to_first_page()
    {
        using var host = new CalendarHost(); using var client = host.CreateClient(); await CatalogTests.Create(client, "jurisdictions", CatalogTests.Jurisdiction()); Assert.Empty((await client.GetFromJsonAsync<JsonObject>("/api/jurisdictions?page=2147483647&pageSize=200"))!["items"]!.AsArray());
    }
}
