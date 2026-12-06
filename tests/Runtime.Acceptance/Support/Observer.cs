using System.Collections.Concurrent;
using MyShell.Runtime;
using Xunit;

namespace Runtime.Acceptance.Support;

/// <summary>An observer that reads every notification it is given, recording the revisions.</summary>
public sealed class Observer : IDisposable
{
    private readonly CancellationTokenSource _stop = new();
    public Observer(Registry registry)
    {
        Subscription = registry.Subscribe();
        Reading = Task.Run(async () =>
        {
            try { await foreach (var revision in Subscription.Changes.ReadAllAsync(_stop.Token)) Seen.Enqueue(revision); }
            catch (OperationCanceledException) { }
        });
    }
    public RegistrySubscription Subscription { get; }
    public ConcurrentQueue<long> Seen { get; } = new();
    public Task Reading { get; }
    public long Latest => Seen.IsEmpty ? -1 : Seen.Max();
    public async Task Sees(long revision)
    {
        for (var i = 0; i < 200 && Latest < revision; i++) await Task.Delay(10);
        Assert.True(Latest >= revision, $"Observer saw revision {Latest}, expected {revision}.");
    }
    public void Dispose() { _stop.Cancel(); Subscription.Dispose(); _stop.Dispose(); }
}

