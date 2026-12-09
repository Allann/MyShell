using Microsoft.Extensions.Configuration;
using MyShell.Runtime;
using MyShell.Runtime.Domain;
using Xunit;

namespace Runtime.Tests;

/// <summary>Event delivery, Bootstrap: the runtime serves consumers' snapshot requests for as long as it runs.</summary>
public class SnapshotRelayTests
{
    private sealed class RecordingBroker : IEventBroker
    {
        public string Network => "test-events";
        public readonly TaskCompletionSource<Func<string, CancellationToken, Task<byte[]?>>> Serving = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public readonly TaskCompletionSource Stopped = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task Apply(BrokerPlan plan, CancellationToken token) => Task.CompletedTask;

        public async Task ServeSnapshots(Func<string, CancellationToken, Task<byte[]?>> read, CancellationToken token)
        {
            Serving.SetResult(read);
            try { await Task.Delay(Timeout.Infinite, token); }
            catch (OperationCanceledException) { Stopped.SetResult(); }
        }
    }

    [Fact]
    public async Task The_runtime_serves_snapshot_requests_from_its_containers_until_it_stops()
    {
        var broker = new RecordingBroker();
        var registry = new Registry();
        using var containers = new Containers(new ConfigurationBuilder().Build(), registry, null!, null!);
        using var relay = new SnapshotRelay(broker, containers);

        await relay.StartAsync(CancellationToken.None);
        // ExecuteAsync runs on the thread pool, so serving begins shortly after start.
        var read = await broker.Serving.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Null(await read("calendars", CancellationToken.None));

        await relay.StopAsync(CancellationToken.None);
        await broker.Stopped.Task.WaitAsync(TimeSpan.FromSeconds(5));
    }
}
