using MyShell.Identity;
using MyShell.EventDelivery;
using MyShell.LeaveDomain;
using MyShell.LeaveInfrastructure;

namespace MyShell.Leave;

public static class LeaveEndpoints
{
    public static IServiceCollection AddLeave(this IServiceCollection services)
    {
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton(provider => LeaveSettings.From(provider.GetRequiredService<IConfiguration>()));
        services.AddScoped(provider => new SqliteLeaveStore(DatabasePath(provider), provider.GetRequiredService<TimeProvider>()));
        // Finishes before accrual and event delivery start.
        services.AddHostedService(provider => new PeopleCatchUp(new SqliteLeaveStore(DatabasePath(provider), provider.GetRequiredService<TimeProvider>())));
        services.AddHostedService(provider => new AccrualPosting(new SqliteLeaveStore(DatabasePath(provider), provider.GetRequiredService<TimeProvider>()), provider.GetRequiredService<TimeProvider>()));
        services.AddSingleton(provider => new LeaveEvents(DatabasePath(provider), provider.GetRequiredService<TimeProvider>()));
        // Publishes Leave's facts from its outbox and follows People, Organisation and Calendar; standalone without a broker.
        return services.AddEventDelivery(LeaveDefinition.Manifest.Id, provider => () => SqliteLeaveStore.Connect(DatabasePath(provider)),
            (provider, _) => [provider.GetRequiredService<LeaveEvents>().People, provider.GetRequiredService<LeaveEvents>().Organisation, provider.GetRequiredService<LeaveEvents>().Calendars]);
    }

    private static string DatabasePath(IServiceProvider provider) =>
        provider.GetRequiredService<IConfiguration>()["LEAVE_DATA_PATH"] ?? Path.Combine(AppContext.BaseDirectory, "artifacts", "leave.db");

    public static WebApplication MapLeave(this WebApplication app)
    {
        app.UseWidgetIdentity(LeaveDefinition.Hosting);
        app.UseDefaultFiles();
        app.UseStaticFiles();
        app.MapGet("/views/{view}", (string view) => LeaveDefinition.Manifest.Views.Any(v => v.Id == view)
            ? Results.File(Path.Combine(app.Environment.WebRootPath!, "index.html"), "text/html")
            : Results.NotFound());
        app.MapGet("/widget.json", () => Results.Json(LeaveDefinition.Manifest));
        app.MapGet("/presentation/bootstrap", (IConfiguration configuration) => Results.Ok(new { shellOrigin = MyShell.WidgetContracts.PresentationOrigin.Normalize(configuration["MYSHELL_SHELL_ORIGIN"]) }));
        app.MapGet("/health", (EventStatus events) => Results.Ok(new { events = events.State }));
        LeaveApi.MapApi(app);
        return app;
    }
}

/// <summary>Runs before event delivery starts, so an installation from before slice 2a reads People's snapshot again.</summary>
internal sealed class PeopleCatchUp(SqliteLeaveStore store) : IHostedService
{
    public Task StartAsync(CancellationToken cancellationToken) => store.AskAgainForPeopleAsync(LeaveEvents.PeopleSource, cancellationToken);

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}

/// <summary>Posts accrual for ended months when Leave starts and every hour after; posting again with nothing new adds nothing.</summary>
internal sealed class AccrualPosting(SqliteLeaveStore store, TimeProvider clock) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromHours(1), clock);
        do
        {
            var today = DateOnly.FromDateTime(clock.GetLocalNow().DateTime);
            await store.ChangeAsync(book => new Result<LeaveBook>.Accepted(book.PostAccrual(today)), stoppingToken);
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
