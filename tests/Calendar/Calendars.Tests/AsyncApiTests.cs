using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.Data.Sqlite;
using MyShell.EventDelivery;
using Xunit;
using static Calendars.Tests.CatalogTests;

namespace Calendars.Tests;

/// <summary>Event delivery: Calendar's AsyncAPI document describes exactly the events it publishes, with the payload it really sends.</summary>
public class AsyncApiTests
{
    internal static JsonObject Document(string file)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "MyShell.slnx"))) directory = directory.Parent;
        return JsonNode.Parse(File.ReadAllText(Path.Combine(directory!.FullName, "docs", "events", file)))!.AsObject();
    }

    internal static JsonObject Resolve(JsonObject document, JsonNode node) =>
        node["$ref"]?.GetValue<string>() is { } reference
            ? Resolve(document, reference["#/".Length..].Split('/').Aggregate((JsonNode)document, (current, part) => current[part]!))
            : node.AsObject();

    /// <summary>Each message's event type and the property names its payload schema declares.</summary>
    internal static Dictionary<string, string[]> Messages(JsonObject document) =>
        document["components"]!["messages"]!.AsObject().ToDictionary(
            m => m.Value!["name"]!.GetValue<string>(),
            m => Resolve(document, m.Value!["payload"]!)["properties"]!.AsObject().Select(p => p.Key).Order().ToArray());

    [Fact]
    public async Task The_document_lists_every_published_type_with_the_payload_Calendar_sends()
    {
        var document = Document("calendars.asyncapi.json");
        Assert.Equal("3.0.0", document["asyncapi"]!.GetValue<string>());
        var messages = Messages(document);
        Assert.Equal(MyShell.Calendars.CalendarDefinition.Manifest.Events!.Publishes.Order(), messages.Keys.Order());
        Assert.All(document["channels"]!.AsObject(), channel => Assert.StartsWith("calendars.calendar.", channel.Value!["address"]!.GetValue<string>()));

        using var host = new CalendarHost(); using var client = host.CreateClient();
        var (_, calendar) = await CreateCalendar(client);
        calendar["isActive"] = false;
        (await client.PutAsJsonAsync($"/api/calendars/{Id(calendar)}", calendar)).EnsureSuccessStatusCode();
        (await client.PostAsJsonAsync($"/api/calendars/{Id(calendar)}/retire", new { version = 2 })).EnsureSuccessStatusCode();
        await using var connection = new SqliteConnection($"Data Source={host.DatabasePath};Pooling=False");
        await connection.OpenAsync();
        var sent = await SqliteOutbox.PendingAsync(connection, 100);
        Assert.Equal(["calendar.changed", "calendar.created", "calendar.retired", "calendar.workingYearChanged"], sent.Select(e => e.Type).Distinct().Order());
        foreach (var fact in sent)
            Assert.Equal(messages[fact.Type], JsonNode.Parse(fact.Data)!.AsObject().Select(p => p.Key).Order().ToArray());
    }
}
