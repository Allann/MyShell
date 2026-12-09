using MyShell.Runtime.Domain;

namespace MyShell.Runtime;

/// <summary>Records the events widgets publish, envelope only, for developer tools, for as long as the runtime runs (event delivery AC-14).</summary>
public sealed class EventWatch(IEventBroker broker, Registry registry) : BackgroundService
{
    protected override Task ExecuteAsync(CancellationToken stoppingToken) => broker.WatchEvents(registry.Observe, stoppingToken);
}
