using MyShell.OrganisationDomain;
using MyShell.OrganisationInfrastructure;

namespace MyShell.Organisation;

public static class OrganisationEndpoints
{
    public static IServiceCollection AddOrganisation(this IServiceCollection services)
    {
        services.AddSingleton(TimeProvider.System);
        services.AddScoped<IOrganisationStore>(provider => new SqliteOrganisationStore(
            provider.GetRequiredService<IConfiguration>()["ORGANISATION_DATA_PATH"] ?? Path.Combine(AppContext.BaseDirectory, "artifacts", "organisation.db"),
            provider.GetRequiredService<TimeProvider>()));
        return services;
    }

    public static WebApplication MapOrganisation(this WebApplication app)
    {
        app.UseDefaultFiles();
        app.UseStaticFiles();
        app.MapGet("/views/{view}", (string view) => OrganisationDefinition.Manifest.Views.Any(v => v.Id == view)
            ? Results.File(Path.Combine(app.Environment.WebRootPath!, "index.html"), "text/html")
            : Results.NotFound());
        app.MapGet("/widget.json", () => Results.Json(OrganisationDefinition.Manifest));
        app.MapGet("/presentation/bootstrap", (IConfiguration configuration) => Results.Ok(new { shellOrigin = MyShell.WidgetContracts.PresentationOrigin.Normalize(configuration["MYSHELL_SHELL_ORIGIN"]) }));
        app.MapGet("/health", () => Results.Ok());
        OrganisationApi.MapApi(app);
        return app;
    }
}
