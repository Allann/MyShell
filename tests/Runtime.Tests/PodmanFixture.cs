using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using MyShell.WidgetContracts;

namespace Runtime.Tests;

internal static class PodmanFixture
{
    internal static readonly string Executable = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs/Podman/podman.exe");
    internal static async Task<(int Code, string Output)> Run(params string[] args)
    {
        var info = new ProcessStartInfo(Executable) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
        foreach (var arg in new[] { "--connection", "myshell-spike" }.Concat(args)) info.ArgumentList.Add(arg);
        using var process = Process.Start(info)!;
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(3));
        try { await process.WaitForExitAsync(timeout.Token); }
        catch { process.Kill(true); await process.WaitForExitAsync(); throw; }
        return (process.ExitCode, await output + await error);
    }

    internal static async Task Require(params string[] args)
    {
        var result = await Run(args);
        Xunit.Assert.True(result.Code == 0, result.Output);
    }

    internal static string Workspace => Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../"));

    internal sealed record Declaration(WidgetManifest Manifest, WidgetHosting Hosting);
    internal static readonly Declaration Calculator = new(MyShell.Calculator.CalculatorDefinition.Manifest, MyShell.Calculator.CalculatorDefinition.Hosting);
    internal static readonly Declaration Fault = new(FaultWidgetDefinition.Manifest, FaultWidgetDefinition.Hosting);

    private static readonly SemaphoreSlim PublishGate = new(1, 1);
    private static readonly HashSet<string> Published = [];

    /// <summary>Publishes the widget project, then builds its image, so images never contain stale artifacts.</summary>
    internal static async Task BuildImage(string image, string project, string artifacts, string containerfile, params string[] buildArgs)
    {
        await PublishGate.WaitAsync();
        try
        {
            if (Published.Add(project))
            {
                // Build servers and reused MSBuild nodes would inherit the redirected output and hold it open for minutes.
                var start = new ProcessStartInfo("dotnet", ["publish", Path.Combine(Workspace, project), "-c", "Release", "-o", Path.Combine(Workspace, artifacts), "--disable-build-servers", "-nodeReuse:false"])
                    { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
                start.Environment["MSBUILDDISABLENODEREUSE"] = "1";
                using var publish = Process.Start(start)!;
                var log = publish.StandardOutput.ReadToEndAsync();
                _ = publish.StandardError.ReadToEndAsync();
                await publish.WaitForExitAsync();
                Xunit.Assert.True(publish.ExitCode == 0, await log);
            }
        }
        finally { PublishGate.Release(); }
        await Require(["build", "--tag", image, "--file", Path.Combine(Workspace, containerfile), .. buildArgs, Workspace]);
    }

    internal static Task BuildCalculator(string image) =>
        BuildImage(image, "src/Calculator/Calculator.csproj", "artifacts/calculator", "src/Calculator/Containerfile");

    internal static Task BuildFault(string image, bool unhealthy) =>
        BuildImage(image, "tests/Fixtures/FaultWidget/FaultWidget.csproj", "artifacts/fault-widget",
            "tests/Fixtures/FaultWidget/Containerfile", "--build-arg", "UNHEALTHY=" + unhealthy.ToString().ToLowerInvariant());

    /// <summary>Publishes a complete release: archive first, declaration last.</summary>
    internal static async Task Publish(string folder, string image, Declaration declaration)
    {
        Directory.CreateDirectory(folder);
        var archive = Path.Combine(folder, "image.tar");
        await Require("save", "--output", archive, image);
        await using var stream = File.OpenRead(archive);
        var hash = Convert.ToHexString(await SHA256.HashDataAsync(stream));
        var release = new WidgetRelease(WidgetContractValidation.CurrentVersion, declaration.Manifest, declaration.Hosting, image, hash);
        await File.WriteAllTextAsync(Path.Combine(folder, "release.json"), JsonSerializer.Serialize(release, WidgetContractJson.Options));
    }
}
