using System.Net.Http.Json;
using Event.Widget;
using Event.Widget.Contracts;
using Grpc.Core;
using Grpc.Net.Client;
using Xunit;

namespace Ecosystem.Spikes.Tests;

public sealed class GrpcContainerTests(StackEnvironment environment) : IClassFixture<StackEnvironment>
{
    [Fact]
    public async Task SameContractWorksAcrossPublishedAndContainerNetworkEndpointsWithoutQueuing()
    {
        var httpAddress = await environment.Widget("grpc");
        var container = environment.Prefix + "-grpc";
        var address = "http://" + (await environment.Run("port", container, "8081/tcp")).Trim();
        using var channel = GrpcChannel.ForAddress(address);
        var client = new WidgetCommands.WidgetCommandsClient(channel);
        var reply = await client.AddLocationAsync(new() { Id = "windows-call", Name = "Brisbane" }, deadline: DateTime.UtcNow.AddSeconds(3));
        Assert.Equal("windows-call", reply.Id);
        Assert.Equal("HTTP/2", reply.Protocol);

        var probeImage = "localhost/" + environment.Prefix + ":probe";
        await environment.Run("build", "--tag", probeImage, "--file", Path.Combine(StackEnvironment.Root, "spikes/Grpc.Probe/Containerfile"), StackEnvironment.Root);
        var result = await environment.Run("run", "--rm", "--network", environment.Prefix, probeImage, "http://" + container + ":8081");
        Assert.Contains("container-call HTTP/2", result);
        using var http = new HttpClient();
        Assert.Equal(2, (await http.GetFromJsonAsync<WidgetState>(httpAddress + "/state"))!.Locations);
        var timeout = await Assert.ThrowsAsync<RpcException>(async () => await client.AddLocationAsync(
            new() { Id = "late", Name = "Must not commit", DelayMs = 800 }, deadline: DateTime.UtcNow.AddMilliseconds(100)));
        Assert.Equal(StatusCode.DeadlineExceeded, timeout.StatusCode);
        await Task.Delay(1000);
        Assert.Equal(2, (await http.GetFromJsonAsync<WidgetState>(httpAddress + "/state"))!.Locations);
        await environment.Run("stop", "--time", "1", container);
        var unavailable = await Assert.ThrowsAsync<RpcException>(async () => await client.AddLocationAsync(
            new() { Id = "stopped", Name = "Never queue" }, deadline: DateTime.UtcNow.AddSeconds(1)));
        Assert.Contains(unavailable.StatusCode, new[] { StatusCode.Unavailable, StatusCode.DeadlineExceeded });
        await environment.Run("start", container);
        await StackEnvironment.Until(async () =>
        {
            try { return (await http.GetFromJsonAsync<WidgetState>(httpAddress + "/state"))!.Locations == 2; }
            catch (HttpRequestException) { return false; }
        });
    }
}
