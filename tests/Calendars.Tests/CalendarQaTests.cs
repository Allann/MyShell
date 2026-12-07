using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.Data.Sqlite;
using Xunit;

namespace Calendars.Tests;

public sealed class CalendarQaTests
{
    [Fact]
    public async Task Step09_date_query_includes_custom_occurrence_from_two_nominal_years_earlier()
    {
        using var host = new CalendarHost();
        using var client = host.CreateClient();
        var (root, calendar) = await CatalogTests.CreateCalendar(client);
        var definition = CatalogTests.Definition(CatalogTests.Id(root));
        definition["name"] = "Long-offset fixture";
        definition["rule"] = JsonNode.Parse("""{"kind":"custom","rules":{"ruleType":"Formula","formula":"1/1 + 800"}}""");
        definition["jurisdictionRules"]![0]!["substituteRule"] = "noSubstitute";
        await CatalogTests.Create(client, "holiday-definitions", definition);
        var previewResponse = await client.PostAsJsonAsync("/api/holiday-definitions/preview", new JsonObject {
            ["rule"] = definition["rule"]!.DeepClone(), ["years"] = new JsonArray(2025), ["substituteRule"] = "noSubstitute"
        });
        previewResponse.EnsureSuccessStatusCode();
        var preview = await previewResponse.Content.ReadFromJsonAsync<JsonObject>();
        var date = preview!["items"]![0]!["calculatedDate"]!.GetValue<string>();
        Assert.Equal("2027-03-12", date);
        var dates = await client.GetFromJsonAsync<JsonObject>($"/api/calendars/{CatalogTests.Id(calendar)}/dates?from={date}&to={date}");
        var holidays = dates!["items"]![0]!["holidays"]!.AsArray();
        Assert.Contains(holidays, holiday => holiday!["name"]!.GetValue<string>() == "Local Fixture" && holiday["calculatedDate"]!.GetValue<string>() == date);
    }

    // QA step 12: fail after DELETE has executed inside the real SQLite transaction.
    // The trigger belongs only to this test's disposable database, never user data.
    [Fact]
    public async Task Step12_database_write_failure_rolls_back_all_records_and_retry_recovers()
    {
        using var host = new CalendarHost();
        using var client = host.CreateClient();
        var (root, calendar) = await CatalogTests.CreateCalendar(client);
        var definition = await CatalogTests.Create(client, "holiday-definitions", CatalogTests.Definition(CatalogTests.Id(root)));
        var holiday = await CatalogTests.Create(client, "calendar-holidays", CatalogTests.Holiday(CatalogTests.Id(calendar)));
        var records = new[] { ("jurisdictions", root), ("calendars", calendar), ("holiday-definitions", definition), ("calendar-holidays", holiday) };
        await using var database = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = host.DatabasePath, Pooling = false }.ToString());
        await database.OpenAsync();
        await using var command = database.CreateCommand();
        command.CommandText = "CREATE TRIGGER qa_abort_insert BEFORE INSERT ON catalog BEGIN SELECT RAISE(ABORT, 'QA forced write failure'); END;";
        await command.ExecuteNonQueryAsync();
        var changed = calendar.DeepClone().AsObject();
        changed["name"] = "Must not persist";
        var response = await client.PutAsJsonAsync($"/api/calendars/{CatalogTests.Id(calendar)}", changed);
        Assert.Equal(System.Net.HttpStatusCode.InternalServerError, response.StatusCode);
        foreach (var (collection, before) in records)
        {
            var after = await client.GetFromJsonAsync<JsonObject>($"/api/{collection}/{CatalogTests.Id(before)}");
            Assert.True(JsonNode.DeepEquals(before, after), $"{collection} changed after failed write");
        }
        command.CommandText = "DROP TRIGGER qa_abort_insert";
        await command.ExecuteNonQueryAsync();
        var recovered = await client.PutAsJsonAsync($"/api/calendars/{CatalogTests.Id(calendar)}", changed);
        Assert.True(recovered.IsSuccessStatusCode);
        var saved = await recovered.Content.ReadFromJsonAsync<JsonObject>();
        Assert.Equal("Must not persist", saved!["name"]!.GetValue<string>());
        Assert.Equal(2, saved["version"]!.GetValue<int>());
    }
}
