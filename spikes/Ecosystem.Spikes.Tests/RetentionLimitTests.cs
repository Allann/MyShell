using System.Net.Http.Json;
using Event.Widget;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using NATS.Client.JetStream;
using NATS.Net;
using Xunit;

namespace Ecosystem.Spikes.Tests;

public sealed class RetentionLimitTests(StackEnvironment environment) : IClassFixture<StackEnvironment>
{
    [Fact]
    public async Task FullStreamRejectsNewFactsWithoutEvictingBacklogOrDiscardingOutbox()
    {
        await environment.Register("calendar", "peer");
        await using var client = environment.Client();
        var js = client.CreateJetStreamContext();
        var accepted = 0L;
        NatsJSApiException? rejected = null;
        for (var index = 0; index < 10; index++)
        {
            try
            {
                (await js.PublishAsync("facts.location", new byte[600_000])).EnsureSuccess();
                accepted++;
            }
            catch (NatsJSApiException error) { rejected = error; break; }
        }
        Assert.NotNull(rejected);
        Assert.InRange(accepted, 1L, 9L);
        Assert.Equal(accepted, (await js.GetStreamAsync("FACTS")).Info.State.Messages);

        var directory = Path.Combine(StackEnvironment.Root, "artifacts", environment.Prefix);
        Directory.CreateDirectory(directory);
        using var producer = new WebApplicationFactory<Event.Widget.Program>().WithWebHostBuilder(builder => builder
            .UseSetting("Database", Path.Combine(directory, "producer.db")).UseSetting("Broker", environment.BrokerUrl));
        using var http = producer.CreateClient();
        (await http.PostAsync("/locations/pending", new StringContent(new string('a', 700_000)))).EnsureSuccessStatusCode();
        await Task.Delay(1500);
        var state = await http.GetFromJsonAsync<WidgetState>("/state");
        Assert.Equal(1, state!.Locations);
        Assert.Equal(1, state.Pending);
        Assert.Equal(accepted, (await js.GetStreamAsync("FACTS")).Info.State.Messages);
        Assert.True(await js.DeleteConsumerAsync("FACTS", "calendar"));
        Assert.Equal(accepted, (await js.GetStreamAsync("FACTS")).Info.State.Messages);
    }
}
