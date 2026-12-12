using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.Data.Sqlite;
using MyShell.EventDelivery;
using MyShell.People;
using Xunit;

namespace People.Tests;

/// <summary>People's AsyncAPI document describes exactly the facts it publishes, with the payloads it really sends (Data Sharing rule 1).</summary>
public class AsyncApiTests
{
    private static JsonObject Document()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "MyShell.slnx"))) directory = directory.Parent;
        return JsonNode.Parse(File.ReadAllText(Path.Combine(directory!.FullName, "docs", "events", "people.asyncapi.json")))!.AsObject();
    }

    private static JsonObject Resolve(JsonObject document, JsonNode node) =>
        node["$ref"]?.GetValue<string>() is { } reference
            ? Resolve(document, reference["#/".Length..].Split('/').Aggregate((JsonNode)document, (current, part) => current[part]!))
            : node.AsObject();

    /// <summary>The property names a schema declares, following <c>allOf</c> so a message can extend the published profile.</summary>
    private static IEnumerable<string> Names(JsonObject document, JsonObject schema) =>
        (schema["allOf"] is JsonArray parts ? parts.SelectMany(p => Names(document, Resolve(document, p!))) : [])
            .Concat(schema["properties"] is JsonObject properties ? properties.Select(p => p.Key) : []);

    [Fact]
    public async Task The_document_lists_every_published_type_with_the_payload_People_sends()
    {
        var document = Document();
        Assert.Equal("3.0.0", document["asyncapi"]!.GetValue<string>());
        var messages = document["components"]!["messages"]!.AsObject().ToDictionary(m => m.Value!["name"]!.GetValue<string>(), m => Resolve(document, m.Value!["payload"]!));
        Assert.Equal(PeopleDefinition.Manifest.Events!.Publishes.Order(), messages.Keys.Order());
        Assert.All(document["channels"]!.AsObject(), channel => Assert.StartsWith("people.", channel.Value!["address"]!.GetValue<string>()));

        // Produce every type: the sample registers people; then a profile change, a departure, its undoing and a deletion.
        using var host = new PeopleHost();
        using var hr = host.As("grace.okafor");
        (await host.CreateClient().PostAsync("/api/sample", null)).EnsureSuccessStatusCode();
        var mei = (await hr.GetFromJsonAsync<JsonObject>("/api/people?text=Mei"))!["items"]![0]!;
        var id = mei["id"]!.GetValue<string>();
        var start = mei["profile"]!["start"]!.GetValue<string>();
        (await hr.PutAsJsonAsync($"/api/people/{id}", new { revision = 2, legalGivenNames = "Mei", familyName = "Chen", preferredName = "May" })).EnsureSuccessStatusCode();
        (await hr.PutAsJsonAsync($"/api/people/{id}/periods/{start}", new { revision = 3, employmentType = "employee", start, end = "2030-01-31" })).EnsureSuccessStatusCode();
        (await hr.PutAsJsonAsync($"/api/people/{id}/periods/{start}", new { revision = 4, employmentType = "employee", start })).EnsureSuccessStatusCode();
        (await hr.PostAsJsonAsync($"/api/people/{id}/delete", new { revision = 5 })).EnsureSuccessStatusCode();

        await using var connection = new SqliteConnection($"Data Source={host.DatabasePath};Pooling=False");
        await connection.OpenAsync();
        var sent = await SqliteOutbox.PendingAsync(connection, 10_000);
        Assert.Equal(messages.Keys.Order(), sent.Select(e => e.Type).Distinct().Order());
        foreach (var fact in sent.DistinctBy(f => f.Type))
            Assert.Equal(Names(document, messages[fact.Type]).Order(), JsonNode.Parse(fact.Data)!.AsObject().Select(p => p.Key).Order());
    }

    [Fact]
    public async Task The_document_declares_the_events_People_consumes_and_the_snapshot_it_serves()
    {
        var document = Document();
        var consumes = document["x-consumes"]!.AsArray().Select(c => (c!["from"]!.GetValue<string>(), string.Join(",", c["types"]!.AsArray().Select(t => t!.GetValue<string>()))));
        Assert.Equal(PeopleDefinition.Manifest.Events!.Consumes.Select(c => (c.From, string.Join(",", c.Types))), consumes);

        var snapshot = document["x-snapshot"]!.AsObject();
        Assert.Equal(PeopleDefinition.Manifest.Events!.Snapshot, snapshot["path"]!.GetValue<string>());
        using var host = new PeopleHost();
        using var client = host.CreateClient();
        var served = (await client.GetFromJsonAsync<JsonObject>(PeopleDefinition.Manifest.Events!.Snapshot))!;
        Assert.Equal(served.Select(p => p.Key).Order(), Resolve(document, snapshot["schema"]!)["properties"]!.AsObject().Select(p => p.Key).Order());
    }
}
