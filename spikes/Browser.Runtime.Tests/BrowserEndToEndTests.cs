using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text.Json;
using Xunit;
using Xunit.Abstractions;

namespace Browser.Runtime.Tests;

public sealed class BrowserEndToEndTests(WidgetEnvironment widgets, ITestOutputHelper output) : IClassFixture<WidgetEnvironment>
{
    [Fact]
    public Task RealBrowserEmbedsTrustedHttpsWidgetsAndReflectsIndependentLifecycle() => Run(false);

    [Fact]
    public Task PublicOriginBrowserHonoursLocalNetworkPermission() => Run(true);

    private async Task Run(bool remote)
    {
        foreach (var id in widgets.Ids) await widgets.Run("stop", "--time", "1", widgets.Container(id));
        var port = FreePort();
        var runtimeOrigin = $"https://shell.dev.localhost:{port}";
        var shellOrigin = remote ? "https://example.com" : runtimeOrigin;
        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var directory = Path.Combine(WidgetEnvironment.Workspace, "artifacts", widgets.RunId);
        var certificate = widgets.Certificate;
        var settings = Path.Combine(directory, "runtime.json");
        await File.WriteAllTextAsync(settings, JsonSerializer.Serialize(new
        {
            Poc = new
            {
                Token = token, ShellOrigin = shellOrigin, RuntimeOrigin = runtimeOrigin, Port = port, Certificate = certificate.PfxPath,
                Podman = widgets.Executable, widgets.Connection,
                ShellPath = Path.Combine(WidgetEnvironment.Workspace, "spikes/Browser.Shell/dist"),
                Widgets = widgets.Ids.Select(id => new WidgetDefinition(id, WidgetEnvironment.Title(id),
                    $"https://{id}.dev.localhost:{port}", widgets.Container(id)))
            }
        }));
        var hostStart = new ProcessStartInfo("dotnet")
        {
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true
        };
        hostStart.ArgumentList.Add(Path.Combine(WidgetEnvironment.Workspace,
            "spikes/Browser.Runtime/bin/Debug/net10.0/Browser.Runtime.dll"));
        hostStart.Environment["MYSHELL_POC_CONFIG"] = settings;
        using var host = Process.Start(hostStart)!;
        var hostOutput = host.StandardOutput.ReadToEndAsync();
        var hostError = host.StandardError.ReadToEndAsync();
        try
        {
            await WaitForHost(port, host);
            var browserStart = new ProcessStartInfo("cmd.exe")
            {
                WorkingDirectory = Path.Combine(WidgetEnvironment.Workspace, "spikes/Browser.Shell"),
                UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardOutput = true, RedirectStandardError = true
            };
            browserStart.ArgumentList.Add("/d");
            browserStart.ArgumentList.Add("/s");
            browserStart.ArgumentList.Add("/c");
            browserStart.ArgumentList.Add(remote ? "npx.cmd playwright test --config playwright.remote.config.ts" : "npm.cmd run test:browser");
            browserStart.Environment["POC_SHELL_ORIGIN"] = shellOrigin;
            browserStart.Environment["POC_SESSION_TOKEN"] = token;
            browserStart.Environment["POC_RUNTIME_ORIGIN"] = runtimeOrigin;
            browserStart.Environment["CI"] = "true";
            using var browser = Process.Start(browserStart)!;
            var browserOutput = browser.StandardOutput.ReadToEndAsync();
            var browserError = browser.StandardError.ReadToEndAsync();
            using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(2));
            try { await browser.WaitForExitAsync(timeout.Token); }
            finally { if (!browser.HasExited) browser.Kill(entireProcessTree: true); }
            var result = ((await browserOutput) + (await browserError)).Replace(token, "[redacted]");
            output.WriteLine(result);
            Assert.True(browser.ExitCode == 0, result);
        }
        finally
        {
            if (!host.HasExited) host.Kill(entireProcessTree: true);
            await host.WaitForExitAsync();
            var logs = (await hostOutput) + (await hostError);
            output.WriteLine(logs.Replace(token, "[redacted]"));
            File.Delete(settings);
        }
    }

    private static int FreePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }

    private static async Task WaitForHost(int port, Process host)
    {
        using var http = new HttpClient(new SocketsHttpHandler { UseProxy = false }) { Timeout = TimeSpan.FromSeconds(5) };
        for (var attempt = 0; attempt < 40; attempt++)
        {
            Assert.False(host.HasExited, "HTTPS runtime exited before becoming reachable.");
            try
            {
                using var response = await http.GetAsync($"https://localhost:{port}/api/widgets");
                Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
                return;
            }
            catch (HttpRequestException) { await Task.Delay(250); }
            catch (TaskCanceledException) { await Task.Delay(250); }
        }
        throw new TimeoutException("HTTPS runtime did not become reachable with normal certificate validation.");
    }
}
