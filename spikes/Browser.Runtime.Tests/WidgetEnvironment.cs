using Microsoft.AspNetCore.Hosting;
using Podman.Runtime;
using Xunit;

namespace Browser.Runtime.Tests;

public sealed class WidgetEnvironment : IAsyncLifetime
{
    internal readonly string RunId = "myshell-browser-" + Guid.NewGuid().ToString("N");
    internal string Image => "localhost/" + RunId + ":test";
    internal readonly string Connection = Environment.GetEnvironmentVariable("PODMAN_CONNECTION") ?? "myshell-spike";
    internal readonly string Executable = Environment.GetEnvironmentVariable("PODMAN_EXE") ?? Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Podman", "podman.exe");
    internal string[] Ids => ["calendar", "org"];
    private PodmanCli Cli => new(Executable);
    private DevelopmentHttpsCertificate? _certificate;
    internal DevelopmentHttpsCertificate Certificate => _certificate ??= DevelopmentHttpsCertificate.ExportExisting(
        Path.Combine(Workspace, "artifacts", RunId), "localhost", "shell.dev.localhost", "calendar.dev.localhost", "org.dev.localhost");

    public async Task InitializeAsync()
    {
        await Run("build", "--tag", Image, "--file", Path.Combine(Workspace, "spikes/Podman.Widget/Containerfile"), Workspace);
        foreach (var id in Ids)
            await Run("create", "--name", Container(id), "--publish", "127.0.0.1::8080",
                "--env", "WidgetStatePath=/tmp/value.txt", "--env", "WidgetName=" + Title(id), Image);
    }

    public async Task DisposeAsync()
    {
        try
        {
            await Run("rm", "--force", Container("calendar"), Container("org"));
            await Run("rmi", Image);
            foreach (var id in Ids)
                Assert.NotEqual(0, (await Cli.RunAsync("--connection", Connection, "container", "exists", Container(id))).ExitCode);
            Assert.NotEqual(0, (await Cli.RunAsync("--connection", Connection, "image", "exists", Image)).ExitCode);
        }
        finally { _certificate?.Dispose(); }
    }

    internal string Container(string id) => RunId + "-" + id;
    internal static string Title(string id) => id == "calendar" ? "Calendar" : "Organisation";

    internal void Configure(IWebHostBuilder builder)
    {
        builder.UseSetting("Poc:Podman", Executable).UseSetting("Poc:Connection", Connection);
        for (var index = 0; index < Ids.Length; index++)
        {
            var id = Ids[index];
            builder.UseSetting($"Poc:Widgets:{index}:Id", id)
                .UseSetting($"Poc:Widgets:{index}:Title", Title(id))
                .UseSetting($"Poc:Widgets:{index}:Origin", $"https://{id}.localhost:7443")
                .UseSetting($"Poc:Widgets:{index}:Container", Container(id));
        }
    }

    internal async Task<string> Run(params string[] arguments)
    {
        var result = await Cli.RunAsync(["--connection", Connection, .. arguments]);
        Assert.True(result.ExitCode == 0, $"Podman {arguments[0]} failed: {result.Error}");
        return result.Output;
    }

    internal async Task<string> Value(string id)
    {
        var address = (await Run("port", Container(id), "8080/tcp")).Trim();
        using var http = new HttpClient { BaseAddress = new Uri("http://" + address), Timeout = TimeSpan.FromSeconds(2) };
        return await http.GetStringAsync("/value");
    }

    internal static string Workspace
    {
        get
        {
            var directory = new DirectoryInfo(AppContext.BaseDirectory);
            while (!File.Exists(Path.Combine(directory.FullName, "global.json")))
                directory = directory.Parent ?? throw new DirectoryNotFoundException("Spike workspace missing.");
            return directory.FullName;
        }
    }
}
