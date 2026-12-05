using System.Net.Http.Json;
using Event.Widget;
using NATS.Net;
using NATS.Client.JetStream;
using Xunit.Abstractions;
using Xunit;

namespace Ecosystem.Spikes.Tests;

public sealed class DurableEventTests(StackEnvironment environment, ITestOutputHelper output) : IClassFixture<StackEnvironment>
{
    [Fact]
    public async Task InstalledStoppedConsumerReceivesFactAfterBrokerReplacement()
    {
        try { await VerifyDelivery(); }
        catch
        {
            output.WriteLine(await environment.Run("logs", environment.Prefix + "-calendar"));
            output.WriteLine(await environment.Run("logs", environment.Prefix + "-org"));
            throw;
        }
    }

    private async Task VerifyDelivery()
    {
        await environment.Register("calendar", "peer");
        var producer = await environment.Widget("org");
        using var http = new HttpClient();
        (await http.PostAsync(producer + "/locations/location-1", new StringContent("Brisbane"))).EnsureSuccessStatusCode();
        await StackEnvironment.Until(async () => (await http.GetFromJsonAsync<WidgetState>(producer + "/state"))!.Pending == 0);
        await environment.Run("rm", "--force", environment.Broker);
        await environment.StartBroker();
        var consumer = await environment.Widget("calendar", "calendar");
        await StackEnvironment.Until(async () => (await http.GetFromJsonAsync<WidgetState>(consumer + "/state"))!.Applied == 1);

        // Commit an event while the broker is down, then replace its producer.
        await environment.Run("rm", "--force", environment.Broker);
        (await http.PostAsync(producer + "/locations/location-2", new StringContent("London"))).EnsureSuccessStatusCode();
        Assert.Equal(1, (await http.GetFromJsonAsync<WidgetState>(producer + "/state"))!.Pending);
        await environment.Run("rm", "--force", environment.Prefix + "-org");
        producer = await environment.Widget("org");
        Assert.Equal(1, (await http.GetFromJsonAsync<WidgetState>(producer + "/state"))!.Pending);
        await environment.StartBroker();
        await StackEnvironment.Until(async () => (await http.GetFromJsonAsync<WidgetState>(consumer + "/state"))!.Applied == 2);

        // Replace after committing the business effect but before acknowledging.
        await environment.Run("rm", "--force", environment.Prefix + "-calendar");
        (await http.PostAsync(producer + "/locations/location-3", new StringContent("Paris"))).EnsureSuccessStatusCode();
        consumer = await environment.Widget("calendar", "calendar", pauseBeforeAck: true);
        await StackEnvironment.Until(async () => (await http.GetFromJsonAsync<WidgetState>(consumer + "/state"))!.Applied == 3);
        await environment.Run("rm", "--force", environment.Prefix + "-calendar");
        consumer = await environment.Widget("calendar", "calendar");
        await StackEnvironment.Until(async () => (await http.GetFromJsonAsync<WidgetState>(consumer + "/state"))!.Deliveries >= 4);
        Assert.Equal(3, (await http.GetFromJsonAsync<WidgetState>(consumer + "/state"))!.Applied);

        await environment.Run("stop", "--time", "1", environment.Prefix + "-calendar");
        (await http.PostAsync(producer + "/locations/location-4", new StringContent("Tokyo"))).EnsureSuccessStatusCode();
        await StackEnvironment.Until(async () => (await http.GetFromJsonAsync<WidgetState>(producer + "/state"))!.Pending == 0);
        await using var client = environment.Client();
        var js = client.CreateJetStreamContext();
        (await js.PublishAsync("facts.onlycalendar", new LocationAdded("private", "Only calendar"))).EnsureSuccess();
        Assert.Equal(5L, (await js.GetStreamAsync("FACTS")).Info.State.Messages);
        Assert.True(await js.DeleteConsumerAsync("FACTS", "calendar"));
        Assert.Equal(4L, (await js.GetStreamAsync("FACTS")).Info.State.Messages);
        var peer = await environment.Widget("peer", "peer");
        await StackEnvironment.Until(async () => (await http.GetFromJsonAsync<WidgetState>(peer + "/state"))!.Applied == 4);
        await StackEnvironment.Until(async () => (await js.GetStreamAsync("FACTS")).Info.State.Messages == 0);
    }
}
