using Podman.Runtime;

namespace Browser.Runtime;

public sealed record WidgetDefinition(string Id, string Title, string Origin, string Container);
public sealed record WidgetView(string Id, string Title, string Origin, bool Available);
public sealed class CommandOutcomeUnknownException(Exception cause)
    : Exception("Command outcome unknown. Check widget state before retrying.", cause);

public sealed class WidgetRuntime(IConfiguration configuration) : IDisposable
{
    private readonly WidgetDefinition[] _widgets = configuration.GetSection("Poc:Widgets").Get<WidgetDefinition[]>() ?? [];
    private readonly PodmanCli _cli = new(configuration["Poc:Podman"] ?? Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Podman", "podman.exe"));
    private readonly string _connection = configuration["Poc:Connection"] ?? "myshell-spike";
    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(1) };

    public WidgetDefinition? Find(string id) => _widgets.SingleOrDefault(widget => widget.Id == id);
    internal string FrameSources => string.Join(" ", _widgets.Select(widget => widget.Origin));
    internal WidgetDefinition? FindOrigin(string authority) => _widgets.SingleOrDefault(widget =>
        new Uri(widget.Origin).Authority.Equals(authority, StringComparison.OrdinalIgnoreCase));

    public Task<WidgetView[]> GetViewsAsync() => Task.WhenAll(_widgets.Select(View));

    internal async Task<WidgetView> View(WidgetDefinition widget)
    {
        var running = await Run("inspect", "--format", "{{.State.Running}}", widget.Container);
        var available = running.ExitCode == 0 && running.Output.Trim() == "true" && await IsHealthy(widget);
        return new WidgetView(widget.Id, widget.Title, widget.Origin, available);
    }

    private async Task<bool> IsHealthy(WidgetDefinition widget)
    {
        try
        {
            using var response = await _http.GetAsync(await Destination(widget) + "health");
            return response.IsSuccessStatusCode;
        }
        catch (HttpRequestException) { return false; }
        catch (TaskCanceledException) { return false; }
    }

    public async Task<bool> Start(WidgetDefinition widget)
    {
        await Require("start", widget.Container);
        for (var attempt = 0; attempt < 30; attempt++)
        {
            if ((await View(widget)).Available) return true;
            await Task.Delay(100);
        }
        return false;
    }

    public async Task<bool> Stop(WidgetDefinition widget)
    {
        await Require("stop", "--time", "1", widget.Container);
        return true;
    }

    public async Task<bool> Command(WidgetDefinition widget, string value)
    {
        if (!(await View(widget)).Available) return false;
        try
        {
            using var response = await _http.PostAsync(await Destination(widget) + "value", new StringContent(value));
            response.EnsureSuccessStatusCode();
            return true;
        }
        catch (HttpRequestException error) { throw new CommandOutcomeUnknownException(error); }
        catch (TaskCanceledException error) { throw new CommandOutcomeUnknownException(error); }
    }

    public async Task<string> Destination(WidgetDefinition widget)
        => "http://" + (await Require("port", widget.Container, "8080/tcp")).Trim() + "/";

    private Task<CommandResult> Run(params string[] arguments) =>
        _cli.RunAsync(["--connection", _connection, .. arguments]);

    private async Task<string> Require(params string[] arguments)
    {
        var result = await Run(arguments);
        if (result.ExitCode != 0) throw new InvalidOperationException("Podman could not complete the requested widget operation.");
        return result.Output;
    }

    public void Dispose() => _http.Dispose();
}
