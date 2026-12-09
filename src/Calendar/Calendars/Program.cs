namespace MyShell.Calendars;

public class Program
{
    public static async Task Main(string[] args)
    {
        if (args is ["--export-declaration", var path])
        {
            var declaration = new { CalendarDefinition.Manifest.ContractVersion, CalendarDefinition.Manifest, CalendarDefinition.Hosting };
            await File.WriteAllTextAsync(path, System.Text.Json.JsonSerializer.Serialize(declaration, MyShell.WidgetContracts.WidgetContractJson.Options));
            return;
        }
        var builder = WebApplication.CreateBuilder(args);
        builder.Services.AddCalendars();
        var app = builder.Build();
        app.MapCalendars();
        await app.RunAsync();
    }
}
