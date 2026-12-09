using System.Diagnostics;
using MyShell.Runtime.Infrastructure;

namespace Runtime.Infrastructure.Tests;

/// <summary>The development Podman connection, for tests that inspect what the adapters created.</summary>
internal static class PodmanHelper
{
    internal static readonly PodmanOptions Options = new(Executable(), "myshell-spike");

    private static string Executable()
    {
        if (Environment.GetEnvironmentVariable("PODMAN_EXE") is { Length: > 0 } configured) return configured;
        var candidates = (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator).Select(folder => Path.Combine(folder, "podman.exe"))
            .Append(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs/Podman/podman.exe"))
            .Append(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "RedHat/Podman/podman.exe"));
        return candidates.FirstOrDefault(File.Exists) ?? throw new InvalidOperationException("podman.exe was not found");
    }

    internal static async Task<string> Run(params string[] args)
    {
        var result = await Execute(args);
        Xunit.Assert.True(result.Code == 0, $"podman {args[0]}: {result.Output}");
        return result.Output;
    }

    internal static async Task<(int Code, string Output)> Execute(params string[] args)
    {
        var info = new ProcessStartInfo(Options.Executable) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
        foreach (var arg in new[] { "--connection", Options.Connection }.Concat(args)) info.ArgumentList.Add(arg);
        using var process = Process.Start(info)!;
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();
        return (process.ExitCode, await output + await error);
    }
}
