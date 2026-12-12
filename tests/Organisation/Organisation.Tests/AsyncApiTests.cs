using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.Data.Sqlite;
using MyShell.EventDelivery;
using MyShell.Organisation;
using Xunit;

namespace Organisation.Tests;

/// <summary>Event delivery: Organisation's AsyncAPI document describes exactly the facts it publishes, with the payloads it really sends.</summary>
public class AsyncApiTests
{
    private static JsonObject Document()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "MyShell.slnx"))) directory = directory.Parent;
        return JsonNode.Parse(File.ReadAllText(Path.Combine(directory!.FullName, "docs", "events", "organisation.asyncapi.json")))!.AsObject();
    }

    private static JsonObject Resolve(JsonObject document, JsonNode node) =>
        node["$ref"]?.GetValue<string>() is { } reference
            ? Resolve(document, reference["#/".Length..].Split('/').Aggregate((JsonNode)document, (current, part) => current[part]!))
            : node.AsObject();

    /// <summary>The property names a schema declares, with those of its <c>details</c> object prefixed, so nested drift is caught too.</summary>
    private static IEnumerable<string> Names(JsonObject document, JsonObject schema, string prefix = "") =>
        schema["properties"]!.AsObject().SelectMany(p =>
        {
            var property = Resolve(document, p.Value!);
            var nested = property["oneOf"] is JsonArray options ? options.Select(o => Resolve(document, o!)).FirstOrDefault(o => o["properties"] is not null) : property["properties"] is not null ? property : null;
            return nested is null ? [prefix + p.Key] : Names(document, nested, prefix + p.Key + ".").Prepend(prefix + p.Key);
        });

    private static IEnumerable<string> Names(JsonObject data, string prefix = "") =>
        data.SelectMany(p => p.Value is JsonObject nested ? Names(nested, prefix + p.Key + ".").Prepend(prefix + p.Key) : [prefix + p.Key]);

    [Fact]
    public async Task The_document_lists_every_published_type_with_the_payload_Organisation_sends()
    {
        var document = Document();
        Assert.Equal("3.0.0", document["asyncapi"]!.GetValue<string>());
        var messages = document["components"]!["messages"]!.AsObject().ToDictionary(m => m.Value!["name"]!.GetValue<string>(), m => Resolve(document, m.Value!["payload"]!));
        Assert.Equal(OrganisationDefinition.Manifest.Events!.Publishes.Order(), messages.Keys.Order());
        Assert.All(document["channels"]!.AsObject(), channel => Assert.StartsWith("organisation.", channel.Value!["address"]!.GetValue<string>()));

        // The sample publishes units, positions, locations, links, placements, reporting lines and designations.
        using var host = new OrganisationHost();
        using var client = host.CreateClient();
        (await client.PostAsync("/api/sample", null)).EnsureSuccessStatusCode();
        await using var connection = new SqliteConnection($"Data Source={host.DatabasePath};Pooling=False");
        await connection.OpenAsync();
        var sent = await SqliteOutbox.PendingAsync(connection, 10_000);
        Assert.True(sent.Select(e => e.Type).Distinct().Count() >= 8, string.Join(", ", sent.Select(e => e.Type).Distinct()));
        foreach (var fact in sent.Where(f => JsonNode.Parse(f.Data)!["details"] is not null || !f.Data.Contains("\"details\"", StringComparison.Ordinal)).DistinctBy(f => f.Type))
            Assert.Equal(Names(document, messages[fact.Type]).Order(), Names(JsonNode.Parse(fact.Data)!.AsObject()).Order());
    }

    [Fact]
    public async Task The_document_declares_the_events_Organisation_consumes_and_the_snapshot_it_serves()
    {
        var document = Document();
        var consumes = document["x-consumes"]!.AsArray().Select(c => (c!["from"]!.GetValue<string>(), string.Join(",", c["types"]!.AsArray().Select(t => t!.GetValue<string>()))));
        Assert.Equal(OrganisationDefinition.Manifest.Events!.Consumes.Select(c => (c.From, string.Join(",", c.Types))), consumes);

        var snapshot = document["x-snapshot"]!.AsObject();
        Assert.Equal(OrganisationDefinition.Manifest.Events!.Snapshot, snapshot["path"]!.GetValue<string>());
        using var host = new OrganisationHost();
        using var client = host.CreateClient();
        var served = (await client.GetFromJsonAsync<JsonObject>(OrganisationDefinition.Manifest.Events!.Snapshot))!;
        Assert.Equal(served.Select(p => p.Key).Order(), Resolve(document, snapshot["schema"]!)["properties"]!.AsObject().Select(p => p.Key).Order());
    }
}
