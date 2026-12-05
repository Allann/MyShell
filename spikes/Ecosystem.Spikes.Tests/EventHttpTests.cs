using System.Net.Http.Json;
using Event.Widget;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace Ecosystem.Spikes.Tests;

public sealed class EventHttpTests(StackEnvironment environment) : IClassFixture<StackEnvironment>
{
    [Fact]
    public async Task PublicHttpInterfacesRecoverAndDeduplicateWithARealBroker()
    {
        await environment.Register("calendar");
        var directory = Path.Combine(StackEnvironment.Root, "artifacts", environment.Prefix);
        Directory.CreateDirectory(directory);
        using var producer = Factory(Path.Combine(directory, "producer.db"));
        using var http = producer.CreateClient();
        using (var consumer = Factory(Path.Combine(directory, "consumer.db"), pause: true))
        using (var calendar = consumer.CreateClient())
        {
            (await http.PostAsync("/locations/one", new StringContent("Brisbane"))).EnsureSuccessStatusCode();
            await StackEnvironment.Until(async () => (await calendar.GetFromJsonAsync<WidgetState>("/state"))!.Applied == 1);
        }
        using var replacement = Factory(Path.Combine(directory, "consumer.db"), pause: false);
        using var replaced = replacement.CreateClient();
        await StackEnvironment.Until(async () => (await replaced.GetFromJsonAsync<WidgetState>("/state"))!.Deliveries >= 2);
        Assert.Equal(1, (await replaced.GetFromJsonAsync<WidgetState>("/state"))!.Applied);
        await environment.Run("rm", "--force", environment.Broker);
        (await http.PostAsync("/locations/two", new StringContent("London"))).EnsureSuccessStatusCode();
        Assert.Equal(1, (await http.GetFromJsonAsync<WidgetState>("/state"))!.Pending);
        await environment.StartBroker();
        await StackEnvironment.Until(async () => (await replaced.GetFromJsonAsync<WidgetState>("/state"))!.Applied == 2);
        await StackEnvironment.Until(async () => (await http.GetFromJsonAsync<WidgetState>("/state"))!.Pending == 0);
    }

    private WebApplicationFactory<Event.Widget.Program> Factory(string path, bool? pause = null) =>
        new WebApplicationFactory<Event.Widget.Program>().WithWebHostBuilder(builder => builder
            .UseSetting("Database", path).UseSetting("Broker", environment.BrokerUrl)
            .UseSetting("Consumer", pause is null ? "" : "calendar").UseSetting("PauseBeforeAck", (pause ?? false).ToString()));
}
