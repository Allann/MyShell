namespace MyShell.Runtime;

/// <summary>Ends sessions on time even when nobody is making requests, so open pages stop receiving updates.</summary>
public sealed class SessionWatch(Sessions sessions, TimeProvider time, ILogger<SessionWatch> logger) : BackgroundService
{
    /// <summary>How often sessions are looked at. Keycloak is asked much less often: see <see cref="SessionOptions.CheckInterval"/>.</summary>
    public static readonly TimeSpan Interval = TimeSpan.FromSeconds(30);
    public static readonly TimeSpan ShortestCheckInterval = 2 * Interval;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval, time);
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                // One failed look must not stop later ones: sessions would then never end by themselves.
                try { await sessions.CheckAsync(stoppingToken); }
                catch (Exception error) when (error is not OperationCanceledException) { logger.LogError(error, "Checking sessions failed; trying again shortly."); }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
    }
}
