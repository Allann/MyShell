using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Xunit;
namespace Calendars.Tests;

public class ObservationInputTests
{
    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    public async Task Blank_optional_local_name_inherits_definition_name(string localName)
    {
        using var host = new CalendarHost(); using var client = host.CreateClient(); var jurisdiction = await CatalogTests.Create(client, "jurisdictions", CatalogTests.Jurisdiction()); var input = CatalogTests.Definition(CatalogTests.Id(jurisdiction)); input["jurisdictionRules"]![0]!["localName"] = localName; var definition = await CatalogTests.Create(client, "holiday-definitions", input); Assert.Null(definition["jurisdictionRules"]![0]!["localName"]);
        using var response = await client.PostAsJsonAsync("/api/holiday-definitions/generate", new { jurisdictionId = CatalogTests.Id(jurisdiction), year = 2027 }); response.EnsureSuccessStatusCode(); Assert.Equal("Fixture", (await response.Content.ReadFromJsonAsync<JsonObject>())!["items"]![0]!["name"]!.GetValue<string>());
    }
}
