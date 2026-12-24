namespace MyShell.Leave;

public class Program
{
    public static async Task Main(string[] args)
    {
        if (args is ["--export-declaration", var path])
        {
            var declaration = new { LeaveDefinition.Manifest.ContractVersion, LeaveDefinition.Manifest, LeaveDefinition.Hosting };
            await File.WriteAllTextAsync(path, System.Text.Json.JsonSerializer.Serialize(declaration, MyShell.WidgetContracts.WidgetContractJson.Options));
            return;
        }
        var builder = WebApplication.CreateBuilder(args);
        builder.Services.AddLeave();
        var app = builder.Build();
        app.MapLeave();
        await app.RunAsync();
    }
}
