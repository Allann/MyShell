using Podman.Runtime;
using System.Text.Json;
using Xunit;
using System.Diagnostics;

namespace Podman.Runtime.Tests;

public sealed class PodmanCliTests
{
    [Fact]
    public async Task CancellationTerminatesTheLaunchedProcessAndItsChild()
    {
        var directory = Path.Combine(Path.GetTempPath(), "myshell-process-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var script = Path.Combine(directory, "parent.ps1");
        var pidFile = Path.Combine(directory, "pids.json");
        var processes = new List<Process>();
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        await File.WriteAllTextAsync(script, """
            param([string]$PidFile)
            $child = Start-Process -FilePath (Get-Process -Id $PID).Path -ArgumentList '-NoProfile','-Command','Start-Sleep -Seconds 60' -WindowStyle Hidden -PassThru
            @{ parent = $PID; child = $child.Id } | ConvertTo-Json | Set-Content -LiteralPath ($PidFile + '.tmp')
            Move-Item -LiteralPath ($PidFile + '.tmp') -Destination $PidFile
            Wait-Process -Id $child.Id
            """);
        var executable = Path.Combine(Environment.SystemDirectory, "WindowsPowerShell/v1.0/powershell.exe");
        var running = new PodmanCli(executable).RunAsync(cancellation.Token, "-NoProfile", "-File", script, pidFile);
        try
        {
            for (var attempt = 0; attempt < 100 && !File.Exists(pidFile); attempt++) await Task.Delay(100);
            Assert.True(File.Exists(pidFile), "The native fixture did not report its process identities.");
            using var ids = JsonDocument.Parse(await File.ReadAllTextAsync(pidFile));
            processes.Add(Process.GetProcessById(ids.RootElement.GetProperty("parent").GetInt32()));
            processes.Add(Process.GetProcessById(ids.RootElement.GetProperty("child").GetInt32()));
            Assert.All(processes, process => Assert.False(process.HasExited));
            cancellation.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => running);
            Assert.All(processes, process => Assert.True(process.HasExited));
        }
        finally
        {
            cancellation.Cancel();
            foreach (var process in processes)
            {
                try { if (!process.HasExited) process.Kill(entireProcessTree: true); }
                catch (InvalidOperationException) { }
                finally { process.Dispose(); }
            }
            File.Delete(script); File.Delete(pidFile); File.Delete(pidFile + ".tmp"); Directory.Delete(directory);
        }
    }

    internal static string Executable => Environment.GetEnvironmentVariable("PODMAN_EXE")
        ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Programs", "Podman", "podman.exe");

    [Fact]
    public async Task ReportsInstalledPodmanVersion()
    {
        var result = await new PodmanCli(Executable).RunAsync("--version");

        Assert.Equal(0, result.ExitCode);
        Assert.StartsWith("podman version ", result.Output);
    }

    [Fact]
    public async Task ReportsNativeCommandFailureWithoutHidingItsError()
    {
        var result = await new PodmanCli(Executable).RunAsync("myshell-nonexistent-command");

        Assert.NotEqual(0, result.ExitCode);
        Assert.Contains("myshell-nonexistent-command", result.Error);
    }

    [Fact]
    public async Task CancelsALongRunningNativeCommand()
    {
        using var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(200));
        var cli = new PodmanCli(Executable);
        var connection = Environment.GetEnvironmentVariable("PODMAN_CONNECTION") ?? "myshell-spike";

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => cli.RunAsync(cancellation.Token,
            "--connection", connection, "events", "--since", "0s", "--until", "3s"));
    }

    [Fact]
    public async Task AlreadyCancelledCallDoesNotStartTheExecutable()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            new PodmanCli("not-an-installed-executable").RunAsync(cancellation.Token, "--version"));
    }

    [Fact]
    public async Task NamedMachineRunsRootlessLinux()
    {
        var connection = Environment.GetEnvironmentVariable("PODMAN_CONNECTION") ?? "myshell-spike";
        var result = await new PodmanCli(Executable).RunAsync("--connection", connection, "info", "--format", "json");

        Assert.Equal(0, result.ExitCode);
        using var info = JsonDocument.Parse(result.Output);
        var host = info.RootElement.GetProperty("host");
        Assert.Equal("linux", host.GetProperty("os").GetString());
        Assert.True(host.GetProperty("security").GetProperty("rootless").GetBoolean());
    }
}
