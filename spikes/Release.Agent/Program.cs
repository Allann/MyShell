namespace Release.Agent;

public sealed class Program
{
    public static void Main(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args);
        builder.Services.AddSingleton<FolderInstaller>();
        builder.Services.AddHostedService(services => services.GetRequiredService<FolderInstaller>());
        var app = builder.Build();
        app.MapGet("/installed", (FolderInstaller installer) => installer.Installed);
        app.MapGet("/errors", (FolderInstaller installer) => installer.Errors);
        app.Run();
    }
}

public sealed record ReleaseDescriptor(string Id, string Version, string Image, string Sha256);
public sealed record InstalledRelease(string Id, string Version, string Address, string Container);
