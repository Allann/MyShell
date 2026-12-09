namespace MyShell.Organisation;

public class Program
{
    public static async Task Main(string[] args)
    {
        if (args is ["--export-declaration", var path])
        {
            var declaration = new { OrganisationDefinition.Manifest.ContractVersion, OrganisationDefinition.Manifest, OrganisationDefinition.Hosting };
            await File.WriteAllTextAsync(path, System.Text.Json.JsonSerializer.Serialize(declaration, MyShell.WidgetContracts.WidgetContractJson.Options));
            return;
        }
        var builder = WebApplication.CreateBuilder(args);
        builder.Services.AddOrganisation();
        var app = builder.Build();
        app.MapOrganisation();
        await app.RunAsync();
    }
}
