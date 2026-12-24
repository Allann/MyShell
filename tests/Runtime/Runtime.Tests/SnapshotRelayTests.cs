using Microsoft.Extensions.Configuration;
using MyShell.Runtime;
using MyShell.Runtime.Domain;
using MyShell.WidgetContracts;
using Xunit;

namespace Runtime.Tests;

/// <summary>Event delivery, Bootstrap and AC-14: the runtime serves snapshot requests and watches events for as long as it runs.</summary>
public class SnapshotRelayTests
{
    private sealed class RecordingBroker : IEventBroker
    {
        public string Network => "test-events";
        public readonly TaskCompletionSource<Func<string, int, CancellationToken, Task<byte[]?>>> Serving = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public readonly TaskCompletionSource Stopped = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task Apply(BrokerPlan plan, CancellationToken token) => Task.CompletedTask;

        public async Task ServeSnapshots(Func<string, int, CancellationToken, Task<byte[]?>> read, CancellationToken token)
        {
            Serving.SetResult(read);
            try { await Task.Delay(Timeout.Infinite, token); }
            catch (OperationCanceledException) { Stopped.SetResult(); }
        }

        public readonly TaskCompletionSource<Action<ObservedEvent>> Watching = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async Task WatchEvents(Action<ObservedEvent> observe, CancellationToken token)
        {
            Watching.SetResult(observe);
            try { await Task.Delay(Timeout.Infinite, token); }
            catch (OperationCanceledException) { Stopped.SetResult(); }
        }
    }

    [Fact]
    public async Task The_runtime_records_the_events_it_watches_for_developer_tools_until_it_stops()
    {
        var broker = new RecordingBroker();
        var registry = new Registry();
        using var watch = new EventWatch(broker, registry);

        await watch.StartAsync(CancellationToken.None);
        var observe = await broker.Watching.Task.WaitAsync(TimeSpan.FromSeconds(5));
        var seen = new ObservedEvent(DateTimeOffset.UtcNow, "calendars", "calendar.created", 1, Guid.CreateVersion7());
        observe(seen);
        Assert.Equal([seen], registry.Read().ToContract().Events);

        await watch.StopAsync(CancellationToken.None);
        await broker.Stopped.Task.WaitAsync(TimeSpan.FromSeconds(5));
    }

    [Fact]
    public async Task The_runtime_serves_snapshot_requests_from_its_containers_until_it_stops()
    {
        var broker = new RecordingBroker();
        var registry = new Registry();
        using var containers = new Containers(new ConfigurationBuilder().Build(), registry, null!, null!, new TestSecrets());
        using var relay = new SnapshotRelay(broker, containers);

        await relay.StartAsync(CancellationToken.None);
        // ExecuteAsync runs on the thread pool, so serving begins shortly after start.
        var read = await broker.Serving.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Null(await read("calendars", 1, CancellationToken.None));

        await relay.StopAsync(CancellationToken.None);
        await broker.Stopped.Task.WaitAsync(TimeSpan.FromSeconds(5));
    }
}
