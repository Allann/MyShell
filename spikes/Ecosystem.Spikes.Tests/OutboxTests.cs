using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace Ecosystem.Spikes.Tests;

public sealed class OutboxTests
{
    [Fact]
    public async Task AcceptedLocationAndItsFactSurviveApplicationReplacementWhileBrokerIsDown()
    {
        var directory = Path.Combine(Path.GetTempPath(), "myshell-outbox-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "state.db");
        try
        {
            using (var first = Factory(path))
            using (var http = first.CreateClient())
            {
                Assert.Equal(HttpStatusCode.Accepted, (await http.PostAsync("/locations/location-1", new StringContent("Brisbane"))).StatusCode);
                Assert.Equal(HttpStatusCode.Accepted, (await http.PostAsync("/locations/location-1", new StringContent("Brisbane"))).StatusCode);
            }
            using var replacement = Factory(path);
            using var client = replacement.CreateClient();
            var state = await client.GetFromJsonAsync<State>("/state");
            Assert.Equal(1, state!.Locations);
            Assert.Equal(1, state.Pending);
        }
        finally { Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools(); Directory.Delete(directory, true); }
    }

    private static WebApplicationFactory<Event.Widget.Program> Factory(string path) =>
        new WebApplicationFactory<Event.Widget.Program>().WithWebHostBuilder(builder => builder
            .UseSetting("Database", path).UseSetting("Broker", "nats://127.0.0.1:1"));

    private sealed record State(int Locations, int Pending);
}
