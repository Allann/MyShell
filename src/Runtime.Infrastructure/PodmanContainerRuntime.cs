using System.Diagnostics;
using MyShell.Runtime.Domain;

namespace MyShell.Runtime.Infrastructure;

public sealed record PodmanOptions(string Executable, string Connection);

/// <summary>Runs Podman CLI commands against one named connection.</summary>
public sealed class PodmanContainerRuntime(PodmanOptions options) : IContainerRuntime
{
    public Task LoadImage(string archive, CancellationToken token) => Run(token, "load", "--input", archive);
    public Task TagImage(string source, string target, CancellationToken token) => Run(token, "tag", source, target);

    public Task StartContainer(ContainerSpec spec, CancellationToken token) =>
        Run(token, ["run", "--detach", "--name", spec.Name, "--publish", "127.0.0.1::" + spec.ContainerPort,
            .. spec.Environment.SelectMany(variable => new[] { "--env", variable.Key + "=" + variable.Value }), spec.Image]);

    public async Task<string> PublishedAddress(string container, int containerPort, CancellationToken token) =>
        "http://" + (await Run(token, "port", container, containerPort + "/tcp")).Trim();

    public Task RemoveContainer(string container, CancellationToken token) => Run(token, "rm", "--force", "--ignore", container);
    public Task RemoveImage(string image, CancellationToken token) => Run(token, "rmi", "--ignore", image);

    private async Task<string> Run(CancellationToken token, params string[] args)
    {
        var info = new ProcessStartInfo(options.Executable) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
        foreach (var arg in new[] { "--connection", options.Connection }.Concat(args)) info.ArgumentList.Add(arg);
        using var process = Process.Start(info) ?? throw new InvalidOperationException("Cannot start Podman.");
        var output = process.StandardOutput.ReadToEndAsync(CancellationToken.None);
        var error = process.StandardError.ReadToEndAsync(CancellationToken.None);
        try { await process.WaitForExitAsync(token); }
        catch (OperationCanceledException)
        {
            if (!process.HasExited) process.Kill(true);
            await process.WaitForExitAsync(CancellationToken.None);
            await Task.WhenAll(output, error);
            throw;
        }
        var result = await output;
        var failure = await error;
        if (process.ExitCode != 0) throw new InvalidOperationException("Podman " + args[0] + ": " + failure);
        return result;
    }
}
