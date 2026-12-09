using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Xunit;
namespace Calendars.Tests;

public class DateBoundaryTests
{
    private static async Task<(JsonObject Root, JsonObject Calendar, JsonObject Definition)> LeapCalendar(HttpClient client)
    {
        var (root, calendar) = await CatalogTests.CreateCalendar(client);
        var definition = CatalogTests.Definition(CatalogTests.Id(root));
        definition["rule"] = JsonNode.Parse("""{"kind":"fixed","month":2,"day":29}""");
        return (root, calendar, definition);
    }

    [Fact]
    public async Task An_absent_adjacent_leap_day_does_not_hide_another_cross_year_substitution()
    {
        using var host = new CalendarHost(); using var client = host.CreateClient(); var (root, calendar, input) = await LeapCalendar(client);
        input["jurisdictionRules"]![0]!["effectiveFrom"] = "2022-01-01"; await CatalogTests.Create(client, "holiday-definitions", input);
        input = CatalogTests.Definition(CatalogTests.Id(root)); Calendars.TestSupport.CalendarTestDocuments.FixedObservedRule(input, 1, 1, "moveToFriday"); await CatalogTests.Create(client, "holiday-definitions", input);
        using var response = await client.GetAsync($"/api/calendars/{CatalogTests.Id(calendar)}/dates?from=2021-12-31&to=2021-12-31"); Assert.Equal(HttpStatusCode.OK, response.StatusCode); Assert.Equal("2022-01-01", Assert.Single((await response.Content.ReadFromJsonAsync<JsonObject>())!["items"]![0]!["holidays"]!.AsArray())!["calculatedDate"]!.GetValue<string>());
    }
    [Fact]
    public async Task Leap_year_range_does_not_fail_for_uncalculable_adjacent_years()
    {
        using var host = new CalendarHost(); using var client = host.CreateClient(); var (root, calendar, input) = await LeapCalendar(client); await CatalogTests.Create(client, "holiday-definitions", input);
        using var response = await client.GetAsync($"/api/calendars/{CatalogTests.Id(calendar)}/dates?from=2028-02-29&to=2028-02-29"); Assert.Equal(HttpStatusCode.OK, response.StatusCode); Assert.Single((await response.Content.ReadFromJsonAsync<JsonObject>())!["items"]![0]!["holidays"]!.AsArray());
        using var invalidYear = await client.PostAsJsonAsync("/api/holiday-definitions/generate", new { jurisdictionId = CatalogTests.Id(root), year = 2027 }); Assert.Equal(HttpStatusCode.BadRequest, invalidYear.StatusCode);
    }
}
