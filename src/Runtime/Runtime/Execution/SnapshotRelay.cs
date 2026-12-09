using MyShell.Runtime.Domain;

namespace MyShell.Runtime;

/// <summary>
/// Answers consumers' snapshot requests for as long as the runtime runs: each request is relayed to the route its
/// source's manifest declares (<see cref="Containers.ReadSnapshot"/>), or answered "wait".
/// </summary>
public sealed class SnapshotRelay(IEventBroker broker, Containers containers) : BackgroundService
{
    protected override Task ExecuteAsync(CancellationToken stoppingToken) => broker.ServeSnapshots(containers.ReadSnapshot, stoppingToken);
}
