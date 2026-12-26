using MyShell.CalendarsDomain;
namespace MyShell.Calendars;

/// <summary>
/// Publishes working years that no edit causes: before Calendar answers its first request, for an installation from before
/// they were published, and then hourly, so each January adds a year.
/// </summary>
public sealed class WorkingYearPublisher(IServiceScopeFactory scopes, ILogger<WorkingYearPublisher> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromHours(1);

    public override async Task StartAsync(CancellationToken cancellationToken)
    {
        await PublishAsync(cancellationToken).ConfigureAwait(false);
        await base.StartAsync(cancellationToken).ConfigureAwait(false);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (true)
        {
            await Task.Delay(Interval, stoppingToken).ConfigureAwait(false);
            await PublishAsync(stoppingToken).ConfigureAwait(false);
        }
    }

    private async Task PublishAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var scope = scopes.CreateScope();
            await scope.ServiceProvider.GetRequiredService<ICalendarCatalog>().PublishWorkingYearsAsync(cancellationToken).ConfigureAwait(false);
        }
        // A failure must not stop Calendar; the next pass, or the next saved change, publishes them.
        catch (Exception error) when (error is not OperationCanceledException) { logger.LogError(error, "Working years could not be published"); }
    }
}
