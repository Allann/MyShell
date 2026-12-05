using System.Net.Http.Json;
using Event.Widget;
using Event.Widget.Contracts;
using Grpc.Core;
using Grpc.Net.Client;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Xunit;

namespace Ecosystem.Spikes.Tests;

public sealed class GrpcHttpTests
{
    [Fact]
    public async Task ContractExecutesAndCancelledCommandDoesNotCommit()
    {
        var directory = Path.Combine(StackEnvironment.Root, "artifacts", "grpc-http-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        using var factory = new WebApplicationFactory<Event.Widget.Program>().WithWebHostBuilder(builder => builder
            .UseSetting("Database", Path.Combine(directory, "state.db")).UseSetting("Broker", "nats://127.0.0.1:1"));
        factory.UseKestrel(options => options.Listen(System.Net.IPAddress.Loopback, 0, endpoint => endpoint.Protocols = HttpProtocols.Http2));
        using var http = factory.CreateClient();
        http.DefaultRequestVersion = System.Net.HttpVersion.Version20;
        http.DefaultVersionPolicy = HttpVersionPolicy.RequestVersionExact;
        using var channel = GrpcChannel.ForAddress(http.BaseAddress!, new GrpcChannelOptions { HttpClient = http });
        var client = new WidgetCommands.WidgetCommandsClient(channel);
        var reply = await client.AddLocationAsync(new() { Id = "one", Name = "Brisbane" }, deadline: DateTime.UtcNow.AddSeconds(3));
        Assert.Equal("one", reply.Id);
        Assert.Equal("HTTP/2", reply.Protocol);
        var error = await Assert.ThrowsAsync<RpcException>(async () => await client.AddLocationAsync(
            new() { Id = "cancelled", Name = "Must not commit", DelayMs = 800 }, deadline: DateTime.UtcNow.AddMilliseconds(100)));
        Assert.True(error.StatusCode == StatusCode.DeadlineExceeded, error.ToString());
        using var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));
        var cancelled = await Assert.ThrowsAsync<RpcException>(async () => await client.AddLocationAsync(
            new() { Id = "explicitly-cancelled", Name = "Must not commit", DelayMs = 800 },
            deadline: DateTime.UtcNow.AddSeconds(3), cancellationToken: cancellation.Token));
        Assert.Equal(StatusCode.Cancelled, cancelled.StatusCode);
        await Task.Delay(1000);
        Assert.Equal(1, (await http.GetFromJsonAsync<WidgetState>("/state"))!.Locations);
    }
}
