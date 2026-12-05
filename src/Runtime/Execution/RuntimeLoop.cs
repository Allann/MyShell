using MyShell.Runtime.Domain;

namespace MyShell.Runtime;

/// <summary>When the agent rescans: after a folder notification settles, and otherwise every <see cref="RescanInterval"/>.</summary>
public sealed record RuntimeLoopOptions(TimeSpan RescanInterval, TimeSpan Debounce)
{
    public static RuntimeLoopOptions Default { get; } = new(TimeSpan.FromSeconds(5), TimeSpan.FromMilliseconds(250));
}

/// <summary>
/// Drives the agent: start-up reconciliation, then a tick whenever a folder notification has settled for
/// <see cref="RuntimeLoopOptions.Debounce"/> or the safety-rescan interval passes, whichever comes first.
/// Notifications arriving during a tick or a settle period coalesce into one further tick. Time comes from
/// <see cref="TimeProvider"/>.
/// </summary>
public sealed class RuntimeLoop(RuntimeAgent agent, IReleaseSource source, TimeProvider time, RuntimeLoopOptions options)
{
    private int _ticks;

    /// <summary>Completed ticks. A tick counts once the loop is already waiting for the next trigger.</summary>
    public int Ticks => Volatile.Read(ref _ticks);

    public async Task Run(CancellationToken token)
    {
        // At most one pending notification: further ones coalesce into it.
        using var notified = new SemaphoreSlim(0, 1);
        try
        {
            using var watching = source.Watch(() => Signal(notified));
            // Nothing is planned until start-up reconciliation succeeds; a failed attempt is retried at the next trigger.
            while (!await agent.TryStart(token)) await NextTrigger(notified, afterTick: false, token);
            while (true)
            {
                await agent.Tick(token);
                await NextTrigger(notified, afterTick: true, token);
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        finally { await agent.DisposeAsync(); }
    }

    private async Task NextTrigger(SemaphoreSlim notified, bool afterTick, CancellationToken token)
    {
        using var waiting = CancellationTokenSource.CreateLinkedTokenSource(token);
        var rescan = Task.Delay(options.RescanInterval, time, waiting.Token);
        var notification = notified.WaitAsync(waiting.Token);
        if (afterTick) Interlocked.Increment(ref _ticks);
        var first = await Task.WhenAny(rescan, notification);
        await waiting.CancelAsync();
        await Task.WhenAll(Quietly(rescan), Quietly(notification));
        token.ThrowIfCancellationRequested();
        if (first == notification && notification.IsCompletedSuccessfully)
        {
            await Task.Delay(options.Debounce, time, token);
            notified.Wait(0);
        }
    }

    private static void Signal(SemaphoreSlim notified)
    {
        try { if (notified.CurrentCount == 0) notified.Release(); }
        catch (Exception error) when (error is SemaphoreFullException or ObjectDisposedException) { }
    }

    private static async Task Quietly(Task task)
    {
        try { await task; }
        catch (OperationCanceledException) { }
    }
}
