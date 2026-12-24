using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.Data.Sqlite;
using MyShell.EventDelivery;
using MyShell.Leave;
using Xunit;

namespace Leave.Tests;

/// <summary>Leave's AsyncAPI document describes exactly the facts it publishes, with the payloads it really sends (Data Sharing rule 1).</summary>
public class AsyncApiTests
{
    private static JsonObject Document()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "MyShell.slnx"))) directory = directory.Parent;
        return JsonNode.Parse(File.ReadAllText(Path.Combine(directory!.FullName, "docs", "events", "leave.asyncapi.json")))!.AsObject();
    }

    private static JsonObject Resolve(JsonObject document, JsonNode node) =>
        node["$ref"]?.GetValue<string>() is { } reference
            ? Resolve(document, reference["#/".Length..].Split('/').Aggregate((JsonNode)document, (current, part) => current[part]!))
            : node.AsObject();

    [Fact]
    public async Task The_document_lists_every_published_type_with_the_payload_Leave_sends()
    {
        var document = Document();
        Assert.Equal("3.0.0", document["asyncapi"]!.GetValue<string>());
        var messages = document["components"]!["messages"]!.AsObject().ToDictionary(m => m.Value!["name"]!.GetValue<string>(), m => Resolve(document, m.Value!["payload"]!));
        Assert.Equal(LeaveDefinition.Manifest.Events!.Publishes.Order(), messages.Keys.Order());
        Assert.All(document["channels"]!.AsObject(), channel => Assert.StartsWith("leave.", channel.Value!["address"]!.GetValue<string>()));

        // The sample requests, approves, declines and cancels, and every ledger change publishes a balance.
        using var host = await new LeaveHost().WithSample();

        await using var connection = new SqliteConnection($"Data Source={host.DatabasePath};Pooling=False");
        await connection.OpenAsync();
        var sent = await SqliteOutbox.PendingAsync(connection, 10_000);
        Assert.Equal(messages.Keys.Order(), sent.Select(e => e.Type).Distinct().Order());
        foreach (var fact in sent.DistinctBy(f => f.Type))
            Assert.Equal(messages[fact.Type]["properties"]!.AsObject().Select(p => p.Key).Order(), JsonNode.Parse(fact.Data)!.AsObject().Select(p => p.Key).Order());
    }

    [Fact]
    public async Task The_document_declares_the_events_Leave_consumes_and_the_snapshot_it_serves()
    {
        var document = Document();
        var consumes = document["x-consumes"]!.AsArray().Select(c => (c!["from"]!.GetValue<string>(), string.Join(",", c["types"]!.AsArray().Select(t => t!.GetValue<string>()))));
        Assert.Equal(LeaveDefinition.Manifest.Events!.Consumes.Select(c => (c.From, string.Join(",", c.Types))), consumes);
        var snapshot = document["x-snapshot"]!.AsObject();
        Assert.Equal(LeaveDefinition.Manifest.Events!.Snapshot, snapshot["path"]!.GetValue<string>());

        using var host = new LeaveHost();
        var served = (await host.CreateClient().GetFromJsonAsync<JsonObject>(LeaveDefinition.Manifest.Events!.Snapshot))!;

        Assert.Equal(served.Select(p => p.Key).Order(), Resolve(document, snapshot["schema"]!)["properties"]!.AsObject().Select(p => p.Key).Order());
    }
}
