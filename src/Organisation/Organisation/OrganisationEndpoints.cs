using MyShell.Identity;
using MyShell.EventDelivery;
using MyShell.OrganisationDomain;
using MyShell.OrganisationInfrastructure;

namespace MyShell.Organisation;

public static class OrganisationEndpoints
{
    public static IServiceCollection AddOrganisation(this IServiceCollection services)
    {
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton(provider => OrganisationSettings.From(provider.GetRequiredService<IConfiguration>()));
        services.AddScoped<IOrganisationStore>(provider => new SqliteOrganisationStore(DatabasePath(provider), provider.GetRequiredService<TimeProvider>()));
        services.AddSingleton(provider => new OrganisationEvents(DatabasePath(provider), provider.GetRequiredService<TimeProvider>()));
        // Publishes Organisation's facts from its outbox and consumes Calendar's calendar and People's person and login events; standalone without a broker.
        return services.AddEventDelivery(OrganisationDefinition.Manifest.Id, provider => () => SqliteOrganisationStore.Connect(DatabasePath(provider)),
            (provider, _) => { var events = provider.GetRequiredService<OrganisationEvents>(); return [events.Calendars, events.People]; });
    }

    private static string DatabasePath(IServiceProvider provider) =>
        provider.GetRequiredService<IConfiguration>()["ORGANISATION_DATA_PATH"] ?? Path.Combine(AppContext.BaseDirectory, "artifacts", "organisation.db");

    public static WebApplication MapOrganisation(this WebApplication app)
    {
        app.UseWidgetIdentity(OrganisationDefinition.Hosting);
        app.UseDefaultFiles();
        app.UseStaticFiles();
        app.MapGet("/views/{view}", (string view) => OrganisationDefinition.Manifest.Views.Any(v => v.Id == view)
            ? Results.File(Path.Combine(app.Environment.WebRootPath!, "index.html"), "text/html")
            : Results.NotFound());
        app.MapGet("/widget.json", () => Results.Json(OrganisationDefinition.Manifest));
        app.MapGet("/presentation/bootstrap", (IConfiguration configuration) => Results.Ok(new { shellOrigin = MyShell.WidgetContracts.PresentationOrigin.Normalize(configuration["MYSHELL_SHELL_ORIGIN"]) }));
        app.MapGet("/health", (EventStatus events) => Results.Ok(new { events = events.State }));
        OrganisationApi.MapApi(app);
        return app;
    }
}
