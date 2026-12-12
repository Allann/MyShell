using MyShell.Runtime.Domain;
using MyShell.WidgetContracts;

namespace Runtime.Acceptance.Support;

/// <summary>
/// In-memory event broker: it holds the last plan applied, as the real broker holds exactly the planned users and
/// consumers, and its streams once created are kept. It can be made unreachable. State survives runtime restarts.
/// </summary>
public sealed class SimulatedBroker(EffectLog effects) : IEventBroker
{
    private readonly object _gate = new();
    private readonly HashSet<string> _streams = new(StringComparer.Ordinal);
    public string Network => RuntimeWorld.Prefix + "-events";
    public bool Unreachable { get; set; }
    public bool Started { get; private set; }
    public BrokerPlan Current { get; private set; } = BrokerPlan.For([]);
    public int Applied { get; private set; }

    public IReadOnlyCollection<string> Streams { get { lock (_gate) return [.. _streams]; } }

    public Task Apply(BrokerPlan plan, CancellationToken token)
    {
        if (Unreachable) throw new InvalidOperationException("Broker unreachable");
        lock (_gate)
        {
            if (!Started && plan.IsEmpty) return Task.CompletedTask;
            Started = true;
            Current = plan;
            Applied++;
            foreach (var stream in plan.Streams) _streams.Add(stream.Name);
        }
        effects.Add("broker " + string.Join(",", plan.Users.Select(user => user.Name)));
        return Task.CompletedTask;
    }

    /// <summary>The relay the runtime serves with; scenarios call <see cref="MyShell.Runtime.Containers.ReadSnapshot"/> directly.</summary>
    public Func<string, int, CancellationToken, Task<byte[]?>>? SnapshotReader { get; private set; }

    public async Task WatchEvents(Action<ObservedEvent> observe, CancellationToken token)
    {
        try { await Task.Delay(Timeout.Infinite, token); }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
    }

    public async Task ServeSnapshots(Func<string, int, CancellationToken, Task<byte[]?>> read, CancellationToken token)
    {
        SnapshotReader = read;
        try { await Task.Delay(Timeout.Infinite, token); }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
    }
}
