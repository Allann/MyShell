using System.Diagnostics;

namespace MyShell.Runtime.Infrastructure;

public sealed record PodmanOptions(string Executable, string Connection);

/// <summary>Runs Podman CLI commands against one named connection; failures are InvalidOperationException.</summary>
internal sealed class PodmanCli(PodmanOptions options)
{
    public async Task<string> Run(CancellationToken token, params string[] args)
    {
        var result = await Execute(token, args);
        if (result.Code != 0) throw new InvalidOperationException("Podman " + args[0] + ": " + result.Error);
        return result.Output;
    }

    public async Task<(int Code, string Output, string Error)> Execute(CancellationToken token, params string[] args)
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
        return (process.ExitCode, await output, await error);
    }
}
