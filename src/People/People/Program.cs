namespace MyShell.People;

public class Program
{
    public static async Task Main(string[] args)
    {
        if (args is ["--export-declaration", var path])
        {
            var declaration = new { PeopleDefinition.Manifest.ContractVersion, PeopleDefinition.Manifest, PeopleDefinition.Hosting };
            await File.WriteAllTextAsync(path, System.Text.Json.JsonSerializer.Serialize(declaration, MyShell.WidgetContracts.WidgetContractJson.Options));
            return;
        }
        var builder = WebApplication.CreateBuilder(args);
        builder.Services.AddPeople();
        var app = builder.Build();
        app.MapPeople();
        await app.RunAsync();
    }
}
