using System.Text.Json.Nodes;
using MyShell.Runtime.Domain;

namespace MyShell.Runtime.Infrastructure;

/// <summary>Runs Podman CLI commands against one named connection.</summary>
public sealed class PodmanContainerRuntime(PodmanOptions options) : IContainerRuntime
{
    private readonly PodmanCli _cli = new(options);

    public Task LoadImage(string archive, CancellationToken token) => Run(token, "load", "--input", archive);
    public Task TagImage(string source, string target, CancellationToken token) => Run(token, "tag", source, target);

    public Task StartContainer(ContainerSpec spec, CancellationToken token) =>
        Run(token, ["run", "--detach", "--name", spec.Name, "--publish", "127.0.0.1::" + spec.ContainerPort,
            .. (spec.Network is null ? Array.Empty<string>() : ["--network", spec.Network]),
            .. spec.Environment.SelectMany(variable => new[] { "--env", variable.Key + "=" + variable.Value }),
            .. spec.Labels.SelectMany(label => new[] { "--label", label.Key + "=" + label.Value }), spec.Image]);

    public async Task<ContainerObservation?> Inspect(string container, CancellationToken token)
    {
        // "container exists" exits 1 for a missing container and with another code for a real failure.
        var exists = await Execute(token, "container", "exists", container);
        if (exists.Code == 1) return null;
        if (exists.Code != 0) throw new InvalidOperationException("Podman container exists: " + exists.Error);
        var inspected = JsonNode.Parse(await Run(token, "container", "inspect", container))!.AsArray().Single()!;
        return new(container, inspected["State"]?["Running"]?.GetValue<bool>() ?? false, Labels(inspected["Config"]?["Labels"]));
    }

    public async Task<IReadOnlyList<ContainerObservation>> ListLabelled(string label, string value, CancellationToken token)
    {
        var listed = JsonNode.Parse(await Run(token, "ps", "--all", "--filter", "label=" + label + "=" + value, "--format", "json")) as JsonArray ?? [];
        return [.. listed.Select(container => new ContainerObservation(
            container!["Names"]!.AsArray().First()!.GetValue<string>(),
            string.Equals(container["State"]?.GetValue<string>(), "running", StringComparison.OrdinalIgnoreCase),
            Labels(container["Labels"])))];
    }

    private static IReadOnlyDictionary<string, string> Labels(JsonNode? labels) =>
        labels is JsonObject values ? values.ToDictionary(entry => entry.Key, entry => entry.Value?.GetValue<string>() ?? "") : new Dictionary<string, string>();

    /// <summary>
    /// The loopback address of the container's published port. A container that is not serving yet (starting,
    /// stopped) prints nothing: that is reported as InvalidOperationException, as any other Podman failure is.
    /// </summary>
    public async Task<string> PublishedAddress(string container, int containerPort, CancellationToken token)
    {
        var published = (await Run(token, "port", container, containerPort + "/tcp"))
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault();
        var address = "http://" + published;
        if (published is null || !Uri.TryCreate(address, UriKind.Absolute, out var uri) || uri.Port <= 0 || uri.AbsolutePath != "/")
            throw new InvalidOperationException("Podman port: " + container + " has no published port " + containerPort + " yet.");
        return address;
    }

    public Task RemoveContainer(string container, CancellationToken token) => Run(token, "rm", "--force", "--ignore", container);
    public Task RemoveImage(string image, CancellationToken token) => Run(token, "rmi", "--ignore", image);

    private Task<string> Run(CancellationToken token, params string[] args) => _cli.Run(token, args);
    private Task<(int Code, string Output, string Error)> Execute(CancellationToken token, params string[] args) => _cli.Execute(token, args);
}
