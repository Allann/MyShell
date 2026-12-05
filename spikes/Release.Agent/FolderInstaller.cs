using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using Podman.Runtime;

namespace Release.Agent;

public sealed class FolderInstaller(IConfiguration configuration, ILogger<FolderInstaller> logger) : BackgroundService
{
    private readonly ConcurrentDictionary<string, InstalledRelease> _installed = new();
    private readonly HashSet<string> _failed = [];
    private readonly HashSet<string> _activated = [];
    private readonly ConcurrentDictionary<string, string> _errors = new();
    private readonly PodmanCli _cli = new(configuration["Podman"] ?? Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs/Podman/podman.exe"));
    private string Prefix => configuration["Prefix"] ?? throw new InvalidOperationException("Fixture resource prefix is required.");
    public InstalledRelease[] Installed => [.. _installed.Values];
    public IReadOnlyDictionary<string, string> Errors => _errors;

    protected override async Task ExecuteAsync(CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            foreach (var folder in Directory.EnumerateDirectories(configuration["ApprovedFolder"]!))
            {
                try { await Consider(folder, token); }
                catch (Exception error) when (error is IOException or JsonException or InvalidOperationException or UnauthorizedAccessException)
                { _errors[Path.GetFileName(folder)] = error.Message; logger.LogDebug(error, "Release not activated"); }
            }
            await Task.Delay(250, token);
        }
    }

    private async Task Consider(string folder, CancellationToken token)
    {
        var marker = Path.Combine(folder, "release.json");
        if (!File.Exists(marker) || IsLink(folder) || IsLink(marker)) return;
        var release = JsonSerializer.Deserialize<ReleaseDescriptor>(await File.ReadAllTextAsync(marker, token));
        if (!Valid(release)) return;
        var key = release!.Id + "-" + release.Version;
        if (_failed.Contains(key) || _activated.Contains(key)) return;
        _installed.TryGetValue(release.Id, out var current);
        var archive = Path.Combine(folder, "image.tar");
        if (!File.Exists(archive) || IsLink(archive) || !await Matches(archive, release.Sha256, token)) return;
        var cache = Path.Combine(configuration["CacheFolder"]!, key);
        Directory.CreateDirectory(cache);
        var local = Path.Combine(cache, "image.tar");
        File.Copy(archive, local, true);
        if (!await Matches(local, release.Sha256, token)) return;
        await Run(token, "load", "--input", local);
        if (await Activate(release, current, token)) _activated.Add(key);
        else _failed.Add(key);
    }

    private bool Valid(ReleaseDescriptor? release) => release is { Id: not null, Version: not null, Image: not null, Sha256: not null } &&
        (configuration["AllowedWidgets"] ?? "").Split(';').Contains(release.Id) &&
        Safe(release.Id) && Safe(release.Version) &&
        release.Image.StartsWith("localhost/" + Prefix + ":", StringComparison.Ordinal) &&
        Regex.IsMatch(release.Sha256, "^[a-fA-F0-9]{64}$");

    private static bool Safe(string value) => Regex.IsMatch(value, "^[a-zA-Z0-9][a-zA-Z0-9.-]{0,63}$");
    private static bool IsLink(string path) => (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0;

    private static async Task<bool> Matches(string path, string expected, CancellationToken token)
    {
        await using var file = File.OpenRead(path);
        return Convert.ToHexString(await SHA256.HashDataAsync(file, token)).Equals(expected, StringComparison.OrdinalIgnoreCase);
    }

    private async Task<bool> Activate(ReleaseDescriptor release, InstalledRelease? previous, CancellationToken token)
    {
        var candidate = Prefix + "-" + release.Id + "-" + release.Version;
        if (previous is not null) await Run(token, "stop", "--time", "1", previous.Container);
        try
        {
            await Run(token, "run", "--detach", "--name", candidate, "--publish", "127.0.0.1::8080",
                "--volume", Prefix + "-installed-" + release.Id + ":/data:U", release.Image);
            var address = "http://" + (await Run(token, "port", candidate, "8080/tcp")).Trim();
            if (await Ready(address, token))
            {
                _installed[release.Id] = new(release.Id, release.Version, address, candidate);
                _errors.TryRemove(release.Id, out _);
                return true;
            }
            _errors[release.Id] = "Candidate failed readiness; previous release restored.";
        }
        catch (InvalidOperationException error) { _errors[release.Id] = error.Message; }
        await Run(token, "rm", "--force", candidate);
        if (previous is not null) await Run(token, "start", previous.Container);
        return false;
    }

    private static async Task<bool> Ready(string address, CancellationToken token)
    {
        using var http = new HttpClient(new SocketsHttpHandler { UseProxy = false }) { Timeout = TimeSpan.FromMilliseconds(500) };
        for (var attempt = 0; attempt < 10; attempt++)
        {
            try { if ((await http.GetAsync(address + "/health", token)).IsSuccessStatusCode) return true; }
            catch (HttpRequestException) { }
            catch (OperationCanceledException) when (!token.IsCancellationRequested) { }
            await Task.Delay(100, token);
        }
        return false;
    }

    private async Task<string> Run(CancellationToken token, params string[] args)
    {
        var result = await _cli.RunAsync(token, ["--connection", configuration["Connection"] ?? "myshell-spike", .. args]);
        if (result.ExitCode != 0) throw new InvalidOperationException(result.Error);
        return result.Output;
    }
}
