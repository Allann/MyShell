using System.Diagnostics;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using MyShell.Runtime.Infrastructure;
using MyShell.WidgetContracts;
using NATS.Client.Core;
using NATS.Net;
using Xunit;

namespace EventDelivery.EndToEnd;

/// <summary>
/// The real runtime in-process, against real Podman, installing real Calendar, Organisation, People and Leave images built from this
/// workspace. Each test gets its own resource prefix, approved folder and cache, and removes everything it created.
/// </summary>
public sealed class EndToEndRuntime : IAsyncDisposable
{
    public const string Connection = "myshell-spike";
    private const string Token = "test-secret";
    private static readonly SemaphoreSlim BuildGate = new(1, 1);
    private static Task<IReadOnlyDictionary<string, Release>>? built;

    /// <summary>A widget ready to install: its image archive and its release declaration.</summary>
    public sealed record Release(string Archive, WidgetRelease Declaration);

    private readonly string prefix = "myshell-e2e-" + Guid.NewGuid().ToString("N")[..10];
    private readonly string root;
    private readonly WebApplicationFactory<MyShell.Runtime.Program> app;
    private IReadOnlyDictionary<string, Release> releases = new Dictionary<string, Release>();

    public HttpClient Runtime { get; }
    public string Prefix => prefix;
    public string CacheFolder => Path.Combine(root, "cache");
    private string Approved => Path.Combine(root, "approved");

    private EndToEndRuntime()
    {
        root = Path.Combine(Workspace, "artifacts", prefix);
        Directory.CreateDirectory(Approved);
        app = new WebApplicationFactory<MyShell.Runtime.Program>().WithWebHostBuilder(builder => builder
            .UseSetting("Shell:Token", Token)
            .UseSetting("Shell:Connection", Connection)
            .UseSetting("Shell:Origin", "http://localhost")
            .UseSetting("Shell:ApprovedFolder", Approved)
            .UseSetting("Shell:CacheFolder", CacheFolder)
            .UseSetting("Shell:ResourcePrefix", prefix));
        Runtime = app.CreateClient();
        Runtime.DefaultRequestHeaders.Authorization = new("Bearer", Token);
    }

    public static async Task<EndToEndRuntime> StartAsync()
    {
        var releases = await BuildOnceAsync();
        var runtime = new EndToEndRuntime { releases = releases };
        return runtime;
    }

    // ---- Releases ----------------------------------------------------------------------------

    private static Task<IReadOnlyDictionary<string, Release>> BuildOnceAsync()
    {
        lock (BuildGate) return built ??= BuildAsync();
    }

    /// <summary>Publishes every widget, builds their images from the workspace and saves each archive once per test run.</summary>
    private static async Task<IReadOnlyDictionary<string, Release>> BuildAsync()
    {
        // One folder, replaced on each run, so archives from earlier runs never accumulate.
        var folder = Path.Combine(Workspace, "artifacts", "e2e-releases");
        if (Directory.Exists(folder)) Directory.Delete(folder, true);
        Directory.CreateDirectory(folder);
        var calendars = await BuildAsync(folder, "calendars", "src/Calendar/Calendars/Calendars.csproj", "artifacts/calendars", "src/Calendar/Calendars/Containerfile",
            MyShell.Calendars.CalendarDefinition.Manifest, MyShell.Calendars.CalendarDefinition.Hosting);
        var organisation = await BuildAsync(folder, "organisation", "src/Organisation/Organisation/Organisation.csproj", "artifacts/organisation", "src/Organisation/Organisation/Containerfile",
            MyShell.Organisation.OrganisationDefinition.Manifest, MyShell.Organisation.OrganisationDefinition.Hosting);
        var people = await BuildAsync(folder, "people", "src/People/People/People.csproj", "artifacts/people", "src/People/People/Containerfile",
            MyShell.People.PeopleDefinition.Manifest, MyShell.People.PeopleDefinition.Hosting);
        var leave = await BuildAsync(folder, "leave", "src/Leave/Leave/Leave.csproj", "artifacts/leave", "src/Leave/Leave/Containerfile",
            MyShell.Leave.LeaveDefinition.Manifest, MyShell.Leave.LeaveDefinition.Hosting);
        return new Dictionary<string, Release> { ["calendars"] = calendars, ["organisation"] = organisation, ["people"] = people, ["leave"] = leave };
    }

    private static async Task<Release> BuildAsync(string folder, string id, string project, string artifacts, string containerfile, WidgetManifest manifest, WidgetHosting hosting)
    {
        await Dotnet("publish", Path.Combine(Workspace, project), "-c", "Release", "-o", Path.Combine(Workspace, artifacts), "--disable-build-servers", "-nodeReuse:false");
        var image = $"localhost/myshell-e2e-{id}:test";
        await Podman("build", "--tag", image, "--file", Path.Combine(Workspace, containerfile), Workspace);
        var archive = Path.Combine(folder, id + ".tar");
        await Podman("save", "--output", archive, image);
        await using var stream = File.OpenRead(archive);
        var hash = Convert.ToHexString(await SHA256.HashDataAsync(stream));
        return new(archive, new WidgetRelease(manifest.ContractVersion, manifest, hosting, image, hash));
    }

    // ---- Installing and observing ------------------------------------------------------------

    /// <summary>Publishes the widget's release into the approved folder, archive first and declaration last, and waits until it is ready.</summary>
    public async Task<JsonObject> InstallAsync(string id)
    {
        var release = releases[id];
        var folder = Path.Combine(Approved, id);
        Directory.CreateDirectory(folder);
        File.Copy(release.Archive, Path.Combine(folder, "image.tar"));
        await File.WriteAllTextAsync(Path.Combine(folder, "release.json"), JsonSerializer.Serialize(release.Declaration, WidgetContractJson.Options));
        return await UntilAsync(async () => (await WidgetAsync(id)) is { } widget && State(widget) == "ready" ? widget : null, $"{id} ready",
            async () => (await WidgetAsync(id)) is { } widget && State(widget) == "failed" ? widget.ToJsonString() : null);
    }

    /// <summary>Withdraws the widget's release and waits until the runtime has removed it.</summary>
    public async Task UninstallAsync(string id)
    {
        Directory.Delete(Path.Combine(Approved, id), true);
        await UntilAsync(async () => (await WidgetAsync(id)) is not { } widget || State(widget) == "removed" ? true : (bool?)null, $"{id} removed");
    }

    public async Task<JsonObject?> WidgetAsync(string id) =>
        (await Runtime.GetFromJsonAsync<JsonArray>("/api/widgets"))!.OfType<JsonObject>().FirstOrDefault(w => w["id"]!.GetValue<string>() == id);

    public async Task<JsonObject> SnapshotAsync() => (await Runtime.GetFromJsonAsync<JsonObject>("/api/snapshot"))!;

    private static string State(JsonObject widget) => widget["state"]!.GetValue<string>();

    public static string ContainerOf(JsonObject widget) => widget["container"]!.GetValue<string>();

    /// <summary>The installation id, which names the container after the prefix and fixes the widget's broker password.</summary>
    public MyShell.Runtime.Domain.InstallationId InstallationOf(JsonObject widget) => new(ContainerOf(widget)[(prefix.Length + 1)..]);

    /// <summary>A client for the widget's own HTTP API on its container's published loopback port, identified as the runtime identifies the local owner.</summary>
    public async Task<HttpClient> WidgetClientAsync(JsonObject widget, int containerPort)
    {
        var address = (await Podman("port", ContainerOf(widget), containerPort + "/tcp")).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)[0];
        var client = new HttpClient { BaseAddress = new Uri("http://" + address), Timeout = TimeSpan.FromSeconds(10) };
        var secret = new FileIngressSecrets(Path.Combine(CacheFolder, "ingress.secret")).For(InstallationOf(widget));
        foreach (var (name, value) in MyShell.Runtime.WidgetIdentity.Headers(MyShell.Runtime.Viewer.LocalOwner, secret)) client.DefaultRequestHeaders.Add(name, value);
        return client;
    }

    /// <summary>A client the runtime of a shared installation would identify as <paramref name="subject"/>, so never as a local owner.</summary>
    public static HttpClient As(HttpClient widget, string subject)
    {
        var client = new HttpClient { BaseAddress = widget.BaseAddress, Timeout = TimeSpan.FromSeconds(10) };
        // Everything the runtime would send for the local owner, its secret included, but for another login.
        foreach (var (name, values) in widget.DefaultRequestHeaders) client.DefaultRequestHeaders.TryAddWithoutValidation(name, values);
        client.DefaultRequestHeaders.Remove(IdentityHeaders.Subject);
        client.DefaultRequestHeaders.Add(IdentityHeaders.Subject, subject);
        client.DefaultRequestHeaders.Remove(IdentityHeaders.LocalOwner);
        return client;
    }

    /// <summary>Reads a widget's snapshot as the runtime does; signed-in people may not.</summary>
    public static async Task<JsonObject?> ReadSnapshotAsync(HttpClient widget, string path)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Add(IdentityHeaders.Caller, IdentityHeaders.RuntimeCaller);
        using var response = await widget.SendAsync(request);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<JsonObject>();
    }

    /// <summary>A client for the broker as the runtime's admin, on its loopback port.</summary>
    public async Task<NatsClient> BrokerAsync(string user = "admin", string? password = null)
    {
        var address = (await Podman("port", prefix + "-broker", "4222/tcp")).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)[0];
        var secrets = new FileBrokerSecrets(Path.Combine(CacheFolder, "broker.secret"));
        return new NatsClient(new NatsOpts
        {
            Url = "nats://" + address, AuthOpts = new NatsAuthOpts { Username = user, Password = password ?? secrets.Admin },
            ConnectTimeout = TimeSpan.FromSeconds(2), RequestTimeout = TimeSpan.FromSeconds(5), MaxReconnectRetry = 0,
        });
    }

    public string BrokerPassword(MyShell.Runtime.Domain.InstallationId installation) =>
        new FileBrokerSecrets(Path.Combine(CacheFolder, "broker.secret")).Password(installation);

    /// <summary>Polls until <paramref name="read"/> returns a value, failing early when <paramref name="failure"/> reports one.</summary>
    public static async Task<T> UntilAsync<T>(Func<Task<T?>> read, string what, Func<Task<string?>>? failure = null, int seconds = 180)
    {
        var deadline = DateTime.UtcNow.AddSeconds(seconds);
        while (true)
        {
            if (await read() is { } value) return value;
            if (failure is not null && await failure() is { } reason) Assert.Fail($"Waiting for {what}: {reason}");
            Assert.True(DateTime.UtcNow < deadline, $"Timed out waiting for {what}.");
            await Task.Delay(500);
        }
    }

    public static async Task<string> Podman(params string[] args)
    {
        var (code, output, error) = await RunAsync(PodmanExecutable(), ["--connection", Connection, .. args]);
        Assert.True(code == 0, $"podman {args[0]} failed: {error}");
        return output;
    }

    public async ValueTask DisposeAsync()
    {
        Runtime.Dispose();
        await app.DisposeAsync();
        // Only this test's resources: every runtime resource is named after its unique prefix.
        var containers = (await RunAsync(PodmanExecutable(), ["--connection", Connection, "ps", "--all", "--filter", "name=^" + prefix + "-", "--format", "{{.Names}}"])).Output
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        foreach (var container in containers) await RunAsync(PodmanExecutable(), ["--connection", Connection, "rm", "--force", "--volumes", "--ignore", container]);
        var images = (await RunAsync(PodmanExecutable(), ["--connection", Connection, "images", "--filter", "reference=localhost/" + prefix + "-*", "--format", "{{.Repository}}:{{.Tag}}"])).Output
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        foreach (var image in images) await RunAsync(PodmanExecutable(), ["--connection", Connection, "rmi", "--ignore", image]);
        await RunAsync(PodmanExecutable(), ["--connection", Connection, "volume", "rm", "--force", prefix + "-broker"]);
        await RunAsync(PodmanExecutable(), ["--connection", Connection, "network", "rm", "--force", prefix + "-events"]);
        try { Directory.Delete(root, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    // ---- Processes ---------------------------------------------------------------------------

    public static string Workspace { get; } = FindWorkspace();

    private static string FindWorkspace()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "MyShell.slnx"))) directory = directory.Parent;
        return (directory ?? throw new DirectoryNotFoundException("MyShell solution root not found")).FullName;
    }

    private static string PodmanExecutable()
    {
        if (Environment.GetEnvironmentVariable("PODMAN_EXE") is { Length: > 0 } configured) return configured;
        var candidates = (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator).Select(folder => Path.Combine(folder, "podman.exe"))
            .Append(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs/Podman/podman.exe"))
            .Append(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "RedHat/Podman/podman.exe"));
        return candidates.FirstOrDefault(File.Exists) ?? throw new InvalidOperationException("podman.exe was not found");
    }

    private static async Task Dotnet(params string[] args)
    {
        var (code, output, error) = await RunAsync("dotnet", args, new() { ["MSBUILDDISABLENODEREUSE"] = "1" });
        Assert.True(code == 0, $"dotnet {args[0]} failed: {output}{error}");
    }

    private static async Task<(int Code, string Output, string Error)> RunAsync(string executable, string[] args, Dictionary<string, string>? environment = null)
    {
        var info = new ProcessStartInfo(executable) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
        foreach (var arg in args) info.ArgumentList.Add(arg);
        foreach (var (name, value) in environment ?? []) info.Environment[name] = value;
        using var process = Process.Start(info)!;
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(5));
        try { await process.WaitForExitAsync(timeout.Token); }
        catch { process.Kill(true); await process.WaitForExitAsync(); throw; }
        return (process.ExitCode, await output, await error);
    }
}
