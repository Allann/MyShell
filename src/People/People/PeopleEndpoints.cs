using MyShell.EventDelivery;
using MyShell.PeopleDomain;
using MyShell.PeopleInfrastructure;

namespace MyShell.People;

public static class PeopleEndpoints
{
    public static IServiceCollection AddPeople(this IServiceCollection services)
    {
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton(provider => PeopleSettings.From(provider.GetRequiredService<IConfiguration>()));
        services.AddScoped<IPeopleStore>(provider => new SqlitePeopleStore(DatabasePath(provider), provider.GetRequiredService<TimeProvider>()));
        // Publishes People's facts from its outbox; standalone without a broker. Slice 1 consumes nothing.
        return services.AddEventDelivery(PeopleDefinition.Manifest.Id, provider => () => SqlitePeopleStore.Connect(DatabasePath(provider)));
    }

    private static string DatabasePath(IServiceProvider provider) =>
        provider.GetRequiredService<IConfiguration>()["PEOPLE_DATA_PATH"] ?? Path.Combine(AppContext.BaseDirectory, "artifacts", "people.db");

    public static WebApplication MapPeople(this WebApplication app)
    {
        app.UseDefaultFiles();
        app.UseStaticFiles();
        app.MapGet("/views/{view}", (string view) => PeopleDefinition.Manifest.Views.Any(v => v.Id == view)
            ? Results.File(Path.Combine(app.Environment.WebRootPath!, "index.html"), "text/html")
            : Results.NotFound());
        app.MapGet("/widget.json", () => Results.Json(PeopleDefinition.Manifest));
        app.MapGet("/presentation/bootstrap", (IConfiguration configuration) => Results.Ok(new { shellOrigin = MyShell.WidgetContracts.PresentationOrigin.Normalize(configuration["MYSHELL_SHELL_ORIGIN"]) }));
        app.MapGet("/health", (EventStatus events) => Results.Ok(new { events = events.State }));
        PeopleApi.MapApi(app);
        return app;
    }
}
